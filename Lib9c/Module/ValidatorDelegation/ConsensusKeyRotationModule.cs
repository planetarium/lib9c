#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
    /// The account has these keys:
    /// <list type="bullet">
    /// <item><description>A new consensus address → the operator address
    /// (<see cref="Binary"/>, an alias).</description></item>
    /// <item><description>An operator address → its
    /// <see cref="ValidatorKeyRotationRecord"/> (<see cref="List"/>), which holds the latest
    /// rotation of the operator.</description></item>
    /// <item><description><see cref="RotationCountKey"/> → the number of applied rotations
    /// (<see cref="Integer"/>).</description></item>
    /// <item><description><see cref="SummaryKey"/> → the summary of the latest rotation of the
    /// chain: one element of the operator, its new public key and its reward recipient.
    /// </description></item>
    /// </list>
    /// </para>
    /// <para>
    /// The leaked patch operator key could write this account before the plugin range that
    /// protects it (S).  So only the keys that the rotation can have written are honored:
    /// <list type="bullet">
    /// <item><description>With the table (<see cref="ConsensusKeyRotation.Entries"/> not
    /// empty): the operators and the new consensus addresses of its entries.
    /// </description></item>
    /// <item><description>Without the table (a later regular release): the operators and the
    /// new consensus address of the summary's single element.  The rotation writes the summary
    /// over whatever is there (this entry only), and the account is protected from S, so a
    /// forged summary is replaced at F.</description></item>
    /// </list>
    /// A value anywhere else is ignored, and every value is read without throwing.
    /// </para>
    /// </summary>
    public static class ConsensusKeyRotationModule
    {
        /// <summary>
        /// The key in the rotation account that holds the number of applied rotations.
        /// </summary>
        public static readonly Address RotationCountKey = Addresses.ValidatorConsensusKeyRotation;

        /// <summary>
        /// The key in the rotation account that holds the summary of the applied rotations.
        /// </summary>
        public static readonly Address SummaryKey =
            new Address("0000000000000000000000000000000000000317");

        private const string SummaryTypeName = "validator_key_rotation_summary";
        private const long SummaryVersion = 1;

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
                var operatorAddress = new Address(binary.ByteArray);
                foreach (var (newAddress, op) in RecognizedAliases(worldState))
                {
                    if (newAddress.Equals(consensusAddress) && op.Equals(operatorAddress))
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
        /// Tries to get the rotation record of the given operator.  Only the record of a
        /// recognized operator is read; a malformed one reads as none.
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
            record = null!;
            if (!RecognizedOperators(worldState).Contains(operatorAddress))
            {
                return false;
            }

            if (worldState.GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(operatorAddress) is not List list)
            {
                return false;
            }

            try
            {
                record = new ValidatorKeyRotationRecord(list);
                return true;
            }
            catch (Exception e) when (!RotationExceptionFilter.IsFatal(e))
            {
                record = null!;
                return false;
            }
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
        /// either as a rotated operator or as a new consensus address (recognized ones only).
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <param name="address">The address to check.</param>
        /// <returns><see langword="true"/> if the address appears in the rotation state.
        /// </returns>
        public static bool IsValidatorKeyRotationAddress(
            this IWorldState worldState, Address address)
            => !address.Equals(RotationCountKey)
                && !address.Equals(SummaryKey)
                && (RecognizedOperators(worldState).Contains(address)
                    || RecognizedAliases(worldState).Any(a => a.NewAddress.Equals(address)))
                && worldState
                    .GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(address) is not null;

        /// <summary>
        /// Returns <see langword="true"/> if at least one rotation has been applied.  A count
        /// out of range or of a wrong type reads as zero.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns><see langword="true"/> if any rotation has been applied.</returns>
        public static bool HasAnyValidatorKeyRotation(this IWorldState worldState)
            => ReadCount(worldState) > 0 || GetSummary(worldState).Count > 0;

        /// <summary>
        /// Gets the summary of the applied rotations: for each rotated operator, its new public
        /// key and its reward recipient.  A malformed summary (or element) reads as empty.
        /// </summary>
        /// <param name="worldState">The world state.</param>
        /// <returns>The summary elements.</returns>
        public static IReadOnlyList<(Address Operator, PublicKey NewPublicKey, Address RewardRecipient)>
            GetSummary(this IWorldState worldState)
        {
            var elements = new List<(Address, PublicKey, Address)>();
            if (worldState.GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(SummaryKey) is not List list)
            {
                return elements;
            }

            try
            {
                if (list.Count < 3
                    || list[0] is not Text text || text != SummaryTypeName
                    || list[1] is not Integer version || version.Value != SummaryVersion
                    || list[2] is not List items)
                {
                    return elements;
                }

                // The rotation writes a single element; anything else is not its summary.
                if (items.Count != 1)
                {
                    return elements;
                }

                foreach (var item in items)
                {
                    if (item is List { Count: 3 } element
                        && element[0] is Binary op && op.ByteArray.Length == Address.Size
                        && element[1] is Binary key
                        && element[2] is Binary recipient
                        && recipient.ByteArray.Length == Address.Size)
                    {
                        elements.Add((
                            new Address(op.ByteArray),
                            new PublicKey(key.ByteArray),
                            new Address(recipient.ByteArray)));
                    }
                }
            }
            catch (Exception e) when (!RotationExceptionFilter.IsFatal(e))
            {
                elements.Clear();
            }

            return elements;
        }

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
        /// record of the operator, the rotation count and the summary.  A later rotation of an
        /// operator replaces its record and its summary element and adds the alias of its new
        /// consensus address; the alias of the previous key stays, so its last commit is still
        /// resolved.
        /// <para>
        /// Everything is written over whatever is there and nothing it reads can throw: any
        /// conflicting or malformed value could only have been written beforehand by a leaked
        /// key, and failing would let that key stop the rotation.
        /// </para>
        /// </summary>
        /// <param name="world">The world.</param>
        /// <param name="entry">The rotation entry.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        /// <returns>The world with the rotation recorded.</returns>
        public static IWorld SetValidatorKeyRotation(
            this IWorld world, ConsensusKeyRotation.Entry entry, long height)
        {
            var record = new ValidatorKeyRotationRecord(
                entry.NewPublicKey, entry.RewardRecipient, revoked: true, height);

            // The count only has to be positive once a rotation is applied; writing it as at
            // least 1 (instead of adding to what is there) keeps a repeated run in the window
            // from changing it.
            var count = Math.Max(ReadCount(world), 1L);

            // The summary is this entry alone: nothing of what is there is kept (an element of
            // another planet, a repeated element, anything forged before the protected range).
            var summaryValue = List.Empty
                .Add(SummaryTypeName)
                .Add(SummaryVersion)
                .Add(List.Empty.Add(List.Empty
                    .Add(entry.Operator.Bencoded)
                    .Add(entry.NewPublicKey.Format(true))
                    .Add(entry.RewardRecipient.Bencoded)));

            return world.MutateAccount(
                Addresses.ValidatorConsensusKeyRotation,
                account => account
                    .SetState(entry.NewConsensusAddress, entry.Operator.Bencoded)
                    .SetState(entry.Operator, record.Bencoded)
                    .SetState(RotationCountKey, new Integer(count))
                    .SetState(SummaryKey, summaryValue));
        }

        private static long ReadCount(IWorldState worldState)
            => worldState.GetAccountState(Addresses.ValidatorConsensusKeyRotation)
                    .GetState(RotationCountKey) is Integer c
                && c.Value >= BigInteger.Zero
                && c.Value < long.MaxValue
                ? (long)c.Value
                : 0L;

        private static ISet<Address> RecognizedOperators(IWorldState worldState)
        {
            var entries = ConsensusKeyRotation.Entries;
            return entries.Count > 0
                ? entries.Select(e => e.Operator).ToHashSet()
                : worldState.GetSummary().Select(e => e.Operator).ToHashSet();
        }

        private static IEnumerable<(Address NewAddress, Address Operator)> RecognizedAliases(
            IWorldState worldState)
        {
            var entries = ConsensusKeyRotation.Entries;
            return entries.Count > 0
                ? entries.Select(e => (e.NewConsensusAddress, e.Operator))
                : worldState.GetSummary().Select(e => (e.NewPublicKey.Address, e.Operator));
        }
    }
}
