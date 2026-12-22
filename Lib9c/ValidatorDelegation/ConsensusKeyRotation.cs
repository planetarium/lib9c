#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Libplanet.Types.Blocks;
using Libplanet.Types.Consensus;

namespace Nekoyume.ValidatorDelegation
{
    /// <summary>
    /// The static table of validator consensus key rotations (hard fork).
    /// <para>
    /// Each <see cref="Entry"/> replaces the consensus public key of a validator whose key
    /// has been compromised (<see cref="Entry.OldPublicKey"/>) with a new one
    /// (<see cref="Entry.NewPublicKey"/>) at <see cref="Entry.ActivationHeight"/>.
    /// The validator keeps its operator address (<see cref="Entry.Operator"/>) and its whole
    /// delegation ledger, while every reward that used to be paid to the operator address is
    /// paid to <see cref="Entry.RewardRecipient"/> instead.
    /// </para>
    /// <para>
    /// The operator address is an explicit field of an entry.  For the first rotation of a
    /// validator it is the address of the old public key, but a later rotation of the same
    /// validator replaces a key whose address is not the operator address, so the operator
    /// cannot be derived from the old public key.
    /// </para>
    /// <para>
    /// The block <c>F = ActivationHeight</c> executes the rotation at the very beginning of
    /// the block (see <see cref="Action.ValidatorDelegation.RotateValidatorConsensusKey"/>),
    /// so the validator set for the block <c>F + 1</c> already contains the new key.
    /// </para>
    /// <para>
    /// An entry only takes effect in a block of its chain (<see cref="IsBlockOfEntry"/>): a
    /// block mined by its old or new consensus address, or whose last commit is signed by its
    /// old or new consensus key.  The rotation itself also needs the activation window, so an
    /// entry of another planet (its height is millions of blocks away) never rotates here.
    /// The validator set filter (<see cref="GetAllowedConsensusKeys"/>) has no window,
    /// though: if the previous block's set has a key of another planet's entry (a set forged
    /// before the protected range), that entry matches by the last commit and its key is
    /// allowed too.  This is closed by operation, not by the code: before the plugin range
    /// the set must be exactly this chain's old key, and right after it exactly the new key.
    /// Within the window the final state is written over whatever the state has, in every
    /// block of the chain: a leaked key that can write state before the rotation must not be
    /// able to make it skip or fail.
    /// </para>
    /// <para>
    /// With an empty table and no rotation summary in the state, the rotation code paths
    /// behave exactly as before, except one rule that applies whatever the table is, from the
    /// plugin range that ships this code: the state patch actions cannot write the protected
    /// accounts (<see cref="Nekoyume.Module.PatchOperatorModule.ThrowIfProtectedStateTarget"/>).
    /// While the table is not empty, or the summary is written (<see cref="IsInEffect"/>),
    /// <c>PromoteValidator</c> and <c>ValidatorSetOperate</c> are refused and the validator set
    /// is filtered to the table's (or the summary's) key.
    /// </para>
    /// <para>
    /// A later table must keep every earlier entry and only add new ones (Validate refuses a
    /// later rotation whose first rotation is missing): with the table the rules recognize
    /// the table's addresses only, and without it the summary's single latest entry.
    /// </para>
    /// </summary>
    public static class ConsensusKeyRotation
    {
        /// <summary>
        /// The number of blocks after <see cref="Entry.ActivationHeight"/> during which the
        /// rotation may still be applied (retried).  Outside
        /// [<c>ActivationHeight</c>, <c>ActivationHeight + ActivationWindow</c>] an entry does
        /// nothing, so an entry that reaches a network whose height is already far beyond the
        /// activation height does not fire there.
        /// </summary>
        public const long ActivationWindow = 3600L;

