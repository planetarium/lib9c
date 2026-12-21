#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Libplanet.Types.Blocks;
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
/// Regression tests of the attacks reproduced in the eighth review (Q1 .. Q6): a two-planet
/// table, a repeated summary, an admin seized before S with ValidatorSetOperate, a removed
/// migration height, a broken ledger and a zero voting power.
/// </summary>
public class Round8AttackRegressionTest : ValidatorDelegationTestBase
{
    private const long AdminValidUntil = 20_000_000L;
    private static readonly FungibleAssetValue ValidatorGold = DelegationCurrency * 100;
    private static readonly Address OldOperator = PatchTableSheet.Operator;

    private readonly PrivateKey _oldKey = new PrivateKey();
    private readonly PrivateKey _newKey = new PrivateKey();
    private readonly Address _recipient = new PrivateKey().Address;
    private readonly Address _newOperator = new PrivateKey().Address;
    private readonly Address _admin = new PrivateKey().Address;

    // The other planet's entry of the same (network) table.
    private readonly PrivateKey _otherOldKey = new PrivateKey();
    private readonly PrivateKey _otherNewKey = new PrivateKey();
    private readonly Address _otherRecipient = new PrivateKey().Address;
    private readonly ITestOutputHelper _out;

    public Round8AttackRegressionTest(ITestOutputHelper output)
    {
        _out = output;
    }

    private Address Operator => _oldKey.Address;

