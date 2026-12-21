#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Libplanet.Crypto;
using Libplanet.Types.Blocks;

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
    /// entry within its activation window only in a block of the chain of
    /// <see cref="Entry.ChainValidator"/> (<see cref="IsBlockOfChain"/>): its miner, or a signer
    /// of its last commit, is a consensus key of that validator.  These come from the block,
    /// so the old operator cannot forge them, unlike any state it could write before the
    /// rotation with <see cref="SetAddressState"/> or <see cref="RemoveAddressState"/>; and the
    /// last commit is verified against the validator set by libplanet, so a leaked validator
    /// key cannot avoid it by mining the block with another key.  The actions and the block policy read the record the
    /// rotation writes, so a rotation applies from the block that executes it (<c>F</c>), never
    /// retroactively.
    /// </para>
    /// <para>
    /// The action writes the admin state, the record and the revoked mark in every block of the
    /// window of the chain, with the entry's height, without reading what is there.
    /// With an empty table the actions read the record written at F (a later release keeps
    /// the new operator); with no record either, the operator is
    /// <see cref="PatchTableSheet.Operator"/> as before.  The state patch actions cannot write
    /// the protected accounts whatever the table is, from the plugin range that ships this code
    /// (<see cref="Nekoyume.Module.PatchOperatorModule.ThrowIfProtectedStateTarget"/>).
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
        //          "0x...validator operator of the planet (an operator of the consensus key table)",
        //          "0x...old operator", "0x...new operator",
        //          "0x...admin address", 20000000L /* admin valid until, as it is now */,
        //          12345678L /* the planet's consensus key rotation height */),
        //
        // The activation height must be the planet's consensus key rotation height (Validate
        // checks it): both are applied by the begin-block actions of the same block.  The admin
        // address and its expiry are written to the AdminState at F: use the current ones, read
        // from the mainnet state, even if already expired (Odin).  The expiry is not a defense:
        // RenewAdminState does not check it, so the holder of the admin key can renew an
        // expired admin at any time (and the rotation writes the table's value back only within
        // its window).  Keep the admin address only if its key is not leaked; otherwise put a
        // new admin address here.
        //
        // When this table changes, update the pinned copy in
        // .Lib9c.Tests/ValidatorDelegation/ConsensusKeyRotationTableTest.cs in the same commit,
        // and judge the built artifact with .Lib9c.Tests/Tools/dump-rotation-table.sh --expect.
        //
        // WARNING:
        // - Never remove or edit an entry once it has been released.
        // - The table is network specific, like the consensus key rotation table.
        // MAINNET (2026-12 patch operator rotation).  Never deploy to the internal network.
        // The admin values are the mainnet's current AdminState, unchanged (read 2026-12-21:
        // Odin's has already expired, Heimdall's is valid until 20,000,000).  The expiry is
        // written as it is but is not a defense: RenewAdminState does not check it, so the admin
        // key can renew it.  The admin keys are cold wallets outside the leak, so they are kept.
        private static readonly ImmutableArray<Entry> DefaultEntries = ImmutableArray.Create(
            // Odin
            Entry.FromHex(
                "0x8E1b572db70aB80bb02783A0D2c594A0edE6db28",
                "0x3fe3106a3547488e157AED606587580e80375295",
                "0x49Fb820E1BABF27216e83DfC9fF476266Dec77CB",
                "0xa1ef9701F151244F9aA7131639990c4664d2aEeF",
                20000000L,
                20725287L),
            // Heimdall
            Entry.FromHex(
                "0x088d96AF8e90b8B2040AeF7B3BF7d375C9E421f7",
                "0x3fe3106a3547488e157AED606587580e80375295",
                "0x49Fb820E1BABF27216e83DfC9fF476266Dec77CB",
                "0xb370948765159F6064f2E8EfC0eB1933CD6f2922",
                20000000L,
                12215110L));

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
            Validate(array, Nekoyume.ValidatorDelegation.ConsensusKeyRotation.Entries);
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
        /// Returns <see langword="true"/> if <paramref name="miner"/> is
        /// <see cref="Entry.ChainValidator"/>, or the old or the new consensus address of a
        /// consensus key rotation entry of that operator.  It reads the static tables only,
        /// nothing that can be written to the state.  The miner alone does not tell the chain
        /// of a block (a leaked validator key can commit a block mined by any key): block
        /// execution uses <see cref="IsBlockOfChain"/>.
        /// </summary>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="miner">The miner of the block (or of the tip, for staging).</param>
        /// <returns><see langword="true"/> if the miner is a consensus address of the entry's
        /// chain.</returns>
        public static bool IsMinerOfChain(Entry entry, Address miner)
        {
            if (miner.Equals(entry.ChainValidator))
            {
                return true;
            }

            foreach (var consensus in Nekoyume.ValidatorDelegation.ConsensusKeyRotation.Entries)
            {
                if (consensus.Operator.Equals(entry.ChainValidator)
                    && (consensus.OldPublicKey.Address.Equals(miner)
                        || consensus.NewConsensusAddress.Equals(miner)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns <see langword="true"/> if a block belongs to the chain of
        /// <paramref name="entry"/>: its miner is a consensus address of
        /// <see cref="Entry.ChainValidator"/> (<see cref="IsMinerOfChain"/>), or a signer of its
        /// last commit is (by the signer's consensus address).  The last commit is verified by
        /// libplanet against the validator set, so neither a state-writing key nor a proposer
        /// outside the set can forge it.
        /// </summary>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="miner">The miner of the block.</param>
        /// <param name="lastCommit">The last commit of the block, if any.</param>
        /// <returns><see langword="true"/> if the block belongs to the entry's chain.</returns>
        public static bool IsBlockOfChain(Entry entry, Address miner, BlockCommit? lastCommit)
            => IsMinerOfChain(entry, miner)
                || Nekoyume.ValidatorDelegation.ConsensusKeyRotation
                    .GetLastCommitSigners(lastCommit)
                    .Any(key => IsMinerOfChain(entry, key.Address));

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="signer"/> is the old operator of an
        /// entry of this chain (by the tip, <see cref="IsBlockOfChain"/>) whose activation height
        /// is <paramref name="blockIndex"/> or lower.  <b>Not a block validity rule</b>: only
        /// for staging and proposing.
        /// </summary>
        /// <param name="signer">The signer of the transaction.</param>
        /// <param name="blockIndex">The index of the block that would include the
        /// transaction.</param>
        /// <param name="tipMiner">The miner of the chain's tip.</param>
        /// <param name="tipLastCommit">The last commit of the chain's tip, if any.</param>
        /// <returns><see langword="true"/> if the node should not stage or propose a transaction
        /// of the signer.</returns>
        public static bool IsScheduledRevokedSigner(
            Address signer, long blockIndex, Address tipMiner, BlockCommit? tipLastCommit)
            => Entries.Any(entry =>
                blockIndex >= entry.ActivationHeight
                && entry.OldOperator.Equals(signer)
                && IsBlockOfChain(entry, tipMiner, tipLastCommit));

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
        public static string? CheckDefaultTable()
            => Check(DefaultEntries, Nekoyume.ValidatorDelegation.ConsensusKeyRotation.DefaultTable);

        /// <summary>
        /// Checks the given entries without throwing.
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <param name="consensusEntries">The consensus key rotation entries to check the
        /// entries against.</param>
        /// <returns>The problem, or <see langword="null"/> if the entries are consistent.
        /// </returns>
        public static string? Check(
            IReadOnlyCollection<Entry> entries,
            IReadOnlyCollection<Nekoyume.ValidatorDelegation.ConsensusKeyRotation.Entry>
                consensusEntries)
        {
            try
            {
                Validate(entries, consensusEntries);
                return null;
            }
            catch (ArgumentException e)
            {
                return e.Message;
            }
        }

        /// <summary>
        /// Checks the consistency of the given entries.
        /// <list type="bullet">
        /// <item><description>Every entry's <see cref="Entry.ChainValidator"/> is the operator
        /// of a consensus key rotation entry with the same activation height, so a typo in it
        /// is caught and the chain is recognized by the block <c>F</c> (its miner or the signers
        /// of its last commit, see <see cref="IsBlockOfChain"/>).
        /// </description></item>
        /// <item><description>The entries of one chain form a chain ordered by the activation
        /// height: the first one replaces <see cref="PatchTableSheet.Operator"/>, each later one
        /// starts from the previous new operator, the activation windows do not overlap, and no
        /// operator comes back.</description></item>
        /// <item><description>The admin address is neither operator.  The admin expiry may be at
        /// or before the activation height (it is written as it is; the expiry does not stop
        /// the admin key, which can renew it with <c>RenewAdminState</c>).</description></item>
        /// </list>
        /// </summary>
        /// <param name="entries">The entries to check.</param>
        /// <param name="consensusEntries">The consensus key rotation entries.</param>
        /// <exception cref="ArgumentException">Thrown when the entries are not consistent.
        /// </exception>
        public static void Validate(
            IReadOnlyCollection<Entry> entries,
            IReadOnlyCollection<Nekoyume.ValidatorDelegation.ConsensusKeyRotation.Entry>
                consensusEntries)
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

                if (!consensusEntries.Any(c =>
                        c.Operator.Equals(entry.ChainValidator)
                        && c.ActivationHeight == entry.ActivationHeight))
                {
                    throw new ArgumentException(
                        $"The chain validator {entry.ChainValidator} is not the operator of a " +
                        $"consensus key rotation at the height {entry.ActivationHeight}.");
                }

                if (entry.AdminAddress.Equals(entry.OldOperator)
                    || entry.AdminAddress.Equals(entry.NewOperator))
                {
                    throw new ArgumentException(
                        $"The admin address must not be an operator: {entry.AdminAddress}.");
                }

                // The expiry may be at or before F: an admin that has already expired (e.g. the
                // Odin admin, valid until 20,000,000) is written as it is.  It is not kept
                // expired: RenewAdminState does not check the expiry, so the holder of the admin
                // key can renew it after F (only within the window is it written back to the
                // table's value, and a renewal earlier in the same block still applies to that
                // block).  So the table's admin address must be a key outside the leak (on the
                // mainnet the admins are cold wallets).  Once the operator has been rotated a
                // missing admin state is still denied (ActionBase.CheckPermission).
                if (entry.AdminValidUntil < 0)
                {
                    throw new ArgumentException(
                        $"The admin expiry must not be negative: {entry.AdminValidUntil}.");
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
        /// <param name="ChainValidator">The operator address of the planet's validator (an
        /// operator of the consensus key rotation table), which tells the planets apart.</param>
        /// <param name="OldOperator">The patch operator to replace.</param>
        /// <param name="NewOperator">The new patch operator.</param>
        /// <param name="AdminAddress">The admin address written to the
        /// <see cref="Model.State.AdminState"/> at the rotation.</param>
        /// <param name="AdminValidUntil">The admin expiry written to the
        /// <see cref="Model.State.AdminState"/> at the rotation.</param>
        /// <param name="ActivationHeight">The height of the block that executes the rotation:
        /// the planet's consensus key rotation height.</param>
        public sealed record Entry(
            Address ChainValidator,
            Address OldOperator,
            Address NewOperator,
            Address AdminAddress,
            long AdminValidUntil,
            long ActivationHeight)
        {
            /// <summary>
            /// Creates an <see cref="Entry"/> from hexadecimal strings.
            /// </summary>
            /// <param name="chainValidatorHex">The chain's validator operator address.</param>
            /// <param name="oldOperatorHex">The old operator address.</param>
            /// <param name="newOperatorHex">The new operator address.</param>
            /// <param name="adminAddressHex">The admin address.</param>
            /// <param name="adminValidUntil">The admin expiry.</param>
            /// <param name="activationHeight">The activation height.</param>
            /// <returns>The created entry.</returns>
            public static Entry FromHex(
                string chainValidatorHex,
                string oldOperatorHex,
                string newOperatorHex,
                string adminAddressHex,
                long adminValidUntil,
                long activationHeight)
                => new Entry(
                    new Address(chainValidatorHex),
                    new Address(oldOperatorHex),
                    new Address(newOperatorHex),
                    new Address(adminAddressHex),
                    adminValidUntil,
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
