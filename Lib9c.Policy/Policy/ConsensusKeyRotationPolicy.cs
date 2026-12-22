#nullable enable
using System;
using Libplanet.Action.State;
using Libplanet.Blockchain;
using Libplanet.Crypto;
using Nekoyume.Action;
using Nekoyume.Module;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Serilog;

namespace Nekoyume.Blockchain.Policy
{
    /// <summary>
    /// The transaction rules of the validator consensus key rotation hard fork.
    /// </summary>
    public static class ConsensusKeyRotationPolicy
    {
        /// <summary>
        /// Returns <see langword="true"/> if a transaction signed by <paramref name="signer"/>
        /// is invalid in the next block of <paramref name="blockChain"/> (the block at
        /// <c>Tip.Index + 1</c>), i.e. the state that the next block is evaluated on already
        /// has a revoked rotation record of the signer: a rotated validator operator
        /// (<see cref="ConsensusKeyRotation"/>) or a replaced patch operator
        /// (<see cref="PatchOperatorRotation"/>).
        /// <para>
        /// This is a block validity rule (<see cref="BlockPolicySource"/>), so it must give the
        /// same answer on every node, including a node that re-validates old blocks:
        /// <list type="bullet">
        /// <item><description>It reads the state after the tip
        /// (<see cref="BlockChain.GetNextWorldState"/>), which is the state the next block is
        /// evaluated on (and, since the Sloth protocol, the state root hash in the next block's
        /// header).  It is determined by the blocks up to the tip only.  Libplanet sets it at
        /// the end of every <c>Append</c> and in the <see cref="BlockChain"/> constructor, and
        /// both <c>Append</c> and the consensus validation (<c>Context.IsValid</c>) hold the
        /// chain's upgradeable read lock, so it is always there when a block is validated.
        /// A node that does not have it cannot validate the next block anyway
        /// (<c>ValidateBlockStateRootHash</c> needs it).</description></item>
        /// <item><description>It depends on the rotation records written by the rotation
        /// actions when the rotation is actually applied (block <c>F</c>), not on the height in
        /// the table: the operator's transactions are invalid from the block <c>F + 1</c> and
        /// valid in every block up to <c>F</c>, and a rotation applied late (e.g. the plugin
        /// range starts after <c>F</c>) does not retroactively invalidate the blocks before it.
        /// Only the records the rotation can have written are honored: with the table, those of
        /// its addresses; without it (a later release), those in the summary that the rotation
        /// writes over at <c>F</c> (see <see cref="ConsensusKeyRotationModule"/> and
        /// <see cref="PatchOperatorModule"/>).  A record forged elsewhere before the protected
        /// range is ignored.</description></item>
        /// </list>
        /// </para>
        /// <para>
        /// The activation block <c>F</c> itself may include a transaction of the operator.  It
        /// is executed after the rotation (the rotation is the first begin-block action), so the
        /// validator operator actions throw and the NCG, Mead and guild gold of the operator
        /// have already been moved.  <see cref="ShouldNotStage"/> keeps the proposer from
        /// including it.
        /// </para>
        /// </summary>
        /// <param name="blockChain">The chain.</param>
        /// <param name="signer">The signer of the transaction.</param>
        /// <returns><see langword="true"/> if the signer is a revoked validator operator.
        /// </returns>
        public static bool IsRevokedSigner(BlockChain blockChain, Address signer)
            => GetStateForNextBlock(blockChain) is { } state
                && IsRevokedIn(state, signer);

        /// <summary>
        /// Returns <see langword="true"/> if a node should not stage or propose a transaction
        /// signed by <paramref name="signer"/>: either it is invalid
        /// (<see cref="IsRevokedSigner"/>) or the static table schedules the revocation of the
        /// signer at the next block or earlier
        /// (<see cref="ConsensusKeyRotation.IsScheduledRevokedSigner"/>).
        /// <para>
        /// This is a local rule (staging and proposing), not a block validity rule, so it may
        /// use the static table: it only keeps this node from proposing the operator's
        /// transaction in the activation block.
        /// </para>
        /// </summary>
        /// <param name="blockChain">The chain.</param>
        /// <param name="signer">The signer of the transaction.</param>
        /// <returns><see langword="true"/> if the transaction should not be staged or proposed.
        /// </returns>
        public static bool ShouldNotStage(BlockChain blockChain, Address signer)
            => ShouldNotStage(blockChain, signer, new NextStateCache(blockChain));

