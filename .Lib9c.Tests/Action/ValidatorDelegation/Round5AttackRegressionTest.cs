#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System;
using System.Collections.Generic;
using System.Linq;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Libplanet.Types.Consensus;
using Nekoyume;
using Nekoyume.Action;
using Nekoyume.Action.Guild.Migration.LegacyModels;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.Model.State;
using Nekoyume.Module;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// Regression tests of the attacks reproduced in the fifth review (N1 .. N6).  The attacker
/// has the old patch operator key (any state through SetAddressState / RemoveAddressState,
/// skipping the admin check, until F) and the old validator key (it can propose blocks before
/// F), so these must be closed by the code, not by the release checks.
/// </summary>
public class Round5AttackRegressionTest : ValidatorDelegationTestBase
{
    private const long AdminValidUntil = 20_000_000L;
    private static readonly FungibleAssetValue ValidatorGold = DelegationCurrency * 100;
    private static readonly Address OldOperator = PatchTableSheet.Operator;

    private readonly PrivateKey _oldKey = new PrivateKey();
    private readonly PrivateKey _newKey = new PrivateKey();
    private readonly Address _recipient = new PrivateKey().Address;
    private readonly Address _newOperator = new PrivateKey().Address;
    private readonly Address _admin = new PrivateKey().Address;
    private readonly ITestOutputHelper _out;

    public Round5AttackRegressionTest(ITestOutputHelper output)
    {
        _out = output;
    }

    private Address Operator => _oldKey.Address;

