using System;
using Bencodex.Types;
using Libplanet.Action;
using Libplanet.Action.State;
using Nekoyume.Action.Guild.Migration.LegacyModels;
using Nekoyume.Model.State;

namespace Nekoyume.Action.Guild.Migration
{
    // TODO: [GuildMigration] Remove this class when the migration is done.
    /// <summary>
    /// An action to migrate the delegation height.
    /// This action triggers the migration of the delegation height.
    /// </summary>
    [ActionType(TypeIdentifier)]
    public class MigrateDelegationHeight : ActionBase
    {
        public const string TypeIdentifier = "migrate_delegation_height";

        private const string HeightKey = "h";

        public long Height { get; private set; }

        public MigrateDelegationHeight()
        {
        }

        public MigrateDelegationHeight(long height)
        {
            Height = height;
        }

        public override IValue PlainValue => Dictionary.Empty
            .Add("type_id", TypeIdentifier)
            .Add("values", Dictionary.Empty
                .Add(HeightKey, Height));

        public override void LoadPlainValue(IValue plainValue)
        {
            if (plainValue is not Dictionary root ||
                !root.TryGetValue((Text)"values", out var rawValues) ||
                rawValues is not Dictionary values ||
                !values.TryGetValue((Text)HeightKey, out var rawHeight) ||
                rawHeight is not Integer height)
            {
                throw new InvalidCastException();
            }

            Height = height;
        }

        public override IWorld Execute(IActionContext context)
        {
            GasTracer.UseGas(1);

            var world = context.PreviousState;

            if (!TryGetAdminState(context, out AdminState adminState))
            {
                throw new InvalidOperationException("Couldn't find admin state");
            }

            if (context.Signer != adminState.AdminAddress)
            {
                throw new PermissionDeniedException(adminState, context.Signer);
            }

            // The consensus key rotation hard fork: an admin key seized before the protected
            // range could set a height far ahead and stop the reward allocation
            // (AllocateReward, AllocateGuildReward), and the rotation does not write the height
            // back.  Refused while (and after) the hard fork is in effect, as PromoteValidator
            // and ValidatorSetOperate are.  With neither the table nor the rotation summary,
            // nothing changes.
            if (Nekoyume.ValidatorDelegation.ConsensusKeyRotation.IsInEffect(world))
            {
                throw new InvalidOperationException(
                    "The delegation migration height cannot be changed during the consensus key "
                    + "rotation hard fork.");
            }

            return world.SetDelegationMigrationHeight(Height);
        }
    }
}
