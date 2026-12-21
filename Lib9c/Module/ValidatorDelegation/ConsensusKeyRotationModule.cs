#nullable enable
using System;
using System.Linq;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Nekoyume.Extensions;
using Nekoyume.ValidatorDelegation;

namespace Nekoyume.Module.ValidatorDelegation
{
    /// <summary>
    /// Reads and writes the validator consensus key rotation state stored in the
    /// <see cref="Addresses.ValidatorConsensusKeyRotation"/> account.
    /// <para>
    /// The account has three kinds of keys:
    /// <list type="bullet">
    /// <item><description>A new consensus address → the operator address
    /// (<see cref="Binary"/>, an alias).  After a second rotation of the same operator both
    /// new consensus addresses keep their aliases, so the votes of the previous key (the last
    /// commit of the block before the second rotation) are still resolved.</description></item>
    /// <item><description>An operator address → its
    /// <see cref="ValidatorKeyRotationRecord"/> (<see cref="List"/>), which holds the latest
    /// rotation of the operator.</description></item>
    /// <item><description><see cref="RotationCountKey"/> → the number of applied rotations
    /// (<see cref="Integer"/>).</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// When the account is empty (no rotation applied), every helper returns the given address
    /// as is, so callers behave exactly as before.  Only the keys that the table can write are
    /// honored (the operators and the new consensus addresses of
    /// <see cref="ConsensusKeyRotation.Entries"/>): a value at any other address may have been
    /// written before the rotation by a leaked state-writing key and is ignored.
    /// </para>
    /// </summary>
    public static class ConsensusKeyRotationModule
    {
        /// <summary>
        /// The key in the rotation account that holds the number of applied rotations.
        /// </summary>
        public static readonly Address RotationCountKey = Addresses.ValidatorConsensusKeyRotation;

        /// <summary>
        /// Resolves a consensus address (the address of a vote's or a block's public key)
        /// to the operator address of the validator.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="consensusAddress">The consensus address.</param>
        /// <returns>The operator address if the consensus address is a rotated one; otherwise
        /// <paramref name="consensusAddress"/> itself.</returns>
        public static Address ResolveValidatorOperator(
            this IWorldState worldState, Address consensusAddress)
        {
            var value = worldState
                .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                .GetState(consensusAddress);
            if (value is Binary binary && binary.ByteArray.Length == Address.Size)
            {
                // Only an alias that the table could have written is honored: a value at any
                // other address may have been written beforehand by a leaked state-writing key.
                var operatorAddress = new Address(binary);
                foreach (var entry in ConsensusKeyRotation.Entries)
                {
                    if (entry.NewConsensusAddress.Equals(consensusAddress)
                        && entry.Operator.Equals(operatorAddress))
                    {
                        return operatorAddress;
                    }
                }
            }

            return consensusAddress;
        }

        /// <summary>
        /// Returns the address that must receive the rewards of the given operator.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="operatorAddress">The operator address of a validator.</param>
        /// <returns>The reward recipient of the rotation record if the operator has rotated
        /// its consensus key; otherwise <paramref name="operatorAddress"/> itself.</returns>
        public static Address GetValidatorRewardRecipient(
            this IWorldState worldState, Address operatorAddress)
            => worldState.TryGetValidatorKeyRotationRecord(operatorAddress, out var record)
                ? record.RewardRecipient
                : operatorAddress;

        /// <summary>
        /// Tries to get the rotation record of the given operator.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="operatorAddress">The operator address.</param>
        /// <param name="record">The rotation record if exists.</param>
        /// <returns><see langword="true"/> if the record exists.</returns>
        public static bool TryGetValidatorKeyRotationRecord(
            this IWorldState worldState,
            Address operatorAddress,
            out ValidatorKeyRotationRecord record)
        {
            // Only the record of a table operator is honored (see ResolveValidatorOperator).
            var value = IsTableOperator(operatorAddress)
                ? worldState
                    .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(operatorAddress)
                : null;
            if (value is List list)
            {
                // A malformed value (e.g. written by a leaked key before the rotation) reads as
                // no record instead of failing every reward allocation.
                try
                {
                    record = new ValidatorKeyRotationRecord(list);
                    return true;
                }
                catch (Exception)
                {
                    // Fall through.
                }
            }

            record = null!;
            return false;
        }

