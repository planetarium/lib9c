#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Libplanet.Action.State;
using Libplanet.Crypto;

namespace Nekoyume.Action
{
    /// <summary>
    /// The static table of patch operator rotations (hard fork).
    /// <para>
    /// The patch operator is the address whose transactions skip the admin permission check of
    /// <see cref="PatchTableSheet"/>, <see cref="PatchTableSheetCompressed"/>,
    /// <see cref="SetAddressState"/>, <see cref="SetAddressStateCompressed"/> and
    /// <see cref="RemoveAddressState"/>.  It was the hard-coded
    /// <see cref="PatchTableSheet.Operator"/>; an entry replaces it with
    /// <see cref="Entry.NewOperator"/> on one chain.
    /// </para>
    /// <para>
    /// An entry does not take effect by its height alone: the operator address is the same on
    /// every planet while the planets' heights differ, so a height would make the past blocks of
    /// another planet invalid.  The <see cref="RotatePatchOperator"/> policy action applies an
    /// entry within its activation window only on the chain that has
    /// <see cref="Entry.ChainValidator"/> as a validator, and records the rotation in the
    /// state.  The actions and the block policy read the record, so a rotation applies from the
    /// block that executes it (<c>F</c>), never retroactively, and the result is deterministic.
    /// </para>
    /// <para>
    /// When the table is empty, every code path behaves exactly as before.
    /// </para>
    /// </summary>
    public static class PatchOperatorRotation
    {
        /// <summary>
        /// The number of blocks after <see cref="Entry.ActivationHeight"/> during which the
        /// rotation may still be applied.  The same as
        /// <see cref="Nekoyume.ValidatorDelegation.ConsensusKeyRotation.ActivationWindow"/>.
        /// </summary>
        public const long ActivationWindow =
            Nekoyume.ValidatorDelegation.ConsensusKeyRotation.ActivationWindow;

        // NOTE: Put the actual rotation entries here.
        // e.g. Entry.FromHex(
        //          "0x...validator operator of the planet", "0x...old", "0x...new", 12345678L),
        //
        // Use the same activation height as the planet's consensus key rotation entry: both are
        // applied by the begin-block actions of the same block.
        //
        // When this table changes, update the pinned copy in
        // .Lib9c.Tests/ValidatorDelegation/ConsensusKeyRotationTableTest.cs in the same commit,
        // and judge the built artifact with .Lib9c.Tests/Tools/dump-rotation-table.sh --expect.
        //
        // WARNING:
        // - Never remove or edit an entry once it has been released.
        // - The table is network specific, like the consensus key rotation table.
        private static readonly ImmutableArray<Entry> DefaultEntries =
            ImmutableArray<Entry>.Empty;

        private static readonly AsyncLocal<ImmutableArray<Entry>?> OverriddenEntries = new();

        /// <summary>
        /// The rotation entries in effect.
        /// </summary>
        public static IReadOnlyList<Entry> Entries => OverriddenEntries.Value ?? DefaultEntries;

        /// <summary>
        /// The built-in table, regardless of <see cref="OverrideEntriesForTesting"/>.
        /// <b>For tests only</b>.
        /// </summary>
        internal static IReadOnlyList<Entry> DefaultTable => DefaultEntries;

