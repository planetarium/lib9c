#nullable enable
namespace Lib9c.Tests.Action
{
    using System;
    using System.Collections.Generic;
    using Bencodex.Types;
    using Lib9c.Tests.Action.ValidatorDelegation;
    using Libplanet.Action.State;
    using Libplanet.Crypto;
    using Nekoyume;
    using Nekoyume.Action;
    using Nekoyume.Model.State;
    using Nekoyume.Module;
    using Xunit;

    /// <summary>
    /// The patch operator rotation: the address that skips the admin permission check of the
    /// table / state patch actions changes from <see cref="PatchTableSheet.Operator"/> to the
    /// entry's new operator in the block that executes <see cref="RotatePatchOperator"/>.
    /// </summary>
    public class PatchOperatorRotationTest : ValidatorDelegationTestBase
    {
        private const string TableName = "TestTable";

        private static readonly Address OldOperator = PatchTableSheet.Operator;

        private readonly PrivateKey _validatorKey = new PrivateKey();
        private readonly Address _newOperator = new PrivateKey().Address;
        private readonly Address _admin = new PrivateKey().Address;

        private static Address Sheet => Addresses.TableSheet.Derive(TableName);

        [Fact]
        public void EmptyTable_KeepsTheOldOperator()
        {
            using var empty = PatchOperatorRotation.OverrideEntriesForTesting(
                Array.Empty<PatchOperatorRotation.Entry>());
            var world = Setup(out var height, adminValidUntil: 1);

            Assert.Same(world, ExecuteRotate(world, height + 100));
            Assert.Equal(OldOperator, world.GetPatchOperator());

            // The old operator still skips the (expired) admin policy, the new one does not.
            Assert.Equal("patched", Patch(world, height + 100, OldOperator).GetSheetCsv(Sheet));
            Assert.ThrowsAny<Exception>(() => Patch(world, height + 100, _newOperator));
        }

        [Fact]
        public void BeforeActivation_OldOperatorPatches()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 10;
            using var rotation = Override(activation);

            Assert.Same(world, ExecuteRotate(world, activation - 1));
            Assert.Equal("patched", Patch(world, activation - 1, OldOperator).GetSheetCsv(Sheet));
            Assert.Throws<PermissionDeniedException>(
                () => Patch(world, activation - 1, _newOperator));
        }

        [Fact]
        public void FromActivation_OnlyTheNewOperatorPatches()
        {
            // The activation is at 13; the admin policy expires at 30.
            var world = Setup(out var height, adminValidUntil: 30);
            var activation = height + 10;
            using var rotation = Override(activation);

            world = ExecuteRotate(world, activation);

            Assert.Equal(_newOperator, world.GetPatchOperator());
            Assert.True(world.IsRevokedPatchOperator(OldOperator));
            Assert.False(world.IsRevokedPatchOperator(_newOperator));

            // In the activation block itself and later, the old operator is an ordinary signer.
            foreach (var index in new[] { activation, activation + 1 })
            {
                Assert.Throws<PermissionDeniedException>(() => Patch(world, index, OldOperator));
                Assert.Equal("patched", Patch(world, index, _newOperator).GetSheetCsv(Sheet));
            }

            // The new operator skips an expired admin policy, as the old one did.
            Assert.Equal(
                "patched", Patch(world, activation + 1000, _newOperator).GetSheetCsv(Sheet));
            Assert.Throws<PolicyExpiredException>(
                () => Patch(world, activation + 1000, OldOperator));

            // Applied once.
            Assert.Same(world, ExecuteRotate(world, activation + 1));
        }

        [Fact]
        public void AllPatchActions_FollowTheRotation()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            var before = world;
            var after = ExecuteRotate(world, activation);

            var account = new PrivateKey().Address;
            var target = new PrivateKey().Address;
            Func<ActionBase>[] actions =
            {
                () => new PatchTableSheet { TableName = TableName, TableCsv = "patched" },
                () => new PatchTableSheetCompressed
                {
                    TableName = TableName,
                    CompressedTableCsv = PatchTableSheetCompressed.CompressCsv("patched"),
                },
                () => new SetAddressState(new List<(Address, Address, IValue)>
                {
                    (account, target, (Text)"value"),
                }),
                () => new SetAddressStateCompressed(new List<(Address, Address, IValue)>
                {
                    (account, target, (Text)"value"),
                }),
                () => new RemoveAddressState(new List<(Address, Address)> { (account, target) }),
            };

