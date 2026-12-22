#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using Bencodex;
using Bencodex.Types;
using Lib9c;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Libplanet.Types.Consensus;
using Nekoyume.Delegation;
using Nekoyume.Module;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.TableData.Stake;

namespace Nekoyume.ValidatorDelegation
{
    public sealed class ValidatorDelegatee
        : Delegatee<ValidatorRepository, ValidatorDelegatee, ValidatorDelegator>,
        IEquatable<ValidatorDelegatee>, IBencodable
    {
        public ValidatorDelegatee(
            Address address,
            PublicKey publicKey,
            BigInteger commissionPercentage,
            long creationHeight,
            IEnumerable<Currency> rewardCurrencies,
            ValidatorRepository repository)
            : base(
                  address: address,
                  accountAddress: repository.DelegateeAccountAddress,
                  delegationCurrency: ValidatorDelegationCurrency,
                  rewardCurrencies: rewardCurrencies,
                  delegationPoolAddress: InactiveDelegationPoolAddress,
                  rewardPoolAddress: DelegationAddress.RewardPoolAddress(address, repository.DelegateeAccountAddress),
                  rewardRemainderPoolAddress: Addresses.CommunityPool,
                  slashedPoolAddress: Addresses.CommunityPool,
                  unbondingPeriod: repository.World.TryGetSheet<StakePolicySheet>(out var sheet)
                    ? sheet.LockupIntervalValue
                    : DefaultUnbondingPeriod,
                  maxUnbondLockInEntries: ValidatorMaxUnbondLockInEntries,
                  maxRebondGraceEntries: ValidatorMaxRebondGraceEntries,
                  repository: repository)
        {
            if (!address.Equals(publicKey.Address))
            {
                throw new ArgumentException("The address and the public key do not match.");
            }

            if (commissionPercentage < MinCommissionPercentage || commissionPercentage > MaxCommissionPercentage)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(commissionPercentage),
                    $"The commission percentage must be between {MinCommissionPercentage} and {MaxCommissionPercentage}.");
            }

