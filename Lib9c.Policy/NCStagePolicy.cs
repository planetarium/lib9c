using Serilog;

namespace Nekoyume.Blockchain
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using System.Linq;
    using Libplanet.Blockchain;
    using Libplanet.Blockchain.Policies;
    using Libplanet.Crypto;
    using Libplanet.Types.Tx;
    using Nekoyume.Blockchain.Policy;

    /// <summary>
    /// The stage policy of Nine Chronicles, which filters transactions before they are staged.
    /// </summary>
    public class NCStagePolicy : IStagePolicy
    {
        private readonly VolatileStagePolicy _impl;
        private readonly ConcurrentDictionary<Address, SortedList<Transaction, TxId>> _txs;
        private readonly int _quotaPerSigner;
        private readonly ConcurrentDictionary<Address, int> _quotaPerSignerList;
        private IAccessControlService? _accessControlService;

        public NCStagePolicy(TimeSpan txLifeTime, int quotaPerSigner, IAccessControlService? accessControlService = null)
        {
            if (quotaPerSigner < 0)
            {
                throw new ArgumentOutOfRangeException(
                    $"{nameof(quotaPerSigner)} must be positive: ${quotaPerSigner}");
            }

            _txs = new ConcurrentDictionary<Address, SortedList<Transaction, TxId>>();
            _quotaPerSigner = quotaPerSigner;
            _impl = (txLifeTime == default)
                ? new VolatileStagePolicy()
                : new VolatileStagePolicy(txLifeTime);

            _quotaPerSignerList = new ConcurrentDictionary<Address, int>();
            _accessControlService = accessControlService;
        }

        public Transaction? Get(BlockChain blockChain, TxId id, bool filtered = true)
            => _impl.Get(blockChain, id, filtered);

        public long GetNextTxNonce(BlockChain blockChain, Address address)
            => _impl.GetNextTxNonce(blockChain, address);

        public void Ignore(BlockChain blockChain, TxId id)
            => _impl.Ignore(blockChain, id);

        public bool Ignores(BlockChain blockChain, TxId id)
            => _impl.Ignores(blockChain, id);

        public IEnumerable<Transaction> Iterate(BlockChain blockChain, bool filtered = true)
        {
            if (filtered)
            {
                var txsPerSigner = new ConcurrentDictionary<Address, SortedSet<Transaction>>();
                var revokedSigners = new Dictionary<Address, bool>();
                var nextState = new ConsensusKeyRotationPolicy.NextStateCache(blockChain);
                foreach (Transaction tx in _impl.Iterate(blockChain, filtered))
                {
                    // A transaction staged before the operator's revocation must not be
                    // proposed after it either (a local rule, see ShouldNotStage).
                    if (!revokedSigners.TryGetValue(tx.Signer, out var revoked))
                    {
                        revoked = ConsensusKeyRotationPolicy.ShouldNotStage(
                            blockChain, tx.Signer, nextState);
                        revokedSigners[tx.Signer] = revoked;
                    }

                    if (revoked)
                    {
                        continue;
                    }

                    if (!txsPerSigner.TryGetValue(tx.Signer, out var s))
                    {
                        txsPerSigner[tx.Signer] = s = new SortedSet<Transaction>(new TxComparer());
                    }

                    s.Add(tx);
                    int txQuotaPerSigner = _quotaPerSigner;

                    // update txQuotaPerSigner if signer is in the list
                    try
                    {
                        if (_accessControlService?.GetTxQuotaAsync(tx.Signer).Result is { } acsTxQuota)
                        {
                            txQuotaPerSigner = acsTxQuota;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error("[NCStagePolicy-ACS] {0} {1}", ex.Message, ex.StackTrace);
                        txQuotaPerSigner = _quotaPerSigner;
                    }

                    if (s.Count > txQuotaPerSigner && s.Max is { } max)
                    {
                        s.Remove(max);
                    }
                }

#pragma warning disable LAA1002 // DictionariesOrSetsShouldBeOrderedToEnumerate
                return txsPerSigner.Values.SelectMany(i => i);
#pragma warning restore LAA1002 // DictionariesOrSetsShouldBeOrderedToEnumerate
            }
            else
            {
                return _impl.Iterate(blockChain, filtered);
            }
        }

        /// <summary>
        /// Stages a transaction unless the policy refuses it.
        /// </summary>
        /// <param name="blockChain">The chain to stage the transaction to.</param>
        /// <param name="transaction">The transaction to stage.</param>
        /// <returns><see langword="true"/> if the transaction is staged.</returns>
        public bool Stage(BlockChain blockChain, Transaction transaction)
        {
            // Do not stage a transaction of a revoked validator operator, nor of an operator
            // whose revocation is scheduled at the next block or earlier.  Checked outside the
            // try block below so that it is not bypassed on an exception.
            if (ConsensusKeyRotationPolicy.ShouldNotStage(blockChain, transaction.Signer))
            {
                return false;
            }

            try
            {
                if (_accessControlService?.GetTxQuotaAsync(transaction.Signer).Result is { } acsTxQuota)
                {
                    _quotaPerSignerList[transaction.Signer] = acsTxQuota;

                    if (acsTxQuota == 0)
                    {
                        return false;
                    }
                }
                else if (_quotaPerSigner < 1)
                {
                    return false;
                }

                var deniedTxs = new[]
                {
                    // CreatePledge Transaction with 50000 addresses
                    TxId.FromHex(
                        "300826da62b595d8cd663dadf04995a7411534d1cdc17dac75ce88754472f774"),
                    // CreatePledge Transaction with 5000 addresses
                    TxId.FromHex(
                        "210d1374d8f068de657de6b991e63888da9cadbc68e505ac917b35568b5340f8"),
                };
                if (deniedTxs.Contains(transaction.Id))
                {
                    return false;
                }

                return _impl.Stage(blockChain, transaction);
            }
            catch (Exception ex)
            {
                Log.Error("[NCStagePolicy-ACS] {0} {1}", ex.Message, ex.StackTrace);
                return _impl.Stage(blockChain, transaction);
            }
        }

        public bool Unstage(BlockChain blockChain, TxId id)
            => _impl.Unstage(blockChain, id);

        private class TxComparer : IComparer<Transaction>
        {
            public int Compare(Transaction? x, Transaction? y)
            {
                if (x == null && y == null)
                {
                    return 0;
                }

                if (x == null)
                {
                    return -1;
                }

                if (y == null)
                {
                    return 1;
                }

                if (x.Nonce < y.Nonce)
                {
                    return -1;
                }
                else if (x.Nonce > y.Nonce)
                {
                    return 1;
                }
                else if (x.Timestamp < y.Timestamp)
                {
                    return -1;
                }
                else if (x.Timestamp > y.Timestamp)
                {
                    return 1;
                }
                else
                {
                    return 0;
                }
            }
        }
    }
}
