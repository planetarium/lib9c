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
    /// The leaked patch operator key could write any state before the protected range (S), and
    /// the leaked validator key can propose blocks.  So the rotation follows one principle: it
    /// does not decide anything from a state the attacker could have written, it writes the
    /// final state over whatever is there, and it never throws.
    /// <list type="bullet">
    /// <item><description>It runs in every block of
    /// [<c>ActivationHeight</c>, <c>ActivationHeight + ActivationWindow</c>] of the entry's
    /// chain: the miner is the entry's old or new consensus address, or the block's last commit
    /// is signed by its old or new key (<see cref="ConsensusKeyRotation.IsBlockOfEntry"/>; the
    /// block, not the state, and the leaked key cannot avoid it by mining with another key),
    /// and every run
    /// writes the same values (heights are the entry's activation height), so running again in
    /// a later block of the window changes nothing.</description></item>
    /// <item><description>It overwrites: the record, the alias, the summary (this entry only),
    /// the validator list (the new key only, among the keys of this chain's table) and the
    /// consensus set (the new key only).  The voting power is the old key's current one if it
    /// can be read and is positive, otherwise 1.</description></item>
    /// <item><description>Moving the ledger is a side job done only if it can be read: the
    /// delegatee's key and commission, the reward addresses of the operator's delegators, and
    /// the operator's balances.  Anything that cannot be read is skipped.</description></item>
    /// </list>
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

            foreach (var entry in entries)
            {
                if (ConsensusKeyRotation.IsInActivationWindow(entry, context.BlockIndex)
                    && ConsensusKeyRotation.IsBlockOfEntry(
                        entry, context.Miner, context.LastCommit))
                {
                    world = Rotate(world, context, entry);
                }
            }

            return world;
        }

        private static IWorld Rotate(
            IWorld world, IActionContext context, ConsensusKeyRotation.Entry entry)
        {
            var operatorAddress = entry.Operator;
            var rewardRecipient = entry.RewardRecipient;
            var height = entry.ActivationHeight;

            // The voting power to carry over: the old key's current power if it can be read
            // and is positive (the delegatee's, else the consensus set's), otherwise 1.
            var power = TryRead(() => new ValidatorRepository(world, context)
                .GetDelegatee(operatorAddress).Power);
            if (power is not { Sign: > 0 })
            {
                power = TryRead(() => world.GetValidatorSet().Validators
                    .Where(v => v.PublicKey.Equals(entry.OldPublicKey))
                    .Select(v => v.Power)
                    .FirstOrDefault());
            }

            var newValidator = new Validator(
                entry.NewPublicKey,
                power is { Sign: > 0 } p ? p : System.Numerics.BigInteger.One);

            // 1. The rotation record, the alias, the count and the summary (this entry only),
            //    written first so that every lookup below and in the following policy actions
            //    of this block sees them.
            world = world.SetValidatorKeyRotation(entry, height);

            // 2. The validator list: every key of this chain's table entries is removed, and the
            //    new key is set.  A list that cannot be read is replaced.
            var chainKeys = ConsensusKeyRotation.Entries
                .Where(e => e.Operator.Equals(operatorAddress))
                .SelectMany(e => new[] { e.OldPublicKey, e.NewPublicKey })
                .ToHashSet();
            var list = TryRead(() => new ValidatorRepository(world, context).GetValidatorList())
                ?? new ValidatorList();
            foreach (var key in chainKeys)
            {
                list = list.RemoveValidator(key);
            }

            var listRepository = new ValidatorRepository(world, context);
            listRepository.SetValidatorList(list.SetValidator(newValidator));
            world = listRepository.World;

            // 3. The consensus set of this chain: the new key only.  The end-block
            //    UpdateValidators keeps it so (it filters the set to the table's key).
            world = world.SetValidatorSet(new ValidatorSet(new List<Validator> { newValidator }));

            // 4. Side jobs on the ledger, each only if it can be read.
            world = TryUpdate(world, w =>
            {
                // The delegatee: new key, default commission, jailed/tombstoned cleared.
                var repository = new ValidatorRepository(w, context);
                var delegatee = repository.GetDelegatee(operatorAddress);
                delegatee.RotateConsensusKey(entry.NewPublicKey, height);
                repository.SetDelegatee(delegatee);
                return repository.World;
            });

            // The reward addresses of the operator's delegators.  The pending rewards are NOT
            // claimed: claiming starts a new reward period at this height before the begin-block
            // reward allocation of this block, and a delegator that moves later in this block
            // would then be paid this block's rewards twice.  The pending share stays in the
            // distribution pool, and the only way out of it is the reward address.
            world = TryUpdate(world, w =>
            {
                var repository = new ValidatorRepository(w, context);
                var delegator = repository.GetDelegator(operatorAddress);
                delegator.Metadata.RewardAddress = rewardRecipient;
                repository.SetDelegator(delegator);
                return repository.World;
            });
            world = TryUpdate(world, w =>
            {
                var guildRepository = new GuildRepository(w, context);
                if (!guildRepository.TryGetDelegatee(operatorAddress, out var guildDelegatee))
                {
                    return w;
                }

                guildDelegatee.Metadata.Jailed = false;
                guildDelegatee.Metadata.JailedUntil = -1L;
                guildDelegatee.Metadata.Tombstoned = false;
                guildRepository.SetDelegatee(guildDelegatee);
                var guildDelegator = guildRepository.GetDelegator(operatorAddress);
                guildDelegator.Metadata.RewardAddress = rewardRecipient;
                guildRepository.SetDelegator(guildDelegator);
                return guildRepository.World;
            });

            // The operator's balances, each currency on its own.
            var currencies = new List<Currency> { Currencies.Mead, Currencies.GuildGold };
            if (TryRead(() => (Currency?)world.GetGoldCurrency()) is { } gold)
            {
                currencies.Insert(0, gold);
            }

            foreach (var currency in currencies)
            {
                world = TryUpdate(world, w =>
                {
                    var balance = w.GetBalance(operatorAddress, currency);
                    return balance.Sign > 0
                        ? w.TransferAsset(context, operatorAddress, rewardRecipient, balance)
                        : w;
                });
            }

            return world;
        }

        /// <summary>
        /// Reads a value that may be missing or malformed (written by a leaked key before the
        /// protected range); a failure reads as <see langword="null"/>.  The rotation must never
        /// throw, so every exception of the read is caught; the result is deterministic.
        /// </summary>
        private static T? TryRead<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (!IsFatal(e))
            {
                return default;
            }
        }

        /// <summary>
        /// Runs a side job of the rotation; if it throws (a ledger that cannot be read), the
        /// world is left as it was before the job.
        /// </summary>
        private static IWorld TryUpdate(IWorld world, Func<IWorld, IWorld> update)
        {
            try
            {
                return update(world);
            }
            catch (Exception e) when (!IsFatal(e))
            {
                return world;
            }
        }

        /// <summary>
        /// The exception that is rethrown instead of skipping a side job.  Libplanet's
        /// ActionEvaluator rethrows only <see cref="OutOfMemoryException"/> as it is and treats
        /// every other exception as a failure of the action, so this does the same: an
        /// out-of-memory error stops the evaluation, and any other exception only skips the
        /// side job (the rotation itself has been written before).
        /// </summary>
        private static bool IsFatal(Exception e) => e is OutOfMemoryException;
    }
}
