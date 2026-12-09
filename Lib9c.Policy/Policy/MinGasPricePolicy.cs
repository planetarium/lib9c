namespace Nekoyume.Blockchain.Policy
{
    /// <summary>
    /// The minimum gas price, in the smallest unit of <see cref="Lib9c.Currencies.Mead"/>
    /// (10^-18 Mead), that a transaction in a block must carry.  A value of <c>0</c> means
    /// that the rule is off and only negative gas prices and limits are refused, as before.
    /// </summary>
    /// <remarks>
    /// This is a block validation rule: it is checked for every transaction of every block
    /// that a node appends, so the start index of each planet must be at or after the last
    /// block that already contains a transaction below the minimum.
    /// </remarks>
    public sealed class MinGasPricePolicy : VariableSubPolicy<long>
    {
        /// <summary>
        /// The minimum gas price once the rule is on: 0.00001 Mead.
        /// </summary>
        public const long MinimumGasPrice = 10_000_000_000_000L;

        /// <summary>
        /// The first Odin block index where <see cref="MinimumGasPrice"/> applies.
        /// </summary>
        public const long OdinStartIndex = 20_567_035L;

        /// <summary>
        /// The first Heimdall block index where <see cref="MinimumGasPrice"/> applies.
        /// </summary>
        public const long HeimdallStartIndex = 12_057_539L;

        private MinGasPricePolicy(long defaultValue)
            : base(defaultValue)
        {
        }

        private MinGasPricePolicy(
            MinGasPricePolicy minGasPricePolicy,
            SpannedSubPolicy<long> spannedSubPolicy)
            : base(minGasPricePolicy, spannedSubPolicy)
        {
        }

        /// <summary>
        /// The rule is off.
        /// </summary>
        public static IVariableSubPolicy<long> Default =>
            new MinGasPricePolicy(0L);

        /// <summary>
        /// Odin mainnet: on from <see cref="OdinStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<long> Odin =>
            Default
                .Add(new SpannedSubPolicy<long>(
                    startIndex: OdinStartIndex,
                    value: MinimumGasPrice));

        /// <summary>
        /// Heimdall mainnet: on from <see cref="HeimdallStartIndex"/>.
        /// </summary>
        public static IVariableSubPolicy<long> Heimdall =>
            Default
                .Add(new SpannedSubPolicy<long>(
                    startIndex: HeimdallStartIndex,
                    value: MinimumGasPrice));

        /// <summary>
        /// Thor mainnet: off.
        /// </summary>
        public static IVariableSubPolicy<long> Thor =>
            Default;

        /// <summary>
        /// Odin internal network: off.
        /// </summary>
        public static IVariableSubPolicy<long> OdinInternal =>
            Default;

        /// <summary>
        /// Heimdall internal network: off.
        /// </summary>
        public static IVariableSubPolicy<long> HeimdallInternal =>
            Default;

        /// <summary>
        /// Thor internal network: off.
        /// </summary>
        public static IVariableSubPolicy<long> ThorInternal =>
            Default;
    }
}
