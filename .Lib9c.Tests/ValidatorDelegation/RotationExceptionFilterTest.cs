namespace Lib9c.Tests.ValidatorDelegation
{
    using System;
    using Nekoyume.ValidatorDelegation;
    using Xunit;

    /// <summary>
    /// Tests of <see cref="RotationExceptionFilter"/>, the shared rule of the rotation code's
    /// catch blocks (the twelfth review, important 7).
    /// </summary>
    public class RotationExceptionFilterTest
    {
        /// <summary>
        /// Only <see cref="OutOfMemoryException"/> is rethrown, as libplanet does.
        /// </summary>
        [Fact]
        public void IsFatal_OnlyOutOfMemory()
        {
            Assert.True(RotationExceptionFilter.IsFatal(new OutOfMemoryException()));
            Assert.True(RotationExceptionFilter.IsFatal(new InsufficientMemoryException()));
            Assert.False(RotationExceptionFilter.IsFatal(new InvalidCastException()));
            Assert.False(RotationExceptionFilter.IsFatal(new ArgumentException()));
            Assert.False(RotationExceptionFilter.IsFatal(new NullReferenceException()));
        }
    }
}
