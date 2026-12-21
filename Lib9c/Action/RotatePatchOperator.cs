#nullable enable
using Bencodex.Types;
using Libplanet.Action;
using Libplanet.Action.State;
using Nekoyume.Module;

namespace Nekoyume.Action
{
    /// <summary>
    /// A begin-block policy action that executes the patch operator rotations of
    /// <see cref="PatchOperatorRotation.Entries"/>.
    /// <para>
    /// An entry is applied when the block index is within its activation window, the chain is
    /// the entry's chain (<see cref="PatchOperatorRotation.IsEntryOfThisChain"/>), and the
    /// current patch operator is the entry's old operator.  After that the current operator is
    /// the new one, so the entry is never applied again.  It is a separate action from
    /// <see cref="ValidatorDelegation.RotateValidatorConsensusKey"/> so that a failure of one
    /// rotation (a policy action that throws is reverted alone) does not undo the other.
    /// </para>
    /// <para>
    /// The old operator's balances are not moved: it is an ordinary account (see the report);
    /// its transactions are rejected by the block policy from the next block.
    /// </para>
    /// </summary>
    public sealed class RotatePatchOperator : ActionBase
    {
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
            var entries = PatchOperatorRotation.Entries;
            if (entries.Count == 0)
            {
                return world;
            }

            foreach (var entry in entries)
            {
                if (!PatchOperatorRotation.IsInActivationWindow(entry, context.BlockIndex)
                    || !PatchOperatorRotation.IsEntryOfThisChain(world, entry)
                    || !world.GetPatchOperator().Equals(entry.OldOperator))
                {
                    continue;
                }

                world = world.SetPatchOperatorRotation(entry, context.BlockIndex);
            }

            return world;
        }
    }
}
