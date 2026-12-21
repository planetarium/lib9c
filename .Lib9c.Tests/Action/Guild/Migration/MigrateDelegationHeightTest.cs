#nullable enable
namespace Lib9c.Tests.Action.Guild.Migration
{
    using System;
    using Lib9c.Tests.Util;
    using Libplanet.Action.State;
    using Libplanet.Crypto;
    using Libplanet.Mocks;
    using Nekoyume.Action;
    using Nekoyume.Action.Guild.Migration;
    using Nekoyume.Action.Guild.Migration.LegacyModels;
    using Nekoyume.Model.State;
    using Nekoyume.Module;
    using Nekoyume.Module.ValidatorDelegation;
    using Nekoyume.ValidatorDelegation;
    using Xunit;

    /// <summary>
    /// Tests of <see cref="MigrateDelegationHeight"/>, including its refusal while the
    /// consensus key rotation hard fork is in effect (the twelfth review, important 3).
    /// </summary>
    public class MigrateDelegationHeightTest
    {
        private readonly PrivateKey _admin = new PrivateKey();

        /// <summary>
        /// Without the table and the rotation summary the admin sets the height as before.
        /// </summary>
        [Fact]
        public void Execute_WithoutTheHardFork_SetsTheHeight()
        {
            using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            var world = Execute(MakeWorld(), _admin.Address, 123L);
            Assert.Equal(123L, world.GetDelegationMigrationHeight());
        }

        /// <summary>
        /// With the table, even the admin cannot change the height.
        /// </summary>
        [Fact]
        public void Execute_WithTheTable_IsRefused()
        {
            using var rotation = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                MakeEntry(),
            });
            var world = MakeWorld().SetDelegationMigrationHeight(10L);
            Assert.Throws<InvalidOperationException>(
                () => Execute(world, _admin.Address, 1_000_000_000L));
        }

        /// <summary>
        /// Without the table (a later release), the rotation summary written at F keeps the
        /// refusal.
        /// </summary>
        [Fact]
        public void Execute_WithTheSummaryOnly_IsRefused()
        {
            var entry = MakeEntry();
            var world = MakeWorld()
                .SetDelegationMigrationHeight(10L)
                .SetValidatorKeyRotation(entry, entry.ActivationHeight);
            using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            Assert.Throws<InvalidOperationException>(
                () => Execute(world, _admin.Address, 1_000_000_000L));
            Assert.Equal(10L, world.GetDelegationMigrationHeight());
        }

        /// <summary>
        /// A signer that is not the admin is refused by the permission check first.
        /// </summary>
        [Fact]
        public void Execute_ByNonAdmin_IsRefused()
        {
            using var empty = ConsensusKeyRotation.OverrideEntriesForTesting(
                Array.Empty<ConsensusKeyRotation.Entry>());
            Assert.Throws<PermissionDeniedException>(
                () => Execute(MakeWorld(), new PrivateKey().Address, 1L));
        }

        private static ConsensusKeyRotation.Entry MakeEntry()
        {
            var oldKey = new PrivateKey();
            return new ConsensusKeyRotation.Entry(
                oldKey.Address,
                oldKey.PublicKey,
                new PrivateKey().PublicKey,
                new PrivateKey().Address,
                5L);
        }

        private static IWorld Execute(IWorld world, Address signer, long height)
            => new MigrateDelegationHeight(height).Execute(new ActionContext
            {
                PreviousState = world,
                Signer = signer,
                BlockIndex = 1L,
            });

        private IWorld MakeWorld()
            => new World(MockUtil.MockModernWorldState)
                .SetLegacyState(
                    AdminState.Address,
                    new AdminState(_admin.Address, long.MaxValue).Serialize());
    }
}
