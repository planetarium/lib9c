using System.Linq;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Action;
using Libplanet.Types.Consensus;
using Nekoyume.ValidatorDelegation;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.Model.Guild;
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

            if (world.GetDelegationMigrationHeight() is null)
            {
                return world;
            }

            var prevValidators = world.GetValidatorSet().Validators;
            var repository = new ValidatorRepository(world, context);
            var validators = repository.GetValidatorList().ActiveSet();

            // The consensus key rotation hard fork: only the table's key of this chain (or,
            // without the table, the summary's keys) may be in the set, so a validator planted
            // or hidden by a leaked state-writing key never comes into it.  Without a table and
            // a summary nothing is filtered.
            if (ConsensusKeyRotation.GetAllowedConsensusKeys(
                    world, context.Miner, context.BlockIndex) is { } allowed)
            {
                validators = validators.Where(v => allowed.Contains(v.PublicKey)).ToList();
            }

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
    }
}
