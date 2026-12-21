#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Bencodex.Types;
using Lib9c;
using Libplanet.Action;
using Libplanet.Action.State;
using Libplanet.Types.Assets;
using Libplanet.Types.Consensus;
using Nekoyume.Action.Guild.Migration.LegacyModels;
using Nekoyume.Model.Guild;
using Nekoyume.Module;
using Nekoyume.Module.Guild;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;

namespace Nekoyume.Action.ValidatorDelegation
{
    /// <summary>
    /// A begin-block policy action that executes the validator consensus key rotations of
    /// <see cref="ConsensusKeyRotation.Entries"/>.
    /// <para>
    /// It must be the very first begin-block action so that the rewards of the activation
    /// block already go to the reward recipient.
    /// </para>
    /// <para>
    /// An entry is applied in a block within
    /// [<c>ActivationHeight</c>, <c>ActivationHeight + ActivationWindow</c>] whose miner is the
    /// entry's old or new consensus address, unless the state is already what the rotation
    /// writes.  It overwrites the rotation record and re-keys the delegatee whatever its key is,
    /// so a state written beforehand by a leaked key cannot make it skip.  If the rotation fails
    /// (throws), it is retried in every block of the window; after the window nothing happens.
    /// </para>
    /// <para>
    /// The operator's pending self-delegation rewards are not claimed (see the comment in the
    /// rotation); they stay in the distribution pools and can only be paid to the reward
    /// recipient.
    /// </para>
    /// </summary>
    public sealed class RotateValidatorConsensusKey : ActionBase
    {
        /// <summary>
        /// Creates a new instance of <see cref="RotateValidatorConsensusKey"/>.
        /// </summary>
        public RotateValidatorConsensusKey()
        {
        }

        /// <inheritdoc cref="IAction.PlainValue"/>
        public override IValue PlainValue => Null.Value;

        /// <inheritdoc cref="IAction.LoadPlainValue(IValue)"/>
        public override void LoadPlainValue(IValue plainValue)
        {
            // Method intentionally left empty.
        }

        /// <inheritdoc cref="IAction.Execute(IActionContext)"/>
        public override IWorld Execute(IActionContext context)
        {
            var world = context.PreviousState;
            var entries = ConsensusKeyRotation.Entries;

            if (entries.Count == 0)
            {
                return world;
            }

            // The delegation migration height is not checked: it is an ordinary state that the
            // leaked patch operator key could remove before F to make the rotation skip.  A
            // chain without the delegation has no delegatee, so the rotation fails there and
            // changes nothing.

            foreach (var entry in entries)
            {
                // The chain is told by the block's miner (the old or the new consensus address
                // of the entry), and the rotation is applied unless it already is, whatever the
                // delegatee's public key is.  Nothing here depends on a state that the leaked
                // patch operator key could have written before the rotation (it could change or
                // remove the delegatee's key to make the rotation skip, and the chain stop at
                // F + 1).
                if (!ConsensusKeyRotation.IsInActivationWindow(entry, context.BlockIndex)
                    || !ConsensusKeyRotation.IsMinerOfEntry(entry, context.Miner)
                    || IsApplied(world, context, entry))
                {
                    continue;
                }

                world = Rotate(world, context, entry);
            }

            return world;
        }

        /// <summary>
        /// Whether the state is already what rotating <paramref name="entry"/> writes: the
        /// record, the delegatee's new key, the reward address, and the consensus set.
        /// </summary>
        private static bool IsApplied(
            IWorld world, IActionContext context, ConsensusKeyRotation.Entry entry)
        {
            if (!world.TryGetValidatorKeyRotationRecord(entry.Operator, out var record)
                || !record.NewPublicKey.Equals(entry.NewPublicKey)
                || !record.RewardRecipient.Equals(entry.RewardRecipient)
                || !record.Revoked)
            {
                return false;
            }

            var repository = new ValidatorRepository(world, context);
            if (!repository.TryGetDelegatee(entry.Operator, out var delegatee)
                || !delegatee.PublicKey.Equals(entry.NewPublicKey)
                || !repository.GetDelegator(entry.Operator).Metadata.RewardAddress
                    .Equals(entry.RewardRecipient))
            {
                return false;
            }

            var validatorSet = world.GetValidatorSet();
            return validatorSet.ContainsPublicKey(entry.NewPublicKey)
                && !validatorSet.ContainsPublicKey(entry.OldPublicKey);
        }