        /// <summary>
        /// Overrides <see cref="Entries"/> in the current asynchronous control flow.
        /// <b>For tests only</b>.  Dispose the returned object to restore the previous entries.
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
        /// Returns <see langword="true"/> if the chain of <paramref name="state"/> is the chain
        /// of <paramref name="entry"/>, i.e. <see cref="Entry.ChainValidator"/> is a validator
        /// delegatee there.
        /// </summary>
        /// <param name="state">A state of the chain.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <returns><see langword="true"/> if the entry belongs to the chain.</returns>
        public static bool IsEntryOfThisChain(IWorldState state, Entry entry)
            => state.GetAccountState(Addresses.ValidatorDelegatee)
                .GetState(entry.ChainValidator) is not null;

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="signer"/> is the old operator of an
        /// entry of this chain whose activation height is <paramref name="blockIndex"/> or lower.
        /// <b>Not a block validity rule</b>: only for staging and proposing, like
        /// <see cref="Nekoyume.ValidatorDelegation.ConsensusKeyRotation.IsScheduledRevokedSigner"/>.
        /// </summary>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="blockIndex">The index of the block that would include the
        /// transaction.</param>
        /// <param name="state">A recent state of the chain, read only when the signer and the
        /// height match an entry.</param>
        /// <returns><see langword="true"/> if the node should not stage or propose a transaction
        /// of the signer.</returns>
        public static bool IsScheduledRevokedSigner(
            Address signer, long blockIndex, Func<IWorldState> state)
        {
            IWorldState? worldState = null;
            foreach (var entry in Entries)
            {
                if (blockIndex < entry.ActivationHeight || !entry.OldOperator.Equals(signer))
                {
                    continue;
                }

                worldState ??= state();
                if (IsEntryOfThisChain(worldState, entry))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The table-only fallback of <see cref="IsScheduledRevokedSigner"/> when the state
        /// cannot be read.  <b>Not a block validity rule</b>.
        /// </summary>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="blockIndex">The index of the block that would include the
        /// transaction.</param>
        /// <returns><see langword="true"/> if the table schedules the signer's revocation.
        /// </returns>
        public static bool IsScheduledOperator(Address signer, long blockIndex)
            => Entries.Any(entry =>
                blockIndex >= entry.ActivationHeight && entry.OldOperator.Equals(signer));

        /// <summary>
        /// Checks the built-in table without throwing.
        /// </summary>
        /// <returns>The problem, or <see langword="null"/> if it is consistent.</returns>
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
        /// Checks the consistency of the given entries.  The entries of one chain (the same
        /// <see cref="Entry.ChainValidator"/>) form a chain ordered by the activation height:
        /// the first one replaces <see cref="PatchTableSheet.Operator"/>, each later one starts
        /// from the previous new operator, the activation windows do not overlap, and no
        /// operator comes back.
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <exception cref="ArgumentException">Thrown when the entries are not consistent.
        /// </exception>
        public static void Validate(IReadOnlyCollection<Entry> entries)
        {
            foreach (var entry in entries)
            {
                if (entry.OldOperator.Equals(entry.NewOperator))
                {
                    throw new ArgumentException(
                        $"The old and new operators are the same: {entry.OldOperator}.");
                }

                if (entry.ActivationHeight <= 0)
                {
                    throw new ArgumentException(
                        $"The activation height must be positive: {entry.ActivationHeight}.");
                }
            }

            var chains = entries
                .GroupBy(entry => entry.ChainValidator)
                .Select(group => group.OrderBy(entry => entry.ActivationHeight).ToList());
            foreach (var chain in chains)
            {
                if (!chain[0].OldOperator.Equals(PatchTableSheet.Operator))
                {
                    throw new ArgumentException(
                        "The first operator rotation of a chain must replace " +
                        $"{PatchTableSheet.Operator}, not {chain[0].OldOperator}.");
                }

                var used = new HashSet<Address> { chain[0].OldOperator };
                for (var i = 0; i < chain.Count; i++)
                {
                    var entry = chain[i];
                    if (i > 0)
                    {
                        var previous = chain[i - 1];
                        if (!entry.OldOperator.Equals(previous.NewOperator))
                        {
                            throw new ArgumentException(
                                "A later operator rotation must start from the previous new " +
                                $"operator {previous.NewOperator}.");
                        }

                        if (entry.ActivationHeight - previous.ActivationHeight <= ActivationWindow)
                        {
                            throw new ArgumentException(
                                "The operator rotations of a chain must be more than " +
                                $"{ActivationWindow} blocks apart.");
                        }
                    }

                    if (!used.Add(entry.NewOperator))
                    {
                        throw new ArgumentException(
                            $"An operator is used again: {entry.NewOperator}.");
                    }
                }
            }
        }

        /// <summary>
        /// An entry of the patch operator rotation table.
        /// </summary>
        /// <param name="ChainValidator">The operator address of a validator of the chain the
        /// entry belongs to (the planet's validator), which tells the planets apart.</param>
        /// <param name="OldOperator">The patch operator to replace.</param>
        /// <param name="NewOperator">The new patch operator.</param>
        /// <param name="ActivationHeight">The height of the block that executes the rotation.
        /// </param>
        public sealed record Entry(
            Address ChainValidator,
            Address OldOperator,
            Address NewOperator,
            long ActivationHeight)
        {
            /// <summary>
            /// Creates an <see cref="Entry"/> from hexadecimal strings.
            /// </summary>
            /// <param name="chainValidatorHex">The chain's validator operator address.</param>
            /// <param name="oldOperatorHex">The old operator address.</param>
            /// <param name="newOperatorHex">The new operator address.</param>
            /// <param name="activationHeight">The activation height.</param>
            /// <returns>The created entry.</returns>
            public static Entry FromHex(
                string chainValidatorHex,
                string oldOperatorHex,
                string newOperatorHex,
                long activationHeight)
                => new Entry(
                    new Address(chainValidatorHex),
                    new Address(oldOperatorHex),
                    new Address(newOperatorHex),
                    activationHeight);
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
