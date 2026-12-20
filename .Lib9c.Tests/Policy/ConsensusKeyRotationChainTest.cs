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
    using Libplanet.Crypto;
    using Libplanet.Store;
    using Libplanet.Store.Trie;
    using Libplanet.Types.Assets;
    using Libplanet.Types.Blocks;
    using Libplanet.Types.Consensus;
    using Libplanet.Types.Tx;
    using Nekoyume;
    using Nekoyume.Action;
    using Nekoyume.Action.Loader;
    using Nekoyume.Blockchain;
    using Nekoyume.Blockchain.Policy;
    using Nekoyume.Model;
    using Nekoyume.Model.State;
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
        private const long Activation = 3L;

        // 5 Mead per block: proposer 1% + 4% (0.25) and commission 10% of 4.75 (0.475).
        private static readonly FungibleAssetValue RewardPerBlock =
            FungibleAssetValue.Parse(Currencies.Mead, "0.725");

        private readonly PrivateKey _oldKey = new PrivateKey();
        private readonly PrivateKey _newKey = new PrivateKey();
        private readonly Address _recipient = new PrivateKey().Address;

        [Fact]
        public void Rotation_HandsOverToNewKey()
        {
            using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    _oldKey.PublicKey, _newKey.PublicKey, _recipient, Activation),
            });
            var policy = new BlockPolicySource().GetPolicy(null!, null!, null!, null!);
            var stagePolicy = new VolatileStagePolicy();
            var genesis = MakeGenesisBlock(_oldKey);
            using var store = new MemoryStore();
            using var keyValueStore = new MemoryKeyValueStore();
            using var stateStore = new TrieStateStore(keyValueStore);
            var chain = BlockChain.Create(
                policy,
                stagePolicy,
                store,
                stateStore,
                genesis,
                new ActionEvaluator(
                    policy.PolicyActionsRegistry, stateStore, new NCActionLoader()));
            var actionLoader = new NCActionLoader();
            var operatorAddress = _oldKey.Address;
            var power = Assert.Single(chain.GetNextWorldState()!.GetValidatorSet().Validators).Power;

            // Blocks 1 .. F - 1: the old key; nothing is rotated yet.
            BlockCommit? lastCommit = null;
            for (var i = 1L; i < Activation; i++)
            {
                lastCommit = AppendBlock(chain, _oldKey, lastCommit);
            }

            var beforeActivation = chain.GetNextWorldState()!;
            Assert.False(beforeActivation.HasAnyValidatorKeyRotation());
            Assert.Equal(
                _oldKey.PublicKey,
                Assert.Single(beforeActivation.GetValidatorSet().Validators).PublicKey);

            // A transaction of the operator is still valid in the block F.
            var operatorTx = MakeOperatorTransaction(chain, genesis);
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, operatorTx));
            Assert.True(new NCStagePolicy(TimeSpan.FromHours(1), 100).Stage(chain, operatorTx));

            // Block F: still proposed and committed by the old key; it executes the rotation.
            lastCommit = AppendBlock(chain, _oldKey, lastCommit);
            var afterActivation = chain.GetNextWorldState()!;
            Assert.True(afterActivation.HasAnyValidatorKeyRotation());
            var validator = Assert.Single(afterActivation.GetValidatorSet().Validators);
            Assert.Equal(new Validator(_newKey.PublicKey, power), validator);
            var rotatedDelegatee = new ValidatorRepository(
                new World(afterActivation), new ActionContext()).GetDelegatee(operatorAddress);
            Assert.Equal(_newKey.PublicKey, rotatedDelegatee.PublicKey);
            Assert.Equal(Currencies.Mead * 0, afterActivation.GetBalance(operatorAddress, Currencies.Mead));
            Assert.True(afterActivation.GetBalance(_recipient, Currencies.Mead).Sign > 0);

            // From F + 1, the operator's transactions are rejected and not staged.
            Assert.IsType<TxPolicyViolationException>(
                BlockPolicySource.ValidateNextBlockTxRaw(chain, actionLoader, operatorTx));
            var otherKey = new PrivateKey();
            var otherTx = Transaction.Create(
                0, otherKey, genesis.Hash, Array.Empty<IValue>());
            var ncStagePolicy = new NCStagePolicy(TimeSpan.FromHours(1), 100);
            Assert.False(ncStagePolicy.Stage(chain, operatorTx));
            Assert.True(ncStagePolicy.Stage(chain, otherTx));

            // Even if staged, the proposer ignores it.
            chain.StageTransaction(operatorTx);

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
        public void EmptyTable_KeepsOldKey()
        {
            Assert.Empty(ConsensusKeyRotation.Entries);
            var policy = new BlockPolicySource().GetPolicy(null!, null!, null!, null!);
            var genesis = MakeGenesisBlock(_oldKey);
            using var store = new MemoryStore();
            using var keyValueStore = new MemoryKeyValueStore();
            using var stateStore = new TrieStateStore(keyValueStore);
            var chain = BlockChain.Create(
                policy,
                new VolatileStagePolicy(),
                store,
                stateStore,
                genesis,
                new ActionEvaluator(
                    policy.PolicyActionsRegistry, stateStore, new NCActionLoader()));

            BlockCommit? lastCommit = null;
            for (var i = 1L; i <= Activation + 2; i++)
            {
                lastCommit = AppendBlock(chain, _oldKey, lastCommit);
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
                    otherOperatorKey.PublicKey, new PrivateKey().PublicKey, _recipient, 1L),
            });
            var policy = new BlockPolicySource().GetPolicy(null!, null!, null!, null!);
            var genesis = MakeGenesisBlock(_oldKey);
            using var store = new MemoryStore();
            using var keyValueStore = new MemoryKeyValueStore();
            using var stateStore = new TrieStateStore(keyValueStore);
            var chain = BlockChain.Create(
                policy,
                new VolatileStagePolicy(),
                store,
                stateStore,
                genesis,
                new ActionEvaluator(
                    policy.PolicyActionsRegistry, stateStore, new NCActionLoader()));
            BlockCommit? lastCommit = null;
            for (var i = 1L; i <= 3; i++)
            {
                lastCommit = AppendBlock(chain, _oldKey, lastCommit);
            }

            var tx = Transaction.Create(
                0, otherOperatorKey, genesis.Hash, Array.Empty<IValue>());
            Assert.Null(BlockPolicySource.ValidateNextBlockTxRaw(
                chain, new NCActionLoader(), tx));
            Assert.True(new NCStagePolicy(TimeSpan.FromHours(1), 100).Stage(chain, tx));
            Assert.False(chain.GetNextWorldState()!.HasAnyValidatorKeyRotation());
        }

        private static BlockCommit AppendBlock(
            BlockChain chain, PrivateKey proposer, BlockCommit? lastCommit)
        {
            var block = chain.ProposeBlock(proposer, lastCommit);
            return Commit(chain, block, proposer);
        }

        private static BlockCommit Commit(BlockChain chain, Block block, PrivateKey signer)
        {
            var validatorSet = chain.GetNextWorldState()!.GetValidatorSet();
            var vote = new VoteMetadata(
                block.Index,
                0,
                block.Hash,
                DateTimeOffset.UtcNow,
                signer.PublicKey,
                validatorSet.GetValidator(signer.PublicKey).Power,
                VoteFlag.PreCommit).Sign(signer);
            var commit = new BlockCommit(
                block.Index, 0, block.Hash, ImmutableArray.Create(vote));
            chain.Append(block, commit);
            return commit;
        }

        private static Block MakeGenesisBlock(PrivateKey validatorKey)
        {
            var nonce = new byte[] { 0x00, 0x01, 0x02, 0x03 };
            var (_, pendingActivation) = ActivationKey.Create(new PrivateKey(), nonce);
            return BlockHelper.ProposeGenesisBlock(
                new ValidatorSet(new List<Validator>
                {
                    new (validatorKey.PublicKey, 10_000_000_000_000_000_000),
                }),
                TableSheetsImporter.ImportSheets(),
                new GoldDistribution[0],
                new[] { pendingActivation },
                minerPrivateKey: validatorKey,
                signerPrivateKey: validatorKey);
        }

        private Transaction MakeOperatorTransaction(BlockChain chain, Block genesis)
            => Transaction.Create(
                chain.GetNextTxNonce(_oldKey.Address),
                _oldKey,
                genesis.Hash,
                Array.Empty<IValue>());
    }
}
