#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System.Collections.Generic;
using System.Linq;
using Bencodex.Types;
using Lib9c.Tests.Fixtures.TableCSV.Stake;
using Lib9c.Tests.Util;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Libplanet.Types.Consensus;
using Nekoyume;
using Nekoyume.Action;
using Nekoyume.Action.Guild;
using Nekoyume.Action.Guild.Migration.LegacyModels;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.Model.Guild;
using Nekoyume.Model.State;
using Nekoyume.Module;
using Nekoyume.Module.Guild;
using Nekoyume.TableData.Stake;
using Nekoyume.TypedAddress;
using Nekoyume.ValidatorDelegation;
using Xunit;

/// <summary>
/// Checks that ordinary user flows that touch the validator keep working after a validator
/// consensus key rotation.
/// </summary>
public class ConsensusKeyRotationUserFlowTest
{
    private const long StakeAmount = 100;

    private readonly PrivateKey _oldKey = new PrivateKey();
    private readonly PrivateKey _newKey = new PrivateKey();
    private readonly Address _recipient = new PrivateKey().Address;

    [Fact]
    public void UserFlows_AfterRotation_Work()
    {
        // Given: a validator promoted with the old key and a rotation at the activation height.
        var sheetsOverride = new Dictionary<string, string>
        {
            { "StakeRegularFixedRewardSheet_V1", StakeRegularFixedRewardSheetFixtures.V1 },
            { "StakeRegularFixedRewardSheet_V2", StakeRegularFixedRewardSheetFixtures.V2 },
            { "StakeRegularRewardSheet_V1", StakeRegularRewardSheetFixtures.V1 },
            { "StakeRegularRewardSheet_V2", StakeRegularRewardSheetFixtures.V2 },
            { nameof(StakePolicySheet), StakePolicySheetFixtures.V2 },
        };
        var (_, agentAddr, avatarAddr, world) = InitializeUtil.InitializeStates(
            sheetsOverride: sheetsOverride);
        world = world.SetDelegationMigrationHeight(0);
        var height = 1L;
        world = DelegationUtil.EnsureValidatorPromotionReady(
            world, _oldKey.PublicKey, 50, height);
        var operatorAddress = _oldKey.Address;
        var power = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(operatorAddress).Power;
        world = world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, power),
        }));

        var activation = height + 1;
        using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
        {
            new ConsensusKeyRotation.Entry(
                _oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _recipient, activation),
        });
        world = new RotateValidatorConsensusKey().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation,
            Miner = _oldKey.Address,
            IsPolicyAction = true,
        });
        var rotated = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(operatorAddress);
        Assert.Equal(_newKey.PublicKey, rotated.PublicKey);
        height = activation + 1;

        // MakeGuild with the operator address as the validator.
        world = DelegationUtil.MakeGuild(
            world, agentAddr, operatorAddress, height, out var guildAddress);

        // Stake as a guild member: the stake is delegated to the operator's ledger.
        world = DelegationUtil.MintNCG(world, agentAddr, StakeAmount, height);
        world = DelegationUtil.Stake(world, agentAddr, StakeAmount, height);
        var delegatee = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(operatorAddress);
        Assert.True(delegatee.Power > power);
        var listed = Assert.Single(
            new ValidatorRepository(world, new ActionContext()).GetValidatorList().Validators);
        Assert.Equal(new Validator(_newKey.PublicKey, delegatee.Power), listed);

        // ClaimStakeReward still works for the guild member.
        Assert.True(world.TryGetStakeState(agentAddr, out var stakeState));
        var claimHeight = stakeState.ClaimableBlockIndex;
        world = new ClaimStakeReward(avatarAddr).Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = claimHeight,
            Signer = agentAddr,
        });
        Assert.True(world.TryGetStakeState(agentAddr, out var claimedStakeState));
        Assert.Equal(claimHeight, claimedStakeState.ReceivedBlockIndex);

        // JoinGuild by another staker.
        var joiner = new PrivateKey().Address;
        world = DelegationUtil.MintNCG(world, joiner, StakeAmount, claimHeight);
        world = DelegationUtil.Stake(world, joiner, StakeAmount, claimHeight);
        world = DelegationUtil.JoinGuild(world, joiner, guildAddress, claimHeight);
        Assert.Equal(
            guildAddress,
            new GuildRepository(world, new ActionContext())
                .GetJoinedGuild(new AgentAddress(joiner)));

        // ApprovePledge joins the planetarium guild that delegates to the operator.
        var planetariumGuildAddress = AddressUtil.CreateGuildAddress();
        world = new GuildRepository(
                world,
                new ActionContext
                {
                    Signer = GuildConfig.PlanetariumGuildOwner,
                    BlockIndex = claimHeight,
                })
            .MakeGuild(planetariumGuildAddress, operatorAddress).World;
        var pledger = new PrivateKey().Address;
        var contractAddress = pledger.Derive(nameof(RequestPledge));
        world = world.SetLegacyState(
            contractAddress,
            List.Empty
                .Add(MeadConfig.PatronAddress.Serialize())
                .Add(false.Serialize())
                .Add(RequestPledge.DefaultRefillMead.Serialize()));
        world = new ApprovePledge { PatronAddress = MeadConfig.PatronAddress }
            .Execute(new ActionContext
            {
                PreviousState = world,
                BlockIndex = claimHeight,
                Signer = pledger,
            });
        Assert.Equal(
            planetariumGuildAddress,
            new GuildRepository(world, new ActionContext())
                .GetJoinedGuild(new AgentAddress(pledger)));

        // The consensus set follows the operator's ledger under the new key.
        world = new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = claimHeight,
            IsPolicyAction = true,
        });
        var finalDelegatee = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(operatorAddress);
        var validator = Assert.Single(world.GetValidatorSet().Validators);
        Assert.Equal(new Validator(_newKey.PublicKey, finalDelegatee.Power), validator);

        // Nothing has been paid to the operator address.
        foreach (var currency in new[] { world.GetGoldCurrency(), Currencies.Mead, Currencies.GuildGold })
        {
            Assert.Equal(currency * 0, world.GetBalance(operatorAddress, currency));
        }
    }

    [Fact]
    public void CreatePledge_AfterRotation_PointsPlanetariumGuildToOperator()
    {
        // Given: no planetarium guild yet, and a block proposed by the new key.
        var (_, _, _, world) = InitializeUtil.InitializeStates();
        var adminAddress = new PrivateKey().Address;
        world = world
            .SetLegacyState(Addresses.Admin, new AdminState(adminAddress, long.MaxValue).Serialize())
            .MintAsset(new ActionContext(), MeadConfig.PatronAddress, Currencies.Mead * 100)
            .SetDelegationMigrationHeight(0);
        var height = 1L;
        world = DelegationUtil.EnsureValidatorPromotionReady(
            world, _oldKey.PublicKey, 50, height);
        var power = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(_oldKey.Address).Power;
        world = world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, power),
        }));
        var activation = height + 1;
        using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
        {
            new ConsensusKeyRotation.Entry(
                _oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _recipient, activation),
        });
        world = new RotateValidatorConsensusKey().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation,
            Miner = _oldKey.Address,
            IsPolicyAction = true,
        });

        // When
        var pledged = new PrivateKey().Address;
        var action = new CreatePledge
        {
            PatronAddress = MeadConfig.PatronAddress,
            Mead = RequestPledge.DefaultRefillMead,
            AgentAddresses = new List<(Address, Address)> { (pledged, pledged.GetPledgeAddress()) },
        };
        world = action.Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation + 1,
            Signer = adminAddress,
            Miner = _newKey.Address,
            RandomSeed = 0,
        });

        // Then: the planetarium guild delegates to the operator, and the pledged agent joined.
        var repository = new GuildRepository(world, new ActionContext());
        var guildAddress = repository.GetJoinedGuild(GuildConfig.PlanetariumGuildOwner);
        Assert.NotNull(guildAddress);
        Assert.Equal(_oldKey.Address, repository.GetGuild(guildAddress!.Value).ValidatorAddress);
        Assert.Equal(guildAddress, repository.GetJoinedGuild(new AgentAddress(pledged)));
    }
}