        /// <inheritdoc cref="ShouldNotStage(BlockChain, Address)"/>
        /// <param name="blockChain">The chain.</param>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="cache">The state of the next block, read at most once for many
        /// signers.</param>
        internal static bool ShouldNotStage(
            BlockChain blockChain, Address signer, NextStateCache cache)
        {
            if (blockChain.Count == 0)
            {
                return false;
            }

            long nextIndex = blockChain.Tip.Index + 1;
            if (cache.State is { } state)
            {
                return IsRevokedIn(state, signer)
                    || IsScheduled(() => ConsensusKeyRotation.IsScheduledRevokedSigner(
                        signer, nextIndex, () => state))
                    || IsScheduled(() => PatchOperatorRotation.IsScheduledRevokedSigner(
                        signer, nextIndex, blockChain.Tip.Miner, blockChain.Tip.LastCommit));
            }

            // The state could not be read (see NextStateCache): fall back to the table alone,
            // without checking that the operator is a validator of this chain.  This rejects at
            // least what the table schedules (possibly an operator of another planet too), and
            // only for staging; the block validation reads the state and fails on its own.
            return cache.Failed
                && (IsScheduled(() => ConsensusKeyRotation.IsScheduledOperator(signer, nextIndex))
                    || IsScheduled(
                        () => PatchOperatorRotation.IsScheduledOperator(signer, nextIndex)));
        }

        /// <summary>
        /// Whether <paramref name="signer"/> is revoked in <paramref name="state"/>: a rotated
        /// validator operator, or a replaced patch operator.  Both are records written by the
        /// rotation actions when they are applied, never removed.
        /// </summary>
        private static bool IsRevokedIn(IWorldState state, Address signer)
            => state.IsRevokedValidatorOperator(signer) || state.IsRevokedPatchOperator(signer);

        /// <summary>
        /// Evaluates a table rule.  A table that cannot be loaded (a type initialization
        /// failure, e.g. a malformed hex value) must not stop the staging of every transaction;
        /// it is reported at start-up by <c>BlockPolicySource.ReportRotationTableProblem</c>.
        /// </summary>
        private static bool IsScheduled(Func<bool> rule)
        {
            try
            {
                return rule();
            }
            catch (TypeInitializationException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the state the next block is evaluated on.  It falls back to the tip's state only
        /// when the next state is not set, which can only be seen by the callers that do not hold
        /// the chain's lock (staging, transaction fetching), never by block validation.  The
        /// rotation record is never removed once written, so the fallback (an older state) can
        /// only reject less, and the block validation stays the authority.
        /// </summary>
        private static IWorldState? GetStateForNextBlock(BlockChain blockChain)
        {
            if (blockChain.Count == 0)
            {
                return null;
            }

            return blockChain.GetNextWorldState() ?? blockChain.GetWorldState();
        }

        /// <summary>
        /// Reads the state the next block is evaluated on once, on first use.  Used only by the
        /// staging paths: an exception while reading the state (e.g. a state root missing from
        /// the store) is logged and remembered in <see cref="Failed"/> instead of thrown, so that
        /// the staging falls back to the table rule.
        /// </summary>
        internal sealed class NextStateCache
        {
            private readonly Func<IWorldState?> _read;
            private bool _done;
            private IWorldState? _state;

            public NextStateCache(BlockChain blockChain)
                : this(() => GetStateForNextBlock(blockChain))
            {
            }

            internal NextStateCache(Func<IWorldState?> read)
            {
                _read = read;
            }

            /// <summary>
            /// Whether reading the state threw.
            /// </summary>
            public bool Failed { get; private set; }

            public IWorldState? State
            {
                get
                {
                    if (!_done)
                    {
                        _done = true;
                        try
                        {
                            _state = _read();
                        }
                        catch (Exception e)
                        {
                            Failed = true;
                            Log.Warning(
                                e,
                                "[ConsensusKeyRotation] Could not read the next state for " +
                                "staging; using the rotation table alone.");
                        }
                    }

                    return _state;
                }
            }
        }
    }
}