            PublicKey = publicKey;
            IsActive = false;
            CommissionPercentage = commissionPercentage;
            CommissionPercentageLastUpdateHeight = creationHeight;
        }

        public ValidatorDelegatee(
            Address address,
            IValue bencoded,
            ValidatorRepository repository)
            : this(
                  address: address,
                  bencoded: (List)bencoded,
                  repository: repository)
        {
        }

        public ValidatorDelegatee(
            Address address,
            List bencoded,
            ValidatorRepository repository)
            : base(
                  address: address,
                  repository: repository)
        {
            PublicKey = new PublicKey(((Binary)bencoded[0]).ByteArray);
            IsActive = (Bencodex.Types.Boolean)bencoded[1];
            CommissionPercentage = (Integer)bencoded[2];
            CommissionPercentageLastUpdateHeight = (Integer)bencoded[3];
            Metadata.UnbondingPeriod = repository.World.TryGetSheet<StakePolicySheet>(out var sheet)
                ? sheet.LockupIntervalValue
                : DefaultUnbondingPeriod;
            Metadata.MaxUnbondLockInEntries = ValidatorMaxUnbondLockInEntries;
            Metadata.MaxRebondGraceEntries = ValidatorMaxRebondGraceEntries;
        }

        public static Currency ValidatorDelegationCurrency => Currencies.GuildGold;

        public static long DefaultUnbondingPeriod => 75600L;

        public static int ValidatorMaxUnbondLockInEntries => 0;

        public static int ValidatorMaxRebondGraceEntries => 0;

        public static BigInteger BaseProposerRewardPercentage => 1;

        public static BigInteger BonusProposerRewardPercentage => 4;

        public static BigInteger DefaultCommissionPercentage => 10;

        public static BigInteger MinCommissionPercentage => 0;

        public static BigInteger MaxCommissionPercentage => 20;

        public static long CommissionPercentageUpdateCooldown => 100;

        public static BigInteger CommissionPercentageMaxChange => 1;

        public BigInteger CommissionPercentage { get; private set; }

        public long CommissionPercentageLastUpdateHeight { get; private set; }

        public List Bencoded => List.Empty
            .Add(PublicKey.Format(true))
            .Add(IsActive)
            .Add(CommissionPercentage)
            .Add(CommissionPercentageLastUpdateHeight);

        IValue IBencodable.Bencoded => Bencoded;

        /// <summary>
        /// The consensus public key of this validator. Only a consensus key rotation changes it.
        /// </summary>
        public PublicKey PublicKey { get; private set; }

        /// <summary>
        /// Whether this validator is in the active validator set.
        /// </summary>
        public bool IsActive { get; private set; }

        public BigInteger Power => TotalDelegated.RawValue;

        public Validator Validator => new(PublicKey, Power);

        public FungibleAssetValue MinSelfDelegation => DelegationCurrency * 10;

        public void AllocateReward(
            FungibleAssetValue rewardToAllocate,
            BigInteger validatorPower,
            BigInteger validatorSetPower,
            Address RewardSource,
            long height)
        {
            ValidatorRepository repository = Repository;

            FungibleAssetValue rewardAllocated
                = (rewardToAllocate * validatorPower).DivRem(validatorSetPower).Quotient;
            FungibleAssetValue commission
                = (rewardAllocated * CommissionPercentage).DivRem(100).Quotient;
            FungibleAssetValue delegationRewards = rewardAllocated - commission;

            if (commission.Sign > 0)
            {
                // After a consensus key rotation, the commission goes to the reward recipient
                // of the operator instead of the operator address itself.
                repository.TransferAsset(
                    RewardSource,
                    repository.World.GetValidatorRewardRecipient(Address),
                    commission);
            }

            if (delegationRewards.Sign > 0)
            {
                repository.TransferAsset(RewardSource, RewardPoolAddress, delegationRewards);
            }

            CollectRewards(height);
        }

        public void SetCommissionPercentage(BigInteger percentage, long height)
        {
            if (CommissionPercentage == percentage)
            {
                throw new InvalidOperationException(
                    "The commission percentage is already set to the requested value.");
            }

            if (height - CommissionPercentageLastUpdateHeight < CommissionPercentageUpdateCooldown)
            {
                throw new InvalidOperationException(
                    $"The commission percentage can be updated only once in {CommissionPercentageUpdateCooldown} blocks.");
            }

            if (percentage < MinCommissionPercentage || percentage > MaxCommissionPercentage)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(percentage),
                    $"The commission percentage must be between {MinCommissionPercentage} and {MaxCommissionPercentage}.");
            }

            if (BigInteger.Abs(CommissionPercentage - percentage) > CommissionPercentageMaxChange)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(percentage),
                    $"The commission percentage can be changed by at most {CommissionPercentageMaxChange}.");
            }

            CommissionPercentage = percentage;
            CommissionPercentageLastUpdateHeight = height;
        }
        /// <summary>
        /// Replaces the consensus public key of this validator, keeping its operator address.
        /// This bypasses the check that the address equals the address of the public key, and
        /// must only be used by the consensus key rotation hard fork.
        /// The commission percentage is reset to <see cref="DefaultCommissionPercentage"/>, and
        /// jailed or tombstoned status is cleared.
        /// <para>
        /// Tombstoned status is cleared on purpose: the only infraction that tombstones a
        /// validator is a duplicate vote evidence signed by its consensus key, and the key being
        /// rotated here is a compromised one.  An evidence forged with the compromised key must
        /// not remove the operator permanently, otherwise a single-validator planet loses its
        /// only validator.  The slashed amount is not restored.
        /// </para>
        /// </summary>
        /// <param name="newPublicKey">The new consensus public key.</param>
        /// <param name="height">The height of the block that executes the rotation.</param>
        internal void RotateConsensusKey(PublicKey newPublicKey, long height)
        {
            PublicKey = newPublicKey;
            CommissionPercentage = DefaultCommissionPercentage;
            CommissionPercentageLastUpdateHeight = height;
            Metadata.Jailed = false;
            Metadata.JailedUntil = -1L;
            Metadata.Tombstoned = false;
        }

        public new void Unjail(long height)
        {
            ValidatorRepository repository = Repository;
            var selfDelegation = FAVFromShare(repository.GetBond(this, Address).Share);
            if (MinSelfDelegation > selfDelegation)
            {
                throw new InvalidOperationException("The self-delegation is still below the minimum.");
            }

            base.Unjail(height);
        }

        public void Activate()
        {
            if (IsActive)
            {
                throw new InvalidOperationException("The validator is already active.");
            }

            ValidatorRepository repository = Repository;
            IsActive = true;
            Metadata.DelegationPoolAddress = ActiveDelegationPoolAddress;

            if (TotalDelegated.Sign > 0)
            {
                repository.TransferAsset(
                    InactiveDelegationPoolAddress,
                    ActiveDelegationPoolAddress,
                    TotalDelegated);
            }
        }

        public void Deactivate()
        {
            if (!IsActive)
            {
                throw new InvalidOperationException("The validator is already inactive.");
            }

            ValidatorRepository repository = Repository;
            IsActive = false;
            Metadata.DelegationPoolAddress = InactiveDelegationPoolAddress;

            if (TotalDelegated.Sign > 0)
            {
                repository.TransferAsset(
                    ActiveDelegationPoolAddress,
                    InactiveDelegationPoolAddress,
                    TotalDelegated);
            }
        }

        protected override void OnDelegationChanged(long height)
        {
            ValidatorRepository repository = Repository;

            if (Jailed)
            {
                return;
            }

            if (Validator.Power.IsZero)
            {
                repository.SetValidatorList(repository.GetValidatorList().RemoveValidator(Validator.PublicKey));
            }
            else
            {
                repository.SetValidatorList(repository.GetValidatorList().SetValidator(Validator));
            }

            // A validator whose consensus key has been rotated is not jailed for a low
            // self-delegation: its operator address is revoked, so it can neither delegate
            // more nor unjail, and the jail would last until the next hard fork.  Before any
            // rotation there is no record, so the rule is unchanged.
            if (repository.World.IsRevokedValidatorOperator(Address))
            {
                return;
            }

            var selfDelegation = FAVFromShare(repository.GetBond(this, Address).Share);
            if (MinSelfDelegation > selfDelegation && !Jailed)
            {
                Jail(height);
            }
        }

        protected override void OnEnjailed()
        {
            ValidatorRepository repository = Repository;
            repository.SetValidatorList(repository.GetValidatorList().RemoveValidator(Validator.PublicKey));
        }

        protected override void OnUnjailed()
        {
            ValidatorRepository repository = Repository;
            repository.SetValidatorList(repository.GetValidatorList().SetValidator(Validator));
        }

        public bool Equals(ValidatorDelegatee? other)
            => other is ValidatorDelegatee validatorDelegatee
            && Metadata.Equals(validatorDelegatee.Metadata)
            && PublicKey.Equals(validatorDelegatee.PublicKey)
            && IsActive == validatorDelegatee.IsActive
            && CommissionPercentage == validatorDelegatee.CommissionPercentage
            && CommissionPercentageLastUpdateHeight == validatorDelegatee.CommissionPercentageLastUpdateHeight;

        public bool Equals(IDelegatee? other)
            => Equals(other as ValidatorDelegatee);

        public override bool Equals(object? obj)
            => Equals(obj as ValidatorDelegatee);

        public override int GetHashCode()
            => HashCode.Combine(Address, AccountAddress);

        public static Address ActiveDelegationPoolAddress => new Address(
            ImmutableArray.Create<byte>(
                0x56, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x41));

        public static Address InactiveDelegationPoolAddress => new Address(
            ImmutableArray.Create<byte>(
                0x56, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x49));
    }
}