            foreach (var create in actions)
            {
                // Before: the old operator skips the check, the new one is denied.
                Run(create(), before, activation - 1, OldOperator);
                Assert.ThrowsAny<Exception>(() => Run(create(), before, activation - 1, _newOperator));

                // After: the other way round.
                Run(create(), after, activation, _newOperator);
                Assert.ThrowsAny<Exception>(() => Run(create(), after, activation, OldOperator));
            }
        }

        [Fact]
        public void EntryOfAnotherChain_DoesNothing()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            using var rotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    new PrivateKey().Address, OldOperator, _newOperator, height + 1),
            });

            Assert.Same(world, ExecuteRotate(world, height + 1));
            Assert.Equal(OldOperator, world.GetPatchOperator());
        }

        [Fact]
        public void AfterWindow_DoesNothing()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);

            Assert.Same(
                world,
                ExecuteRotate(world, activation + PatchOperatorRotation.ActivationWindow + 1));
        }

        [Fact]
        public void SecondRotation_ChainsFromThePreviousOperator()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var newer = new PrivateKey().Address;
            var first = height + 1;
            var second = first + PatchOperatorRotation.ActivationWindow + 1;
            using var rotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    _validatorKey.Address, OldOperator, _newOperator, first),
                new PatchOperatorRotation.Entry(
                    _validatorKey.Address, _newOperator, newer, second),
            });

            world = ExecuteRotate(world, first);
            world = ExecuteRotate(world, second);

            Assert.Equal(newer, world.GetPatchOperator());
            Assert.True(world.IsRevokedPatchOperator(OldOperator));
            Assert.True(world.IsRevokedPatchOperator(_newOperator));
            Assert.Throws<PermissionDeniedException>(() => Patch(world, second, _newOperator));
            Assert.Equal("patched", Patch(world, second, newer).GetSheetCsv(Sheet));
        }

        [Fact]
        public void Validate_RejectsInconsistentEntries()
        {
            var chain = _validatorKey.Address;
            var other = new PrivateKey().Address;

            // The first rotation must replace PatchTableSheet.Operator (typo guard).
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, other, _newOperator, 1),
            }));
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, OldOperator, 1),
            }));
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, _newOperator, 0),
            }));

            // A later rotation: from the previous new operator, after the window, no return.
            var later = 1 + PatchOperatorRotation.ActivationWindow + 1;
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, _newOperator, 1),
                new PatchOperatorRotation.Entry(chain, other, new PrivateKey().Address, later),
            }));
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, _newOperator, 1),
                new PatchOperatorRotation.Entry(chain, _newOperator, other, later - 1),
            }));
            Assert.Throws<ArgumentException>(() => PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, _newOperator, 1),
                new PatchOperatorRotation.Entry(chain, _newOperator, OldOperator, later),
            }));

            // Two planets with their own heights.
            PatchOperatorRotation.Validate(new[]
            {
                new PatchOperatorRotation.Entry(chain, OldOperator, _newOperator, 100),
                new PatchOperatorRotation.Entry(other, OldOperator, _newOperator, 200),
                new PatchOperatorRotation.Entry(chain, _newOperator, other, 100 + later),
            });
            Assert.NotNull(PatchOperatorRotation.Check(new[]
            {
                new PatchOperatorRotation.Entry(chain, other, _newOperator, 1),
            }));
        }

        [Fact]
        public void Entry_FromHex()
        {
            var entry = PatchOperatorRotation.Entry.FromHex(
                _validatorKey.Address.ToString(), OldOperator.ToHex(), _newOperator.ToHex(), 7L);
            Assert.Equal(
                new PatchOperatorRotation.Entry(
                    _validatorKey.Address, OldOperator, _newOperator, 7L),
                entry);
        }

        [Fact]
        public void Serialization()
        {
            var action = new RotatePatchOperator();
            Assert.Equal(Null.Value, action.PlainValue);
            action.LoadPlainValue(action.PlainValue);
        }

        private static IWorld ExecuteRotate(IWorld world, long blockIndex)
            => new RotatePatchOperator().Execute(new ActionContext
            {
                PreviousState = world,
                BlockIndex = blockIndex,
                IsPolicyAction = true,
            });

        private static IWorld Patch(IWorld world, long blockIndex, Address signer)
            => Run(
                new PatchTableSheet { TableName = TableName, TableCsv = "patched" },
                world,
                blockIndex,
                signer);

        private static IWorld Run(ActionBase action, IWorld world, long blockIndex, Address signer)
            => action.Execute(new ActionContext
            {
                PreviousState = world,
                BlockIndex = blockIndex,
                Signer = signer,
            });

        private IDisposable Override(long activationHeight)
            => PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    _validatorKey.Address, OldOperator, _newOperator, activationHeight),
            });

        private IWorld Setup(out long height, long adminValidUntil)
        {
            height = 1L;
            var world = EnsureToMintAsset(World, _validatorKey, DelegationCurrency * 100, height++);
            world = EnsurePromotedValidator(world, _validatorKey, DelegationCurrency * 100, height++);
            return world
                .SetLegacyState(AdminState.Address, new AdminState(_admin, adminValidUntil).Serialize())
                .SetLegacyState(Sheet, "initial".Serialize());
        }
    }
}
