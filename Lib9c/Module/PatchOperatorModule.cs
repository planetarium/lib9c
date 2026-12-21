#nullable enable
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Nekoyume.Action;
using Nekoyume.Extensions;
using Nekoyume.Model.State;

namespace Nekoyume.Module
{
    /// <summary>
    /// Reads and writes the patch operator rotation state stored in the
    /// <see cref="Addresses.PatchOperatorRotation"/> account, and guards the accounts that the
    /// generic state patch actions must not write.
    /// <para>
    /// The account has two kinds of keys:
    /// <list type="bullet">
    /// <item><description><see cref="CurrentKey"/> → the latest rotation
    /// <c>[“patch_operator_rotation”, 1, old operator, new operator, height]</c>.
    /// </description></item>
    /// <item><description>A replaced (revoked) operator address → the height of the block that
    /// replaced it (<see cref="Integer"/>).</description></item>
    /// </list>
    /// When the account is empty, or its record cannot be read, the operator is
    /// <see cref="PatchTableSheet.Operator"/> as before.  Only what the rotation can have
    /// written is honored.  With the table: a record whose [old, new] is an entry, and a
    /// revoked mark of an entry's old operator.  Without the table (a later release): the
    /// record (written over at F, protected from S), and the revoked mark of its old operator
    /// (only the latest rotation's).  Anything else may have been written before the rotation
    /// by the leaked operator key and is ignored.
    /// </para>
    /// <para>
    /// <see cref="ThrowIfProtectedStateTarget"/> applies whatever the table is: from the plugin
    /// range that ships this code, the state patch actions cannot write the protected accounts
    /// even with an empty table.
    /// </para>
    /// </summary>
    public static class PatchOperatorModule
    {
        /// <summary>
        /// The key in the rotation account that holds the latest rotation.
        /// </summary>
        public static readonly Address CurrentKey = Addresses.PatchOperatorRotation;

        /// <summary>
        /// The accounts that <see cref="SetAddressState"/>,
        /// <see cref="SetAddressStateCompressed"/> and <see cref="RemoveAddressState"/> must not
        /// write: the rotation records, the validator delegation and the guild delegation
        /// accounts, and the consensus validator set.  The patch operator key may be leaked, so
        /// it must not be able to forge a rotation, a validator, or a delegation ledger.
        /// </summary>
        public static readonly ImmutableHashSet<Address> ProtectedAccounts = ImmutableHashSet.Create(
            Addresses.ValidatorConsensusKeyRotation,
            Addresses.PatchOperatorRotation,
            Addresses.ValidatorDelegatee,
            Addresses.ValidatorDelegator,
            Addresses.ValidatorDelegateeMetadata,
            Addresses.ValidatorDelegatorMetadata,
            Addresses.ValidatorBond,
            Addresses.ValidatorUnbondLockIn,
            Addresses.ValidatorRebondGrace,
            Addresses.ValidatorLumpSumRewardsRecord,
            Addresses.ValidatorUnbondingSet,
            Addresses.AbstainHistory,
            Addresses.ValidatorList,
            Addresses.NonValidatorDelegatee,
            Addresses.ValidatorRewardBase,
            Addresses.GuildDelegateeMetadata,
            Addresses.GuildDelegatorMetadata,
            Addresses.GuildBond,
            Addresses.GuildUnbondLockIn,
            Addresses.GuildRebondGrace,
            Addresses.GuildLumpSumRewardsRecord,
            Addresses.GuildUnbondingSet,
            Addresses.GuildRewardBase,
            Libplanet.Action.State.ReservedAddresses.ValidatorSetAccount,
            Addresses.Migration);

        private const string StateTypeName = "patch_operator_rotation";
        private const long StateVersion = 1;

        /// <summary>
        /// Throws if a generic state patch must not write <paramref name="targetAddress"/> in
        /// <paramref name="accountAddress"/>: a <see cref="ProtectedAccounts">protected
        /// account</see>, or the <see cref="AdminState"/>.
        /// </summary>
        /// <param name="accountAddress">The account to write.</param>
        /// <param name="targetAddress">The address in the account.</param>
        /// <exception cref="InvalidOperationException">Thrown when the target is protected.
        /// </exception>
        public static void ThrowIfProtectedStateTarget(Address accountAddress, Address targetAddress)
        {
            if (ProtectedAccounts.Contains(accountAddress)
                || (accountAddress.Equals(ReservedAddresses.LegacyAccount)
                    && targetAddress.Equals(AdminState.Address)))
            {
                throw new InvalidOperationException(
                    $"The state at {targetAddress} in the account {accountAddress} cannot be " +
                    "written by a state patch.");
            }
        }

        /// <summary>
        /// Gets the patch operator of the chain: the new operator of the latest rotation, or
        /// <see cref="PatchTableSheet.Operator"/> if none has been applied or the record cannot
        /// be read.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns>The patch operator.</returns>
        public static Address GetPatchOperator(this IWorldState worldState)
            => TryGetRecord(worldState, out var oldOperator, out var newOperator)
                && IsRecognizedRecord(oldOperator, newOperator)
                ? newOperator
                : PatchTableSheet.Operator;

        /// <summary>
        /// Returns <see langword="true"/> if the chain has anything at the rotation record key,
        /// i.e. a patch operator rotation has been (or was claimed to be) applied.  The admin
        /// permission check then rejects a missing <see cref="AdminState"/>.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns><see langword="true"/> if the record key has a value.</returns>
        public static bool HasPatchOperatorRotation(this IWorldState worldState)
            => worldState.GetAccountState(Addresses.PatchOperatorRotation).GetState(CurrentKey)
                is not null;