        private static IWorld Rotate(
            IWorld world, IActionContext context, ConsensusKeyRotation.Entry entry)
        {
            var height = context.BlockIndex;
            var operatorAddress = entry.Operator;
            var rewardRecipient = entry.RewardRecipient;

            // A delegatee at the new consensus address (it could only have been planted before
            // the protected range) used to make the rotation fail here.  It no longer does: the
            // consensus set is filtered to the table's key in every block
            // (UpdateValidators), so such a delegatee can never sign, and failing would only let
            // it stop the rotation.

            // 1. Record the rotation first, so that every reward recipient lookup below
            //    (and in the following policy actions of this block) sees the new recipient.
            world = world.SetValidatorKeyRotation(entry, height);

            // 2. Re-key the validator delegatee: new public key, default commission,
            //    jailed/tombstoned cleared.
            var validatorRepository = new ValidatorRepository(world, context);
            var validatorDelegatee = validatorRepository.GetDelegatee(operatorAddress);
            var power = validatorDelegatee.Power;
            if (power.IsZero)
            {
                throw new InvalidOperationException(
                    "The validator to rotate has no voting power.");
            }

            // The delegatee's key is normally the old key; if it is something else (written
            // before the rotation), that key is replaced as well.
            var currentKey = validatorDelegatee.PublicKey;
            validatorDelegatee.RotateConsensusKey(entry.NewPublicKey, height);
            validatorRepository.SetDelegatee(validatorDelegatee);

            // 3. Replace the old public key with the new one in the validator list.
            var validatorList = ReadValidatorList(validatorRepository)
                .RemoveValidator(entry.OldPublicKey)
                .RemoveValidator(currentKey)
                .SetValidator(new Validator(entry.NewPublicKey, power));
            validatorRepository.SetValidatorList(validatorList);

            // 4. Redirect the self-delegation rewards (validator side) to the recipient.
            //    The pending rewards are NOT claimed here: claiming starts a new reward period
            //    at this height before the begin-block reward allocation of this block, and a
            //    delegator that moves later in this block would then be paid this block's
            //    rewards twice.  The pending share stays in the distribution pool, and the only
            //    way out of the pool is the delegator's reward address, which is now the
            //    recipient.
            var validatorDelegator = validatorRepository.GetDelegator(operatorAddress);
            validatorDelegator.Metadata.RewardAddress = rewardRecipient;
            validatorRepository.SetDelegator(validatorDelegator);

            // 5. Same for the guild side.
            var guildRepository = new GuildRepository(validatorRepository.World, context);
            if (guildRepository.TryGetDelegatee(operatorAddress, out var guildDelegatee))
            {
                guildDelegatee.Metadata.Jailed = false;
                guildDelegatee.Metadata.JailedUntil = -1L;
                guildDelegatee.Metadata.Tombstoned = false;
                guildRepository.SetDelegatee(guildDelegatee);

                // Same as above: only the reward address is changed, nothing is claimed.
                var guildDelegator = guildRepository.GetDelegator(operatorAddress);
                guildDelegator.Metadata.RewardAddress = rewardRecipient;
                guildRepository.SetDelegator(guildDelegator);
            }

            world = guildRepository.World;

            // 6. Write the consensus validator set in the same block.  The end-block
            //    UpdateValidators then sees the same set and list, so it does not bring the old
            //    key back.  Only the old key is replaced; other validators are left as they are.
            var validatorSet = world.GetValidatorSet();
            if (validatorSet.ContainsPublicKey(entry.OldPublicKey)
                || validatorSet.ContainsPublicKey(currentKey))
            {
                var validators = validatorSet.Validators
                    .Where(v => !v.PublicKey.Equals(entry.OldPublicKey)
                        && !v.PublicKey.Equals(currentKey)
                        && !v.PublicKey.Equals(entry.NewPublicKey))
                    .Append(new Validator(entry.NewPublicKey, power))
                    .ToList();
                world = world.SetValidatorSet(new ValidatorSet(validators));
            }

            // 7. Sweep the operator's balances to the reward recipient.  This part is optional:
            //    the steps above are what the chain needs to go on with the new key, and they
            //    must not be undone because of a state this step reads that the leaked patch
            //    operator key could have broken (the gold currency state is an ordinary legacy
            //    state).  A currency that cannot be read is skipped.
            var currencies = new List<Currency> { Currencies.Mead, Currencies.GuildGold };
            if (TryGetGoldCurrency(world) is { } gold)
            {
                currencies.Insert(0, gold);
            }

            foreach (var currency in currencies)
            {
                var balance = world.GetBalance(operatorAddress, currency);
                if (balance.Sign > 0)
                {
                    world = world.TransferAsset(context, operatorAddress, rewardRecipient, balance);
                }
            }

            return world;
        }

        private static Currency? TryGetGoldCurrency(IWorld world)
        {
            // The gold currency state is an ordinary legacy state; these are what reading a
            // missing or malformed one throws.
            try
            {
                return world.GetGoldCurrency();
            }
            catch (Exception e) when (
                e is InvalidOperationException
                    or InvalidCastException
                    or KeyNotFoundException
                    or ArgumentException
                    or FormatException
                    or OverflowException
                    or NullReferenceException)
            {
                return null;
            }
        }

        private static ValidatorList ReadValidatorList(ValidatorRepository repository)
        {
            // A malformed list (written before the protected range) reads as empty; the
            // rotation then writes a list with the new key only.
            try
            {
                return repository.GetValidatorList();
            }
            catch (Exception e) when (
                e is InvalidCastException
                    or KeyNotFoundException
                    or ArgumentException
                    or FormatException
                    or OverflowException
                    or IndexOutOfRangeException
                    or NullReferenceException)
            {
                return new ValidatorList();
            }
        }
    }
}
