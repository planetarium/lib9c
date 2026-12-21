using System;
using System.Collections.Generic;
using System.Linq;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Action;
using Libplanet.Crypto;
using Libplanet.Types.Consensus;
using Nekoyume.ValidatorDelegation;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.Model.Guild;
using Nekoyume.Module.Guild;
using Nekoyume.Action.Guild.Migration.LegacyModels;

namespace Nekoyume.Action.ValidatorDelegation
{
    public sealed class UpdateValidators : ActionBase
    {
        public UpdateValidators() { }

        public override IValue PlainValue => Null.Value;

        public override void LoadPlainValue(IValue plainValue)
        {
        }

        public override IWorld Execute(IActionContext context)
        {
            var world = context.PreviousState;

            // The consensus key rotation hard fork: the set is the table's key of this chain
            // (or, without the table, the summary's key) and nothing else.  Applied before the
            // migration height check (a leaked key could remove that height), and it never
            // throws: a key without a delegatee is simply left out.
            if (ConsensusKeyRotation.GetAllowedConsensusKeys(
                    world, context.Miner, context.LastCommit, context.BlockIndex) is { } allowed)
            {
                return ExecuteFiltered(world, context, allowed);
            }

            if (world.GetDelegationMigrationHeight() is null)
            {
                return world;
            }

            var prevValidators = world.GetValidatorSet().Validators;
            var repository = new ValidatorRepository(world, context);
            var validators = repository.GetValidatorList().ActiveSet();

            // Never write an empty validator set: the chain could not commit any further
            // block.  No block that has been committed so far wrote an empty set (the chain
            // would have halted), so this guard does not change the result of past blocks.
            if (validators.Count == 0)
            {
                return world;
            }

            // The consensus address of a validator may be a rotated one, while its delegatee
            // is stored under the operator address.
            var prevOperators = prevValidators
                .Select(v => world.ResolveValidatorOperator(v.OperatorAddress))
                .ToList();
            var operators = validators
                .Select(v => world.ResolveValidatorOperator(v.OperatorAddress))
                .ToList();

            foreach (var deactivated in prevOperators.Except(operators))
            {
                var validatorDelegatee = repository.GetDelegatee(deactivated);
                validatorDelegatee.Deactivate();
                repository.SetDelegatee(validatorDelegatee);
                var guildRepository = new GuildRepository(repository.World, repository.ActionContext);
                var guildDelegatee = guildRepository.GetDelegatee(deactivated);
                guildDelegatee.Deactivate();
                guildRepository.SetDelegatee(guildDelegatee);
                repository.UpdateWorld(guildRepository.World);
            }

            foreach (var activated in operators.Except(prevOperators))
            {
                var validatorDelegatee = repository.GetDelegatee(activated);
                validatorDelegatee.Activate();
                repository.SetDelegatee(validatorDelegatee);
                var guildRepository = new GuildRepository(repository.World, repository.ActionContext);
                var guildDelegatee = guildRepository.GetDelegatee(activated);
                guildDelegatee.Activate();
                guildRepository.SetDelegatee(guildDelegatee);
                repository.UpdateWorld(guildRepository.World);
            }

            return repository.World.SetValidatorSet(new ValidatorSet(validators));
        }

        /// <summary>
        /// Writes the set as the listed validators among <paramref name="allowed"/>; if none is
        /// listed (or the list cannot be read), the previous set among <paramref name="allowed"/>.
        /// A key not allowed is removed even then.  The set is never written empty.  The
        /// delegatees' active flags are updated only where they can be read.
        /// </summary>
        private static IWorld ExecuteFiltered(
            IWorld world, IActionContext context, ISet<PublicKey> allowed)
        {
            var prevValidators = world.GetValidatorSet().Validators;
            List<Validator> listed;
            try
            {
                // A list forged before the protected range may repeat a key or carry a power of
                // zero or less, which a ValidatorSet refuses: keep the first entry of each key
                // with a positive power.
                listed = new ValidatorRepository(world, context).GetValidatorList().ActiveSet()
                    .Where(v => allowed.Contains(v.PublicKey) && v.Power.Sign > 0)
                    .GroupBy(v => v.PublicKey)
                    .Select(g => g.First())
                    .ToList();
            }
            catch (Exception e) when (!RotationExceptionFilter.IsFatal(e))
            {
                listed = new List<Validator>();
            }

            var validators = listed.Count > 0
                ? listed
                : prevValidators.Where(v => allowed.Contains(v.PublicKey)).ToList();
            if (validators.Count == 0)
            {
                return world;
            }

            var prevOperators = prevValidators
                .Select(v => world.ResolveValidatorOperator(v.OperatorAddress))
                .ToList();
            var operators = validators
                .Select(v => world.ResolveValidatorOperator(v.OperatorAddress))
                .ToList();
            foreach (var deactivated in prevOperators.Except(operators))
            {
                world = TrySetActive(world, context, deactivated, active: false);
            }

            foreach (var activated in operators.Except(prevOperators))
            {
                world = TrySetActive(world, context, activated, active: true);
            }

            return world.SetValidatorSet(new ValidatorSet(validators));
        }

        private static IWorld TrySetActive(
            IWorld world, IActionContext context, Address operatorAddress, bool active)
        {
            try
            {
                var repository = new ValidatorRepository(world, context);
                if (!repository.TryGetDelegatee(operatorAddress, out var validatorDelegatee)
                    || validatorDelegatee.IsActive == active)
                {
                    return world;
                }

                if (active)
                {
                    validatorDelegatee.Activate();
                }
                else
                {
                    validatorDelegatee.Deactivate();
                }

                repository.SetDelegatee(validatorDelegatee);
                var guildRepository = new GuildRepository(repository.World, repository.ActionContext);
                if (guildRepository.TryGetDelegatee(operatorAddress, out var guildDelegatee))
                {
                    if (active)
                    {
                        guildDelegatee.Activate();
                    }
                    else
                    {
                        guildDelegatee.Deactivate();
                    }

                    guildRepository.SetDelegatee(guildDelegatee);
                }

                return guildRepository.World;
            }
            catch (Exception e) when (!RotationExceptionFilter.IsFatal(e))
            {
                // A delegatee that cannot be read (or a planted key without one) is skipped.
                return world;
            }
        }
    }
}
