#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;

namespace Nekoyume.ValidatorDelegation
{
    /// <summary>
    /// The static table of validator consensus key rotations (hard fork).
    /// <para>
    /// Each <see cref="Entry"/> replaces the consensus public key of a validator whose key
    /// has been compromised (<see cref="Entry.OldPublicKey"/>) with a new one
    /// (<see cref="Entry.NewPublicKey"/>) at <see cref="Entry.ActivationHeight"/>.
    /// The validator keeps its operator address (<see cref="Entry.Operator"/>, which is the
    /// address of the old public key) and its whole delegation ledger, while every reward
    /// that used to be paid to the operator address is paid to
    /// <see cref="Entry.RewardRecipient"/> instead.
    /// </para>
    /// <para>
    /// The block <c>F = ActivationHeight</c> executes the rotation at the very beginning of
    /// the block (see <see cref="Action.ValidatorDelegation.RotateValidatorConsensusKey"/>),
    /// so the validator set for the block <c>F + 1</c> already contains the new key.
    /// </para>
    /// <para>
    /// Entries are distinguished by their old public key, so a single table can hold entries
    /// for every planet: an entry only takes effect on the chain whose validator has the old
    /// public key.
    /// </para>
    /// <para>
    /// When the table is empty, every code path behaves exactly as before.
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
        // e.g. Entry.FromHex("03...old", "02...new", "0x...reward recipient", 12345678L),
        //
        // WARNING:
        // - Never remove or edit an entry once it has been released.  Re-executing past blocks
        //   (resync, replay) with a different table produces a different state.
        // - The table is network specific.  The internal network and the mainnet share the old
        //   public keys, so an artifact built with the internal entries must never be deployed
        //   to the mainnet, and vice versa.  Build and release each network's artifact with its
        //   own table.
        private static readonly ImmutableArray<Entry> DefaultEntries =
            ImmutableArray<Entry>.Empty;

        private static readonly AsyncLocal<ImmutableArray<Entry>?> OverriddenEntries = new();

        /// <summary>
        /// The rotation entries in effect.
        /// </summary>
        public static IReadOnlyList<Entry> Entries => OverriddenEntries.Value ?? DefaultEntries;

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
        /// Checks the consistency of the given entries.
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <exception cref="ArgumentException">Thrown when the entries are not consistent.
        /// </exception>
        public static void Validate(IReadOnlyCollection<Entry> entries)
        {
            var publicKeys = new HashSet<PublicKey>();
            var addresses = new HashSet<Address>();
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

                // Every old and new public key must be distinct across all entries.
                if (!publicKeys.Add(entry.OldPublicKey) || !publicKeys.Add(entry.NewPublicKey))
                {
                    throw new ArgumentException(
                        "A public key is duplicated across entries: " +
                        $"{entry.OldPublicKey}, {entry.NewPublicKey}.");
                }

                // Every operator and new consensus address must be distinct across entries
                // so that the rotation state never has overlapping keys.
                if (!addresses.Add(entry.Operator) || !addresses.Add(entry.NewConsensusAddress))
                {
                    throw new ArgumentException(
                        "An operator or a new consensus address is duplicated: " +
                        $"{entry.Operator}, {entry.NewConsensusAddress}.");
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
        /// <param name="OldPublicKey">The compromised consensus public key.  Its address is the
        /// operator address of the validator.</param>
        /// <param name="NewPublicKey">The new consensus public key.</param>
        /// <param name="RewardRecipient">The address that receives every reward of the
        /// operator after the rotation.</param>
        /// <param name="ActivationHeight">The height of the block that executes the rotation.
        /// The new key signs from the next block.</param>
        public sealed record Entry(
            PublicKey OldPublicKey,
            PublicKey NewPublicKey,
            Address RewardRecipient,
            long ActivationHeight)
        {
            /// <summary>
            /// The operator address of the validator, which is kept after the rotation.
            /// </summary>
            public Address Operator => OldPublicKey.Address;

            /// <summary>
            /// The address of the new consensus public key.
            /// </summary>
            public Address NewConsensusAddress => NewPublicKey.Address;

            /// <summary>
            /// Creates an <see cref="Entry"/> from hexadecimal strings.
            /// </summary>
            /// <param name="oldPublicKeyHex">The compressed old public key in hex.</param>
            /// <param name="newPublicKeyHex">The compressed new public key in hex.</param>
            /// <param name="rewardRecipientHex">The reward recipient address in hex.</param>
            /// <param name="activationHeight">The activation height.</param>
            /// <returns>The created entry.</returns>
            public static Entry FromHex(
                string oldPublicKeyHex,
                string newPublicKeyHex,
                string rewardRecipientHex,
                long activationHeight)
                => new Entry(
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