    // N1: in [S, F) the old operator removes the delegation migration height with an ordinary
    // RemoveAddressState (not a protected account).  The rotation no longer reads it.
    [Fact]
    public void N1_RemovedMigrationHeight_DoesNotSkipTheConsensusRotation()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);

        // From S the migration account is protected (ninth round) ...
        Assert.Throws<InvalidOperationException>(() => Run(
            new RemoveAddressState(new List<(Address, Address)>
            {
                (Addresses.Migration, MigrationModule.DelegationMigrationHeight),
            }),
            world,
            activation - 1,
            OldOperator));

        // ... and if it was removed before S, the rotation does not read it.
        world = world.SetAccount(
            Addresses.Migration,
            world.GetAccount(Addresses.Migration).RemoveState(MigrationModule.DelegationMigrationHeight));
        Assert.Null(world.GetDelegationMigrationHeight());

        var after = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);

        AssertRotated(after);
    }

    // N2: the old operator removes the gold currency state.  The balance sweep is optional now:
    // the NCG sweep is skipped, the rotation itself stays.
    [Fact]
    public void N2_RemovedGoldCurrency_DoesNotUndoTheConsensusRotation()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = world.MintAsset(new ActionContext(), Operator, Currencies.Mead * 5);

        world = Run(
            new RemoveAddressState(new List<(Address, Address)>
            {
                (ReservedAddresses.LegacyAccount, GoldCurrencyState.Address),
            }),
            world,
            activation - 1,
            OldOperator);

        var afterPatch = RotatePatch(world, activation, Operator);
        Assert.Equal(_newOperator, afterPatch.GetPatchOperator());
        var after = RotateConsensus(afterPatch, activation, Operator);

        AssertRotated(after);
        Assert.Equal(Currencies.Mead * 5, after.GetBalance(_recipient, Currencies.Mead));
        Assert.Equal(Currencies.Mead * 0, after.GetBalance(Operator, Currencies.Mead));
    }

    // N3: forged revoked records of arbitrary addresses (written before S) are ignored: only the
    // table's addresses are honored.
    [Fact]
    public void N3_ForgedRevokedMarks_OfOtherAddresses_AreIgnored()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        var victim = new PrivateKey().Address;
        var forgedRecord = new ValidatorKeyRotationRecord(new PrivateKey().PublicKey, victim, true, 1);

        world = world
            .SetAccount(
                Addresses.ValidatorConsensusKeyRotation,
                world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                    .SetState(_newOperator, forgedRecord.Bencoded)
                    .SetState(_admin, forgedRecord.Bencoded)
                    .SetState(victim, forgedRecord.Bencoded))
            .SetAccount(
                Addresses.PatchOperatorRotation,
                world.GetAccount(Addresses.PatchOperatorRotation)
                    .SetState(_admin, new Integer(1))
                    .SetState(_recipient, new Integer(1))
                    .SetState(_newOperator, new Integer(1))
                    .SetState(victim, new Integer(1)));

        world = RotatePatch(world, activation, Operator);
        world = RotateConsensus(world, activation, Operator);

        bool Revoked(Address a) => world.IsRevokedValidatorOperator(a) || world.IsRevokedPatchOperator(a);
        foreach (var address in new[] { _newOperator, _admin, _recipient, victim })
        {
            Assert.False(Revoked(address));
            Assert.False(world.IsValidatorKeyRotationAddress(address));
            Assert.Equal(address, world.GetValidatorRewardRecipient(address));
        }

        // The table's addresses are.
        Assert.True(world.IsRevokedValidatorOperator(Operator));
        Assert.True(world.IsRevokedPatchOperator(OldOperator));
    }

    // N4: in [S, F) the old operator mints guild gold to a key with SetAddressState on the
    // currency account, then promotes a validator with it.  PromoteValidator is refused while
    // the hard fork table is in effect.
    [Fact]
    public void N4_PromoteValidator_IsRefusedDuringTheHardFork()
    {
        var world = Setup(out var height);
        var activation = height + 5;
        using var rotation = Override(activation);
        var attackerKey = new PrivateKey();
        var amount = DelegationCurrency * 1_000_000;
        var currencyAccount = new Address(DelegationCurrency.Hash.ToByteArray());

        world = Run(
            new SetAddressState(new List<(Address, Address, IValue)>
            {
                (currencyAccount, Nekoyume.Model.Stake.StakeState.DeriveAddress(attackerKey.Address), new Integer(amount.RawValue)),
            }),
            world,
            height++,
            OldOperator);

        var e = Assert.Throws<InvalidOperationException>(() => Run(
            new PromoteValidator(attackerKey.PublicKey, amount),
            world,
            height,
            attackerKey.Address));
        Assert.Contains("hard fork", e.Message);

        // Without a table (any other build) it is unchanged.
        using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
            Array.Empty<ConsensusKeyRotation.Entry>());
        Run(new PromoteValidator(attackerKey.PublicKey, amount), world, height, attackerKey.Address);
    }

    // N5: the admin renews within the window; the next block of the window reverts the admin
    // state to the table's value (documented) but keeps the record's height.  After the window
    // it stays.
    [Fact]
    public void N5_RenewAdminState_InWindow_KeepsTheRecordHeight()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = RotatePatch(world, activation, Operator);
        var recordAtF = world.GetAccount(Addresses.PatchOperatorRotation).GetState(PatchOperatorModule.CurrentKey);
        var markAtF = world.GetAccount(Addresses.PatchOperatorRotation).GetState(OldOperator);

        var renewed = Run(new RenewAdminState(30_000_000L), world, activation + 10, _admin);
        Assert.Equal(30_000_000L, Admin(renewed).ValidUntil);
        var next = RotatePatch(renewed, activation + 11, _newKey.Address);
        Assert.Equal(AdminValidUntil, Admin(next).ValidUntil);
        Assert.Equal(recordAtF, next.GetAccount(Addresses.PatchOperatorRotation).GetState(PatchOperatorModule.CurrentKey));
        Assert.Equal(markAtF, next.GetAccount(Addresses.PatchOperatorRotation).GetState(OldOperator));

        var late = activation + PatchOperatorRotation.ActivationWindow + 1;
        var renewedLate = Run(new RenewAdminState(30_000_000L), world, late, _admin);
        Assert.Same(renewedLate, RotatePatch(renewedLate, late + 1, _newKey.Address));
    }

    // N6: within the window, a block mined by a key that is neither old nor new (multi-validator
    // chain, or a validator planted before S) never applies anything.  Planting one from S is
    // refused (N4); one planted before S is for the release checks (the set at S is {old key}).
    [Fact]
    public void N6_PlantedProposer_WholeWindow_NothingApplies()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        var planted = new PrivateKey().Address;
        var w = world;
        foreach (var index in new[] { activation, activation + 1, activation + PatchOperatorRotation.ActivationWindow })
        {
            w = RotateConsensus(RotatePatch(w, index, planted), index, planted);
        }

        Assert.Same(world, w);
        Assert.Equal(OldOperator, w.GetPatchOperator());
    }

    // Every state the two rotations read, and whether the old operator can change it from S
    // (when this code is in effect) with its state patch actions: the protected ones are
    // refused, the others no longer stop the rotations.
    [Fact]
    public void ReadStates_OldOperatorCannotStopTheRotations()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        var index = activation - 1;

        // Read by the rotations and protected: refused.
        foreach (var account in PatchOperatorModule.ProtectedAccounts)
        {
            Assert.Throws<InvalidOperationException>(() => Run(
                new RemoveAddressState(new List<(Address, Address)> { (account, Operator) }),
                world,
                index,
                OldOperator));
            Assert.Throws<InvalidOperationException>(() => Run(
                new SetAddressState(new List<(Address, Address, IValue)>
                {
                    (account, new PrivateKey().Address, (Text)"forged"),
                }),
                world,
                index,
                OldOperator));
        }

        Assert.Throws<InvalidOperationException>(() => Run(
            new RemoveAddressState(new List<(Address, Address)>
            {
                (ReservedAddresses.LegacyAccount, AdminState.Address),
            }),
            world,
            index,
            OldOperator));

        // Read by the rotations and not protected: changed, and the rotations still apply.
        var guildGoldAccount = new Address(Currencies.GuildGold.Hash.ToByteArray());
        var changes = new Func<IWorld, IWorld>[]
        {
            // Protected from S (ninth round); forged before S here.
            w => w.SetAccount(
                Addresses.Migration,
                w.GetAccount(Addresses.Migration).RemoveState(MigrationModule.DelegationMigrationHeight)),
            w => Run(
                new RemoveAddressState(new List<(Address, Address)>
                {
                    (ReservedAddresses.LegacyAccount, GoldCurrencyState.Address),
                }),
                w,
                index,
                OldOperator),
            w => Run(
                new PatchTableSheet
                {
                    TableName = nameof(Nekoyume.TableData.Stake.StakePolicySheet),
                    TableCsv = "broken",
                },
                w,
                index,
                OldOperator),
            w => Run(
                new SetAddressState(new List<(Address, Address, IValue)>
                {
                    (guildGoldAccount, _recipient, new Integer(7)),
                }),
                w,
                index,
                OldOperator),
        };
        foreach (var change in changes)
        {
            var changed = change(world);
            var after = RotateConsensus(RotatePatch(changed, activation, Operator), activation, Operator);
            AssertRotated(after);
            Assert.Equal(_newOperator, after.GetPatchOperator());
        }
    }

    private static string Describe(ValidatorSet set)
        => string.Join(", ", set.Validators.Select(v => $"{v.OperatorAddress}:{v.Power}"));

    private static AdminState Admin(IWorld world)
        => new AdminState((Dictionary)world.GetLegacyState(AdminState.Address)!);

    private static IWorld UpdateValidators(IWorld world, long blockIndex)
        => new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            IsPolicyAction = true,
        });

    private static IWorld RotatePatch(IWorld world, long blockIndex, Address miner)
        => new RotatePatchOperator().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner,
            IsPolicyAction = true,
        });

    private static IWorld RotateConsensus(IWorld world, long blockIndex, Address miner)
        => new RotateValidatorConsensusKey().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner,
            IsPolicyAction = true,
        });

    private static IWorld Run(ActionBase action, IWorld world, long blockIndex, Address signer)
        => action.Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Signer = signer,
        });

    private void AssertRotated(IWorld world)
    {
        var set = world.GetValidatorSet();
        Assert.True(set.ContainsPublicKey(_newKey.PublicKey));
        Assert.False(set.ContainsPublicKey(_oldKey.PublicKey));
        Assert.True(world.IsRevokedValidatorOperator(Operator));
        Assert.Equal(
            _newKey.PublicKey,
            new ValidatorRepository(world, new ActionContext()).GetDelegatee(Operator).PublicKey);
    }

    private IDisposable Override(long activationHeight)
    {
        var consensus = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
        {
            new ConsensusKeyRotation.Entry(
                Operator, _oldKey.PublicKey, _newKey.PublicKey, _recipient, activationHeight),
        });
        var patch = PatchOperatorRotation.OverrideEntriesForTesting(new[]
        {
            new PatchOperatorRotation.Entry(
                Operator, OldOperator, _newOperator, _admin, AdminValidUntil, activationHeight),
        });
        return new Both(patch, consensus);
    }

    private IWorld Setup(out long height)
    {
        height = 1L;
        var world = EnsureToMintAsset(World, _oldKey, ValidatorGold, height++);
        world = EnsurePromotedValidator(world, _oldKey, ValidatorGold, height++);
        return world
            .SetValidatorSet(new ValidatorSet(new List<Validator>
            {
                new (_oldKey.PublicKey, ValidatorGold.RawValue),
            }))
            .SetLegacyState(AdminState.Address, new AdminState(_admin, 10_000_000L).Serialize());
    }

    private sealed class Both : IDisposable
    {
        private readonly IDisposable _first;
        private readonly IDisposable _second;

        public Both(IDisposable first, IDisposable second)
        {
            _first = first;
            _second = second;
        }

        public void Dispose()
        {
            _first.Dispose();
            _second.Dispose();
        }
    }
}
