#nullable enable
namespace Lib9c.Tests.Policy
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using System.Linq;
    using Bencodex.Types;
    using Lib9c.Tests.Action;
    using Libplanet.Action;
    using Libplanet.Action.State;
    using Libplanet.Blockchain;
    using Libplanet.Blockchain.Policies;
    using Libplanet.Common;
    using Libplanet.Crypto;
    using Libplanet.Store;
    using Libplanet.Store.Trie;
    using Libplanet.Types.Assets;
    using Libplanet.Types.Blocks;
    using Libplanet.Types.Consensus;
    using Libplanet.Types.Evidence;
    using Libplanet.Types.Tx;
    using Nekoyume;
    using Nekoyume.Action;
    using Nekoyume.Action.Loader;
    using Nekoyume.Blockchain;
    using Nekoyume.Blockchain.Policy;
    using Nekoyume.Model;
    using Nekoyume.Model.State;
    using Nekoyume.Module;
    using Nekoyume.Module.ValidatorDelegation;
    using Nekoyume.ValidatorDelegation;
    using Xunit;

    /// <summary>
    /// Runs a validator consensus key rotation on a real <see cref="BlockChain"/> with
    /// <see cref="BlockPolicySource"/>: the old key proposes and commits up to the activation
    /// block F, and the new key proposes and commits from F + 1.
    /// </summary>
    public class ConsensusKeyRotationChainTest
    {
        private const long Activation = 4L;

        // 5 Mead per block: proposer 1% + 4% (0.25) and commission 10% of 4.75 (0.475).
        private static readonly FungibleAssetValue RewardPerBlock =
            FungibleAssetValue.Parse(Currencies.Mead, "0.725");

        private readonly PrivateKey _oldKey = new PrivateKey();
        private readonly PrivateKey _newKey = new PrivateKey();
        private readonly Address _recipient = new PrivateKey().Address;

        [Fact]
        public void Rotation_HandsOverToNewKey()
        {
            using var rotation = OverrideRotation();
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            var actionLoader = new NCActionLoader();
            var operatorAddress = _oldKey.Address;
            var power = Assert.Single(chain.GetNextWorldState()!.GetValidatorSet().Validators).Power;

            // Blocks 1 .. F - 2: the old key; nothing is rotated yet.
            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation - 1; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            // A transaction of the operator is still valid in the block F - 1.
            var operatorTx = MakeOperatorTransaction(chain, genesis);
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, operatorTx));
            var earlyStagePolicy = new NCStagePolicy(TimeSpan.FromHours(1), 100);
            Assert.True(earlyStagePolicy.Stage(chain, operatorTx));

            // Block F - 1.
            lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            var beforeActivation = chain.GetNextWorldState()!;
            Assert.False(beforeActivation.HasAnyValidatorKeyRotation());
            Assert.Equal(
                _oldKey.PublicKey,
                Assert.Single(beforeActivation.GetValidatorSet().Validators).PublicKey);

            // The block F: the rotation is not applied yet in the state the block is evaluated
            // on, so the operator's transaction is still valid there (a block validity rule
            // must not depend on the static table) ...
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, operatorTx));

            // ... but this node neither stages nor proposes it (a local rule from the table),
            // even if it was staged before.
            var otherTx = Transaction.Create(
                0, new PrivateKey(), genesis.Hash, Array.Empty<IValue>());
            var ncStagePolicy = new NCStagePolicy(TimeSpan.FromHours(1), 100);
            Assert.False(ncStagePolicy.Stage(chain, operatorTx));
            Assert.True(ncStagePolicy.Stage(chain, otherTx));
            Assert.DoesNotContain(earlyStagePolicy.Iterate(chain), tx => tx.Id.Equals(operatorTx.Id));
            Assert.False(chain.StageTransaction(operatorTx));

            // Block F: still proposed and committed by the old key; it executes the rotation.
            var blockF = chain.ProposeBlock(_oldKey, lastCommit);
            Assert.DoesNotContain(blockF.Transactions, tx => tx.Signer.Equals(operatorAddress));
            lastCommit = Commit(chain, blockF, _oldKey);
            var afterActivation = chain.GetNextWorldState()!;
            Assert.True(afterActivation.HasAnyValidatorKeyRotation());

            // From the block F + 1 the rotation record is in the state, so the operator's
            // transaction is invalid.
            Assert.IsType<TxPolicyViolationException>(
                BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, operatorTx));
            Assert.False(ncStagePolicy.Stage(chain, operatorTx));

            // Whatever the action is (not only the validator operator actions).
            var actions = new IValue[]
            {
                new Nekoyume.Action.Guild.ClaimUnbonded().PlainValue,
                new TransferAsset(
                    operatorAddress, new PrivateKey().Address, Currencies.Mead * 1).PlainValue,
            };
            foreach (var action in actions)
            {
                var tx = Transaction.Create(
                    chain.GetNextTxNonce(operatorAddress),
                    _oldKey,
                    genesis.Hash,
                    new[] { action });
                Assert.IsType<TxPolicyViolationException>(
                    BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, tx));
            }

            var validator = Assert.Single(afterActivation.GetValidatorSet().Validators);
            Assert.Equal(new Validator(_newKey.PublicKey, power), validator);
            var rotatedDelegatee = new ValidatorRepository(
                new World(afterActivation), new ActionContext()).GetDelegatee(operatorAddress);
            Assert.Equal(_newKey.PublicKey, rotatedDelegatee.PublicKey);
            Assert.Equal(Currencies.Mead * 0, afterActivation.GetBalance(operatorAddress, Currencies.Mead));
            Assert.True(afterActivation.GetBalance(_recipient, Currencies.Mead).Sign > 0);

            // Blocks F + 1 .. F + 3: proposed and committed by the new key.
            var recipientBalance = afterActivation.GetBalance(_recipient, Currencies.Mead);
            for (var i = 1; i <= 3; i++)
            {
                var block = chain.ProposeBlock(_newKey, lastCommit);
                Assert.Equal(_newKey.Address, block.Miner);
                Assert.DoesNotContain(block.Transactions, tx => tx.Signer.Equals(operatorAddress));
                lastCommit = Commit(chain, block, _newKey);

                var state = chain.GetNextWorldState()!;
                Assert.Equal(
                    new Validator(_newKey.PublicKey, power),
                    Assert.Single(state.GetValidatorSet().Validators));
                Assert.Equal(Currencies.Mead * 0, state.GetBalance(operatorAddress, Currencies.Mead));
                var balance = state.GetBalance(_recipient, Currencies.Mead);
                Assert.Equal(recipientBalance + RewardPerBlock, balance);
                recipientBalance = balance;

                var proposerInfo = new ProposerInfo(
                    state.GetAccountState(Addresses.ValidatorList).GetState(ProposerInfo.Address)!);
                Assert.Equal(_newKey.Address, proposerInfo.Proposer);
            }
        }

        [Fact]
        public void Resync_IsDeterministic()
        {
            using var rotation = OverrideRotation();
            var genesis = MakeGenesisBlock(_oldKey);

            // The first node builds blocks 1 .. F + 3, with the operator trying to sign a
            // transaction from the block F.  The node does not stage it.
            var blocks = new List<Block>();
            var commits = new List<BlockCommit>();
            Transaction operatorTx;
            HashDigest<System.Security.Cryptography.SHA256> firstTipState;
            using (var first = new TestChain(genesis))
            {
                var chain = first.Chain;
                BlockCommit? lastCommit = null;
                operatorTx = MakeOperatorTransaction(chain, genesis);
                for (var i = 1L; i <= Activation + 3; i++)
                {
                    if (i == Activation)
                    {
                        Assert.False(chain.StageTransaction(operatorTx));
                    }

                    var proposer = i <= Activation ? _oldKey : _newKey;
                    var block = chain.ProposeBlock(proposer, lastCommit);
                    Assert.DoesNotContain(block.Transactions, tx => tx.Id.Equals(operatorTx.Id));
                    lastCommit = Commit(chain, block, proposer);
                    blocks.Add(block);
                    commits.Add(lastCommit);
                }

                firstTipState = chain.GetNextWorldState()!.Trie.Hash;
            }

            // The second node syncs the same blocks.  The blocks F + 1 and F + 2 that include
            // the operator's transaction are rejected.
            using var second = new TestChain(genesis);
            var syncing = second.Chain;
            for (var i = 0; i < blocks.Count; i++)
            {
                var index = blocks[i].Index;
                if (index == Activation + 1 || index == Activation + 2)
                {
                    var forged = Forge(blocks[i], _newKey, operatorTx);
                    var forgedCommit = MakeCommit(syncing, forged, _newKey);
                    Assert.ThrowsAny<InvalidTxException>(() => syncing.Append(forged, forgedCommit));
                    Assert.Equal(index, syncing.Count);
                }

                syncing.Append(blocks[i], commits[i]);
                Assert.Equal(blocks[i].Hash, syncing.Tip.Hash);
            }

            var syncedState = syncing.GetNextWorldState()!;
            Assert.Equal(firstTipState, syncedState.Trie.Hash);
            Assert.True(syncedState.HasAnyValidatorKeyRotation());
            Assert.Equal(
                _newKey.PublicKey,
                Assert.Single(syncedState.GetValidatorSet().Validators).PublicKey);
        }

        [Fact]
        public void OperatorTxInActivationBlock_IsValid()
        {
            // A proposer without the local staging rule (e.g. an old image) put a transaction of
            // the operator in the block F.  The block was valid when it was made (the rotation
            // record is written by the block itself), so a node with the new policy accepts it,
            // and the transaction is executed after the rotation.
            using var rotation = OverrideRotation();
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            var operatorTx = MakeOperatorTransaction(chain, genesis);
            var honest = chain.ProposeBlock(_oldKey, lastCommit);
            var blockF = Forge(honest, _oldKey, operatorTx);
            lastCommit = Commit(chain, blockF, _oldKey);
            Assert.Contains(blockF.Transactions, tx => tx.Id.Equals(operatorTx.Id));

            var state = chain.GetNextWorldState()!;
            Assert.True(state.HasAnyValidatorKeyRotation());
            Assert.Equal(Currencies.Mead * 0, state.GetBalance(_oldKey.Address, Currencies.Mead));

            // The next one of the operator is invalid from the block F + 1.
            var nextTx = MakeOperatorTransaction(chain, genesis);
            Assert.IsType<TxPolicyViolationException>(
                BlockPolicySource.ValidateNextBlockTxRaw(chain, new NCActionLoader(), nextTx));
            var honestNext = chain.ProposeBlock(_newKey, lastCommit);
            var forgedNext = Forge(honestNext, _newKey, nextTx);
            Assert.ThrowsAny<InvalidTxException>(
                () => chain.Append(forgedNext, MakeCommit(chain, forgedNext, _newKey)));
            Commit(chain, honestNext, _newKey);
        }

        [Fact]
        public void RotationRecord_RejectsOperatorWithoutTable()
        {
            // A node whose table lacks the entry (e.g. a later release built without it) still
            // rejects the operator: the rule reads the rotation record in the state only.
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            BlockCommit? lastCommit = null;
            using (OverrideRotation())
            {
                for (var i = 1L; i <= Activation; i++)
                {
                    lastCommit = AppendBlock(chain, lastCommit, _oldKey);
                }
            }

            using var emptyTable = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            Assert.Empty(ConsensusKeyRotation.Entries);
            var operatorTx = MakeOperatorTransaction(chain, genesis);
            Assert.IsType<TxPolicyViolationException>(
                BlockPolicySource.ValidateNextBlockTxRaw(chain, new NCActionLoader(), operatorTx));
            Assert.True(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, _oldKey.Address));
            Assert.False(new NCStagePolicy(TimeSpan.FromHours(1), 100).Stage(chain, operatorTx));

            // The chain goes on with the new key.
            lastCommit = AppendBlock(chain, lastCommit, _newKey);
            Assert.True(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, _oldKey.Address));
        }

        [Fact]
        public void RotationFailure_KeepsOldKey()
        {
            // The new key is already a validator of the chain (both keys are in the genesis
            // validator set), so the rotation fails in every block of the window.  The failing
            // policy action is reverted and the chain keeps going with the old key.
            using var rotation = OverrideRotation();
            var genesis = MakeGenesisBlock(_oldKey, _newKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;

            BlockCommit? lastCommit = null;
            FungibleAssetValue? operatorMeadAtF = null;
            for (var i = 1L; i <= Activation + 2; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey, _newKey);
                if (i == Activation)
                {
                    operatorMeadAtF = chain.GetNextWorldState()!
                        .GetBalance(_oldKey.Address, Currencies.Mead);
                }
            }

            var state = chain.GetNextWorldState()!;
            Assert.False(state.HasAnyValidatorKeyRotation());
            var operatorDelegatee = new ValidatorRepository(new World(state), new ActionContext())
                .GetDelegatee(_oldKey.Address);
            Assert.Equal(_oldKey.PublicKey, operatorDelegatee.PublicKey);
            Assert.Equal(
                new HashSet<PublicKey> { _oldKey.PublicKey, _newKey.PublicKey },
                state.GetValidatorSet().Validators.Select(v => v.PublicKey).ToHashSet());
            Assert.Equal(Currencies.Mead * 0, state.GetBalance(_recipient, Currencies.Mead));
            Assert.True(operatorMeadAtF!.Value.Sign > 0);
            Assert.True(state.GetBalance(_oldKey.Address, Currencies.Mead) > operatorMeadAtF.Value);

            // The rotation has not been applied, so the operator's transaction is still valid
            // after F (no retroactive rejection), although this node does not stage it.
            var operatorTx = MakeOperatorTransaction(chain, genesis);
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(
                chain, new NCActionLoader(), operatorTx));
            Assert.False(new NCStagePolicy(TimeSpan.FromHours(1), 100).Stage(chain, operatorTx));
            var honest = chain.ProposeBlock(_oldKey, lastCommit);
            var forged = Forge(honest, _oldKey, operatorTx);
            chain.Append(forged, MakeCommit(chain, forged, _oldKey, _newKey));
            Assert.Equal(forged.Hash, chain.Tip.Hash);
        }

        [Fact]
        public void EmptyTable_KeepsOldKey()
        {
            // Independent of the built-in table of the branch.
            using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            Assert.Empty(ConsensusKeyRotation.Entries);
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;

            BlockCommit? lastCommit = null;
            for (var i = 1L; i <= Activation + 2; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            var state = chain.GetNextWorldState()!;
            Assert.False(state.HasAnyValidatorKeyRotation());
            Assert.Equal(
                _oldKey.PublicKey,
                Assert.Single(state.GetValidatorSet().Validators).PublicKey);
            Assert.True(state.GetBalance(_oldKey.Address, Currencies.Mead).Sign > 0);
            var operatorTx = MakeOperatorTransaction(chain, genesis);
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(
                chain, new NCActionLoader(), operatorTx));
        }

        [Fact]
        public void EntryOfAnotherPlanet_DoesNotRejectItsOperator()
        {
            // An entry of another planet: its operator is not a validator of this chain.
            var otherOperatorKey = new PrivateKey();
            using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    otherOperatorKey.Address, otherOperatorKey.PublicKey, new PrivateKey().PublicKey, _recipient, 1L),
            });
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            BlockCommit? lastCommit = null;
            for (var i = 1L; i <= 3; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            var tx = Transaction.Create(
                0, otherOperatorKey, genesis.Hash, Array.Empty<IValue>());
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(
                chain, new NCActionLoader(), tx));
            Assert.True(new NCStagePolicy(TimeSpan.FromHours(1), 100).Stage(chain, tx));
            Assert.False(chain.GetNextWorldState()!.HasAnyValidatorKeyRotation());
        }

        [Fact]
        public void Staging_FallsBackToTableWhenStateCannotBeRead()
        {
            // When the staging cannot read the next state (it does not hold the chain's lock),
            // it falls back to the table alone.  The block validation path is not affected.
            var otherOperatorKey = new PrivateKey();
            using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    _oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _recipient, Activation),
                new ConsensusKeyRotation.Entry(
                    otherOperatorKey.Address,
                    otherOperatorKey.PublicKey,
                    new PrivateKey().PublicKey,
                    _recipient,
                    Activation),
            });
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            var anyone = new PrivateKey().Address;
            ConsensusKeyRotationPolicy.NextStateCache Broken() =>
                new (() => throw new InvalidOperationException("state root is missing"));

            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation - 1; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            // Next block F - 1: nothing is scheduled yet.
            var cache = Broken();
            Assert.False(ConsensusKeyRotationPolicy.ShouldNotStage(chain, _oldKey.Address, cache));
            Assert.True(cache.Failed);

            // Next block F: the table schedules both operators.  Without the state the other
            // planet's operator cannot be told apart, so it is rejected too (staging only).
            lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            Assert.True(ConsensusKeyRotationPolicy.ShouldNotStage(chain, _oldKey.Address, Broken()));
            Assert.True(ConsensusKeyRotationPolicy.ShouldNotStage(
                chain, otherOperatorKey.Address, Broken()));
            Assert.False(ConsensusKeyRotationPolicy.ShouldNotStage(chain, anyone, Broken()));

            // With the state, only this chain's operator.
            Assert.True(ConsensusKeyRotationPolicy.ShouldNotStage(chain, _oldKey.Address));
            Assert.False(ConsensusKeyRotationPolicy.ShouldNotStage(chain, otherOperatorKey.Address));
        }

        [Fact]
        public void PluginEvaluator_MatchesChainAcrossActivation()
        {
            // The nodes evaluate blocks with the plugin (PluginActionEvaluator through PAEV),
            // not with the in-process evaluator of BlockPolicySource.  Both must give the same
            // state for the blocks F - 1, F (the rotation) and F + 1 (the new key's first).
            using var rotation = OverrideRotation();
            var genesis = MakeGenesisBlock(_oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            var plugin = new Lib9c.Plugin.PluginActionEvaluator(
                new PluginKeyValueStore(testChain.KeyValueStore));

            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation - 1; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            for (var i = Activation - 1; i <= Activation + 1; i++)
            {
                var proposer = i <= Activation ? _oldKey : _newKey;
                var block = chain.ProposeBlock(proposer, lastCommit);
                var baseState = chain.GetNextWorldState()!.Trie.Hash;
                var evaluations = plugin.Evaluate(
                    Lib9c.ActionEvaluatorCommonComponents.PreEvaluationBlockMarshaller
                        .Serialize(block),
                    baseState.ToByteArray());
                var pluginOutput = Lib9c.ActionEvaluatorCommonComponents.ActionEvaluationMarshaller
                    .Deserialize(evaluations.Last()).OutputState;

                lastCommit = Commit(chain, block, proposer);
                var chainOutput = chain.GetNextWorldState()!;
                Assert.Equal(chainOutput.Trie.Hash, pluginOutput);
                Assert.Equal(i >= Activation, chainOutput.HasAnyValidatorKeyRotation());
            }

            Assert.Equal(
                _newKey.PublicKey,
                Assert.Single(chain.GetNextWorldState()!.GetValidatorSet().Validators).PublicKey);
        }

        [Fact]
        public void BothRotations_AtTheSameHeight_OnChainAndPlugin()
        {
            // The consensus key and the patch operator rotate in the same block F on a real
            // chain with an admin policy: the new key signs from F + 1, the admin state is the
            // table's, the old operator is rejected from F + 1 (state record) and not staged from
            // F (table), the new operator's patch skips the admin check and an outsider's does
            // not.  The plugin evaluator gives the same states for F - 1 .. F + 1.
            var newOperatorKey = new PrivateKey();
            var admin = new PrivateKey().Address;
            using var rotation = OverrideRotation();
            using var operatorRotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    _oldKey.Address,
                    PatchTableSheet.Operator,
                    newOperatorKey.Address,
                    admin,
                    20_000_000L,
                    Activation),
            });
            var oldOperator = PatchTableSheet.Operator;
            var genesis = MakeGenesisBlock(
                new AdminState(new PrivateKey().Address, long.MaxValue), _oldKey);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;
            var plugin = new Lib9c.Plugin.PluginActionEvaluator(
                new PluginKeyValueStore(testChain.KeyValueStore));

            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation - 1; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey);
            }

            Assert.False(ConsensusKeyRotationPolicy.ShouldNotStage(chain, oldOperator));

            var outsider = new PrivateKey();
            for (var i = Activation - 1; i <= Activation + 1; i++)
            {
                if (i == Activation)
                {
                    // Next block F: still valid, but this node does not stage it.
                    Assert.False(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, oldOperator));
                    Assert.True(ConsensusKeyRotationPolicy.ShouldNotStage(chain, oldOperator));
                }

                if (i == Activation + 1)
                {
                    StagePatch(chain, genesis, newOperatorKey, "ByNewOperator", "ok");
                    StagePatch(chain, genesis, outsider, "ByOutsider", "no");
                }

                var proposer = i <= Activation ? _oldKey : _newKey;
                var block = chain.ProposeBlock(proposer, lastCommit);
                var baseState = chain.GetNextWorldState()!.Trie.Hash;
                var evaluations = plugin.Evaluate(
                    Lib9c.ActionEvaluatorCommonComponents.PreEvaluationBlockMarshaller
                        .Serialize(block),
                    baseState.ToByteArray());
                var pluginOutput = Lib9c.ActionEvaluatorCommonComponents.ActionEvaluationMarshaller
                    .Deserialize(evaluations.Last()).OutputState;
                lastCommit = Commit(chain, block, proposer);
                Assert.Equal(chain.GetNextWorldState()!.Trie.Hash, pluginOutput);
            }

            var state = chain.GetNextWorldState()!;
            Assert.Equal(_newKey.PublicKey, Assert.Single(state.GetValidatorSet().Validators).PublicKey);
            Assert.Equal(newOperatorKey.Address, state.GetPatchOperator());
            var adminState = new AdminState((Dictionary)new World(state).GetLegacyState(AdminState.Address)!);
            Assert.Equal(admin, adminState.AdminAddress);
            Assert.Equal(20_000_000L, adminState.ValidUntil);
            Assert.True(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, oldOperator));
            Assert.True(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, _oldKey.Address));
            Assert.False(ConsensusKeyRotationPolicy.IsRevokedSigner(chain, newOperatorKey.Address));
            Assert.Equal(
                "ok",
                new World(state).GetSheetCsv(Addresses.TableSheet.Derive("ByNewOperator")));
            Assert.Null(new World(state).GetLegacyState(Addresses.TableSheet.Derive("ByOutsider")));
        }

        [Fact]
        public void Rotation_AppliesInALaterBlockOfTheWindow()
        {
            // The block F is proposed by another validator, so neither rotation is applied
            // there (the chain is told by the miner); the next block proposed by the old key
            // applies both, and the new key signs after that.
            var other = new PrivateKey();
            var newOperator = new PrivateKey().Address;
            using var rotation = OverrideRotation();
            using var operatorRotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    _oldKey.Address,
                    PatchTableSheet.Operator,
                    newOperator,
                    new PrivateKey().Address,
                    20_000_000L,
                    Activation),
            });
            var genesis = MakeGenesisBlock(_oldKey, other);
            using var testChain = new TestChain(genesis);
            var chain = testChain.Chain;

            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation; i++)
            {
                lastCommit = AppendBlock(chain, lastCommit, _oldKey, other);
            }

            lastCommit = AppendBlock(chain, lastCommit, other, _oldKey);
            var afterF = chain.GetNextWorldState()!;
            Assert.False(afterF.HasAnyValidatorKeyRotation());
            Assert.Equal(PatchTableSheet.Operator, afterF.GetPatchOperator());

            lastCommit = AppendBlock(chain, lastCommit, _oldKey, other);
            var afterF1 = chain.GetNextWorldState()!;
            Assert.True(afterF1.HasAnyValidatorKeyRotation());
            Assert.Equal(newOperator, afterF1.GetPatchOperator());
            Assert.Contains(
                afterF1.GetValidatorSet().Validators,
                v => v.PublicKey.Equals(_newKey.PublicKey));
            Assert.DoesNotContain(
                afterF1.GetValidatorSet().Validators,
                v => v.PublicKey.Equals(_oldKey.PublicKey));

            AppendBlock(chain, lastCommit, _newKey, other);
            Assert.Equal(Activation + 2, chain.Tip.Index);
        }

        private static void StagePatch(
            BlockChain chain, Block genesis, PrivateKey signer, string tableName, string csv)
        {
            var patch = new PatchTableSheet { TableName = tableName, TableCsv = csv };
            var tx = Transaction.Create(
                chain.GetNextTxNonce(signer.Address),
                signer,
                genesis.Hash,
                new[] { patch.PlainValue });
            Assert.True(chain.StageTransaction(tx));
        }

        private static BlockCommit AppendBlock(
            BlockChain chain, BlockCommit? lastCommit, params PrivateKey[] signers)
        {
            var block = chain.ProposeBlock(signers[0], lastCommit);
            return Commit(chain, block, signers);
        }

        private static BlockCommit Commit(BlockChain chain, Block block, params PrivateKey[] signers)
        {
            var commit = MakeCommit(chain, block, signers);
            chain.Append(block, commit);
            return commit;
        }

        private static BlockCommit MakeCommit(
            BlockChain chain, Block block, params PrivateKey[] signers)
        {
            var validatorSet = chain.GetNextWorldState()!.GetValidatorSet();

            // Votes must be in the order of the validator set (by operator address).
            var votes = signers
                .OrderBy(signer => signer.Address)
                .Select(signer => new VoteMetadata(
                    block.Index,
                    0,
                    block.Hash,
                    DateTimeOffset.UtcNow,
                    signer.PublicKey,
                    validatorSet.GetValidator(signer.PublicKey).Power,
                    VoteFlag.PreCommit).Sign(signer))
                .ToImmutableArray();
            return new BlockCommit(block.Index, 0, block.Hash, votes);
        }

        /// <summary>
        /// Makes a block with the same content as <paramref name="honest"/> plus
        /// <paramref name="tx"/>, signed by <paramref name="proposer"/>.
        /// </summary>
        private static Block Forge(Block honest, PrivateKey proposer, Transaction tx)
        {
            var transactions = honest.Transactions.Append(tx).OrderBy(t => t.Id).ToList();
            var evidence = new List<EvidenceBase>();
            var content = new BlockContent(
                new BlockMetadata(
                    protocolVersion: honest.ProtocolVersion,
                    index: honest.Index,
                    timestamp: honest.Timestamp,
                    miner: proposer.Address,
                    publicKey: proposer.PublicKey,
                    previousHash: honest.PreviousHash,
                    txHash: BlockContent.DeriveTxHash(transactions),
                    lastCommit: honest.LastCommit,
                    evidenceHash: BlockContent.DeriveEvidenceHash(evidence)),
                transactions,
                evidence);
            return content.Propose().Sign(proposer, honest.StateRootHash);
        }

        private static Block MakeGenesisBlock(params PrivateKey[] validatorKeys)
            => MakeGenesisBlock(null, validatorKeys);

        private static Block MakeGenesisBlock(AdminState? adminState, params PrivateKey[] validatorKeys)
        {
            var nonce = new byte[] { 0x00, 0x01, 0x02, 0x03 };
            var (_, pendingActivation) = ActivationKey.Create(new PrivateKey(), nonce);
            return BlockHelper.ProposeGenesisBlock(
                new ValidatorSet(validatorKeys
                    .Select(key => new Validator(key.PublicKey, 10_000_000_000_000_000_000))
                    .ToList()),
                TableSheetsImporter.ImportSheets(),
                new GoldDistribution[0],
                new[] { pendingActivation },
                adminState: adminState,
                minerPrivateKey: validatorKeys[0],
                signerPrivateKey: validatorKeys[0]);
        }

        private IDisposable OverrideRotation()
            => ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    _oldKey.Address, _oldKey.PublicKey, _newKey.PublicKey, _recipient, Activation),
            });

        private Transaction MakeOperatorTransaction(BlockChain chain, Block genesis)
            => Transaction.Create(
                chain.GetNextTxNonce(_oldKey.Address),
                _oldKey,
                genesis.Hash,
                Array.Empty<IValue>());

        private sealed class PluginKeyValueStore : Lib9c.Plugin.Shared.IPluginKeyValueStore
        {
            private readonly IKeyValueStore _store;

            public PluginKeyValueStore(IKeyValueStore store)
            {
                _store = store;
            }

            public byte[] Get(in ImmutableArray<byte> key) => _store.Get(new KeyBytes(key));

            public void Set(in ImmutableArray<byte> key, byte[] value)
                => _store.Set(new KeyBytes(key), value);

            public void Set(IDictionary<ImmutableArray<byte>, byte[]> values)
                => _store.Set(values.ToDictionary(p => new KeyBytes(p.Key), p => p.Value));

            public void Delete(in ImmutableArray<byte> key) => _store.Delete(new KeyBytes(key));

            public void Delete(IEnumerable<ImmutableArray<byte>> keys)
                => _store.Delete(keys.Select(k => new KeyBytes(k)));

            public bool Exists(in ImmutableArray<byte> key) => _store.Exists(new KeyBytes(key));

            public IEnumerable<ImmutableArray<byte>> ListKeys()
                => _store.ListKeys().Select(k => k.ByteArray);

            public void Dispose()
            {
                // The test chain owns the store.
            }
        }

        private sealed class TestChain : IDisposable
        {
            private readonly MemoryStore _store = new MemoryStore();
            private readonly MemoryKeyValueStore _keyValueStore = new MemoryKeyValueStore();
            private readonly TrieStateStore _stateStore;

            public TestChain(Block genesis)
            {
                _stateStore = new TrieStateStore(_keyValueStore);
                var policy = new BlockPolicySource().GetPolicy(null!, null!, null!, null!);
                Chain = BlockChain.Create(
                    policy,
                    new NCStagePolicy(TimeSpan.FromHours(1), 100),
                    _store,
                    _stateStore,
                    genesis,
                    new ActionEvaluator(
                        policy.PolicyActionsRegistry, _stateStore, new NCActionLoader()));
            }

            public BlockChain Chain { get; }

            public IKeyValueStore KeyValueStore => _keyValueStore;

            public void Dispose()
            {
                _stateStore.Dispose();
                (_keyValueStore as IDisposable)?.Dispose();
                (_store as IDisposable)?.Dispose();
            }
        }
    }
}
