#nullable enable
using System;

namespace Nekoyume.ValidatorDelegation
{
    /// <summary>
    /// The one rule of the consensus key and patch operator rotation code for the exceptions it
    /// catches while reading values a leaked key may have written malformed.
    /// <para>
    /// Libplanet's <c>ActionEvaluator</c> rethrows only <see cref="OutOfMemoryException"/> as
    /// it is and treats every other exception as a failure of the action.  The rotation code
    /// does the same: an out-of-memory error is rethrown (it says nothing about the state, and
    /// swallowing it would make this node alone compute a different state), and any other
    /// exception reads as a missing or malformed value, which is deterministic.
    /// </para>
    /// </summary>
    internal static class RotationExceptionFilter
    {
        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="e"/> must be rethrown instead of
        /// being treated as a missing or malformed value.  Use it as
        /// <c>catch (Exception e) when (!RotationExceptionFilter.IsFatal(e))</c>.
        /// </summary>
        /// <param name="e">The caught exception.</param>
        /// <returns><see langword="true"/> for <see cref="OutOfMemoryException"/>.</returns>
        public static bool IsFatal(Exception e) => e is OutOfMemoryException;
    }
}