        /// <summary>
        /// Returns <see langword="true"/> if the given address is a patch operator that has been
        /// replaced by a rotation.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="address">The address to check.</param>
        /// <returns><see langword="true"/> if the address is a revoked patch operator.</returns>
        public static bool IsRevokedPatchOperator(this IWorldState worldState, Address address)
            => !address.Equals(CurrentKey)
                && IsRecognizedRevokedOperator(worldState, address)
                && worldState.GetAccountState(Addresses.PatchOperatorRotation)
                    .GetState(address) is not null;

        /// <summary>
        /// Returns <see langword="true"/> if the state is exactly what applying
        /// <paramref name="entry"/> writes: the record is the entry's [old, new], the old
        /// operator is revoked, the new one is not, and the admin state is the entry's.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <returns><see langword="true"/> if the entry is applied.</returns>
        public static bool IsPatchOperatorRotationApplied(
            this IWorldState worldState, PatchOperatorRotation.Entry entry)
            => TryGetRecord(worldState, out var oldOperator, out var newOperator)
                && oldOperator.Equals(entry.OldOperator)
                && newOperator.Equals(entry.NewOperator)
                && worldState.IsRevokedPatchOperator(entry.OldOperator)
                && !worldState.IsRevokedPatchOperator(entry.NewOperator)
                && worldState.GetLegacyState(AdminState.Address) is Dictionary admin
                && IsAdminState(admin, entry);

        /// <summary>
        /// Applies a rotation of the patch operator over whatever the state has: the record,
        /// the revoked mark of the old operator, no revoked mark on the new operator, and the
        /// entry's admin state.  It never reads what the old operator could have written before.
        /// </summary>
        /// <param name="world">The world.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        /// <returns>The world with the rotation applied.</returns>
        public static IWorld ApplyPatchOperatorRotation(
            this IWorld world, PatchOperatorRotation.Entry entry, long height)
        {
            // The admin state first: it reads nothing, so nothing below can keep it from being
            // written.
            world = world.SetLegacyState(
                AdminState.Address,
                new AdminState(entry.AdminAddress, entry.AdminValidUntil).Serialize());

            // Re-applied within the window (e.g. the admin state was renewed): keep the height
            // of the record that is already there for this entry, if it is a sane one (not
            // negative, not after this block).  Anything else is this block's height.
            var recordHeight = height;
            if (TryGetRecord(world, out var recordedOld, out var recordedNew)
                && recordedOld.Equals(entry.OldOperator)
                && recordedNew.Equals(entry.NewOperator)
                && world.GetAccountState(Addresses.PatchOperatorRotation).GetState(CurrentKey)
                    is List { Count: >= 5 } existing
                && existing[4] is Integer recorded
                && recorded.Value >= BigInteger.Zero
                && recorded.Value <= height)
            {
                recordHeight = (long)recorded.Value;
            }

            var record = List.Empty
                .Add(StateTypeName)
                .Add(StateVersion)
                .Add(entry.OldOperator.Bencoded)
                .Add(entry.NewOperator.Bencoded)
                .Add(recordHeight);
            return world.MutateAccount(
                Addresses.PatchOperatorRotation,
                account => account
                    .SetState(CurrentKey, record)
                    .SetState(entry.OldOperator, new Integer(recordHeight))
                    .RemoveState(entry.NewOperator));
        }

        /// <summary>
        /// Whether a record [old, new] is one the rotation could have written: an entry of the
        /// table, or, without the table (a later release), any well-formed record (the rotation
        /// writes it over whatever is there at F, and the account is protected from S).
        /// </summary>
        private static bool IsRecognizedRecord(Address oldOperator, Address newOperator)
        {
            var entries = PatchOperatorRotation.Entries;
            return entries.Count == 0
                || entries.Any(e =>
                    e.OldOperator.Equals(oldOperator) && e.NewOperator.Equals(newOperator));
        }

        /// <summary>
        /// Whether a revoked mark at <paramref name="address"/> is one the rotation could have
        /// written: an old operator of the table, or, without the table, the old operator of
        /// the current record.
        /// </summary>
        private static bool IsRecognizedRevokedOperator(IWorldState worldState, Address address)
        {
            var entries = PatchOperatorRotation.Entries;
            if (entries.Count > 0)
            {
                return entries.Any(e => e.OldOperator.Equals(address));
            }

            return TryGetRecord(worldState, out var oldOperator, out _)
                && oldOperator.Equals(address);
        }

        private static bool IsAdminState(Dictionary serialized, PatchOperatorRotation.Entry entry)
        {
            try
            {
                var admin = new AdminState(serialized);
                return admin.AdminAddress.Equals(entry.AdminAddress)
                    && admin.ValidUntil == entry.AdminValidUntil;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool TryGetRecord(
            IWorldState worldState, out Address oldOperator, out Address newOperator)
        {
            oldOperator = default;
            newOperator = default;
            if (worldState.GetAccountState(Addresses.PatchOperatorRotation).GetState(CurrentKey)
                is not List list)
            {
                return false;
            }

            // Anything that is not a well-formed record (it may have been written by the old
            // operator before the rotation) reads as no record.
            try
            {
                if (list.Count < 5
                    || list[0] is not Text text || text != StateTypeName
                    || list[1] is not Integer version || version > StateVersion)
                {
                    return false;
                }

                oldOperator = new Address(list[2]);
                newOperator = new Address(list[3]);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
