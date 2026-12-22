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
    using Nekoyume.ValidatorDelegation;
    using Xunit;

    /// <summary>
    /// The patch operator rotation: the address that skips the admin permission check of the
    /// table / state patch actions changes from <see cref="PatchTableSheet.Operator"/> to the
    /// entry's new operator, and the admin state is rewritten, in the block that executes
    /// <see cref="RotatePatchOperator"/>.  The old operator key is assumed leaked: it could
    /// write any state before the rotation, so the attack tests forge such states.
    /// </summary>
    public class PatchOperatorRotationTest : ValidatorDelegationTestBase
    {
        private const string TableName = "TestTable";
        private const long AdminValidUntil = 20_000_000L;

        private static readonly Address OldOperator = PatchTableSheet.Operator;

        private readonly PrivateKey _validatorKey = new PrivateKey();
        private readonly PrivateKey _newConsensusKey = new PrivateKey();
        private readonly Address _recipient = new PrivateKey().Address;
        private readonly Address _newOperator = new PrivateKey().Address;
        private readonly Address _admin = new PrivateKey().Address;
        private readonly Address _attacker = new PrivateKey().Address;

        private static Address Sheet => Addresses.TableSheet.Derive(TableName);

        private Address Validator => _validatorKey.Address;

        [Fact]
        public void EmptyTable_KeepsTheOldOperator()
        {
            using var empty = PatchOperatorRotation.OverrideEntriesForTesting(
                Array.Empty<PatchOperatorRotation.Entry>());
            var world = Setup(out var height, adminValidUntil: 1);

            Assert.Same(world, ExecuteRotate(world, height + 100, Validator));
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

            Assert.Same(world, ExecuteRotate(world, activation - 1, Validator));
            Assert.Equal("patched", Patch(world, activation - 1, OldOperator).GetSheetCsv(Sheet));
            Assert.Throws<PermissionDeniedException>(
                () => Patch(world, activation - 1, _newOperator));
        }

        [Fact]
        public void FromActivation_OnlyTheNewOperatorPatches()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 10;
            using var rotation = Override(activation);

            world = ExecuteRotate(world, activation, Validator);

            Assert.Equal(_newOperator, world.GetPatchOperator());
            Assert.True(world.IsRevokedPatchOperator(OldOperator));
            Assert.False(world.IsRevokedPatchOperator(_newOperator));
            AssertAdminState(world);

            // In the activation block itself and later, the old operator is an ordinary signer.
            foreach (var index in new[] { activation, activation + 1 })
            {
                Assert.Throws<PermissionDeniedException>(() => Patch(world, index, OldOperator));
                Assert.Equal("patched", Patch(world, index, _newOperator).GetSheetCsv(Sheet));
            }

            // The new operator skips an expired admin policy, as the old one did.
            Assert.Equal(
                "patched", Patch(world, AdminValidUntil + 1, _newOperator).GetSheetCsv(Sheet));
            Assert.Throws<PolicyExpiredException>(
                () => Patch(world, AdminValidUntil + 1, OldOperator));

            // A later block of the window writes the same values again.
            var again = ExecuteRotate(world, activation + 1, _newConsensusKey.Address);
            Assert.Equal(world.GetPatchOperator(), again.GetPatchOperator());
            Assert.Equal(
                world.GetAccount(Addresses.PatchOperatorRotation).GetState(PatchOperatorModule.CurrentKey),
                again.GetAccount(Addresses.PatchOperatorRotation).GetState(PatchOperatorModule.CurrentKey));
            Assert.Equal(world.GetLegacyState(AdminState.Address), again.GetLegacyState(AdminState.Address));
        }

        [Fact]
        public void AllPatchActions_FollowTheRotation()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            var before = world;
            var after = ExecuteRotate(world, activation, Validator);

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
                Run(create(), before, activation - 1, OldOperator);
                Assert.ThrowsAny<Exception>(() => Run(create(), before, activation - 1, _newOperator));
                Run(create(), after, activation, _newOperator);
                Assert.ThrowsAny<Exception>(() => Run(create(), after, activation, OldOperator));
            }
        }

        [Fact]
        public void StatePatches_CannotWriteProtectedAccounts()
        {
            // Even the operator (before or after the rotation) cannot forge a rotation record,
            // the admin state, a validator, the consensus set or a delegation ledger.
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var targets = new List<(Address Account, Address Target)>
            {
                (Addresses.PatchOperatorRotation, PatchOperatorModule.CurrentKey),
                (Addresses.PatchOperatorRotation, _newOperator),
                (Addresses.ValidatorConsensusKeyRotation, Validator),
                (Addresses.ValidatorDelegatee, Validator),
                (Addresses.ValidatorList, Validator),
                (Addresses.GuildDelegatorMetadata, Validator),
                (ReservedAddresses.ValidatorSetAccount, ReservedAddresses.ValidatorSetAccount),
                (ReservedAddresses.LegacyAccount, AdminState.Address),
            };

            foreach (var (account, target) in targets)
            {
                Assert.Throws<InvalidOperationException>(() => Run(
                    new SetAddressState(new List<(Address, Address, IValue)>
                    {
                        (account, target, (Text)"forged"),
                    }),
                    world,
                    height,
                    OldOperator));
                Assert.Throws<InvalidOperationException>(() => Run(
                    new SetAddressStateCompressed(new List<(Address, Address, IValue)>
                    {
                        (account, target, (Text)"forged"),
                    }),
                    world,
                    height,
                    OldOperator));
                Assert.Throws<InvalidOperationException>(() => Run(
                    new RemoveAddressState(new List<(Address, Address)> { (account, target) }),
                    world,
                    height,
                    OldOperator));
            }

            // Other accounts are still writable by the operator.
            Run(
                new SetAddressState(new List<(Address, Address, IValue)>
                {
                    (new PrivateKey().Address, new PrivateKey().Address, (Text)"ok"),
                }),
                world,
                height,
                OldOperator);
        }

        /// <summary>
        /// A: the old operator puts itself (or anyone) in the record before F.
        /// </summary>
        [Fact]
        public void AttackA_PreemptedRecord_IsOverwritten()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            world = Forge(world, PatchOperatorModule.CurrentKey, ForgedRecord(OldOperator, _attacker));

            // A record that is not an entry of the table is ignored even before F.
            Assert.Equal(OldOperator, world.GetPatchOperator());
            Assert.Throws<PermissionDeniedException>(() => Patch(world, activation - 1, _attacker));

            world = ExecuteRotate(world, activation, Validator);

            Assert.Equal(_newOperator, world.GetPatchOperator());
            Assert.Throws<PermissionDeniedException>(() => Patch(world, activation, _attacker));
            Assert.Equal("patched", Patch(world, activation, _newOperator).GetSheetCsv(Sheet));
        }

        /// <summary>
        /// B: the old operator marks the new operator revoked before F.
        /// </summary>
        [Fact]
        public void AttackB_RevokedNewOperator_IsCleared()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            world = Forge(world, _newOperator, new Integer(1));

            world = ExecuteRotate(world, activation, Validator);

            Assert.False(world.IsRevokedPatchOperator(_newOperator));
            Assert.True(world.IsRevokedPatchOperator(OldOperator));
        }

        /// <summary>
        /// B': the record already looks applied, but the rest is not (no revoked mark on the
        /// old operator, another admin).
        /// </summary>
        [Fact]
        public void AttackB2_PartlyForgedRecord_IsCompleted()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            world = Forge(world, PatchOperatorModule.CurrentKey, ForgedRecord(OldOperator, _newOperator))
                .SetLegacyState(AdminState.Address, new AdminState(_attacker, long.MaxValue).Serialize());

            world = ExecuteRotate(world, activation, Validator);

            Assert.True(world.IsRevokedPatchOperator(OldOperator));
            AssertAdminState(world);
        }

        /// <summary>
        /// C: a malformed record (an empty list, a wrong type) must not make every patch throw.
        /// </summary>
        [Fact]
        public void AttackC_MalformedRecord_ReadsAsNone()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            foreach (var malformed in new IValue[] { List.Empty, (Text)"x", List.Empty.Add(1) })
            {
                var forged = Forge(world, PatchOperatorModule.CurrentKey, malformed);
                Assert.Equal(OldOperator, forged.GetPatchOperator());
                Assert.Equal("patched", Patch(forged, activation - 1, OldOperator).GetSheetCsv(Sheet));

                var rotated = ExecuteRotate(forged, activation, Validator);
                Assert.Equal(_newOperator, rotated.GetPatchOperator());
            }
        }

        /// <summary>
        /// E: the old operator removes the chain's validator delegatee before F; the chain is
        /// told by the block's miner, so the rotation still happens.
        /// </summary>
        [Fact]
        public void AttackE_RemovedValidatorDelegatee_DoesNotStopTheRotation()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);
            world = world.SetAccount(
                Addresses.ValidatorDelegatee,
                world.GetAccount(Addresses.ValidatorDelegatee).RemoveState(Validator));

            world = ExecuteRotate(world, activation, Validator);

            Assert.Equal(_newOperator, world.GetPatchOperator());
        }

        /// <summary>
        /// D: the old operator removes the admin state before F (then anyone passes the admin
        /// check); D2: it writes itself as the admin.  The rotation writes the entry's admin
        /// state, and once rotated a missing admin state is denied.
        /// </summary>
        [Fact]
        public void AttackD_AdminState_IsRewrittenAndRequired()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);

            // D: without an admin state anyone passes before the rotation (the old rule).
            var removed = world.SetAccount(
                ReservedAddresses.LegacyAccount,
                world.GetAccount(ReservedAddresses.LegacyAccount).RemoveState(AdminState.Address));
            Assert.Equal("patched", Patch(removed, activation - 1, _attacker).GetSheetCsv(Sheet));
            var rotated = ExecuteRotate(removed, activation, Validator);
            AssertAdminState(rotated);
            Assert.Throws<PermissionDeniedException>(() => Patch(rotated, activation, _attacker));

            // After the rotation a missing admin state is denied, not passed.
            var missing = rotated.SetAccount(
                ReservedAddresses.LegacyAccount,
                rotated.GetAccount(ReservedAddresses.LegacyAccount).RemoveState(AdminState.Address));
            Assert.Throws<PermissionDeniedException>(() => Patch(missing, activation + 1, _attacker));

            // D2: the attacker as the admin.
            var hijacked = world.SetLegacyState(
                AdminState.Address, new AdminState(_attacker, long.MaxValue).Serialize());
            Assert.Equal("patched", Patch(hijacked, activation - 1, _attacker).GetSheetCsv(Sheet));
            rotated = ExecuteRotate(hijacked, activation, Validator);
            AssertAdminState(rotated);
            Assert.Throws<PermissionDeniedException>(() => Patch(rotated, activation, _attacker));
            Assert.Equal("patched", Patch(rotated, activation, _admin).GetSheetCsv(Sheet));
        }

        [Fact]
        public void ExpiredAdmin_IsKeptExpired()
        {
            // Odin: the admin (a cold wallet) expired at 20,000,000, before F (about
            // 20,720,000).  The table keeps the value as it is and the rotation writes it as it
            // is, never moving the expiry.  (The admin key itself can still renew it with
            // RenewAdminState, which does not check the expiry: the expiry is not a defense.)
            const long odinActivation = 20_720_000L;
            const long odinAdminValidUntil = 20_000_000L;
            var odinAdmin = new Address("0xa1ef9701f151244f9aa7131639990c4664d2aeef");
            var world = Setup(out _, adminValidUntil: odinAdminValidUntil)
                .SetLegacyState(
                    AdminState.Address,
                    new AdminState(odinAdmin, odinAdminValidUntil).Serialize());
            using var consensus = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    Validator,
                    _validatorKey.PublicKey,
                    _newConsensusKey.PublicKey,
                    _recipient,
                    odinActivation),
            });
            using var rotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                new PatchOperatorRotation.Entry(
                    Validator,
                    OldOperator,
                    _newOperator,
                    odinAdmin,
                    odinAdminValidUntil,
                    odinActivation),
            });

            world = ExecuteRotate(world, odinActivation, Validator);

            var admin = new AdminState((Dictionary)world.GetLegacyState(AdminState.Address)!);
            Assert.Equal(odinAdmin, admin.AdminAddress);
            Assert.Equal(odinAdminValidUntil, admin.ValidUntil);
            foreach (var index in new[] { odinActivation, odinActivation + 1 })
            {
                // The rotation leaves the admin expired; so is everyone but the new operator.
                Assert.Throws<PolicyExpiredException>(() => Patch(world, index, odinAdmin));
                Assert.Throws<PolicyExpiredException>(() => Patch(world, index, OldOperator));
                Assert.Throws<PolicyExpiredException>(() => Patch(world, index, _attacker));
                Assert.Equal("patched", Patch(world, index, _newOperator).GetSheetCsv(Sheet));
            }

            // A missing admin state is still denied after the rotation, expired or not.
            var missing = world.SetAccount(
                ReservedAddresses.LegacyAccount,
                world.GetAccount(ReservedAddresses.LegacyAccount).RemoveState(AdminState.Address));
            Assert.Throws<PermissionDeniedException>(
                () => Patch(missing, odinActivation + 1, _attacker));
            Assert.Equal(
                "patched", Patch(missing, odinActivation + 1, _newOperator).GetSheetCsv(Sheet));

            // A later block of the window writes the same (expired) admin state again.
            var again = ExecuteRotate(world, odinActivation + 1, _newConsensusKey.Address);
            Assert.Equal(world.GetLegacyState(AdminState.Address), again.GetLegacyState(AdminState.Address));
        }

        [Fact]
        public void OtherMiner_DoesNothing()
        {
            // A block of another chain (its miner is not this entry's validator) does nothing.
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var activation = height + 1;
            using var rotation = Override(activation);

            Assert.Same(world, ExecuteRotate(world, activation, new PrivateKey().Address));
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
                ExecuteRotate(
                    world, activation + PatchOperatorRotation.ActivationWindow + 1, Validator));
        }

        [Fact]
        public void SecondRotation_ChainsFromThePreviousOperator()
        {
            var world = Setup(out var height, adminValidUntil: long.MaxValue);
            var newer = new PrivateKey().Address;
            var newerConsensus = new PrivateKey();
            var first = height + 1;
            var second = first + PatchOperatorRotation.ActivationWindow + 1;
            using var consensus = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    Validator, _validatorKey.PublicKey, _newConsensusKey.PublicKey, _recipient, first),
                new ConsensusKeyRotation.Entry(
                    Validator,
                    _newConsensusKey.PublicKey,
                    newerConsensus.PublicKey,
                    _recipient,
                    second),
            });
            using var rotation = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                Entry(OldOperator, _newOperator, first),
                Entry(_newOperator, newer, second),
            });

            world = ExecuteRotate(world, first, Validator);
            world = ExecuteRotate(world, second, _newConsensusKey.Address);

            Assert.Equal(newer, world.GetPatchOperator());
            Assert.True(world.IsRevokedPatchOperator(OldOperator));
            Assert.True(world.IsRevokedPatchOperator(_newOperator));
            Assert.Throws<PermissionDeniedException>(() => Patch(world, second, _newOperator));
            Assert.Equal("patched", Patch(world, second, newer).GetSheetCsv(Sheet));
        }

        [Fact]
        public void Validate_RejectsInconsistentEntries()
        {
            var other = new PrivateKey().Address;
            var consensus = new[]
            {
                new ConsensusKeyRotation.Entry(
                    Validator, _validatorKey.PublicKey, _newConsensusKey.PublicKey, _recipient, 100),
            };
            void Rejects(params PatchOperatorRotation.Entry[] entries)
                => Assert.Throws<ArgumentException>(
                    () => PatchOperatorRotation.Validate(entries, consensus));

            // Consistent.
            PatchOperatorRotation.Validate(new[] { Entry(OldOperator, _newOperator, 100) }, consensus);

            // The first rotation must replace PatchTableSheet.Operator (typo guard).
            Rejects(Entry(other, _newOperator, 100));
            Rejects(Entry(OldOperator, OldOperator, 100));

            // The chain validator must be a consensus key rotation operator at the same height.
            Rejects(new PatchOperatorRotation.Entry(
                other, OldOperator, _newOperator, _admin, AdminValidUntil, 100));
            Rejects(Entry(OldOperator, _newOperator, 101));

            // The admin is not an operator.  Its expiry may be at or before F (written as it
            // is), but not negative.
            Rejects(new PatchOperatorRotation.Entry(
                Validator, OldOperator, _newOperator, _newOperator, AdminValidUntil, 100));
            PatchOperatorRotation.Validate(
                new[]
                {
                    new PatchOperatorRotation.Entry(
                        Validator, OldOperator, _newOperator, _admin, 100, 100),
                },
                consensus);
            PatchOperatorRotation.Validate(
                new[]
                {
                    new PatchOperatorRotation.Entry(
                        Validator, OldOperator, _newOperator, _admin, 50, 100),
                },
                consensus);
            Rejects(new PatchOperatorRotation.Entry(
                Validator, OldOperator, _newOperator, _admin, -1, 100));

            Assert.NotNull(PatchOperatorRotation.Check(new[] { Entry(other, _newOperator, 100) }, consensus));
        }

        [Fact]
        public void Entry_FromHex()
        {
            var entry = PatchOperatorRotation.Entry.FromHex(
                Validator.ToString(),
                OldOperator.ToHex(),
                _newOperator.ToHex(),
                _admin.ToString(),
                AdminValidUntil,
                7L);
            Assert.Equal(
                new PatchOperatorRotation.Entry(
                    Validator, OldOperator, _newOperator, _admin, AdminValidUntil, 7L),
                entry);
        }

        [Fact]
        public void Serialization()
        {
            var action = new RotatePatchOperator();
            Assert.Equal(Null.Value, action.PlainValue);
            action.LoadPlainValue(action.PlainValue);
        }

        private static IWorld ExecuteRotate(IWorld world, long blockIndex, Address miner)
            => new RotatePatchOperator().Execute(new ActionContext
            {
                PreviousState = world,
                BlockIndex = blockIndex,
                Miner = miner,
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

        private static IWorld Forge(IWorld world, Address key, IValue value)
            => world.SetAccount(
                Addresses.PatchOperatorRotation,
                world.GetAccount(Addresses.PatchOperatorRotation).SetState(key, value));

        private static IValue ForgedRecord(Address oldOperator, Address newOperator)
            => List.Empty
                .Add("patch_operator_rotation")
                .Add(1)
                .Add(oldOperator.Bencoded)
                .Add(newOperator.Bencoded)
                .Add(1);

        private void AssertAdminState(IWorld world)
        {
            var admin = new AdminState((Dictionary)world.GetLegacyState(AdminState.Address)!);
            Assert.Equal(_admin, admin.AdminAddress);
            Assert.Equal(AdminValidUntil, admin.ValidUntil);
        }

        private PatchOperatorRotation.Entry Entry(Address oldOperator, Address newOperator, long height)
            => new PatchOperatorRotation.Entry(
                Validator, oldOperator, newOperator, _admin, AdminValidUntil, height);

        private IDisposable Override(long activationHeight)
        {
            var consensus = ConsensusKeyRotation.OverrideEntriesForTesting(new[]
            {
                new ConsensusKeyRotation.Entry(
                    Validator,
                    _validatorKey.PublicKey,
                    _newConsensusKey.PublicKey,
                    _recipient,
                    activationHeight),
            });
            var patch = PatchOperatorRotation.OverrideEntriesForTesting(new[]
            {
                Entry(OldOperator, _newOperator, activationHeight),
            });
            return new Both(patch, consensus);
        }

        private IWorld Setup(out long height, long adminValidUntil)
        {
            height = 1L;
            var world = EnsureToMintAsset(World, _validatorKey, DelegationCurrency * 100, height++);
            world = EnsurePromotedValidator(world, _validatorKey, DelegationCurrency * 100, height++);
            return world
                .SetLegacyState(AdminState.Address, new AdminState(_admin, adminValidUntil).Serialize())
                .SetLegacyState(Sheet, "initial".Serialize());
        }

        private sealed class Both : IDisposable
        {
            private readonly IDisposable _first;
            private readonly IDisposable _second;

            public Both(IDisposable first, IDisposable second)
            {
                _first = first;
                _second = second;
            }

            public void Dispose()
            {
                _first.Dispose();
                _second.Dispose();
            }
        }
    }
}
