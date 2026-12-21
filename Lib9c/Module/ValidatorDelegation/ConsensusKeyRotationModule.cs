#nullable enable
using System;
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
    /// as is, so callers behave exactly as before.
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
            return value is Binary binary && binary.ByteArray.Length == Address.Size
                ? new Address(binary)
                : consensusAddress;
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
            var value = worldState
                .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                .GetState(operatorAddress);
            if (value is List list)
            {
                record = new ValidatorKeyRotationRecord(list);
                return true;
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
                && worldState
                    .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(address) is not null;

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
        /// Records a rotation: the alias from the new consensus address to the operator,
        /// the record of the operator, and the rotation count.
        /// <para>
        /// A later rotation of an operator that has already been rotated replaces its record
        /// (the record must hold the entry's old public key as its new public key) and adds
        /// the alias of the new consensus address; the alias of the previous key stays.  The
        /// operator stays revoked.
        /// </para>
        /// </summary>
        /// <param name="world">The world.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        /// <returns>The world with the rotation recorded.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the new consensus address or
        /// the reward recipient already appears in the rotation state, or when the operator
        /// appears in it other than as the record of the previous rotation of the entry.
        /// </exception>
        public static IWorld SetValidatorKeyRotation(
            this IWorld world, ConsensusKeyRotation.Entry entry, long height)
        {
            if (world.IsValidatorKeyRotationAddress(entry.NewConsensusAddress)
                || world.IsValidatorKeyRotationAddress(entry.RewardRecipient))
            {
                throw new InvalidOperationException(
                    "The rotation state already has the new consensus address or the reward " +
                    "recipient.");
            }

            if (world.TryGetValidatorKeyRotationRecord(entry.Operator, out var previous))
            {
                if (!previous.NewPublicKey.Equals(entry.OldPublicKey))
                {
                    throw new InvalidOperationException(
                        "The operator has been rotated to a key other than the entry's old " +
                        "public key.");
                }
            }
            else if (world.IsValidatorKeyRotationAddress(entry.Operator))
            {
                throw new InvalidOperationException(
                    "The operator address is a consensus address of another rotation.");
            }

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
