#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Common;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Libplanet.Types.Blocks;
using Libplanet.Types.Consensus;
using Libplanet.Types.Evidence;
using Nekoyume;
using Nekoyume.Action;
using Nekoyume.Action.Guild.Migration;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.Model.Guild;
using Nekoyume.Module;
using Nekoyume.Module.Guild;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Xunit;

public class RotateValidatorConsensusKeyTest : ValidatorDelegationTestBase
{
    private static readonly FungibleAssetValue ValidatorGold = DelegationCurrency * 100;

    private readonly PrivateKey _oldKey = new PrivateKey();
    private readonly PrivateKey _newKey = new PrivateKey();
    private readonly Address _recipient = new PrivateKey().Address;

    private Address Operator => _oldKey.Address;

    [Fact]
    public void Serialization()
    {
        var action = new RotateValidatorConsensusKey();
        Assert.Equal(Null.Value, action.PlainValue);
        new RotateValidatorConsensusKey().LoadPlainValue(action.PlainValue);
    }

    [Fact]
    public void Execute_EmptyTable_ReturnsSameWorld()
    {
        // Independent of the built-in table of the branch.
        using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
            Array.Empty<ConsensusKeyRotation.Entry>());
        var world = EnsureValidator(World, out var height);
        Assert.Empty(ConsensusKeyRotation.Entries);

        var result = ExecuteRotate(world, height + 100);