        // NOTE: Put the actual rotation entries here (compressed public keys in hex).
        // e.g. Entry.FromHex(
        //          "0x...operator", "03...old", "02...new", "0x...reward recipient", 12345678L),
        //
        // When this table changes, update the pinned copy in
        // .Lib9c.Tests/ValidatorDelegation/ConsensusKeyRotationTableTest.cs in the same commit,
        // and check the table of the built artifact with
        // .Lib9c.Tests/Tools/dump-rotation-table.sh before releasing it.
        //
        // WARNING:
        // - Never remove or edit an entry once it has been released.  Re-executing past blocks
        //   (resync, replay) with a different table produces a different state.  Also, with the
        //   table the rotation records are honored only for its addresses: a build that drops
        //   an entry while keeping others stops rejecting that operator, stops resolving its
        //   new key's votes and stops filtering the validator set to its key.  A build with an
        //   empty table falls back to the rotation summary written at F (operators, new keys,
        //   recipients), which keeps these rules.
        // - The table is network specific.  The internal network and the mainnet share the old
        //   public keys, so an artifact built with the internal entries must never be deployed
        //   to the mainnet, and vice versa.  Build and release each network's artifact with its
        //   own table.
        // MAINNET (2026-12 validator consensus key rotation).  Never deploy to the internal
        // network.  Values are public only (key ceremony record, 2026-12-21).
        private static readonly ImmutableArray<Entry> DefaultEntries = ImmutableArray.Create(
            // Odin
            Entry.FromHex(
                "0x8E1b572db70aB80bb02783A0D2c594A0edE6db28",
                "03a0f95711564d10c60ba1889d068c26cb8e5fcd5211d5aeb8810e133d629aa306",
                "020742b8dcaf67ebd14ce65540c9977d02fe7a93619d603256f60a88a891314f16",
                "0x6A4Ce881CCBE8DC00d292fDfB489fc5bFCc44Cb8",
                20725287L),
            // Heimdall
            Entry.FromHex(
                "0x088d96AF8e90b8B2040AeF7B3BF7d375C9E421f7",
                "03e3121bba80e0e9599c75d59c911bb3f9dfe90d3fe7193db1085a0b0d95d0ed7e",
                "0322376c56653c2b5fbd65c77ae3e204fac0518ad7daebfc4c1e9e3c6757e19f33",
                "0x0AeFf2a54aB390f86397F132f9Ce4e3639e94897",
                12215110L));

        private static readonly AsyncLocal<ImmutableArray<Entry>?> OverriddenEntries = new();

        /// <summary>
        /// The rotation entries in effect.
        /// </summary>
        public static IReadOnlyList<Entry> Entries => OverriddenEntries.Value ?? DefaultEntries;

        /// <summary>
        /// The built-in table, regardless of <see cref="OverrideEntriesForTesting"/>.
        /// <b>For tests only</b>: the pinned table test compares it with a fixed copy.
        /// </summary>
        internal static IReadOnlyList<Entry> DefaultTable => DefaultEntries;

        /// <summary>
        /// Overrides <see cref="Entries"/> in the current asynchronous control flow.
        /// <b>For tests only</b> (exposed to the test assembly through
        /// <c>InternalsVisibleTo</c>).  Dispose the returned object to restore the previous
        /// entries.
        /// </summary>
        /// <param name="entries">The entries to use.</param>
        /// <returns>An object that restores the previous entries when disposed.</returns>
        internal static IDisposable OverrideEntriesForTesting(IEnumerable<Entry> entries)
        {
            var array = entries.ToImmutableArray();
            Validate(array);
            var previous = OverriddenEntries.Value;
            OverriddenEntries.Value = array;
            return new Restorer(previous);
        }

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="blockIndex"/> is within the
        /// activation window of <paramref name="entry"/>.
        /// </summary>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="blockIndex">The block index.</param>
        /// <returns><see langword="true"/> if the rotation may be applied at the block.
        /// </returns>
        public static bool IsInActivationWindow(Entry entry, long blockIndex)
            => blockIndex >= entry.ActivationHeight
                && blockIndex - entry.ActivationHeight <= ActivationWindow;

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="miner"/> is the entry's old
        /// consensus address (the proposer up to the rotation) or new one (after it).
        /// <para>
        /// The miner alone does not tell the chain of a block: <c>BlockChain.Append</c> checks
        /// the voting power of a block's commit but not whether its proposer is in the validator
        /// set, so the old key can commit a block whose miner is any key.  Use
        /// <see cref="IsBlockOfEntry"/>, which also reads the block's last commit.
        /// </para>
        /// </summary>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="miner">The miner of the block.</param>
        /// <returns><see langword="true"/> if the miner is a consensus address of the entry.
        /// </returns>
        public static bool IsMinerOfEntry(Entry entry, Address miner)
            => miner.Equals(entry.OldPublicKey.Address) || miner.Equals(entry.NewConsensusAddress);

