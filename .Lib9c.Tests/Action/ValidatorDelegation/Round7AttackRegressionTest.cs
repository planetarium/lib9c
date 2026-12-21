#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Libplanet.Types.Consensus;
using Nekoyume;
using Nekoyume.Action;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.Model.State;
using Nekoyume.Module;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// Regression tests of the attacks reproduced in the seventh review (P1 .. P6).  The attacker
/// has the old patch operator key and the old validator key; the states it could forge before
/// the protected range (S) must not stop or subvert the rotations.
/// </summary>
public class Round7AttackRegressionTest : ValidatorDelegationTestBase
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

    public Round7AttackRegressionTest(ITestOutputHelper output)
    {
        _out = output;
    }

    private Address Operator => _oldKey.Address;

    public static IEnumerable<object[]> ForgedKeys()
    {
        var big = new Integer(BigInteger.Pow(2, 70));
        var rotation = Addresses.ValidatorConsensusKeyRotation;
        var patch = Addresses.PatchOperatorRotation;
        yield return new object[] { "count overflow", rotation, ConsensusKeyRotationModule.RotationCountKey, big };
        yield return new object[] { "count negative", rotation, ConsensusKeyRotationModule.RotationCountKey, new Integer(-1) };
        yield return new object[] { "count text", rotation, ConsensusKeyRotationModule.RotationCountKey, (Text)"x" };
        yield return new object[] { "summary text", rotation, ConsensusKeyRotationModule.SummaryKey, (Text)"x" };
        yield return new object[] { "summary bad key", rotation, ConsensusKeyRotationModule.SummaryKey, List.Empty.Add("validator_key_rotation_summary").Add(1).Add(List.Empty.Add(List.Empty.Add(new Binary(new byte[20])).Add(new Binary(new byte[] { 1, 2 })).Add(new Binary(new byte[20])))) };
        yield return new object[] { "summary version", rotation, ConsensusKeyRotationModule.SummaryKey, List.Empty.Add("validator_key_rotation_summary").Add(big).Add(List.Empty) };
        yield return new object[] { "patch record height overflow", patch, PatchOperatorModule.CurrentKey, List.Empty.Add("patch_operator_rotation").Add(1).Add(OldOperator.Bencoded).Add(new Binary(new byte[20])).Add(big) };
        yield return new object[] { "patch record negative height", patch, PatchOperatorModule.CurrentKey, List.Empty.Add("patch_operator_rotation").Add(1).Add(OldOperator.Bencoded).Add(new Binary(new byte[20])).Add(-5) };
        yield return new object[] { "patch record bad address", patch, PatchOperatorModule.CurrentKey, List.Empty.Add("patch_operator_rotation").Add(1).Add(new Binary(new byte[] { 1 })).Add(new Binary(new byte[20])).Add(1) };
        yield return new object[] { "patch record version overflow", patch, PatchOperatorModule.CurrentKey, List.Empty.Add("patch_operator_rotation").Add(big) };
        yield return new object[] { "patch mark text", patch, OldOperator, (Text)"x" };
        yield return new object[] { "admin text", ReservedAddresses.LegacyAccount, AdminState.Address, (Text)"x" };
        yield return new object[] { "admin empty dict", ReservedAddresses.LegacyAccount, AdminState.Address, Dictionary.Empty };
        yield return new object[] { "validator list text", Addresses.ValidatorList, ValidatorList.Address, (Text)"x" };
    }

    public static IEnumerable<object[]> Garbage()
    {
        yield return new object[] { "mead", "operator", "text" };
        yield return new object[] { "mead", "recipient", "text" };
        yield return new object[] { "gg", "operator", "text" };
        yield return new object[] { "gg", "recipient", "text" };
        yield return new object[] { "ncg", "operator", "text" };
        yield return new object[] { "ncg", "recipient", "text" };
        yield return new object[] { "mead", "operator", "list" };
        yield return new object[] { "mead", "operator", "negative" };
        yield return new object[] { "mead", "recipient", "negative" };
    }

    // P1: in [S, F) the old operator writes a non-integer balance (currency accounts are not
    // protected).  Does the sweep (step 7) undo the whole rotation?
    [Theory]
    [MemberData(nameof(Garbage))]
    public void P1_GarbageBalance_InSF(string currencyName, string who, string kind)
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        var currency = currencyName switch
        {
            "mead" => Currencies.Mead,
            "gg" => Currencies.GuildGold,
            _ => world.GetGoldCurrency(),
        };
        var account = new Address(currency.Hash.ToByteArray());
        var target = who == "operator" ? Operator : _recipient;
        IValue value = kind switch
        {
            "text" => (Text)"x",
            "list" => List.Empty.Add(1),
            _ => new Integer(-5),
        };
        if (who == "recipient")
        {
            // make sure there is something to sweep
            world = world.MintAsset(new ActionContext(), Operator, currency * 5);
        }

        world = Run(
            new SetAddressState(new List<(Address, Address, IValue)> { (account, target, value) }),
            world,
            activation - 1,
            OldOperator);

        var afterPatch = RotatePatch(world, activation, Operator);
        string result;
        try
        {
            var after = RotateConsensus(afterPatch, activation, Operator);
            var set = after.GetValidatorSet();
            result = $"applied: new={set.ContainsPublicKey(_newKey.PublicKey)} old={set.ContainsPublicKey(_oldKey.PublicKey)}";
        }
        catch (Exception e)
        {
            result = $"THREW {e.GetType().Name}: {e.Message}";
        }

        _out.WriteLine($"P1 {currencyName}/{who}/{kind} => {result}");
        Assert.StartsWith("applied: new=True old=False", result);
    }

    // P2: before S the old operator writes the patch rotation record exactly as the table has it
    // but with a height that does not fit in a long, and makes itself the admin.
    [Fact]
    public void P2_ForgedPatchRecordHeightOverflow()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        var attacker = new PrivateKey().Address;
        var forged = List.Empty
            .Add("patch_operator_rotation")
            .Add(1)
            .Add(OldOperator.Bencoded)
            .Add(_newOperator.Bencoded)
            .Add(new Integer(BigInteger.Pow(2, 70)));
        world = world
            .SetAccount(
                Addresses.PatchOperatorRotation,
                world.GetAccount(Addresses.PatchOperatorRotation)
                    .SetState(PatchOperatorModule.CurrentKey, forged))
            .SetLegacyState(AdminState.Address, new AdminState(attacker, long.MaxValue).Serialize());

        string result;
        IWorld after = world;
        try
        {
            after = RotatePatch(world, activation, Operator);
            result = "applied";
        }
        catch (Exception e)
        {
            result = $"THREW {e.GetType().Name}: {e.Message}";
        }

        var admin = new AdminState((Dictionary)after.GetLegacyState(AdminState.Address)!);
        _out.WriteLine($"P2 => {result}; admin = {admin.AdminAddress} (attacker {attacker}), validUntil {admin.ValidUntil}; operator = {after.GetPatchOperator()}; old revoked = {after.IsRevokedPatchOperator(OldOperator)}");
        Assert.Equal("applied", result);
        Assert.Equal(_admin, admin.AdminAddress);
    }

    // P3: before S the old operator writes the rotation count as a value that does not fit in a
    // long.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void P3_ForgedRotationCount(bool overflow)
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = world.SetAccount(
            Addresses.ValidatorConsensusKeyRotation,
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .SetState(
                    ConsensusKeyRotationModule.RotationCountKey,
                    overflow ? new Integer(BigInteger.Pow(2, 70)) : new Integer(long.MaxValue)));

        string result;
        IWorld after = world;
        try
        {
            after = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);
            result = "applied";
        }
        catch (Exception e)
        {
            result = $"THREW {e.GetType().Name}: {e.Message}";
        }

        string hasAny;
        try
        {
            hasAny = after.HasAnyValidatorKeyRotation().ToString();
        }
        catch (Exception e)
        {
            hasAny = "THREW " + e.GetType().Name;
        }

        var set = after.GetValidatorSet();
        _out.WriteLine($"P3 overflow={overflow} => {result}; hasAny = {hasAny}; count = {after.GetAccount(Addresses.ValidatorConsensusKeyRotation).GetState(ConsensusKeyRotationModule.RotationCountKey)}; set new={set.ContainsPublicKey(_newKey.PublicKey)} old={set.ContainsPublicKey(_oldKey.PublicKey)}");
        Assert.Equal("applied", result);
        Assert.Equal("True", hasAny);
    }

    // P4: a validator delegatee planted before S and hidden from the list and the set (so the
    // "set == {old key}" check at S passes) tries to come back after F with one
    // DelegateValidator.  The set is filtered to the table's key every block.
    [Fact]
    public void P4_DormantDelegatee_PlantedBeforeS_StaysOutOfTheSet()
    {
        var world = Setup(out var height);
        var attackerKey = new PrivateKey();
        var amount = DelegationCurrency * 1_000_000;

        world = EnsureToMintAsset(world, attackerKey, amount + (DelegationCurrency * 10), height++);
        world = EnsurePromotedValidator(world, attackerKey, amount, height++);
        var repo = new ValidatorRepository(world, new ActionContext());
        repo.SetValidatorList(repo.GetValidatorList().RemoveValidator(attackerKey.PublicKey));
        world = repo.World.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
        }));

        var activation = height + 5;
        using var rotation = Override(activation);
        world = UpdateValidators(world, height++, Operator);
        Assert.Single(world.GetValidatorSet().Validators);

        world = RotatePatch(world, activation, Operator);
        world = RotateConsensus(world, activation, Operator);
        world = UpdateValidators(world, activation, Operator);
        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);

        world = Run(new DelegateValidator(DelegationCurrency * 1), world, activation + 1, attackerKey.Address);
        world = UpdateValidators(world, activation + 1, _newKey.Address);

        var set = world.GetValidatorSet();
        _out.WriteLine("P4 set after F+1: " + Describe(set));
        Assert.False(set.ContainsPublicKey(attackerKey.PublicKey));
        Assert.Equal(_newKey.PublicKey, Assert.Single(set.Validators).PublicKey);
    }

    // P5: a build without the table (a later regular release), on a state where both rotations
    // have been applied: the rules fall back to the summary / record written at F.
    [Fact]
    public void P5_BuildWithoutTheTable_KeepsTheRules()
    {
        var world = Setup(out var height);
        var activation = height + 1;
        var attackerKey = new PrivateKey();
        var amount = DelegationCurrency * 1_000_000;
        using (Override(activation))
        {
            world = RotatePatch(world, activation, Operator);
            world = RotateConsensus(world, activation, Operator);
            world = UpdateValidators(world, activation, Operator);
        }

        // The next regular release: both tables empty, whatever this branch's tables are.
        using var noConsensus = ConsensusKeyRotation.OverrideEntriesForTesting(
            Array.Empty<ConsensusKeyRotation.Entry>());
        using var noPatch = PatchOperatorRotation.OverrideEntriesForTesting(
            Array.Empty<PatchOperatorRotation.Entry>());
        Assert.Equal(_newOperator, world.GetPatchOperator());
        Assert.True(world.IsRevokedPatchOperator(OldOperator));
        Assert.True(world.IsRevokedValidatorOperator(Operator));
        Assert.Equal(_recipient, world.GetValidatorRewardRecipient(Operator));
        Assert.Equal(Operator, world.ResolveValidatorOperator(_newKey.Address));

        // The old operator no longer skips the admin check.
        var currencyAccount = new Address(DelegationCurrency.Hash.ToByteArray());
        Assert.Throws<PermissionDeniedException>(() => Run(
            new SetAddressState(new List<(Address, Address, IValue)>
            {
                (currencyAccount, Nekoyume.Model.Stake.StakeState.DeriveAddress(attackerKey.Address), new Integer(amount.RawValue)),
            }),
            world,
            activation + 10,
            OldOperator));

        // No new validator.
        world = EnsureToMintAsset(world, attackerKey, amount, activation + 11);
        Assert.Throws<InvalidOperationException>(() => Run(
            new PromoteValidator(attackerKey.PublicKey, amount),
            world,
            activation + 11,
            attackerKey.Address));

        // The set stays the new key (filtered by the summary).
        world = UpdateValidators(world, activation + 12, _newKey.Address);
        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);
    }

    // P6: PromoteValidator through the admin: nothing bypasses the refusal; and the other
    // operator actions of an existing (non-table) validator still work with the table.
    [Fact]
    public void P6_ExistingOtherValidator_StillOperates_WithTable()
    {
        var world = Setup(out var height);
        var otherKey = new PrivateKey();
        var amount = DelegationCurrency * 50;
        world = EnsureToMintAsset(world, otherKey, amount + (DelegationCurrency * 20), height++);
        world = EnsurePromotedValidator(world, otherKey, amount, height++);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = RotatePatch(world, activation, Operator);
        world = RotateConsensus(world, activation, Operator);
        world = Run(new DelegateValidator(DelegationCurrency * 10), world, activation + 1, otherKey.Address);
        world = Run(new UndelegateValidator(5), world, activation + 2, otherKey.Address);
        _out.WriteLine("P6 other validator operator actions OK with the table");
    }

    // P4b: the same dormant delegatee, woken up in [S, F) (after the "set == {old key}" check
    // at S): it never comes into the set, so it can never propose (N6 cannot happen from S).
    [Fact]
    public void P4b_DormantDelegatee_WokenInSF_StaysOutOfTheSet()
    {
        var world = Setup(out var height);
        var attackerKey = new PrivateKey();
        var amount = DelegationCurrency * 1_000_000;
        world = EnsureToMintAsset(world, attackerKey, amount + (DelegationCurrency * 10), height++);
        world = EnsurePromotedValidator(world, attackerKey, amount, height++);
        var repo = new ValidatorRepository(world, new ActionContext());
        repo.SetValidatorList(repo.GetValidatorList().RemoveValidator(attackerKey.PublicKey));
        world = repo.World.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
        }));

        var activation = height + 5;
        using var rotation = Override(activation);
        world = UpdateValidators(world, height++, Operator);

        world = Run(new DelegateValidator(DelegationCurrency * 1), world, height, attackerKey.Address);
        world = UpdateValidators(world, height++, Operator);

        var set = world.GetValidatorSet();
        _out.WriteLine($"P4b set before F: {Describe(set)}");
        Assert.Equal(_oldKey.PublicKey, Assert.Single(set.Validators).PublicKey);

        world = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);
        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);
    }

    // Every value of the rotation keys, the admin state and the validator list that the old
    // operator could have forged before S (a wrong type, an out-of-range integer, a short list,
    // a malformed address or key) is read without throwing: both rotations still apply.
    [Theory]
    [MemberData(nameof(ForgedKeys))]
    public void ForgedKeys_NeverStopTheRotations(string name, Address account, Address key, IValue value)
    {
        var world = Setup(out var height);
        var activation = height + 1;
        using var rotation = Override(activation);
        world = world.SetAccount(account, world.GetAccount(account).SetState(key, value));

        var after = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);

        _out.WriteLine(name);
        Assert.Equal(_newKey.PublicKey, Assert.Single(after.GetValidatorSet().Validators).PublicKey);
        Assert.True(after.IsRevokedValidatorOperator(Operator));
        Assert.True(after.HasAnyValidatorKeyRotation());
        Assert.Equal(_newOperator, after.GetPatchOperator());
        Assert.True(after.IsRevokedPatchOperator(OldOperator));
        var admin = new AdminState((Dictionary)after.GetLegacyState(AdminState.Address)!);
        Assert.Equal(_admin, admin.AdminAddress);
        Assert.Equal(AdminValidUntil, admin.ValidUntil);
    }

    private static string Describe(ValidatorSet set)
        => string.Join(", ", set.Validators.Select(v => $"{v.OperatorAddress}:{v.Power}"));

    private static IWorld UpdateValidators(IWorld world, long blockIndex, Address miner)
        => new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner,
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
