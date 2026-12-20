#nullable enable
using System;
using Bencodex;
using Bencodex.Types;
using Libplanet.Crypto;

namespace Nekoyume.ValidatorDelegation
{
    /// <summary>
    /// The state recorded for an operator address whose consensus key has been rotated.
    /// Stored in the <see cref="Addresses.ValidatorConsensusKeyRotation"/> account under the
    /// operator address.
    /// </summary>
    public sealed class ValidatorKeyRotationRecord : IBencodable, IEquatable<ValidatorKeyRotationRecord>
    {
        private const string StateTypeName = "validator_key_rotation";
        private const long StateVersion = 1;

        /// <summary>
        /// Creates a new <see cref="ValidatorKeyRotationRecord"/>.
        /// </summary>
        /// <param name="newPublicKey">The new consensus public key.</param>
        /// <param name="rewardRecipient">The address that receives the operator's rewards.
        /// </param>
        /// <param name="revoked">Whether the operator address (the address of the old consensus
        /// key) is revoked.</param>
        /// <param name="rotatedHeight">The height of the block that executed the rotation.
        /// </param>
        public ValidatorKeyRotationRecord(
            PublicKey newPublicKey,
            Address rewardRecipient,
            bool revoked,
            long rotatedHeight)
        {
            NewPublicKey = newPublicKey;
            RewardRecipient = rewardRecipient;
            Revoked = revoked;
            RotatedHeight = rotatedHeight;
        }

        /// <summary>
        /// Deserializes a <see cref="ValidatorKeyRotationRecord"/>.
        /// </summary>
        /// <param name="bencoded">The serialized record.</param>
        public ValidatorKeyRotationRecord(List bencoded)
        {
            if (bencoded[0] is not Text text || text != StateTypeName
                || bencoded[1] is not Integer version || version > StateVersion)
            {
                throw new InvalidCastException("Invalid validator key rotation record.");
            }

            NewPublicKey = new PublicKey(((Binary)bencoded[2]).ByteArray);
            RewardRecipient = new Address(bencoded[3]);
            Revoked = (Bencodex.Types.Boolean)bencoded[4];
            RotatedHeight = (Integer)bencoded[5];
        }

        /// <summary>
        /// The new consensus public key.
        /// </summary>
        public PublicKey NewPublicKey { get; }

        /// <summary>
        /// The address that receives the operator's rewards.
        /// </summary>
        public Address RewardRecipient { get; }

        /// <summary>
        /// Whether the operator address (the address of the old consensus key) is revoked.
        /// </summary>
        public bool Revoked { get; }

        /// <summary>
        /// The height of the block that executed the rotation.
        /// </summary>
        public long RotatedHeight { get; }

        /// <summary>
        /// The serialized record.
        /// </summary>
        public List Bencoded => List.Empty
            .Add(StateTypeName)
            .Add(StateVersion)
            .Add(NewPublicKey.Format(true))
            .Add(RewardRecipient.Bencoded)
            .Add(Revoked)
            .Add(RotatedHeight);

        IValue IBencodable.Bencoded => Bencoded;

        /// <inheritdoc cref="IEquatable{T}.Equals(T)"/>
        public bool Equals(ValidatorKeyRotationRecord? other)
            => other is not null
            && NewPublicKey.Equals(other.NewPublicKey)
            && RewardRecipient.Equals(other.RewardRecipient)
            && Revoked == other.Revoked
            && RotatedHeight == other.RotatedHeight;

        /// <inheritdoc cref="object.Equals(object?)"/>
        public override bool Equals(object? obj) => Equals(obj as ValidatorKeyRotationRecord);

        /// <inheritdoc cref="object.GetHashCode"/>
        public override int GetHashCode()
            => HashCode.Combine(NewPublicKey, RewardRecipient, Revoked, RotatedHeight);
    }
}