        /// <summary>
        /// Returns <see langword="true"/> if a block belongs to the chain of
        /// <paramref name="entry"/>: its miner is the entry's old or new consensus address
        /// (<see cref="IsMinerOfEntry"/>), or one of the signers of its last commit
        /// (<see cref="GetLastCommitSigners"/>) is the entry's old or new public key.
        /// <para>
        /// The last commit is what identifies the chain against a leaked old key: libplanet
        /// verifies a block's last commit against the validator set of the previous block, so
        /// on a chain whose set is the entry's key, every block after the first carries a last
        /// commit signed by that key whoever its miner is.  Neither a state-writing key nor a
        /// proposer outside the set can forge it.
        /// </para>
        /// </summary>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="miner">The miner of the block.</param>
        /// <param name="lastCommit">The last commit of the block, if any.</param>
        /// <returns><see langword="true"/> if the block belongs to the entry's chain.</returns>
        public static bool IsBlockOfEntry(Entry entry, Address miner, BlockCommit? lastCommit)
            => IsMinerOfEntry(entry, miner)
                || GetLastCommitSigners(lastCommit).Any(key =>
                    key.Equals(entry.OldPublicKey) || key.Equals(entry.NewPublicKey));

        /// <summary>
        /// The consensus public keys that signed <paramref name="lastCommit"/>: the validators
        /// of its pre-commit votes.  A vote of another flag (a validator that did not answer)
        /// is not a signature.  Empty if there is no last commit (the genesis block and the
        /// block after it, or a PoW block).
        /// </summary>
        /// <param name="lastCommit">The last commit of a block, if any.</param>
        /// <returns>The signers' consensus public keys.</returns>
        public static IEnumerable<PublicKey> GetLastCommitSigners(BlockCommit? lastCommit)
            => lastCommit is null
                ? Enumerable.Empty<PublicKey>()
                : lastCommit.Votes
                    .Where(vote => vote.Flag == VoteFlag.PreCommit)
                    .Select(vote => vote.ValidatorPublicKey);

        /// <summary>
        /// Returns <see langword="true"/> if the hard fork's validator rules are in effect on
        /// the chain of <paramref name="state"/>: the table is not empty, or (a later release
        /// without the table) the rotation summary is written.  Then no validator can be added
        /// (<c>PromoteValidator</c>, <c>ValidatorSetOperate</c>) and the set is filtered.
        /// </summary>
        /// <param name="state">The state.</param>
        /// <returns><see langword="true"/> if the rules are in effect.</returns>
        public static bool IsInEffect(IWorldState state)
            => Entries.Count > 0
                || Nekoyume.Module.ValidatorDelegation.ConsensusKeyRotationModule
                    .GetSummary(state).Count > 0;

