using System;
using System.Collections.Immutable;
using Lib9c;
using Libplanet.Action;
using Libplanet.Action.Loader;
using Libplanet.Action.State;
using Libplanet.Blockchain;
using Libplanet.Blockchain.Policies;
using Libplanet.Types.Assets;
using Libplanet.Types.Blocks;
using Libplanet.Types.Tx;
using Nekoyume.Action;
using Nekoyume.Action.Loader;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Serilog;

#if UNITY_EDITOR || UNITY_STANDALONE
using UniRx;
#else
#endif

#if LIB9C_DEV_EXTENSIONS || UNITY_EDITOR
using Lib9c.DevExtensions;
using Lib9c.DevExtensions.Model;
#endif

namespace Nekoyume.Blockchain.Policy
{
    public partial class BlockPolicySource
    {
        public static int MaxTransactionsPerBlock;

        public const int DefaultMaxTransactionsPerBlock = 200;

        public static readonly TimeSpan BlockInterval = TimeSpan.FromSeconds(8);

        private readonly IActionLoader _actionLoader;

        public BlockPolicySource(
            IActionLoader? actionLoader = null,
            int? maxTransactionPerBlock = null)
        {
            _actionLoader = actionLoader ?? new NCActionLoader();
            MaxTransactionsPerBlock = Math.Min(
                maxTransactionPerBlock ?? DefaultMaxTransactionsPerBlock,
                DefaultMaxTransactionsPerBlock);
        }

        /// <summary>
        /// Creates an <see cref="IBlockPolicy{T}"/> instance for Odin mainnet.
        /// </summary>
        public IBlockPolicy GetPolicy() => GetPolicy(Planet.Odin);

