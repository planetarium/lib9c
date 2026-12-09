using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Bencodex.Types;
using Lib9c.Abstractions;
using Libplanet.Action;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Nekoyume.Extensions;
using Nekoyume.Helper;
using Nekoyume.Model.State;
using Nekoyume.Module;
using Nekoyume.TableData;

namespace Nekoyume.Action
{
    [Serializable]
    [ActionType("claim_world_boss_kill_reward")]
    public class ClaimWordBossKillReward : GameAction, IClaimWordBossKillRewardV1
    {
        public Address AvatarAddress;

        Address IClaimWordBossKillRewardV1.AvatarAddress => AvatarAddress;

        /// <inheritdoc />
        /// <exception cref="InvalidAddressException">Thrown if the avatar address does not
        /// belong to the signer.</exception>
        public override IWorld Execute(IActionContext context)
        {
            GasTracer.UseGas(1);
            IWorld states = context.PreviousState;

            // Validate that the avatar address belongs to the signer.
            if (!Addresses.CheckAvatarAddrIsContainedInAgent(context.Signer, AvatarAddress))
            {
                throw new InvalidAddressException();
            }

            Dictionary<Type, (Address, ISheet)> sheets = states.GetSheets(sheetTypes: new [] {
                typeof(WorldBossCharacterSheet),
                typeof(RuneSheet),
                typeof(RuneWeightSheet),
                typeof(WorldBossListSheet),
                typeof(WorldBossKillRewardSheet),
                typeof(MaterialItemSheet),
            });

            var worldBossListSheet = sheets.GetSheet<WorldBossListSheet>();
            int raidId;
            try
            {
                raidId = worldBossListSheet.FindRaidIdByBlockIndex(context.BlockIndex);
            }
            catch (InvalidOperationException)
            {
                raidId = worldBossListSheet.FindPreviousRaidIdByBlockIndex(context.BlockIndex);
            }

            var raiderAddress = Addresses.GetRaiderAddress(AvatarAddress, raidId);
            RaiderState raiderState = states.GetRaiderState(raiderAddress);
            var row = sheets.GetSheet<WorldBossListSheet>().Values.First(r => r.Id == raidId);
            var bossRow = sheets.GetSheet<WorldBossCharacterSheet>().Values.First(x => x.BossId == row.BossId);
            int rank = WorldBossHelper.CalculateRank(bossRow, raiderState.HighScore);
            var worldBossKillRewardRecordAddress = Addresses.GetWorldBossKillRewardRecordAddress(AvatarAddress, raidId);
            var rewardRecord = new WorldBossKillRewardRecord((List) states.GetLegacyState(worldBossKillRewardRecordAddress));
            Address worldBossAddress = Addresses.GetWorldBossAddress(raidId);
            var worldBossState = new WorldBossState((List) states.GetLegacyState(worldBossAddress));
            states.TryGetPatchedSheet<BoostScheduleSheet>(out var boostScheduleSheet);
            var killRewardBoost = boostScheduleSheet?.FindActive(
                BoostScheduleSheet.Targets.WorldBossKillReward,
                worldBossState.Id,
                context.BlockIndex);
            var random = context.GetRandom();
            var inventory = states.GetInventoryV2(AvatarAddress);
            return states.SetWorldBossKillReward(
                context,
                worldBossKillRewardRecordAddress,
                rewardRecord,
                rank,
                worldBossState,
                sheets.GetSheet<RuneWeightSheet>(),
                sheets.GetSheet<WorldBossKillRewardSheet>(),
                sheets.GetSheet<RuneSheet>(),
                sheets.GetSheet<MaterialItemSheet>(),
                random,
                inventory,
                AvatarAddress,
                context.Signer,
                killRewardBoost
            );
        }

        protected override IImmutableDictionary<string, IValue> PlainValueInternal =>
            new Dictionary<string, IValue>
            {
                ["a"] = AvatarAddress.Serialize(),
            }.ToImmutableDictionary();
        protected override void LoadPlainValueInternal(IImmutableDictionary<string, IValue> plainValue)
        {
            AvatarAddress = plainValue["a"].ToAddress();
        }
    }
}
