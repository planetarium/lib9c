#nullable enable
using System;
using System.Linq;
using Bencodex.Types;
using Lib9c;
using Libplanet.Action;
using Libplanet.Action.State;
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
    /// An entry is applied when the block index is within
    /// [<c>ActivationHeight</c>, <c>ActivationHeight + ActivationWindow</c>] and the validator
    /// delegatee of the operator still has the old public key.  After the rotation the
    /// delegatee has the new public key, so the entry is never applied again.  If the rotation
    /// fails (throws) at the activation height, it is retried in every block of the window;
    /// after the window nothing happens.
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

            if (world.GetDelegationMigrationHeight() is null)
            {
                return world;
            }

            foreach (var entry in entries)
            {
                if (!ConsensusKeyRotation.IsInActivationWindow(entry, context.BlockIndex))
                {
                    continue;
                }

                var repository = new ValidatorRepository(world, context);
                if (!repository.TryGetDelegatee(entry.Operator, out var delegatee)
                    || !delegatee.PublicKey.Equals(entry.OldPublicKey))
                {
                    continue;
                }

                world = Rotate(world, context, entry);
            }

            return world;
        }

        private static IWorld Rotate(
            IWorld world, IActionContext context, ConsensusKeyRotation.Entry entry)
        {
            var height = context.BlockIndex;
            var operatorAddress = entry.Operator;
            var rewardRecipient = entry.RewardRecipient;

            var checkRepository = new ValidatorRepository(world, context);
            if (checkRepository.TryGetDelegatee(entry.NewConsensusAddress, out _))
            {
                throw new InvalidOperationException(
                    "The new consensus address already has a validator delegatee.");
            }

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

            validatorDelegatee.RotateConsensusKey(entry.NewPublicKey, height);
            validatorRepository.SetDelegatee(validatorDelegatee);

            // 3. Replace the old public key with the new one in the validator list.
            var validatorList = validatorRepository.GetValidatorList()
                .RemoveValidator(entry.OldPublicKey)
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
            if (validatorSet.ContainsPublicKey(entry.OldPublicKey))
            {
                var validators = validatorSet.Validators
                    .Where(v => !v.PublicKey.Equals(entry.OldPublicKey))
                    .Append(new Validator(entry.NewPublicKey, power))
                    .ToList();
                world = world.SetValidatorSet(new ValidatorSet(validators));
            }

            // 7. Sweep the operator's balances to the reward recipient.
            var currencies = new[]
            {
                world.GetGoldCurrency(),
                Currencies.Mead,
                Currencies.GuildGold,
            };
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
    }
}