        /// <summary>
        /// Creates an <see cref="IBlockPolicy{T}"/> instance for the given planet.
        /// </summary>
        public IBlockPolicy GetPolicy(Planet planet)
        {
            return planet switch
            {
                Planet.Odin => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.Odin,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Odin,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Odin,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.Odin,
                    minGasPricePolicy: MinGasPricePolicy.Odin
                ),
                Planet.OdinInternal => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.OdinInternal,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Odin,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Odin,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.OdinInternal,
                    minGasPricePolicy: MinGasPricePolicy.OdinInternal
                ),
                Planet.Heimdall => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.Heimdall,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Heimdall,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Heimdall,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.Heimdall,
                    minGasPricePolicy: MinGasPricePolicy.Heimdall
                ),
                Planet.HeimdallInternal => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.Heimdall,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Heimdall,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Heimdall,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.HeimdallInternal,
                    minGasPricePolicy: MinGasPricePolicy.HeimdallInternal
                ),
                Planet.Thor => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.Thor,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Thor,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Thor,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.Thor,
                    minGasPricePolicy: MinGasPricePolicy.Thor
                ),
                Planet.ThorInternal => GetPolicy(
                    maxTransactionsBytesPolicy: MaxTransactionsBytesPolicy.Thor,
                    minTransactionsPerBlockPolicy: MinTransactionsPerBlockPolicy.Thor,
                    maxTransactionsPerBlockPolicy: MaxTransactionsPerBlockPolicy.Thor,
                    maxTransactionsPerSignerPerBlockPolicy: MaxTransactionsPerSignerPerBlockPolicy.ThorInternal,
                    minGasPricePolicy: MinGasPricePolicy.ThorInternal
                ),
                _ => throw new ArgumentException(
                    $"Can't retrieve policy for given planet ({planet})",
                    nameof(planet)
                ),
            };
        }

        /// <summary>
        /// Gets a <see cref="BlockPolicy"/> constructed from given parameters.
        /// </summary>
        /// <param name="minimumDifficulty">The minimum difficulty that a <see cref="Block{T}"/>
        /// can have.  This is ignored for genesis blocks.</param>
        /// <param name="minTransactionsPerBlockPolicy">Used for minimum number of transactions
        /// required per block.</param>
        /// <param name="maxTransactionsPerBlockPolicy">The maximum number of
        /// <see cref="Transaction{T}"/>s that a <see cref="Block{T}"/> can have.</param>
        /// <param name="maxTransactionsPerSignerPerBlockPolicy">The maximum number of
        /// <see cref="Transaction{T}"/>s from a single miner that a <see cref="Block{T}"/>
        /// can have.</param>
        /// <param name="minGasPricePolicy">The minimum gas price that every transaction of
        /// a block must carry, by block index.  <see langword="null"/> means
        /// <see cref="MinGasPricePolicy.Default"/> (off).</param>
        /// <returns>A <see cref="BlockPolicy"/> constructed from given parameters.</returns>
        internal IBlockPolicy GetPolicy(
            IVariableSubPolicy<long> maxTransactionsBytesPolicy,
            IVariableSubPolicy<int> minTransactionsPerBlockPolicy,
            IVariableSubPolicy<int> maxTransactionsPerBlockPolicy,
            IVariableSubPolicy<int> maxTransactionsPerSignerPerBlockPolicy,
            IVariableSubPolicy<long>? minGasPricePolicy = null)
        {
#if LIB9C_DEV_EXTENSIONS || UNITY_EDITOR
            var data = TestbedHelper.LoadData<TestbedCreateAvatar>("TestbedCreateAvatar");
             return new DebugPolicy();
#else
            ReportRotationTableProblem();
            maxTransactionsBytesPolicy = maxTransactionsBytesPolicy
                ?? MaxTransactionsBytesPolicy.Default;
            minTransactionsPerBlockPolicy = minTransactionsPerBlockPolicy
                ?? MinTransactionsPerBlockPolicy.Default;
            maxTransactionsPerBlockPolicy = maxTransactionsPerBlockPolicy
                ?? MaxTransactionsPerBlockPolicy.Default;
            maxTransactionsPerSignerPerBlockPolicy = maxTransactionsPerSignerPerBlockPolicy
                ?? MaxTransactionsPerSignerPerBlockPolicy.Default;
            IVariableSubPolicy<long> minGasPrice = minGasPricePolicy
                ?? MinGasPricePolicy.Default;

            Func<BlockChain, Transaction, TxPolicyViolationException?> validateNextBlockTx =
                (blockChain, transaction) => ValidateNextBlockTxRaw(
                    blockChain, _actionLoader, transaction, minGasPrice);
            Func<BlockChain, Block, BlockPolicyViolationException?> validateNextBlock =
                (blockchain, block) => ValidateNextBlockRaw(
                    block,
                    maxTransactionsBytesPolicy,
                    minTransactionsPerBlockPolicy,
                    maxTransactionsPerBlockPolicy,
                    maxTransactionsPerSignerPerBlockPolicy);

            // The policy actions are shared with PluginActionEvaluator through
            // NCPolicyActions, so the two lists cannot drift apart.
            return new BlockPolicy(
                policyActionsRegistry: NCPolicyActions.CreateRegistry(),
                blockInterval: BlockInterval,
                validateNextBlockTx: validateNextBlockTx,
                validateNextBlock: validateNextBlock,
                getMaxTransactionsBytes: maxTransactionsBytesPolicy.Getter,
                getMinTransactionsPerBlock: minTransactionsPerBlockPolicy.Getter,
                getMaxTransactionsPerBlock: maxTransactionsPerBlockPolicy.Getter,
                getMaxTransactionsPerSignerPerBlock: maxTransactionsPerSignerPerBlockPolicy.Getter);
#endif
        }

        /// <summary>
        /// Logs an error if the built-in consensus key rotation table or the patch operator
        /// rotation table is inconsistent or cannot be loaded (e.g. a malformed hex value).
        /// It never throws: a node must not stop because of it (a table that cannot be loaded
        /// makes the rotation actions fail and the rules fall back to the rotation summary in
        /// the state), and the release checks are where a wrong table must be caught.
        /// </summary>
        internal static void ReportRotationTableProblem()
        {
            try
            {
                if (ConsensusKeyRotation.CheckDefaultTable() is { } problem)
                {
                    Log.Error(
                        "[ConsensusKeyRotation] The built-in rotation table is invalid: {Problem}",
                        problem);
                }
            }
            catch (Exception e)
            {
                Log.Error(e, "[ConsensusKeyRotation] The built-in rotation table cannot be loaded.");
            }

            try
            {
                if (PatchOperatorRotation.CheckDefaultTable() is { } problem)
                {
                    Log.Error(
                        "[PatchOperatorRotation] The built-in rotation table is invalid: {Problem}",
                        problem);
                }
            }
            catch (Exception e)
            {
                Log.Error(e, "[PatchOperatorRotation] The built-in rotation table cannot be loaded.");
            }
        }

        // TODO: Remove BlockChain.GetNextWorldState() from below method.
        internal static TxPolicyViolationException? ValidateNextBlockTxRaw(
            BlockChain blockChain,
            IActionLoader actionLoader,
            Transaction transaction,
            IVariableSubPolicy<long>? minGasPricePolicy = null)
        {
            // Avoid NRE when genesis block appended
            long index = blockChain.Count > 0 ? blockChain.Tip.Index + 1 : 0;

            if (transaction.Actions?.Count > 1)
            {
                return new TxPolicyViolationException(
                    $"Transaction {transaction.Id} has too many actions: " +
                    $"{transaction.Actions?.Count}",
                    transaction.Id);
            }
            else if (ConsensusKeyRotationPolicy.IsRevokedSigner(blockChain, transaction.Signer))
            {
                // The operator address of a validator whose consensus key has been rotated
                // cannot sign transactions from the block after the rotation.  Decided by the
                // rotation record in the state the block is evaluated on, not by the static
                // table, so that no block made before the rotation becomes invalid (see
                // ConsensusKeyRotationPolicy.IsRevokedSigner).
                return new TxPolicyViolationException(
                    $"Transaction {transaction.Id} is signed by a revoked validator operator " +
                    $"{transaction.Signer}.",
                    transaction.Id);
            }
            else if (IsObsolete(transaction, actionLoader, index))
            {
                return new TxPolicyViolationException(
                    $"Transaction {transaction.Id} is obsolete.",
                    transaction.Id);
            }

            try
            {
                // Checked before the bypass below so that the minimum gas price holds even if
                // the patron runs out of Mead.  It only applies from the start index of the
                // planet, so earlier blocks are validated as before.
                if (ValidateMinGasPrice(transaction, index, minGasPricePolicy) is { } tpve)
                {
                    return tpve;
                }

                // This block is used to bypass transactions before mead has been created.
                // It's no longer required for future transactions, so better to be removed later.
                if (blockChain
                    .GetWorldState()
                    .GetBalance(MeadConfig.PatronAddress, Currencies.Mead) < 1 * Currencies.Mead)
                {
                    return null;
                }

                if (!(transaction.MaxGasPrice is { } gasPrice && transaction.GasLimit is { } gasLimit))
                {
                    return new TxPolicyViolationException(
                        "Transaction has no gas price or limit.",
                        transaction.Id);
                }

                if (gasPrice.Sign < 0 || gasLimit < 0)
                {
                    return new TxPolicyViolationException(
                        "Transaction has negative gas price or limit.",
                        transaction.Id);
                }

            }
            catch (InvalidSignatureException)
            {
                return new TxPolicyViolationException(
                    $"Transaction {transaction.Id} has invalid signature.",
                    transaction.Id);
            }

            return null;
        }

        /// <summary>
        /// Checks the gas settings of <paramref name="transaction"/> against the minimum gas
        /// price that <paramref name="minGasPricePolicy"/> gives for
        /// <paramref name="blockIndex"/>.  When the minimum is <c>0</c> (the rule is off)
        /// nothing is checked.  Otherwise the gas price must be in
        /// <see cref="Currencies.Mead"/> and at least the minimum, and the gas limit must be
        /// at least 1.
        /// </summary>
        /// <param name="transaction">The transaction to check.</param>
        /// <param name="blockIndex">The index of the block that would contain
        /// <paramref name="transaction"/>.</param>
        /// <param name="minGasPricePolicy">The minimum gas price by block index.
        /// <see langword="null"/> means the rule is off.</param>
        /// <returns>A <see cref="TxPolicyViolationException"/> if the transaction breaks the
        /// rule, otherwise <see langword="null"/>.</returns>
        internal static TxPolicyViolationException? ValidateMinGasPrice(
            Transaction transaction,
            long blockIndex,
            IVariableSubPolicy<long>? minGasPricePolicy)
        {
            long minimum = minGasPricePolicy?.Getter(blockIndex) ?? 0L;
            if (minimum <= 0)
            {
                return null;
            }

            if (!(transaction.MaxGasPrice is { } gasPrice && transaction.GasLimit is { } gasLimit))
            {
                return new TxPolicyViolationException(
                    "Transaction has no gas price or limit.",
                    transaction.Id);
            }

            if (!gasPrice.Currency.Equals(Currencies.Mead))
            {
                return new TxPolicyViolationException(
                    $"Transaction gas price is not in {Currencies.Mead.Ticker}: " +
                    $"{gasPrice.Currency}.",
                    transaction.Id);
            }

            if (gasPrice.RawValue < minimum)
            {
                return new TxPolicyViolationException(
                    $"Transaction gas price {gasPrice} is lower than the minimum " +
                    $"{FungibleAssetValue.FromRawValue(Currencies.Mead, minimum)} " +
                    $"at block #{blockIndex}.",
                    transaction.Id);
            }

            if (gasLimit < 1)
            {
                return new TxPolicyViolationException(
                    $"Transaction gas limit {gasLimit} is lower than 1 at block #{blockIndex}.",
                    transaction.Id);
            }

            return null;
        }

        internal static BlockPolicyViolationException? ValidateNextBlockRaw(
            Block nextBlock,
            IVariableSubPolicy<long> maxTransactionsBytesPolicy,
            IVariableSubPolicy<int> minTransactionsPerBlockPolicy,
            IVariableSubPolicy<int> maxTransactionsPerBlockPolicy,
            IVariableSubPolicy<int> maxTransactionsPerSignerPerBlockPolicy)
        {
            if (ValidateTransactionsBytesRaw(
                nextBlock,
                maxTransactionsBytesPolicy) is InvalidBlockBytesLengthException ibble)
            {
                return ibble;
            }

            if (ValidateTxCountPerBlockRaw(
                nextBlock,
                minTransactionsPerBlockPolicy,
                maxTransactionsPerBlockPolicy) is InvalidBlockTxCountException ibtce)
            {
                return ibtce;
            }

            if (ValidateTxCountPerSignerPerBlockRaw(
                nextBlock,
                maxTransactionsPerSignerPerBlockPolicy) is InvalidBlockTxCountPerSignerException ibtcpse)
            {
                return ibtcpse;
            }

            return null;
        }

        private class ActionTypeLoaderContext : IActionTypeLoaderContext
        {
            public ActionTypeLoaderContext(long index)
            {
                Index = index;
            }

            public long Index { get; }
        }
    }
}
