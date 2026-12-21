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
    /// An entry is applied in every block within its activation window that belongs to the
    /// entry's chain (<see cref="PatchOperatorRotation.IsBlockOfChain"/>: the miner or a signer
    /// of the last commit).  It writes the
    /// admin state, the record and the revoked mark over whatever is there, with the entry's
    /// height, so a repeated run writes the same values.  The old operator key may be leaked and could
    /// write any state before the rotation, so the rotation depends on nothing it could write:
    /// not on the current operator, not on a validator delegatee, not on a revoked mark.  After
    /// the rotation the state patch actions cannot write the rotation account or the admin
    /// state (<see cref="PatchOperatorModule.ThrowIfProtectedStateTarget"/>).  Within the window an
    /// admin state renewed by the admin is written back to the table's value in the next block
    /// (the window is 3600 blocks, about 8 hours).
    /// </para>
    /// <para>
    /// It is a separate action from
    /// <see cref="ValidatorDelegation.RotateValidatorConsensusKey"/> so that a failure of one
    /// rotation (a policy action that throws is reverted alone) does not undo the other.
    /// </para>
    /// <para>
    /// The old operator's balances are not moved: it is an ordinary account; its transactions
    /// are rejected by the block policy from the block after the rotation.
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
                    || !PatchOperatorRotation.IsBlockOfChain(
                        entry, context.Miner, context.LastCommit))
                {
                    continue;
                }

                // Written in every block of the window of the chain, with the entry's
                // height, so a repeated run writes the same values; nothing is read to decide.
                world = world.ApplyPatchOperatorRotation(entry, entry.ActivationHeight);
            }

            return world;
        }
    }
}
