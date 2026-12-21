#nullable enable
using System;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Nekoyume.Action;
using Nekoyume.Extensions;

namespace Nekoyume.Module
{
    /// <summary>
    /// Reads and writes the patch operator rotation state stored in the
    /// <see cref="Addresses.PatchOperatorRotation"/> account.
    /// <para>
    /// The account has two kinds of keys:
    /// <list type="bullet">
    /// <item><description><see cref="CurrentKey"/> → the latest rotation
    /// <c>[“patch_operator_rotation”, 1, old operator, new operator, height]</c>.
    /// </description></item>
    /// <item><description>A replaced (revoked) operator address → the height of the block that
    /// replaced it (<see cref="Integer"/>).</description></item>
    /// </list>
    /// When the account is empty, the operator is <see cref="PatchTableSheet.Operator"/> as
    /// before.
    /// </para>
    /// </summary>
    public static class PatchOperatorModule
    {
        /// <summary>
        /// The key in the rotation account that holds the latest rotation.
        /// </summary>
        public static readonly Address CurrentKey = Addresses.PatchOperatorRotation;

        private const string StateTypeName = "patch_operator_rotation";
        private const long StateVersion = 1;

        /// <summary>
        /// Gets the patch operator of the chain: the new operator of the latest rotation, or
        /// <see cref="PatchTableSheet.Operator"/> if none has been applied.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns>The patch operator.</returns>
        public static Address GetPatchOperator(this IWorldState worldState)
            => worldState.GetAccountState(Addresses.PatchOperatorRotation).GetState(CurrentKey)
                is List list
                ? Decode(list).NewOperator
                : PatchTableSheet.Operator;

        /// <summary>
        /// Returns <see langword="true"/> if the given address is a patch operator that has been
        /// replaced by a rotation.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="address">The address to check.</param>
        /// <returns><see langword="true"/> if the address is a revoked patch operator.</returns>
        public static bool IsRevokedPatchOperator(this IWorldState worldState, Address address)
            => !address.Equals(CurrentKey)
                && worldState.GetAccountState(Addresses.PatchOperatorRotation)
                    .GetState(address) is not null;

        /// <summary>
        /// Records a rotation of the patch operator.
        /// </summary>
        /// <param name="world">The world.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        /// <returns>The world with the rotation recorded.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the current operator is not
        /// the entry's old operator, or the new operator has been revoked before.</exception>
        public static IWorld SetPatchOperatorRotation(
            this IWorld world, PatchOperatorRotation.Entry entry, long height)
        {
            if (!world.GetPatchOperator().Equals(entry.OldOperator))
            {
                throw new InvalidOperationException(
                    "The current patch operator is not the entry's old operator.");
            }

            if (world.IsRevokedPatchOperator(entry.NewOperator))
            {
                throw new InvalidOperationException(
                    "The new patch operator has been revoked before.");
            }

            var record = List.Empty
                .Add(StateTypeName)
                .Add(StateVersion)
                .Add(entry.OldOperator.Bencoded)
                .Add(entry.NewOperator.Bencoded)
                .Add(height);
            return world.MutateAccount(
                Addresses.PatchOperatorRotation,
                account => account
                    .SetState(CurrentKey, record)
                    .SetState(entry.OldOperator, new Integer(height)));
        }

        private static (Address OldOperator, Address NewOperator, long Height) Decode(List list)
        {
            if (list[0] is not Text text || text != StateTypeName
                || list[1] is not Integer version || version > StateVersion)
            {
                throw new InvalidCastException("Invalid patch operator rotation record.");
            }

            return (new Address(list[2]), new Address(list[3]), (Integer)list[4]);
        }
    }
}