        /// <summary>
        /// The consensus keys that may be in the validator set of the block after
        /// <paramref name="blockIndex"/> (written by <c>UpdateValidators</c> at its end), or
        /// <see langword="null"/> not to filter.
        /// <list type="bullet">
        /// <item><description>With the table: for each operator with an entry of this chain
        /// (<see cref="IsBlockOfEntry"/>: the block's miner or a signer of its last commit),
        /// the old key of its first entry before that entry's height, and
        /// the new key of its latest entry from that height.</description></item>
        /// <item><description>Without the table (a later release): the new key of the summary's
        /// single element written by the rotation, if any.</description></item>
        /// </list>
        /// The mainnet planets have one validator each, so this keeps a validator planted or
        /// hidden by a leaked state-writing key out of the set for good.
        /// </summary>
        /// <param name="state">The state the block is evaluated on.</param>
        /// <param name="miner">The miner of the block.</param>
        /// <param name="lastCommit">The last commit of the block, if any.</param>
        /// <param name="blockIndex">The block index.</param>
        /// <returns>The allowed keys, or <see langword="null"/>.</returns>
        public static ISet<PublicKey>? GetAllowedConsensusKeys(
            IWorldState state, Address miner, BlockCommit? lastCommit, long blockIndex)
        {
            var entries = Entries;
            if (entries.Count == 0)
            {
                var summary = Nekoyume.Module.ValidatorDelegation.ConsensusKeyRotationModule
                    .GetSummary(state);
                return summary.Count > 0
                    ? summary.Select(e => e.NewPublicKey).ToHashSet()
                    : null;
            }

            var operators = entries
                .Where(e => IsBlockOfEntry(e, miner, lastCommit))
                .Select(e => e.Operator)
                .ToHashSet();
            if (operators.Count == 0)
            {
                return null;
            }

            var allowed = new HashSet<PublicKey>();
            foreach (var op in operators)
            {
                var chain = entries
                    .Where(e => e.Operator.Equals(op))
                    .OrderBy(e => e.ActivationHeight)
                    .ToList();
                var latest = chain.LastOrDefault(e => e.ActivationHeight <= blockIndex);
                allowed.Add(latest is null ? chain[0].OldPublicKey : latest.NewPublicKey);
            }

            return allowed;
        }

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="signer"/> is the operator of an
        /// entry whose activation height is <paramref name="blockIndex"/> or lower, and the
        /// operator is a validator of this chain (its delegatee in
        /// <paramref name="state"/> has the old or the new public key of the entry).
        /// <para>
        /// <b>This is not a block validity rule.</b>  It only decides what a node stages and
        /// proposes (<c>NCStagePolicy</c>), so that the proposer of the activation block itself
        /// does not include a transaction of the operator.  Block validity uses the rotation
        /// record in the state instead (see <c>ConsensusKeyRotationPolicy</c>), because the
        /// static table does not tell whether the rotation has actually been applied: a node
        /// with this table must not reject a block that was valid when it was made.
        /// </para>
        /// </summary>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="blockIndex">The index of the block that would include the
        /// transaction.</param>
        /// <param name="state">A recent state of the chain.  It is read only when the signer
        /// and the height match an entry.</param>
        /// <returns><see langword="true"/> if the node should not stage or propose a transaction
        /// of the signer.</returns>
        public static bool IsScheduledRevokedSigner(
            Address signer, long blockIndex, Func<IWorldState> state)
        {
            IWorldState? worldState = null;
            foreach (var entry in Entries)
            {
                if (blockIndex < entry.ActivationHeight || !entry.Operator.Equals(signer))
                {
                    continue;
                }

                worldState ??= state();
                if (IsValidatorOfThisChain(worldState, entry))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="signer"/> is the operator of an
        /// entry whose activation height is <paramref name="blockIndex"/> or lower, without
        /// checking the state.  A fallback of the staging rule when the state cannot be read;
        /// <b>not a block validity rule</b>.
        /// </summary>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="blockIndex">The index of the block that would include the
        /// transaction.</param>
        /// <returns><see langword="true"/> if the table schedules the signer's revocation.
        /// </returns>
        public static bool IsScheduledOperator(Address signer, long blockIndex)
            => Entries.Any(entry =>
                blockIndex >= entry.ActivationHeight && entry.Operator.Equals(signer));

        /// <summary>
        /// Checks the built-in table without throwing, so that a node can report a broken table
        /// loudly at start-up (see <c>BlockPolicySource</c>) instead of failing on it.
        /// <para>
        /// The table is not validated in the type initializer on purpose: a type initialization
        /// failure would make every use of this class throw (the rotation action in every
        /// block, the staging of every transaction), turning a wrong table into a stopped node.
        /// A wrong entry does nothing at worst (its keys never mine or sign), and the release
        /// checks (<c>ConsensusKeyRotationTableTest</c>, <c>dump-rotation-table.sh --expect</c>)
        /// are where a wrong table must be caught.
        /// </para>
        /// </summary>
        /// <returns>The problem of the built-in table, or <see langword="null"/> if it is
        /// consistent.</returns>
        public static string? CheckDefaultTable() => Check(DefaultEntries);

        /// <summary>
        /// Checks the given entries without throwing.
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <returns>The problem, or <see langword="null"/> if the entries are consistent.
        /// </returns>
        public static string? Check(IReadOnlyCollection<Entry> entries)
        {
            try
            {
                Validate(entries);
                return null;
            }
            catch (ArgumentException e)
            {
                return e.Message;
            }
        }

        /// <summary>
        /// Checks the consistency of the given entries.
        /// <para>
        /// The entries of one operator form a chain ordered by the activation height: each
        /// later entry starts from the new public key of the previous one, and the activation
        /// windows do not overlap.  The first entry replaces the key of the operator address.  Every public key of every chain is distinct, every operator
        /// and new consensus address is distinct, and a reward recipient is none of them.
        /// </para>
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <exception cref="ArgumentException">Thrown when the entries are not consistent.
        /// </exception>
        public static void Validate(IReadOnlyCollection<Entry> entries)
        {
            foreach (var entry in entries)
            {
                if (entry.OldPublicKey.Equals(entry.NewPublicKey))
                {
                    throw new ArgumentException(
                        $"The old and new public keys are the same: {entry.OldPublicKey}.");
                }

                if (entry.ActivationHeight <= 0)
                {
                    throw new ArgumentException(
                        $"The activation height must be positive: {entry.ActivationHeight}.");
                }
            }

            var publicKeys = new HashSet<PublicKey>();
            var addresses = new HashSet<Address>();
            var chains = entries
                .GroupBy(entry => entry.Operator)
                .Select(group => group.OrderBy(entry => entry.ActivationHeight).ToList());
            foreach (var chain in chains)
            {
                if (!addresses.Add(chain[0].Operator))
                {
                    throw new ArgumentException(
                        $"An operator address is duplicated: {chain[0].Operator}.");
                }

                // The first rotation of a validator replaces the key whose address is the
                // operator address (a validator is promoted with its operator key).  A typo in
                // either value would otherwise make the entry silently not apply at F, and the
                // chain would stop at F + 1 when only the new key signs.
                if (!chain[0].Operator.Equals(chain[0].OldPublicKey.Address))
                {
                    throw new ArgumentException(
                        $"The first rotation of the operator {chain[0].Operator} must replace " +
                        $"the key of the operator address, not {chain[0].OldPublicKey}.");
                }

                if (!publicKeys.Add(chain[0].OldPublicKey))
                {
                    throw new ArgumentException(
                        $"A public key is duplicated across entries: {chain[0].OldPublicKey}.");
                }

                for (var i = 0; i < chain.Count; i++)
                {
                    var entry = chain[i];
                    if (i > 0)
                    {
                        var previous = chain[i - 1];
                        if (!entry.OldPublicKey.Equals(previous.NewPublicKey))
                        {
                            throw new ArgumentException(
                                $"A later rotation of the operator {entry.Operator} must start " +
                                $"from the previous new public key {previous.NewPublicKey}.");
                        }

                        // Disjoint windows, so that a rotation and the next one of the same
                        // operator never run in the same block.
                        if (entry.ActivationHeight - previous.ActivationHeight <= ActivationWindow)
                        {
                            throw new ArgumentException(
                                $"The rotations of the operator {entry.Operator} must be more " +
                                $"than {ActivationWindow} blocks apart.");
                        }
                    }

                    if (!publicKeys.Add(entry.NewPublicKey))
                    {
                        throw new ArgumentException(
                            "A public key is duplicated across entries: " +
                            $"{entry.NewPublicKey}.");
                    }

                    // Every operator and new consensus address must be distinct so that the
                    // rotation state never has overlapping keys.
                    if (!addresses.Add(entry.NewConsensusAddress))
                    {
                        throw new ArgumentException(
                            "An operator or a new consensus address is duplicated: " +
                            $"{entry.NewConsensusAddress}.");
                    }
                }
            }

            // A reward recipient must not be the operator or the new consensus address of any
            // entry.
            foreach (var entry in entries)
            {
                if (addresses.Contains(entry.RewardRecipient))
                {
                    throw new ArgumentException(
                        "The reward recipient must differ from every operator and new " +
                        $"consensus address: {entry.RewardRecipient}.");
                }
            }
        }

        /// <summary>
        /// An entry of the rotation table.
        /// </summary>
        /// <param name="Operator">The operator address of the validator, which is kept after
        /// the rotation.  For the first rotation of a validator it is the address of
        /// <paramref name="OldPublicKey"/>; for a later rotation it is not.</param>
        /// <param name="OldPublicKey">The consensus public key to replace (the compromised
        /// one).  The rotation only happens if the operator's delegatee has this key.</param>
        /// <param name="NewPublicKey">The new consensus public key.</param>
        /// <param name="RewardRecipient">The address that receives every reward of the
        /// operator after the rotation.</param>
        /// <param name="ActivationHeight">The height of the block that executes the rotation.
        /// The new key signs from the next block.</param>
        public sealed record Entry(
            Address Operator,
            PublicKey OldPublicKey,
            PublicKey NewPublicKey,
            Address RewardRecipient,
            long ActivationHeight)
        {
            /// <summary>
            /// The address of the new consensus public key.
            /// </summary>
            public Address NewConsensusAddress => NewPublicKey.Address;

            /// <summary>
            /// Creates an <see cref="Entry"/> from hexadecimal strings.
            /// </summary>
            /// <param name="operatorHex">The operator address in hex.</param>
            /// <param name="oldPublicKeyHex">The compressed old public key in hex.</param>
            /// <param name="newPublicKeyHex">The compressed new public key in hex.</param>
            /// <param name="rewardRecipientHex">The reward recipient address in hex.</param>
            /// <param name="activationHeight">The activation height.</param>
            /// <returns>The created entry.</returns>
            public static Entry FromHex(
                string operatorHex,
                string oldPublicKeyHex,
                string newPublicKeyHex,
                string rewardRecipientHex,
                long activationHeight)
                => new Entry(
                    new Address(operatorHex),
                    PublicKey.FromHex(oldPublicKeyHex),
                    PublicKey.FromHex(newPublicKeyHex),
                    new Address(rewardRecipientHex),
                    activationHeight);
        }

        private static bool IsValidatorOfThisChain(IWorldState state, Entry entry)
        {
            // The first element of a serialized ValidatorDelegatee is its compressed public key.
            if (state.GetAccountState(Addresses.ValidatorDelegatee).GetState(entry.Operator)
                    is not List { Count: > 0 } list
                || list[0] is not Binary binary)
            {
                return false;
            }

            var publicKey = new PublicKey(binary.ByteArray);
            return publicKey.Equals(entry.OldPublicKey) || publicKey.Equals(entry.NewPublicKey);
        }

        private sealed class Restorer : IDisposable
        {
            private readonly ImmutableArray<Entry>? _previous;
            private bool _disposed;

            public Restorer(ImmutableArray<Entry>? previous)
            {
                _previous = previous;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                OverriddenEntries.Value = _previous;
                _disposed = true;
            }
        }
    }
}
