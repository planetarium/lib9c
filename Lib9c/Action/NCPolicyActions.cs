#nullable enable
using System.Collections.Immutable;
using Libplanet.Action;
using Nekoyume.Action.ValidatorDelegation;

namespace Nekoyume.Action
{
    /// <summary>
    /// The single source of the policy (block / tx) actions of Nine Chronicles.
    /// Both the block policy (<c>BlockPolicySource</c>) and the pluggable action evaluator
    /// (<c>PluginActionEvaluator</c>) build their registries here, so the two lists can never
    /// drift apart.
    /// </summary>
    public static class NCPolicyActions
    {
        /// <summary>
        /// Creates a new <see cref="PolicyActionsRegistry"/> with the policy actions.
        /// </summary>
        /// <returns>A new registry.</returns>
        public static PolicyActionsRegistry CreateRegistry()
            => new PolicyActionsRegistry(
                beginBlockActions: new IAction[]
                {
                    // Must be the first begin-block action, so that the rewards of the
                    // activation block already go to the reward recipient.
                    new RotateValidatorConsensusKey(),

                    // The patch operator rotation of the same hard fork (table / state patch
                    // actions read the operator from the state it writes).
                    new RotatePatchOperator(),

                    // SlashValidator is disabled: punishment brings no benefit to
                    // single-validator planets and only leaves a path to halt the chain with an
                    // evidence forged by a compromised consensus key.
                    // new SlashValidator(),
                    new AllocateGuildReward(),
                    new AllocateReward(),
                }.ToImmutableArray(),
                endBlockActions: new IAction[]
                {
                    new UpdateValidators(),
                    new RecordProposer(),
                    new RewardGold(),
                }.ToImmutableArray(),
                beginTxActions: new IAction[]
                {
                    new Mortgage(),
                }.ToImmutableArray(),
                endTxActions: new IAction[]
                {
                    new Reward(),
                    new Refund(),
                }.ToImmutableArray());
    }
}