        /// <summary>
        /// Returns <see langword="true"/> if the given address is the operator address of a
        /// validator whose old consensus key has been revoked.  The address is also the address
        /// of the revoked consensus key.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="address">The address to check.</param>
        /// <returns><see langword="true"/> if the address is revoked.</returns>
        public static bool IsRevokedValidatorOperator(this IWorldState worldState, Address address)
            => worldState.TryGetValidatorKeyRotationRecord(address, out var record)
                && record.Revoked;

        /// <summary>
        /// Returns <see langword="true"/> if the given consensus address belongs to a rotated
        /// validator but is not the address of its current consensus key, i.e. the address of a
        /// rotated-out key.  An infraction (null vote or duplicate vote evidence) made with such
        /// a key must not punish the operator.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="consensusAddress">The address of the consensus key of the infraction.
        /// </param>
        /// <returns><see langword="true"/> if the key has been rotated out.</returns>
        public static bool IsRotatedOutConsensusAddress(
            this IWorldState worldState, Address consensusAddress)
        {
            var operatorAddress = worldState.ResolveValidatorOperator(consensusAddress);
            return worldState.TryGetValidatorKeyRotationRecord(operatorAddress, out var record)
                && !record.NewPublicKey.Address.Equals(consensusAddress);
        }

        /// <summary>
        /// Returns <see langword="true"/> if the given address appears in the rotation state,
        /// either as a rotated operator or as a new consensus address.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="address">The address to check.</param>
        /// <returns><see langword="true"/> if the address appears in the rotation state.
        /// </returns>
        public static bool IsValidatorKeyRotationAddress(
            this IWorldState worldState, Address address)
            => !address.Equals(RotationCountKey)
                && (IsTableOperator(address)
                    || ConsensusKeyRotation.Entries.Any(e => e.NewConsensusAddress.Equals(address)))
                && worldState
                    .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(address) is not null;

        private static bool IsTableOperator(Address address)
            => ConsensusKeyRotation.Entries.Any(e => e.Operator.Equals(address));

        /// <summary>
        /// Returns <see langword="true"/> if at least one rotation has been applied.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns><see langword="true"/> if any rotation has been applied.</returns>
        public static bool HasAnyValidatorKeyRotation(this IWorldState worldState)
            => worldState
                .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                .GetState(RotationCountKey) is Integer count
                && count > 0;

        /// <summary>
        /// Throws if the given signer is a rotated operator address or a new consensus
        /// address.  Validator operator actions must not be signed by either of them.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="signer">The signer of the action.</param>
        /// <exception cref="InvalidOperationException">Thrown when the signer is a rotated
        /// address.</exception>
        public static void ThrowIfValidatorKeyRotationAddress(
            this IWorldState worldState, Address signer)
        {
            if (worldState.IsValidatorKeyRotationAddress(signer))
            {
                throw new InvalidOperationException(
                    $"The signer {signer} is a rotated validator address and cannot perform " +
                    "validator operator actions.");
            }
        }

        /// <summary>
        /// Records a rotation: the alias from the new consensus address to the operator, the
        /// record of the operator, and the rotation count.  A later rotation of an operator
        /// replaces its record and adds the alias of its new consensus address; the alias of
        /// the previous key stays, so its last commit is still resolved.
        /// </summary>
        /// <param name="world">The world.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        /// <returns>The world with the rotation recorded.</returns>
        public static IWorld SetValidatorKeyRotation(
            this IWorld world, ConsensusKeyRotation.Entry entry, long height)
        {
            // Written over whatever is there: the entries are consistent (Validate), and any
            // conflicting key could only have been written beforehand by a leaked key; refusing
            // it would let that key stop the rotation.
            var record = new ValidatorKeyRotationRecord(
                entry.NewPublicKey, entry.RewardRecipient, revoked: true, height);
            var count = world
                .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                .GetState(RotationCountKey) is Integer c
                ? (long)c.Value
                : 0L;
            return world.MutateAccount(
                Addresses.ValidatorConsensusKeyRotation,
                account => account
                    .SetState(entry.NewConsensusAddress, entry.Operator.Bencoded)
                    .SetState(entry.Operator, record.Bencoded)
                    .SetState(RotationCountKey, new Integer(count + 1)));
        }
    }
}
