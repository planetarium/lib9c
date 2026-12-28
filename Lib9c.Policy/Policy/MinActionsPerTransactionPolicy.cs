namespace Nekoyume.Blockchain.Policy
{
    /// <summary>
    /// The minimum number of actions that a transaction in a block must carry.  A value of
    /// <c>0</c> means that the rule is off and transactions without any action are accepted,
    /// as before.
    /// </summary>
    /// <remarks>
    /// This is a block validation rule: it is checked for every transaction of every block
    /// that a node appends, so the start index of each planet must be after the last block
    /// that already contains a transaction without any action (Odin #20,777,724 and Heimdall
    /// #12,267,216 as of 2026-12-27), and after every validator runs a version with this rule.
    /// </remarks>
    public sealed class MinActionsPerTransactionPolicy : VariableSubPolicy<int>
    {
        /// <summary>
        /// The minimum number of actions once the rule is on.
        /// </summary>
        public const int MinimumActions = 1;

        /// <summary>
        /// The first Odin block index where <see cref="MinimumActions"/> applies.
        /// </summary>
        public const long OdinStartIndex = 20_975_300L;

        /// <summary>
        /// The first Heimdall block index where <see cref="MinimumActions"/> applies.
        /// </summary>
        public const long HeimdallStartIndex = 12_463_600L;

        /// <summary>
        /// The first block index of the Odin internal network where
        /// <see cref="MinimumActions"/> applies.
        /// </summary>
        public const long OdinInternalStartIndex = 21_030_000L;

        /// <summary>
        /// The first block index of the Heimdall internal network where
        /// <see cref="MinimumActions"/> applies.
        /// </summary>
        public const long HeimdallInternalStartIndex = 12_514_600L;

        private MinActionsPerTransactionPolicy(int defaultValue)
            : base(defaultValue)
        {
        }

        private MinActionsPerTransactionPolicy(
            MinActionsPerTransactionPolicy minActionsPerTransactionPolicy,
            SpannedSubPolicy<int> spannedSubPolicy)
            : base(minActionsPerTransactionPolicy, spannedSubPolicy)
        {
        }

        /// <summary>
        /// The rule is off.
        /// </summary>
        public static IVariableSubPolicy<int> Default =>
            new MinActionsPerTransactionPolicy(0);

        /// <summary>
        /// Odin mainnet: on from <see cref="OdinStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<int> Odin =>
            Default
                .Add(new SpannedSubPolicy<int>(
                    startIndex: OdinStartIndex,
                    value: MinimumActions));

        /// <summary>
        /// Heimdall mainnet: on from <see cref="HeimdallStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<int> Heimdall =>
            Default
                .Add(new SpannedSubPolicy<int>(
                    startIndex: HeimdallStartIndex,
                    value: MinimumActions));

        /// <summary>
        /// Odin internal network: on from <see cref="OdinInternalStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<int> OdinInternal =>
            Default
                .Add(new SpannedSubPolicy<int>(
                    startIndex: OdinInternalStartIndex,
                    value: MinimumActions));

        /// <summary>
        /// Heimdall internal network: on from <see cref="HeimdallInternalStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<int> HeimdallInternal =>
            Default
                .Add(new SpannedSubPolicy<int>(
                    startIndex: HeimdallInternalStartIndex,
                    value: MinimumActions));
    }
}
