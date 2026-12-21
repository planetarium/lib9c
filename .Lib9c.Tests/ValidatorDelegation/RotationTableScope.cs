#nullable enable
namespace Lib9c.Tests.ValidatorDelegation
{
    using System;
    using Nekoyume.ValidatorDelegation;

    /// <summary>
    /// Runs test set-up code with an empty consensus key rotation table, whatever the built-in
    /// table of the branch is.  The hard fork refuses <c>PromoteValidator</c> while the table is
    /// not empty, but many tests promote validators to set up an ordinary chain; on a branch
    /// with a filled table (the mainnet or the internal network build) they must still work.
    /// </summary>
    public static class RotationTableScope
    {
        /// <summary>
        /// Runs <paramref name="run"/> with an empty consensus key rotation table.
        /// </summary>
        /// <typeparam name="T">The result type.</typeparam>
        /// <param name="run">The code to run.</param>
        /// <returns>The result of <paramref name="run"/>.</returns>
        public static T WithoutTable<T>(Func<T> run)
        {
            using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            return run();
        }
    }
}