        Assert.Same(world, result);
    }

    [Fact]
    public void Execute_BeforeActivation_ReturnsSameWorld()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 10;
        using var rotation = Override(activation);

        var result = ExecuteRotate(world, activation - 1);

        Assert.Same(world, result);
        Assert.False(result.HasAnyValidatorKeyRotation());
    }

    [Fact]
    public void Execute_WithoutDelegatee_StillWritesTheRotation()
    {
        // Nothing to read (no migration height, no delegatee): the rotation still writes the
        // final state (record, summary, list and set with the new key at power 1) and skips
        // the ledger jobs.  It never throws.
        var world = new World(Libplanet.Mocks.MockUtil.MockModernWorldState);
        using var rotation = Override(1L);

        var result = ExecuteRotate(world, 10L);

        Assert.True(result.IsRevokedValidatorOperator(Operator));
        Assert.Single(result.GetSummary());
        Assert.Equal(
            new Validator(_newKey.PublicKey, System.Numerics.BigInteger.One),
            Assert.Single(result.GetValidatorSet().Validators));
    }

    [Fact]
    public void Execute_RotatesKeyAndRedirectsRewards()
    {
        // Given: a validator with a changed commission, accumulated self rewards and balances.
        var world = EnsureValidator(World, out var height);
        world = EnsureCommissionChangedValidator(world, _oldKey, 15, ref height);
        world = EnsureRewardAllocatedValidator(
            world, _oldKey, Mead * 1000, NCG * 1000, ref height);
        var mintContext = new ActionContext { PreviousState = world, BlockIndex = height };
        world = world
            .MintAsset(mintContext, Operator, NCG * 7)
            .MintAsset(mintContext, Operator, Mead * 11)
            .MintAsset(mintContext, Operator, GuildGold * 13);

        var before = new ValidatorRepository(world, new ActionContext());
        var delegateeBefore = before.GetDelegatee(Operator);
        var powerBefore = delegateeBefore.Power;
        var validatorDistributionPool = delegateeBefore.DistributionPoolAddress();
        var guildDistributionPool = new GuildRepository(world, new ActionContext())
            .GetDelegatee(Operator).DistributionPoolAddress();
        var currencies = new[] { NCG, Mead, GuildGold };
        var operatorBefore = currencies.ToDictionary(c => c, c => world.GetBalance(Operator, c));
        var poolsBefore = currencies.ToDictionary(
            c => c,
            c => world.GetBalance(validatorDistributionPool, c)
                + world.GetBalance(guildDistributionPool, c));
        Assert.Equal(15, delegateeBefore.CommissionPercentage);

        // When
        var activation = height + 1;
        using var rotation = Override(activation);
        var result = ExecuteRotate(world, activation);

        // Then: consensus key replaced, operator and power kept.
        var repository = new ValidatorRepository(result, new ActionContext());
        var delegatee = repository.GetDelegatee(Operator);
        Assert.Equal(_newKey.PublicKey, delegatee.PublicKey);
        Assert.Equal(Operator, delegatee.Address);
        Assert.Equal(powerBefore, delegatee.Power);
        Assert.Equal(ValidatorDelegatee.DefaultCommissionPercentage, delegatee.CommissionPercentage);
        Assert.Equal(activation, delegatee.CommissionPercentageLastUpdateHeight);
        Assert.False(delegatee.Jailed);
        Assert.False(delegatee.Tombstoned);
        Assert.Equal(delegateeBefore.IsActive, delegatee.IsActive);
        Assert.Throws<FailedLoadStateException>(
            () => repository.GetDelegatee(_newKey.Address));

        var validatorList = repository.GetValidatorList();
        var listed = Assert.Single(validatorList.Validators);
        Assert.Equal(new Validator(_newKey.PublicKey, powerBefore), listed);

        var validatorSet = result.GetValidatorSet();
        var setValidator = Assert.Single(validatorSet.Validators);
        Assert.Equal(new Validator(_newKey.PublicKey, powerBefore), setValidator);

        // Rotation state.
        Assert.True(result.HasAnyValidatorKeyRotation());
        Assert.Equal(Operator, result.ResolveValidatorOperator(_newKey.Address));
        Assert.Equal(Operator, result.ResolveValidatorOperator(Operator));
        Assert.Equal(_recipient, result.GetValidatorRewardRecipient(Operator));
        Assert.True(result.IsRevokedValidatorOperator(Operator));
        Assert.False(result.IsRevokedValidatorOperator(_newKey.Address));
        Assert.True(result.TryGetValidatorKeyRotationRecord(Operator, out var record));
        Assert.Equal(
            new ValidatorKeyRotationRecord(_newKey.PublicKey, _recipient, true, activation),
            record);

        // Delegator reward addresses.
        Assert.Equal(_recipient, repository.GetDelegator(Operator).RewardAddress);
        var guildRepository = new GuildRepository(result, new ActionContext());
        Assert.Equal(_recipient, guildRepository.GetDelegator(Operator).RewardAddress);

        // Balances: the operator is emptied and the recipient gets the balances.  The pending
        // self rewards are not claimed; they stay in the distribution pools.
        foreach (var currency in currencies)
        {
            Assert.Equal(currency * 0, result.GetBalance(Operator, currency));
            Assert.Equal(operatorBefore[currency], result.GetBalance(_recipient, currency));
            var poolsAfter = result.GetBalance(validatorDistributionPool, currency)
                + result.GetBalance(guildDistributionPool, currency);
            Assert.Equal(poolsBefore[currency], poolsAfter);
        }

        // The pending self rewards can only leave the pools to the recipient: distribute the
        // operator's bonds (as a future claim would) and check where the rewards go.
        var claimHeight = activation + 1;
        var claimContext = new ActionContext { PreviousState = result, BlockIndex = claimHeight };
        var claimValidatorRepository = new ValidatorRepository(result, claimContext);
        claimValidatorRepository.GetDelegatee(Operator).DistributeReward(
            claimValidatorRepository.GetDelegator(Operator), claimHeight);
        var claimGuildRepository = new GuildRepository(claimValidatorRepository.World, claimContext);
        claimGuildRepository.GetDelegatee(Operator).DistributeReward(
            claimGuildRepository.GetDelegator(Operator), claimHeight);
        var distributed = claimGuildRepository.World;
        foreach (var currency in currencies)
        {
            Assert.Equal(currency * 0, distributed.GetBalance(Operator, currency));
            var paid = poolsBefore[currency]
                - distributed.GetBalance(validatorDistributionPool, currency)
                - distributed.GetBalance(guildDistributionPool, currency);
            Assert.Equal(
                operatorBefore[currency] + paid,
                distributed.GetBalance(_recipient, currency));
        }

        Assert.True(
            distributed.GetBalance(_recipient, Mead) > result.GetBalance(_recipient, Mead),
            "The pending self rewards (Mead) must be paid to the recipient.");
    }

    [Fact]
    public void Execute_AtEndOfActivationWindow_Rotates()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);

        var result = ExecuteRotate(world, activation + ConsensusKeyRotation.ActivationWindow);

        Assert.True(result.HasAnyValidatorKeyRotation());
        Assert.Equal(
            _newKey.PublicKey,
            new ValidatorRepository(result, new ActionContext()).GetDelegatee(Operator).PublicKey);
    }

    [Fact]
    public void Execute_AfterActivationWindow_DoesNothing()
    {
        // The rotation has not happened within the window (e.g. the plugin range started
        // late, or the entry belongs to another network): nothing happens afterwards.
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);

        var result = ExecuteRotate(
            world, activation + ConsensusKeyRotation.ActivationWindow + 1);

        Assert.Same(world, result);
        Assert.Equal(
            _oldKey.PublicKey,
            new ValidatorRepository(result, new ActionContext()).GetDelegatee(Operator).PublicKey);
    }

    [Fact]
    public void Execute_NewAddressAlreadyValidator_StillRotates()
    {
        // A delegatee at the new consensus address (only possible if planted before the
        // protected range) no longer stops the rotation: the set is filtered to the table's key
        // every block, so it cannot sign anyway.
        var world = EnsureValidator(World, out var height);
        world = EnsureToMintAsset(world, _newKey, ValidatorGold, height);
        world = EnsurePromotedValidator(world, _newKey, ValidatorGold, height);
        var activation = height + 1;
        using var rotation = Override(activation);

        var result = ExecuteRotate(world, activation);

        Assert.True(result.HasAnyValidatorKeyRotation());
        Assert.Equal(
            _newKey.PublicKey,
            new ValidatorRepository(result, new ActionContext()).GetDelegatee(Operator).PublicKey);
        Assert.Equal(_newKey.PublicKey, Assert.Single(result.GetValidatorSet().Validators).PublicKey);
    }

    [Fact]
    public void Execute_Twice_DoesNothing()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);

        // A later block of the window runs it again and writes the same values.
        var again = ExecuteRotate(world, activation + 1);

        Assert.Equal(world.GetValidatorSet(), again.GetValidatorSet());
        Assert.True(again.TryGetValidatorKeyRotationRecord(Operator, out var record));
        Assert.True(world.TryGetValidatorKeyRotationRecord(Operator, out var first));
        Assert.Equal(first, record);
        Assert.Equal(world.GetSummary(), again.GetSummary());
        Assert.Equal(
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .GetState(ConsensusKeyRotationModule.RotationCountKey),
            again.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .GetState(ConsensusKeyRotationModule.RotationCountKey));
        Assert.Equal(
            new ValidatorRepository(world, new ActionContext()).GetValidatorList().Validators,
            new ValidatorRepository(again, new ActionContext()).GetValidatorList().Validators);
    }

    [Fact]
    public void Execute_TombstonedByOldKey_IsRestored()
    {
        var world = EnsureValidator(World, out var height);
        world = EnsureTombstonedValidator(world, _oldKey, height++);
        var tombstoned = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(Operator);
        Assert.True(tombstoned.Tombstoned);
        Assert.Empty(new ValidatorRepository(world, new ActionContext())
            .GetValidatorList().Validators);

        var activation = height;
        using var rotation = Override(activation);
        var result = ExecuteRotate(world, activation);

        var repository = new ValidatorRepository(result, new ActionContext());
        var delegatee = repository.GetDelegatee(Operator);
        Assert.False(delegatee.Jailed);
        Assert.False(delegatee.Tombstoned);
        Assert.Equal(-1L, delegatee.JailedUntil);
        var guildDelegatee = new GuildRepository(result, new ActionContext())
            .GetDelegatee(Operator);
        Assert.False(guildDelegatee.Jailed);
        Assert.False(guildDelegatee.Tombstoned);
        var listed = Assert.Single(repository.GetValidatorList().Validators);
        Assert.Equal(_newKey.PublicKey, listed.PublicKey);
        Assert.Equal(_newKey.PublicKey, Assert.Single(result.GetValidatorSet().Validators).PublicKey);

        // A user can delegate to the validator again (it is not tombstoned anymore).
        var member = new PrivateKey();
        var master = new PrivateKey();
        result = EnsureToMintAsset(result, master, DelegationCurrency * 10, activation + 1);
        result = EnsureMakeGuild(result, master.Address, Operator, activation + 1, 0);
        result = EnsureToMintAsset(result, member, DelegationCurrency * 10, activation + 1);
        result = EnsureJoinGuild(result, member.Address, master.Address, Operator, activation + 1);
    }

    [Fact]
    public void Execute_JailedByAbstain_IsRestored()
    {
        var world = EnsureValidator(World, out var height);
        height++;
        world = EnsureJailedValidator(world, _oldKey, ref height);
        var jailed = new ValidatorRepository(world, new ActionContext()).GetDelegatee(Operator);
        Assert.True(jailed.Jailed);
        Assert.False(jailed.Tombstoned);
        Assert.Empty(new ValidatorRepository(world, new ActionContext())
            .GetValidatorList().Validators);

        var activation = height;
        using var rotation = Override(activation);
        var result = ExecuteRotate(world, activation);

        var repository = new ValidatorRepository(result, new ActionContext());
        var delegatee = repository.GetDelegatee(Operator);
        Assert.False(delegatee.Jailed);
        Assert.Equal(-1L, delegatee.JailedUntil);
        Assert.False(new GuildRepository(result, new ActionContext())
            .GetDelegatee(Operator).Jailed);
        Assert.Equal(
            new Validator(_newKey.PublicKey, delegatee.Power),
            Assert.Single(repository.GetValidatorList().Validators));
        Assert.Equal(
            _newKey.PublicKey,
            Assert.Single(result.GetValidatorSet().Validators).PublicKey);
    }

    [Fact]
    public void Execute_LowSelfDelegation_IsNotJailedAgain()
    {
        // The operator's self-delegation fell below the minimum (10 GG) before the rotation,
        // so the validator is jailed.  The rotation releases it, and since the operator can no
        // longer sign (to delegate more or to unjail), a later delegation change must not jail
        // it again.
        var world = EnsureValidator(World, out var height);
        var bond = new ValidatorRepository(world, new ActionContext())
            .GetBond(
                new ValidatorRepository(world, new ActionContext()).GetDelegatee(Operator),
                Operator);
        world = EnsureUnbondingValidator(world, Operator, bond.Share * 95 / 100, height++);
        Assert.True(new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(Operator).Jailed);

        var activation = height;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);
        var rotated = new ValidatorRepository(world, new ActionContext()).GetDelegatee(Operator);
        Assert.False(rotated.Jailed);
        Assert.True(rotated.MinSelfDelegation > rotated.FAVFromShare(
            new ValidatorRepository(world, new ActionContext()).GetBond(rotated, Operator).Share));

        // A user joins a guild of the validator: the delegation changes.
        var master = new PrivateKey();
        var member = new PrivateKey();
        world = EnsureToMintAsset(world, master, DelegationCurrency * 10, activation + 1);
        world = EnsureMakeGuild(world, master.Address, Operator, activation + 1, 0);
        world = EnsureToMintAsset(world, member, DelegationCurrency * 20, activation + 1);
        world = EnsureJoinGuild(world, member.Address, master.Address, Operator, activation + 1);

        var repository = new ValidatorRepository(world, new ActionContext());
        var delegatee = repository.GetDelegatee(Operator);
        Assert.False(delegatee.Jailed);
        Assert.True(delegatee.Power > rotated.Power);
        Assert.Equal(
            new Validator(_newKey.PublicKey, delegatee.Power),
            Assert.Single(repository.GetValidatorList().Validators));

        // Without a rotation, the same change keeps a validator with a low self-delegation
        // jailed (the existing rule).
        var otherKey = new PrivateKey();
        var other = EnsureToMintAsset(World, otherKey, ValidatorGold, 1L);
        other = EnsurePromotedValidator(other, otherKey, ValidatorGold, 2L);
        var otherBond = new ValidatorRepository(other, new ActionContext())
            .GetBond(
                new ValidatorRepository(other, new ActionContext()).GetDelegatee(otherKey.Address),
                otherKey.Address);
        other = EnsureUnbondingValidator(
            other, otherKey.Address, otherBond.Share * 95 / 100, 3L);
        other = EnsureToMintAsset(other, master, DelegationCurrency * 10, 4L);
        other = EnsureMakeGuild(other, master.Address, otherKey.Address, 4L, 0);
        other = EnsureToMintAsset(other, member, DelegationCurrency * 20, 4L);
        other = EnsureJoinGuild(other, member.Address, master.Address, otherKey.Address, 4L);
        Assert.True(new ValidatorRepository(other, new ActionContext())
            .GetDelegatee(otherKey.Address).Jailed);
    }

    [Fact]
    public void Execute_SetIsTheNewKeyOnly()
    {
        var other = new PrivateKey();
        var world = EnsureValidator(World, out var height);
        world = EnsureToMintAsset(world, other, ValidatorGold, height);
        world = EnsurePromotedValidator(world, other, ValidatorGold, height);
        world = world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
            new (other.PublicKey, ValidatorGold.RawValue),
        }));

        var activation = height + 1;
        using var rotation = Override(activation);
        var result = ExecuteRotate(world, activation);

        // The chain's set is the new key only (the mainnet planets have one validator each;
        // another key, legitimate or planted, is not kept), and the end-block filter keeps it.
        Assert.Equal(
            new Validator(_newKey.PublicKey, ValidatorGold.RawValue),
            Assert.Single(result.GetValidatorSet().Validators));
        result = new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = result,
            BlockIndex = activation,
            Miner = Operator,
            IsPolicyAction = true,
        });
        Assert.Equal(_newKey.PublicKey, Assert.Single(result.GetValidatorSet().Validators).PublicKey);
    }

    [Fact]
    public void UpdateValidators_AfterRotation_KeepsNewKey()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);
        var isActive = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(Operator).IsActive;

        var result = ExecuteUpdateValidators(world, activation);

        var validator = Assert.Single(result.GetValidatorSet().Validators);
        Assert.Equal(_newKey.PublicKey, validator.PublicKey);
        Assert.Equal(
            isActive,
            new ValidatorRepository(result, new ActionContext()).GetDelegatee(Operator).IsActive);
    }

    [Fact]
    public void Rewards_AtAndAfterActivation_GoToRecipient()
    {
        // Given: a validator with a guild and a guild member, as on the mainnet.
        var world = EnsureValidator(World, out var height);
        var master = new PrivateKey();
        var member = new PrivateKey();
        world = EnsureToMintAsset(world, master, DelegationCurrency * 30, height);
        world = EnsureMakeGuild(world, master.Address, Operator, height, 0);
        world = EnsureToMintAsset(world, member, DelegationCurrency * 70, height);
        world = EnsureJoinGuild(world, member.Address, master.Address, Operator, height);
        height++;
        world = EnsureProposer(world, _oldKey, height);
        var activation = height + 1;

        // Baseline: no rotation, the old key keeps signing.
        var baseline = world;
        var baselineDeltas = new List<BlockDelta>();
        for (var i = 0; i < 3; i++)
        {
            baseline = RunBlock(
                baseline, activation + i, _oldKey, _oldKey.Address, Operator, out var delta);
            baselineDeltas.Add(delta);
        }

        // Rotated: the old key signs up to F, the new key from F + 1.
        using var rotation = Override(activation);
        var rotated = world;
        var rotatedDeltas = new List<BlockDelta>();
        var voters = new[] { _oldKey, _oldKey, _newKey };
        var miners = new[] { _oldKey.Address, _newKey.Address, _newKey.Address };
        for (var i = 0; i < 3; i++)
        {
            rotated = RunBlock(
                rotated, activation + i, voters[i], miners[i], _recipient, out var delta);
            rotatedDeltas.Add(delta);
            foreach (var currency in new[] { NCG, Mead, GuildGold })
            {
                Assert.Equal(currency * 0, rotated.GetBalance(Operator, currency));
            }
        }

        for (var i = 0; i < 3; i++)
        {
            var expected = baselineDeltas[i];
            var actual = rotatedDeltas[i];

            // The recipient receives exactly what the operator would have received:
            // the NCG validator share, the Mead commission and the Mead proposer reward.
            Assert.Equal(expected.Recipient, actual.Recipient);
            Assert.True(actual.Recipient[Mead].Sign > 0);
            Assert.True(actual.Recipient[NCG].Sign > 0);
            Assert.Equal(GuildGold * 0, actual.Operator[GuildGold]);
            Assert.Equal(NCG * 0, actual.Operator[NCG]);
            Assert.Equal(Mead * 0, actual.Operator[Mead]);

            // The community pool and the validator / guild reward pools get the same amounts.
            Assert.Equal(expected.CommunityPool, actual.CommunityPool);
            Assert.Equal(expected.ValidatorPool, actual.ValidatorPool);
            Assert.Equal(expected.GuildPool, actual.GuildPool);
            Assert.True(actual.GuildPool[NCG].Sign > 0);
        }

        // The guild member can still claim its rewards.
        var claimContext = new ActionContext
        {
            PreviousState = rotated,
            BlockIndex = activation + 3,
            Signer = member.Address,
        };
        var claimed = new Nekoyume.Action.Guild.ClaimReward().Execute(claimContext);
        Assert.True(claimed.GetBalance(member.Address, NCG).Sign > 0);
    }

    /// <summary>
    /// A delegator that moves in the activation block F (claim, join) and claims again in
    /// F + 1 and F + 2 must receive exactly what it receives without the rotation.
    /// The rotation must not create a reward base snapshot at F before the block's rewards
    /// are allocated, otherwise the rewards of F are paid twice.
    /// </summary>
    /// <param name="mode">0: a guild member claims, 1: the guild master claims the guild
    /// reward, 2: a new member joins in F and claims later.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Claims_AfterMovingInActivationBlock_MatchBaseline(int mode)
    {
        var world = EnsureValidator(World, out var height);
        var master = new PrivateKey();
        var member = new PrivateKey();
        var joiner = new PrivateKey();
        world = EnsureToMintAsset(world, master, DelegationCurrency * 30, height);
        world = EnsureMakeGuild(world, master.Address, Operator, height, 0);
        world = EnsureToMintAsset(world, member, DelegationCurrency * 70, height);
        world = EnsureJoinGuild(world, member.Address, master.Address, Operator, height);
        world = EnsureToMintAsset(world, joiner, DelegationCurrency * 50, height);
        height++;
        world = EnsureProposer(world, _oldKey, height);
        var activation = height + 1;
        var guildAddress = new GuildRepository(world, new ActionContext())
            .GetJoinedGuild(new Nekoyume.TypedAddress.AgentAddress(master.Address))!.Value;
        Address who = mode switch
        {
            0 => member.Address,
            1 => guildAddress,
            _ => joiner.Address,
        };

        Dictionary<Currency, FungibleAssetValue> Run(IWorld w, bool rotate)
        {
            using var rotation = rotate
                ? Override(activation)
                : ConsensusKeyRotation.OverrideEntriesForTesting(
                    Array.Empty<ConsensusKeyRotation.Entry>());
            var start = Balances(w, who);
            var voters = new[] { _oldKey, _oldKey, rotate ? _newKey : _oldKey };
            var miners = new[]
            {
                _oldKey.Address,
                rotate ? _newKey.Address : _oldKey.Address,
                rotate ? _newKey.Address : _oldKey.Address,
            };
            for (var i = 0; i < 3; i++)
            {
                var blockIndex = activation + i;
                w = RunBlock(w, blockIndex, voters[i], miners[i], _recipient, out _);
                var context = new ActionContext
                {
                    PreviousState = w,
                    BlockIndex = blockIndex,
                };
                switch (mode)
                {
                    case 0:
                        context.Signer = member.Address;
                        w = new Nekoyume.Action.Guild.ClaimReward().Execute(context);
                        break;
                    case 1:
                        context.Signer = master.Address;
                        w = new Nekoyume.Action.Guild.ClaimGuildReward().Execute(context);
                        break;
                    default:
                        w = i == 0
                            ? EnsureJoinGuild(w, joiner.Address, master.Address, Operator, blockIndex)
                            : new Nekoyume.Action.Guild.ClaimReward().Execute(new ActionContext
                            {
                                PreviousState = w,
                                BlockIndex = blockIndex,
                                Signer = joiner.Address,
                            });
                        break;
                }
            }

            return Diff(Balances(w, who), start);
        }

        var baseline = Run(world, false);
        var rotated = Run(world, true);

        Assert.True(baseline[NCG].Sign > 0);
        Assert.Equal(baseline[NCG], rotated[NCG]);
        Assert.Equal(baseline[Mead], rotated[Mead]);
    }

    [Fact]
    public void SlashValidator_IgnoresOldKeyInfractions()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);

        // An evidence made with the revoked key does not tombstone the operator.
        var oldEvidence = CreateDuplicateVoteEvidence(_oldKey, activation);
        var afterOld = ExecuteSlash(world, activation + 1, oldEvidence, CreateLastCommit(_newKey, activation));
        Assert.False(new ValidatorRepository(afterOld, new ActionContext())
            .GetDelegatee(Operator).Tombstoned);

        // Null votes of the revoked key do not jail the operator either.
        var abstained = world;
        for (var i = 0L; i <= AbstainHistory.MaxAbstainAllowance + 1; i++)
        {
            var nullVote = CreateNullVote(_oldKey, activation + i);
            var commit = new BlockCommit(
                activation + i, 0, nullVote.BlockHash, ImmutableArray.Create(nullVote));
            abstained = ExecuteSlash(abstained, activation + i + 1, null, commit);
        }

        Assert.False(new ValidatorRepository(abstained, new ActionContext())
            .GetDelegatee(Operator).Jailed);

        // An evidence made with the new key is resolved to the operator.
        var newEvidence = CreateDuplicateVoteEvidence(_newKey, activation);
        var afterNew = ExecuteSlash(world, activation + 1, newEvidence, CreateLastCommit(_newKey, activation));
        Assert.True(new ValidatorRepository(afterNew, new ActionContext())
            .GetDelegatee(Operator).Tombstoned);
    }

    [Fact]
    public void OperatorActions_SignedByRotatedAddresses_Throw()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);
        var blockIndex = activation + 200;

        foreach (var signer in new[] { Operator, _newKey.Address })
        {
            var actions = new ActionBase[]
            {
                new DelegateValidator(DelegationCurrency * 1),
                new UndelegateValidator(1),
                new SetValidatorCommission(11),
                new UnjailValidator(),
                new ClaimValidatorRewardSelf(),
            };
            foreach (var action in actions)
            {
                var context = new ActionContext
                {
                    PreviousState = world,
                    BlockIndex = blockIndex,
                    Signer = signer,
                };
                var e = Assert.Throws<InvalidOperationException>(() => action.Execute(context));
                Assert.Contains("rotated validator address", e.Message);
            }
        }

        var promote = new PromoteValidator(_newKey.PublicKey, DelegationCurrency * 10);
        var promoteContext = new ActionContext
        {
            PreviousState = EnsureToMintAsset(world, _newKey, DelegationCurrency * 10, blockIndex),
            BlockIndex = blockIndex,
            Signer = _newKey.Address,
        };
        var pe = Assert.Throws<InvalidOperationException>(
            () => promote.ExecutePublic(promoteContext));
        Assert.Contains("rotated validator address", pe.Message);

        var repository = new ValidatorRepository(world, new ActionContext { BlockIndex = blockIndex });
        var ce = Assert.Throws<InvalidOperationException>(
            () => repository.CreateDelegatee(_newKey.PublicKey, 10));
        Assert.Contains("rotation", ce.Message);
    }

    [Fact]
    public void NonOperatorActions_SignedByOperator_AfterRotation()
    {
        // The action layer does not block the operator's non-operator actions; the block
        // policy does (ConsensusKeyRotationPolicy, from the block after the rotation).  This
        // pins what they do if one is executed anyway, e.g. in the activation block itself.
        var world = EnsureValidator(World, out var height);
        var guildRepository = new GuildRepository(world, new ActionContext());
        var share = guildRepository.GetBond(guildRepository.GetDelegatee(Operator), Operator)
            .Share / 10;
        world = EnsureUnbondingValidator(world, Operator, share, height++);
        var activation = height;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);
        var recipientBefore = Balances(world, _recipient);

        // A transfer of what was moved fails: nothing is left at the operator address.
        var transfer = new TransferAsset(Operator, new PrivateKey().Address, NCG * 1);
        Assert.Throws<InsufficientBalanceException>(() => transfer.Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation,
            Signer = Operator,
        }));

        // Claiming the unbonding made before the rotation, after its unbonding period.
        var unbondingPeriod = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(Operator).UnbondingPeriod;
        var claimed = new Nekoyume.Action.Guild.ClaimUnbonded().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation + unbondingPeriod + 1,
            Signer = Operator,
        });
        var pool = new GuildRepository(world, new ActionContext())
            .GetDelegator(Operator).Metadata.DelegationPoolAddress;
        Assert.Equal(Nekoyume.Model.Stake.StakeState.DeriveAddress(Operator), pool);

        // The released guild gold goes back to the operator's own delegation pool (its stake),
        // not to the reward recipient: it stays frozen there, since the operator cannot sign
        // after the rotation.  Nothing reaches the operator's balance or the recipient.
        Assert.Equal(
            GuildGold * 10,
            claimed.GetBalance(pool, GuildGold) - world.GetBalance(pool, GuildGold));
        Assert.Equal(Balances(world, Operator), Balances(claimed, Operator));
        Assert.Equal(recipientBefore, Balances(claimed, _recipient));
    }

    [Fact]
    public void OperatorActions_BeforeRotation_StillWork()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1000;
        using var rotation = Override(activation);
        var context = new ActionContext
        {
            PreviousState = world,
            BlockIndex = height,
            Signer = Operator,
        };

        var result = new ClaimValidatorRewardSelf().Execute(context);

        Assert.NotNull(result);
    }

    [Fact]
    public void MigratePlanetariumValidator_AfterRotation_Throws()
    {
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = ExecuteRotate(world, activation);

        var context = new ActionContext
        {
            PreviousState = world,
            BlockIndex = activation + 1,
            Signer = new PrivateKey().Address,
        };
        var e = Assert.Throws<InvalidOperationException>(
            () => new MigratePlanetariumValidator().Execute(context));
        Assert.Contains("consensus key rotation", e.Message);
    }

    [Fact]
    public void MigratePlanetariumValidator_BeforeRotation_KeepsBehavior()
    {
        var world = EnsureValidator(World, out var height);
        var context = new ActionContext
        {
            PreviousState = world,
            BlockIndex = height,
            Signer = new PrivateKey().Address,
        };

        // Without the planetarium guild it fails as before (not because of the rotation).
        var e = Assert.Throws<InvalidOperationException>(
            () => new MigratePlanetariumValidator().Execute(context));
        Assert.DoesNotContain("consensus key rotation", e.Message);
    }

    [Fact]
    public void Validate_RejectsInconsistentEntries()
    {
        var recipient = new PrivateKey().Address;
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _oldKey.PublicKey, recipient, 1),
        }));
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _oldKey.Address, 1),
        }));
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _newKey.Address, 1),
        }));
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, recipient, 0),
        }));
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, recipient, 1),
            new ConsensusKeyRotation.Entry(_newKey.Address, _newKey.PublicKey, new PrivateKey().PublicKey, recipient, 1),
        }));

        // A new key that is another entry's old key.
        var otherOld = new PrivateKey();
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, otherOld.PublicKey, recipient, 1),
            new ConsensusKeyRotation.Entry(otherOld.Address, otherOld.PublicKey, new PrivateKey().PublicKey, recipient, 1),
        }));

        // A reward recipient that is another entry's operator or new consensus address.
        var otherNew = new PrivateKey();
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, otherOld.Address, 1),
            new ConsensusKeyRotation.Entry(otherOld.Address, otherOld.PublicKey, otherNew.PublicKey, recipient, 1),
        }));
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, otherNew.Address, 1),
            new ConsensusKeyRotation.Entry(otherOld.Address, otherOld.PublicKey, otherNew.PublicKey, recipient, 1),
        }));

        // Consistent entries of two planets sharing a recipient.
        ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(_oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, recipient, 1),
            new ConsensusKeyRotation.Entry(otherOld.Address, otherOld.PublicKey, otherNew.PublicKey, recipient, 2),
        });
    }

    [Fact]
    public void PolicyActions_AreSharedAndOrdered()
    {
        // PluginActionEvaluator and BlockPolicySource both build their registries with
        // NCPolicyActions.CreateRegistry(), so checking the shared registry and the policy's
        // registry covers both.
        static string[] Names(System.Collections.Immutable.ImmutableArray<Libplanet.Action.IAction> actions)
            => actions.Select(a => a.GetType().Name).ToArray();

        var shared = NCPolicyActions.CreateRegistry();
        var policy = new Nekoyume.Blockchain.Policy.BlockPolicySource()
            .GetPolicy(null!, null!, null!, null!).PolicyActionsRegistry;

        var expectedBegin = new[]
        {
            nameof(RotateValidatorConsensusKey),
            nameof(RotatePatchOperator),
            nameof(AllocateGuildReward),
            nameof(AllocateReward),
        };
        var expectedEnd = new[]
        {
            nameof(UpdateValidators), nameof(RecordProposer), nameof(RewardGold),
        };
        foreach (var registry in new Libplanet.Action.IPolicyActionsRegistry[] { shared, policy })
        {
            Assert.Equal(expectedBegin, Names(registry.BeginBlockActions));
            Assert.Equal(expectedEnd, Names(registry.EndBlockActions));
            Assert.Equal(new[] { nameof(Mortgage) }, Names(registry.BeginTxActions));
            Assert.Equal(new[] { nameof(Reward), nameof(Refund) }, Names(registry.EndTxActions));
        }
    }

    [Fact]
    public void Entry_FromHex()
    {
        var operatorAddress = new PrivateKey().Address;
        var entry = ConsensusKeyRotation.Entry.FromHex(
            operatorAddress.ToString(),
            _oldKey.PublicKey.ToHex(true),
            _newKey.PublicKey.ToHex(true),
            _recipient.ToHex(),
            123L);

        Assert.Equal(operatorAddress, entry.Operator);
        Assert.Equal(_oldKey.PublicKey, entry.OldPublicKey);
        Assert.Equal(_newKey.PublicKey, entry.NewPublicKey);
        Assert.Equal(_recipient, entry.RewardRecipient);
        Assert.Equal(123L, entry.ActivationHeight);
        Assert.Equal(_newKey.Address, entry.NewConsensusAddress);
    }

    [Fact]
    public void Validate_ChainedRotationsOfOneOperator()
    {
        var recipient = new PrivateKey().Address;
        var newerKey = new PrivateKey();
        var first = new ConsensusKeyRotation.Entry(
            Operator, _oldKey.PublicKey, _newKey.PublicKey, recipient, 10);
        var secondHeight = 10 + ConsensusKeyRotation.ActivationWindow + 1;

        // The second rotation starts from the first one's new key, after its window.
        ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(
                Operator, _newKey.PublicKey, newerKey.PublicKey, recipient, secondHeight),
            first,
        });

        // It does not start from the previous new key.
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            first,
            new ConsensusKeyRotation.Entry(
                Operator, _oldKey.PublicKey, newerKey.PublicKey, recipient, secondHeight),
        }));

        // The windows overlap.
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            first,
            new ConsensusKeyRotation.Entry(
                Operator, _newKey.PublicKey, newerKey.PublicKey, recipient, secondHeight - 1),
        }));

        // It goes back to a key used before.
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            first,
            new ConsensusKeyRotation.Entry(
                Operator, _newKey.PublicKey, _oldKey.PublicKey, recipient, secondHeight),
        }));

        // An operator address that is another entry's new consensus address.
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            first,
            new ConsensusKeyRotation.Entry(
                _newKey.Address, _newKey.PublicKey, newerKey.PublicKey, recipient, 1),
        }));
    }

    [Fact]
    public void Validate_FirstRotationReplacesTheOperatorKey()
    {
        var recipient = new PrivateKey().Address;

        // A typo in the operator address or in the old key: the entry would never apply.
        var e = Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(
                new PrivateKey().Address, _oldKey.PublicKey, _newKey.PublicKey, recipient, 1),
        }));
        Assert.Contains("first rotation", e.Message);
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(
                Operator, new PrivateKey().PublicKey, _newKey.PublicKey, recipient, 1),
        }));

        // A later rotation alone (without the first one) is rejected for the same reason.
        Assert.Throws<ArgumentException>(() => ConsensusKeyRotation.Validate(new[]
        {
            new ConsensusKeyRotation.Entry(
                Operator, _newKey.PublicKey, new PrivateKey().PublicKey, recipient, 1),
        }));
    }

    [Fact]
    public void Execute_SecondRotation_ChainsFromPreviousKey()
    {
        // A second rotation of the same operator: the key to replace is the first rotation's
        // new key, whose address is not the operator address.
        var world = EnsureValidator(World, out var height);
        var newerKey = new PrivateKey();
        var secondRecipient = new PrivateKey().Address;
        var firstHeight = height + 1;
        var secondHeight = firstHeight + ConsensusKeyRotation.ActivationWindow + 1;
        var first = new ConsensusKeyRotation.Entry(
            Operator, _oldKey.PublicKey, _newKey.PublicKey, _recipient, firstHeight);
        var second = new ConsensusKeyRotation.Entry(
            Operator, _newKey.PublicKey, newerKey.PublicKey, secondRecipient, secondHeight);
        using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[] { first, second });

        world = ExecuteRotate(world, firstHeight);

        // Out of the first window and before the second: nothing (the miner is the new key).
        Assert.Same(world, ExecuteRotate(world, secondHeight - 1, newerKey.Address));

        // Something lands on the operator address between the two rotations.
        world = world.MintAsset(
            new ActionContext { BlockIndex = secondHeight - 1 }, Operator, NCG * 3);
        var result = ExecuteRotate(world, secondHeight, _newKey.Address);

        var repository = new ValidatorRepository(result, new ActionContext());
        var delegatee = repository.GetDelegatee(Operator);
        Assert.Equal(newerKey.PublicKey, delegatee.PublicKey);
        Assert.Equal(
            newerKey.PublicKey,
            Assert.Single(repository.GetValidatorList().Validators).PublicKey);
        Assert.Equal(
            newerKey.PublicKey,
            Assert.Single(result.GetValidatorSet().Validators).PublicKey);

        // The record holds the latest rotation; both aliases resolve to the operator.
        Assert.True(result.TryGetValidatorKeyRotationRecord(Operator, out var record));
        Assert.Equal(
            new ValidatorKeyRotationRecord(newerKey.PublicKey, secondRecipient, true, secondHeight),
            record);
        Assert.True(result.IsRevokedValidatorOperator(Operator));
        Assert.Equal(Operator, result.ResolveValidatorOperator(_newKey.Address));
        Assert.Equal(Operator, result.ResolveValidatorOperator(newerKey.Address));
        Assert.Equal(secondRecipient, result.GetValidatorRewardRecipient(Operator));
        // The count only has to be positive (it is no longer added to, so a repeated run in
        // the window does not change it); the summary holds the latest rotation alone.
        Assert.True(result.HasAnyValidatorKeyRotation());
        var summary = Assert.Single(result.GetSummary());
        Assert.Equal((Operator, newerKey.PublicKey, secondRecipient), summary);
        Assert.Equal(
            secondRecipient,
            repository.GetDelegator(Operator).Metadata.RewardAddress);
        var guildDelegator = new GuildRepository(result, new ActionContext())
            .GetDelegator(Operator);
        Assert.Equal(secondRecipient, guildDelegator.Metadata.RewardAddress);
        Assert.Equal(NCG * 0, result.GetBalance(Operator, NCG));
        Assert.Equal(NCG * 3, result.GetBalance(secondRecipient, NCG));

        // Infractions of the rotated-out keys are ignored; those of the current key count.
        var lastCommit = CreateLastCommit(newerKey, secondHeight);
        foreach (var rotatedOut in new[] { _oldKey, _newKey })
        {
            var evidence = CreateDuplicateVoteEvidence(rotatedOut, secondHeight);
            var slashed = ExecuteSlash(result, secondHeight + 1, evidence, lastCommit);
            Assert.False(new ValidatorRepository(slashed, new ActionContext())
                .GetDelegatee(Operator).Tombstoned);
        }

        var current = ExecuteSlash(
            result,
            secondHeight + 1,
            CreateDuplicateVoteEvidence(newerKey, secondHeight),
            lastCommit);
        Assert.True(new ValidatorRepository(current, new ActionContext())
            .GetDelegatee(Operator).Tombstoned);
    }

    [Fact]
    public void Execute_SecondRotation_WithoutFirst_DoesNothing()
    {
        // The first rotation missed its window on this chain: the delegatee still has the old
        // key, not the second entry's old key, so the second entry does nothing either.
        var world = EnsureValidator(World, out var height);
        var firstHeight = height + 1;
        var secondHeight = firstHeight + ConsensusKeyRotation.ActivationWindow + 1;
        using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
        {
            new ConsensusKeyRotation.Entry(
                Operator, _oldKey.PublicKey, _newKey.PublicKey, _recipient, firstHeight),
            new ConsensusKeyRotation.Entry(
                Operator,
                _newKey.PublicKey,
                new PrivateKey().PublicKey,
                _recipient,
                secondHeight),
        });

        Assert.Same(world, ExecuteRotate(world, secondHeight));
    }

    [Fact]
    public void ForgedRotationState_IsOverwritten()
    {
        // The leaked patch operator key could write the rotation account before F (before
        // the new plugin range): a record of the operator with its own recipient, an alias of
        // the new consensus address, a malformed value.  The rotation writes over them instead
        // of failing (failing would stop the chain at F + 1).
        var world = EnsureValidator(World, out var height);
        var attacker = new PrivateKey().Address;
        var forgedRecord = new ValidatorKeyRotationRecord(
            new PrivateKey().PublicKey, attacker, true, 1);
        world = world.SetAccount(
            Addresses.ValidatorConsensusKeyRotation,
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .SetState(Operator, forgedRecord.Bencoded)
                .SetState(_newKey.Address, attacker.Bencoded)
                .SetState(_recipient, List.Empty));
        var activation = height + 1;
        using var rotation = Override(activation);
        Assert.Equal(attacker, world.GetValidatorRewardRecipient(Operator));

        var result = ExecuteRotate(world, activation);

        Assert.True(result.TryGetValidatorKeyRotationRecord(Operator, out var record));
        Assert.Equal(
            new ValidatorKeyRotationRecord(_newKey.PublicKey, _recipient, true, activation),
            record);
        Assert.Equal(_recipient, result.GetValidatorRewardRecipient(Operator));
        Assert.Equal(Operator, result.ResolveValidatorOperator(_newKey.Address));
        Assert.Equal(
            _newKey.PublicKey,
            new ValidatorRepository(result, new ActionContext()).GetDelegatee(Operator).PublicKey);
    }

    [Fact]
    public void ForgedDelegateeKey_IsReplaced()
    {
        // The delegatee's key was changed before F (so that "the delegatee has the old key"
        // would be false and the rotation would skip).  The rotation applies anyway and the
        // forged key leaves the list and the set.
        var world = EnsureValidator(World, out var height);
        var forgedKey = new PrivateKey().PublicKey;
        var serialized = (List)world.GetAccount(Addresses.ValidatorDelegatee).GetState(Operator)!;
        world = world.SetAccount(
            Addresses.ValidatorDelegatee,
            world.GetAccount(Addresses.ValidatorDelegatee).SetState(
                Operator,
                new List(serialized.Skip(1).Prepend(new Binary(forgedKey.Format(true))))));
        world = world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (forgedKey, ValidatorGold.RawValue),
        }));
        var activation = height + 1;
        using var rotation = Override(activation);

        var result = ExecuteRotate(world, activation);

        var repository = new ValidatorRepository(result, new ActionContext());
        Assert.Equal(_newKey.PublicKey, repository.GetDelegatee(Operator).PublicKey);
        Assert.Equal(
            _newKey.PublicKey,
            Assert.Single(repository.GetValidatorList().Validators).PublicKey);
        Assert.Equal(
            _newKey.PublicKey,
            Assert.Single(result.GetValidatorSet().Validators).PublicKey);
    }

    [Fact]
    public void MalformedRecord_ReadsAsNone()
    {
        var world = EnsureValidator(World, out _);
        var other = new PrivateKey().Address;
        world = world.SetAccount(
            Addresses.ValidatorConsensusKeyRotation,
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .SetState(other, List.Empty.Add("validator_key_rotation")));

        Assert.False(world.TryGetValidatorKeyRotationRecord(other, out _));
        Assert.Equal(other, world.GetValidatorRewardRecipient(other));
        Assert.False(world.IsRevokedValidatorOperator(other));
    }

    [Fact]
    public void Execute_OtherMiner_DoesNothing()
    {
        // A block of another chain (its miner is neither the old nor the new consensus
        // address of the entry) does nothing.
        var world = EnsureValidator(World, out var height);
        var activation = height + 1;
        using var rotation = Override(activation);

        Assert.Same(world, ExecuteRotate(world, activation, new PrivateKey().Address));
    }

    [Fact]
    public void Record_DecodesTheFirstFormat()
    {
        // The internal network already holds records written by the first version of the
        // rotation.  The encoding must stay readable: pin it byte by byte.
        var key = new PrivateKey(ByteUtil.ParseHex(
            "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90"));
        var recipient = new Address("0x39d493363CB6eD88f96235Feb699Edf76020F749");
        var compressed = key.PublicKey.Format(true);
        var expected = new List<byte>();
        expected.AddRange(System.Text.Encoding.ASCII.GetBytes("lu22:validator_key_rotationi1e33:"));
        expected.AddRange(compressed);
        expected.AddRange(System.Text.Encoding.ASCII.GetBytes("20:"));
        expected.AddRange(recipient.ToByteArray());
        expected.AddRange(System.Text.Encoding.ASCII.GetBytes("ti12427323ee"));

        var codec = new Bencodex.Codec();
        var decoded = new ValidatorKeyRotationRecord((List)codec.Decode(expected.ToArray()));

        Assert.Equal(key.PublicKey, decoded.NewPublicKey);
        Assert.Equal(recipient, decoded.RewardRecipient);
        Assert.True(decoded.Revoked);
        Assert.Equal(12427323L, decoded.RotatedHeight);
        Assert.Equal(expected.ToArray(), codec.Encode(decoded.Bencoded));
    }

    private static IWorld ExecuteUpdateValidators(IWorld world, long blockIndex)
        => new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            IsPolicyAction = true,
        });

    private static IWorld ExecuteSlash(
        IWorld world, long blockIndex, EvidenceBase? evidence, BlockCommit lastCommit)
        => new SlashValidator().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            LastCommit = lastCommit,
            Evidence = evidence is null
                ? new List<EvidenceBase>()
                : new List<EvidenceBase> { evidence },
            IsPolicyAction = true,
        });

    private static Dictionary<Currency, FungibleAssetValue> Balances(
        IWorld world, Address address)
        => new[] { NCG, Mead, GuildGold }.ToDictionary(c => c, c => world.GetBalance(address, c));

    private static Dictionary<Currency, FungibleAssetValue> Diff(
        Dictionary<Currency, FungibleAssetValue> after,
        Dictionary<Currency, FungibleAssetValue> before)
        => after.ToDictionary(p => p.Key, p => p.Value - before[p.Key]);

    private IWorld ExecuteRotate(IWorld world, long blockIndex, Address? miner = null)
        => new RotateValidatorConsensusKey().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner ?? Operator,
            IsPolicyAction = true,
        });

    private IDisposable Override(long activationHeight)
        => ConsensusKeyRotation.OverrideEntriesForTesting(new[]
        {
            new ConsensusKeyRotation.Entry(
                _oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _recipient, activationHeight),
        });

    private IWorld EnsureValidator(IWorld world, out long height)
    {
        height = 1L;
        world = EnsureToMintAsset(world, _oldKey, ValidatorGold, height++);
        world = EnsurePromotedValidator(world, _oldKey, ValidatorGold, height++);

        // As on the mainnet, the validator is in the consensus set while its delegatee is
        // inactive.
        return world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
        }));
    }

    /// <summary>
    /// Runs the validator related policy actions of a block in the plugin order and returns
    /// the balance changes made by the reward allocation actions.
    /// </summary>
    private IWorld RunBlock(
        IWorld world,
        long blockIndex,
        PrivateKey lastCommitSigner,
        Address miner,
        Address recipient,
        out BlockDelta delta)
    {
        var lastCommit = CreateLastCommit(lastCommitSigner, blockIndex - 1);
        IWorld Run(IWorld w, Libplanet.Action.IAction action) => action.Execute(new ActionContext
        {
            PreviousState = w,
            BlockIndex = blockIndex,
            LastCommit = lastCommit,
            Miner = miner,
            Signer = miner,
            IsPolicyAction = true,
        });

        // Begin block.
        world = Run(world, new RotateValidatorConsensusKey());
        var mintContext = new ActionContext { PreviousState = world, BlockIndex = blockIndex };
        world = world
            .MintAsset(mintContext, Addresses.RewardPool, Mead * 100)
            .MintAsset(mintContext, Addresses.RewardPool, NCG * 100);

        var validatorDistribution = new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(Operator).DistributionPoolAddress();
        var guildDistribution = new GuildRepository(world, new ActionContext())
            .GetDelegatee(Operator).DistributionPoolAddress();
        var recipientBefore = Balances(world, recipient);
        var operatorBefore = Balances(world, Operator);
        var communityBefore = Balances(world, Addresses.CommunityPool);
        var validatorPoolBefore = Balances(world, validatorDistribution);
        var guildPoolBefore = Balances(world, guildDistribution);

        world = Run(world, new AllocateGuildReward());
        world = Run(world, new AllocateReward());

        delta = new BlockDelta(
            Diff(Balances(world, recipient), recipientBefore),
            Diff(Balances(world, Operator), operatorBefore),
            Diff(Balances(world, Addresses.CommunityPool), communityBefore),
            Diff(Balances(world, validatorDistribution), validatorPoolBefore),
            Diff(Balances(world, guildDistribution), guildPoolBefore));

        // End block.
        world = Run(world, new UpdateValidators());
        world = Run(world, new RecordProposer());
        return world;
    }

    private sealed class BlockDelta
    {
        public BlockDelta(
            Dictionary<Currency, FungibleAssetValue> recipient,
            Dictionary<Currency, FungibleAssetValue> @operator,
            Dictionary<Currency, FungibleAssetValue> communityPool,
            Dictionary<Currency, FungibleAssetValue> validatorPool,
            Dictionary<Currency, FungibleAssetValue> guildPool)
        {
            Recipient = recipient;
            Operator = @operator;
            CommunityPool = communityPool;
            ValidatorPool = validatorPool;
            GuildPool = guildPool;
        }

        public Dictionary<Currency, FungibleAssetValue> Recipient { get; }

        public Dictionary<Currency, FungibleAssetValue> Operator { get; }

        public Dictionary<Currency, FungibleAssetValue> CommunityPool { get; }

        public Dictionary<Currency, FungibleAssetValue> ValidatorPool { get; }

        public Dictionary<Currency, FungibleAssetValue> GuildPool { get; }
    }
}