    // Q1: the table has both planets' entries.  Before S, on this chain, the attacker (it has
    // the other planet's old validator key too) promotes a validator with that key, re-keys
    // its delegatee to the other planet's NEW public key (public in the plugin), hides it from
    // the list and the set, and forges the summary + alias of the other planet's entry.
    // F keeps the forged summary element (it is a projection of the table).  With the table the
    // set filter keeps it out here, because the key is hidden from the set and the blocks'
    // miner and last commit are this chain's (the filter matches an entry by the miner or the
    // last commit's signers; a key of the other planet's entry left in the previous set would
    // match it, which operation rules out before S); without the table (later release) the
    // summary allows it.
    [Fact]
    public void Q1_OtherPlanetsElement_SurvivesF_AndEntersTheSetWithoutTheTable()
    {
        var world = Setup(out var height);
        var amount = DelegationCurrency * 1_000_000;
        world = EnsureToMintAsset(world, _otherOldKey, amount + (DelegationCurrency * 10), height++);
        world = EnsurePromotedValidator(world, _otherOldKey, amount, height++);
        var repo = new ValidatorRepository(world, new ActionContext());
        var planted = repo.GetDelegatee(_otherOldKey.Address);
        planted.RotateConsensusKey(_otherNewKey.PublicKey, height);
        repo.SetDelegatee(planted);
        repo.SetValidatorList(repo.GetValidatorList().RemoveValidator(_otherOldKey.PublicKey));
        world = repo.World.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
        }));
        var forgedSummary = List.Empty
            .Add("validator_key_rotation_summary")
            .Add(1)
            .Add(List.Empty.Add(List.Empty
                .Add(_otherOldKey.Address.Bencoded)
                .Add(_otherNewKey.PublicKey.Format(true))
                .Add(_otherRecipient.Bencoded)));
        world = world.SetAccount(
            Addresses.ValidatorConsensusKeyRotation,
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .SetState(ConsensusKeyRotationModule.SummaryKey, forgedSummary)
                .SetState(_otherNewKey.Address, _otherOldKey.Address.Bencoded));
        _out.WriteLine("Q1 set at S: " + Describe(world.GetValidatorSet()));
        _out.WriteLine("Q1 list at S: " + DescribeList(world));

        var activation = height + 5;
        using (Override(activation, both: true))
        {
            world = UpdateValidators(world, height++, Operator);
            Assert.Single(world.GetValidatorSet().Validators);
            world = RotatePatch(world, activation, Operator);
            world = RotateConsensus(world, activation, Operator);
            world = UpdateValidators(world, activation, Operator);
            _out.WriteLine("Q1 set after F (table): " + Describe(world.GetValidatorSet()));
            _out.WriteLine("Q1 summary after F: " + string.Join(" | ", world.GetSummary().Select(e => e.Operator.ToString())));

            // with the table, waking it up does nothing
            var w2 = Run(new DelegateValidator(DelegationCurrency * 1), world, activation + 1, _otherOldKey.Address);
            w2 = UpdateValidators(w2, activation + 1, _newKey.Address);
            _out.WriteLine("Q1 set after wake-up WITH table: " + Describe(w2.GetValidatorSet()));
            Assert.Single(w2.GetValidatorSet().Validators);
        }

        // The later regular release without the table.
        string result;
        try
        {
            world = Run(new DelegateValidator(DelegationCurrency * 1), world, activation + 100, _otherOldKey.Address);
            result = "delegated";
        }
        catch (Exception e)
        {
            result = $"delegate THREW {e.GetType().Name}: {e.Message}";
        }

        try
        {
            world = UpdateValidators(world, activation + 100, _newKey.Address);
        }
        catch (Exception e)
        {
            result += $"; UpdateValidators THREW {e.GetType().Name}: {e.Message}";
        }

        var set = world.GetValidatorSet();
        var other = set.Validators.Where(v => v.PublicKey.Equals(_otherNewKey.PublicKey)).Select(v => v.Power).FirstOrDefault();
        _out.WriteLine($"Q1 => {result}; set WITHOUT table: {Describe(set)}; other planet's key > 2/3 = {other * 3 > set.TotalPower * 2}");
        Assert.Equal(_newKey.PublicKey, Assert.Single(set.Validators).PublicKey);
    }

    // Q1b: the kept elements are not de-duplicated: a huge forged summary of repeated table
    // projections survives F and is decoded by every reader in the build without the table.
    [Theory]
    [InlineData(20_000)]
    public void Q1b_RepeatedElements_SurviveF(int copies)
    {
        var world = Setup(out var height);
        var element = List.Empty
            .Add(_otherOldKey.Address.Bencoded)
            .Add(_otherNewKey.PublicKey.Format(true))
            .Add(_otherRecipient.Bencoded);
        var forgedSummary = List.Empty
            .Add("validator_key_rotation_summary")
            .Add(1)
            .Add(new List(Enumerable.Repeat((IValue)element, copies)));
        world = world.SetAccount(
            Addresses.ValidatorConsensusKeyRotation,
            world.GetAccount(Addresses.ValidatorConsensusKeyRotation)
                .SetState(ConsensusKeyRotationModule.SummaryKey, forgedSummary));
        var activation = height + 1;
        using (Override(activation, both: true))
        {
            world = RotatePatch(world, activation, Operator);
            world = RotateConsensus(world, activation, Operator);
        }

        var watch = Stopwatch.StartNew();
        var count = world.GetSummary().Count;
        var one = watch.Elapsed;
        watch.Restart();
        world.ResolveValidatorOperator(_newKey.Address);
        world.IsRevokedValidatorOperator(Operator);
        var two = watch.Elapsed;
        var size = new Bencodex.Codec().Encode(world.GetAccount(Addresses.ValidatorConsensusKeyRotation).GetState(ConsensusKeyRotationModule.SummaryKey)!).Length;
        _out.WriteLine($"Q1b summary elements after F = {count} ({size} bytes); GetSummary = {one.TotalMilliseconds:F0} ms; resolve + revoked check (table-less) = {two.TotalMilliseconds:F0} ms");
        Assert.Equal(1, count);
    }

    // Q2: before S the attacker makes itself the admin (AdminState is an ordinary legacy state
    // then).  In [S, F): the old operator removes the delegation migration height (not
    // protected) so that UpdateValidators does nothing, and the admin appends its own key with
    // ValidatorSetOperate.
    [Theory]
    [InlineData(true, "old")]
    [InlineData(true, "attacker")]
    [InlineData(true, "attackerCommittedByOld")]
    [InlineData(false, "old")]
    public void Q2_AdminSeizedBeforeS_ValidatorSetOperate_InSF(bool removeMigrationHeight, string proposerOfF)
    {
        var world = Setup(out var height);
        var attacker = new PrivateKey();
        world = world.SetLegacyState(AdminState.Address, new AdminState(attacker.Address, long.MaxValue).Serialize());

        var activation = height + 5;
        using var rotation = Override(activation, both: false);
        world = UpdateValidators(world, height++, Operator);
        Assert.Single(world.GetValidatorSet().Validators);

        string steps = string.Empty;
        if (removeMigrationHeight)
        {
            try
            {
                world = Run(
                    new RemoveAddressState(new List<(Address, Address)>
                    {
                        (Addresses.Migration, MigrationModule.DelegationMigrationHeight),
                    }),
                    world,
                    height,
                    OldOperator);
                steps += "migration height removed; ";
            }
            catch (Exception e)
            {
                steps += $"remove THREW {e.GetType().Name}; ";
            }
        }

        try
        {
            world = Run(
                ValidatorSetOperate.Append(new Validator(attacker.PublicKey, BigInteger.Pow(10, 30))),
                world,
                height,
                attacker.Address);
            steps += "ValidatorSetOperate OK; ";
        }
        catch (Exception e)
        {
            steps += $"ValidatorSetOperate THREW {e.GetType().Name}; ";
        }

        world = UpdateValidators(world, height++, Operator);
        var set = world.GetValidatorSet();
        _out.WriteLine($"Q2 {steps}set in [S,F): {Describe(set)}");

        var miner = proposerOfF == "old" ? Operator : attacker.Address;

        // A block mined by the attacker is valid if the old key commits it (BlockChain.Append
        // checks the commit's power, not the proposer), and then its last commit is the old
        // key's.
        var lastCommit = proposerOfF == "attackerCommittedByOld" ? CommitBy(_oldKey, activation - 1) : null;
        for (var index = activation; index <= activation + 2; index++)
        {
            world = RotatePatch(world, index, miner, lastCommit);
            world = RotateConsensus(world, index, miner, lastCommit);
            world = UpdateValidators(world, index, miner, lastCommit);
            if (lastCommit is { })
            {
                lastCommit = CommitBy(_newKey, index);
            }
        }

        set = world.GetValidatorSet();
        var power = set.Validators.Where(v => v.PublicKey.Equals(attacker.PublicKey)).Select(v => v.Power).FirstOrDefault();
        var admin = world.GetLegacyState(AdminState.Address) is Dictionary d ? new AdminState(d).AdminAddress.ToString() : "?";
        _out.WriteLine($"Q2 removeHeight={removeMigrationHeight} proposer={proposerOfF} => set after F+2: {Describe(set)}; attacker > 2/3 = {power * 3 > set.TotalPower * 2}; patch operator = {world.GetPatchOperator()} (new {_newOperator}); admin = {admin} (attacker {attacker.Address})");
        Assert.DoesNotContain("ValidatorSetOperate OK", steps);
        Assert.DoesNotContain("migration height removed", steps);
        Assert.False(set.ContainsPublicKey(attacker.PublicKey));
        if (proposerOfF != "attacker")
        {
            Assert.Equal(_newKey.PublicKey, Assert.Single(set.Validators).PublicKey);
            Assert.Equal(_newOperator, world.GetPatchOperator());
        }
        else
        {
            // The miner alone is not the chain: a block mined by the attacker is valid when the
            // old key commits it, and such a block carries the old key's last commit, which
            // applies the rotation ("attackerCommittedByOld", and the chain test
            // SpoofedMiner_CommittedByOldKey_StillRotatesAtF).  This context has neither a
            // matching miner nor a last commit (no such block exists after the first one), so
            // nothing is applied.
            Assert.Equal(_oldKey.PublicKey, Assert.Single(set.Validators).PublicKey);
        }
    }

    // Q3: the migration height (protected from S; removed before S here): the rotation itself.
    [Fact]
    public void Q3_MigrationHeightRemovedInSF_RotationStillApplies()
    {
        var world = Setup(out var height);
        var activation = height + 5;
        using var rotation = Override(activation, both: false);
        Assert.Throws<InvalidOperationException>(() => Run(
            new RemoveAddressState(new List<(Address, Address)>
            {
                (Addresses.Migration, MigrationModule.DelegationMigrationHeight),
            }),
            world,
            height,
            OldOperator));

        // Removed before S instead: nothing on the hard fork path reads it.
        world = world.SetAccount(
            Addresses.Migration,
            world.GetAccount(Addresses.Migration).RemoveState(MigrationModule.DelegationMigrationHeight));
        world = UpdateValidators(world, height++, Operator);
        world = RotatePatch(world, activation, Operator);
        world = RotateConsensus(world, activation, Operator);
        world = UpdateValidators(world, activation, Operator);
        var set = world.GetValidatorSet();
        _out.WriteLine("Q3 set after F: " + Describe(set));
        Assert.Equal(_newKey.PublicKey, Assert.Single(set.Validators).PublicKey);
    }

    // Q4: before S the delegatee itself (or its metadata) is removed.  The rotation still writes
    // the final state; only the ledger jobs are skipped.
    [Theory]
    [InlineData("delegatee")]
    [InlineData("metadata")]
    public void Q4_LedgerBrokenBeforeS(string what)
    {
        var world = Setup(out var height);
        var account = what == "delegatee" ? Addresses.ValidatorDelegatee : Addresses.ValidatorDelegateeMetadata;
        var keys = new[] { Operator };
        if (what == "metadata")
        {
            var d = new ValidatorRepository(world, new ActionContext()).GetDelegatee(Operator);
            keys = new[] { d.Metadata.Address };
        }

        foreach (var key in keys)
        {
            Assert.NotNull(world.GetAccount(account).GetState(key));
            world = world.SetAccount(account, world.GetAccount(account).RemoveState(key));
        }

        var activation = height + 2;
        using var rotation = Override(activation, both: false);
        var applied = 0;
        string last = string.Empty;
        foreach (var index in new[] { activation, activation + 1, activation + ConsensusKeyRotation.ActivationWindow })
        {
            world = RotatePatch(world, index, Operator);
            try
            {
                world = RotateConsensus(world, index, Operator);
                applied++;
            }
            catch (Exception e)
            {
                last = $"{e.GetType().Name}: {e.Message}";
            }

            world = UpdateValidators(world, index, Operator);
        }

        var set = world.GetValidatorSet();
        _out.WriteLine($"Q4 {what} => consensus rotation applied {applied}/3 ({last}); set after the window: {Describe(set)} (old {Operator}); patch operator rotated = {world.GetPatchOperator().Equals(_newOperator)}; summary = {world.GetSummary().Count}");
        Assert.Equal(3, applied);
        Assert.Equal(_newKey.PublicKey, Assert.Single(set.Validators).PublicKey);
        Assert.True(world.IsRevokedValidatorOperator(Operator));
    }

    // Q6: in [S, F) the old validator key (the operator) undelegates everything.
    [Fact]
    public void Q6_OperatorUndelegatesAll_InSF()
    {
        var world = Setup(out var height);
        var activation = height + 3;
        using var rotation = Override(activation, both: false);
        var repo = new ValidatorRepository(world, new ActionContext());
        var share = repo.GetBond(repo.GetDelegatee(Operator), Operator).Share;
        string step;
        try
        {
            world = Run(new UndelegateValidator(share), world, height, Operator);
            step = "undelegated all";
        }
        catch (Exception e)
        {
            step = $"undelegate THREW {e.GetType().Name}: {e.Message}";
        }

        world = UpdateValidators(world, height++, Operator);
        string result;
        try
        {
            world = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);
            result = "applied";
        }
        catch (Exception e)
        {
            result = $"THREW {e.GetType().Name}: {e.Message}";
        }

        world = UpdateValidators(world, activation, Operator);
        _out.WriteLine($"Q6 {step}; rotation {result}; set: {Describe(world.GetValidatorSet())} (old {Operator})");
        Assert.Equal("applied", result);
        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);
    }

    // Ninth review N2: the validator list is forged before S (garbage, 150 large entries, the
    // new key repeated with the old key in between).  The rotation applies and the set is the
    // new key only.
    [Theory]
    [InlineData("garbage")]
    [InlineData("big150")]
    [InlineData("dupNewKey")]
    public void N2_ForgedValidatorListBeforeS(string what)
    {
        var world = Setup(out var height);
        IValue forged = what switch
        {
            "garbage" => List.Empty.Add("x").Add(1),
            "big150" => new List(Enumerable.Range(0, 150)
                .Select(i => new Validator(new PrivateKey().PublicKey, BigInteger.Pow(10, 40) - i))
                .Select(v => (IValue)v.Bencoded)),
            _ => new List(new[]
            {
                (IValue)new Validator(_newKey.PublicKey, BigInteger.Pow(10, 40)).Bencoded,
                new Validator(_newKey.PublicKey, 5).Bencoded,
                new Validator(_oldKey.PublicKey, 7).Bencoded,
                new Validator(_newKey.PublicKey, BigInteger.Pow(10, 41)).Bencoded,
            }),
        };
        world = world.SetAccount(
            Addresses.ValidatorList,
            world.GetAccount(Addresses.ValidatorList).SetState(ValidatorList.Address, forged));
        var activation = height + 3;
        using var rotation = Override(activation, both: false);
        world = UpdateValidators(world, height, Operator);
        Assert.Equal(_oldKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);

        world = RotateConsensus(RotatePatch(world, activation, Operator), activation, Operator);
        world = UpdateValidators(world, activation, Operator);
        world = RotateConsensus(world, activation + 1, _newKey.Address);
        world = UpdateValidators(world, activation + 1, _newKey.Address);

        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);
    }

    // Ninth review N6: before S a small validator is planted in the set and the old key is
    // listed twice.  The end-block filter must not throw on the repeated key: the planted
    // validator leaves the set at the first block from S, and after F the set is the new key.
    [Fact]
    public void N6_DuplicatedAllowedKeyInList_IsDeduplicated()
    {
        var world = Setup(out var height);
        var attacker = new PrivateKey();
        world = world.SetValidatorSet(new ValidatorSet(new List<Validator>
        {
            new (_oldKey.PublicKey, ValidatorGold.RawValue),
            new (attacker.PublicKey, ValidatorGold.RawValue / 10),
        }));
        var forged = new List(new[]
        {
            (IValue)new Validator(_oldKey.PublicKey, 7).Bencoded,
            new Validator(_oldKey.PublicKey, 5).Bencoded,
            new Validator(_oldKey.PublicKey, 0).Bencoded,
        });
        world = world.SetAccount(
            Addresses.ValidatorList,
            world.GetAccount(Addresses.ValidatorList).SetState(ValidatorList.Address, forged));
        var activation = height + 3;
        using var rotation = Override(activation, both: false);

        var filtered = new UpdateValidators().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = height,
            Miner = Operator,
            IsPolicyAction = true,
        });
        Assert.Equal(
            new Validator(_oldKey.PublicKey, 7),
            Assert.Single(filtered.GetValidatorSet().Validators));

        world = RotateConsensus(RotatePatch(filtered, activation, Operator), activation, Operator);
        world = UpdateValidators(world, activation, Operator);
        Assert.Equal(_newKey.PublicKey, Assert.Single(world.GetValidatorSet().Validators).PublicKey);
    }

    private static string Describe(ValidatorSet set)
        => string.Join(", ", set.Validators.Select(v => $"{v.OperatorAddress}:{v.Power}"));

    private static string DescribeList(IWorld world)
        => string.Join(", ", new ValidatorRepository(world, new ActionContext()).GetValidatorList().Validators.Select(v => $"{v.OperatorAddress}:{v.Power}"));

    private static IWorld RotatePatch(
        IWorld world, long blockIndex, Address miner, BlockCommit? lastCommit = null)
        => new RotatePatchOperator().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner,
            LastCommit = lastCommit,
            IsPolicyAction = true,
        });

    private static IWorld RotateConsensus(
        IWorld world, long blockIndex, Address miner, BlockCommit? lastCommit = null)
        => new RotateValidatorConsensusKey().Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Miner = miner,
            LastCommit = lastCommit,
            IsPolicyAction = true,
        });

    // A commit of the block at blockIndex signed by the key alone.
    private static BlockCommit CommitBy(PrivateKey key, long blockIndex)
    {
        var hash = new BlockHash(new byte[BlockHash.Size]);
        var vote = new VoteMetadata(
            blockIndex,
            0,
            hash,
            DateTimeOffset.UtcNow,
            key.PublicKey,
            BigInteger.One,
            VoteFlag.PreCommit).Sign(key);
        return new BlockCommit(blockIndex, 0, hash, ImmutableArray.Create(vote));
    }

    private static IWorld Run(ActionBase action, IWorld world, long blockIndex, Address signer)
        => action.Execute(new ActionContext
        {
            PreviousState = world,
            BlockIndex = blockIndex,
            Signer = signer,
        });

    // A policy action that throws is reverted alone (the block goes on with the previous state).
    private IWorld UpdateValidators(
        IWorld world, long blockIndex, Address miner, BlockCommit? lastCommit = null)
    {
        try
        {
            return new UpdateValidators().Execute(new ActionContext
            {
                PreviousState = world,
                BlockIndex = blockIndex,
                Miner = miner,
                LastCommit = lastCommit,
                IsPolicyAction = true,
            });
        }
        catch (Exception e)
        {
            _out.WriteLine($"  UpdateValidators at {blockIndex} THREW {e.GetType().Name}: {e.Message} (state unchanged)");
            return world;
        }
    }

    private IDisposable Override(long activationHeight, bool both)
    {
        var entries = new List<ConsensusKeyRotation.Entry>
        {
            new ConsensusKeyRotation.Entry(
                Operator, _oldKey.PublicKey, _newKey.PublicKey, _recipient, activationHeight),
        };
        if (both)
        {
            entries.Add(new ConsensusKeyRotation.Entry(
                _otherOldKey.Address, _otherOldKey.PublicKey, _otherNewKey.PublicKey, _otherRecipient, activationHeight + 7));
        }

        var consensus = ConsensusKeyRotation.OverrideEntriesForTesting(entries);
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
