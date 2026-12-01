namespace Lib9c.Tests.Action
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.Serialization.Formatters.Binary;
    using Bencodex.Types;
    using Lib9c;
    using Libplanet.Action;
    using Libplanet.Action.State;
    using Libplanet.Crypto;
    using Libplanet.Mocks;
    using Libplanet.Types.Assets;
    using Nekoyume;
    using Nekoyume.Action;
    using Nekoyume.Battle;
    using Nekoyume.Exceptions;
    using Nekoyume.Extensions;
    using Nekoyume.Model;
    using Nekoyume.Model.EnumType;
    using Nekoyume.Model.Item;
    using Nekoyume.Model.Mail;
    using Nekoyume.Model.Quest;
    using Nekoyume.Model.Rune;
    using Nekoyume.Model.Skill;
    using Nekoyume.Model.State;
    using Nekoyume.Module;
    using Nekoyume.TableData;
    using Nekoyume.TableData.Crystal;
    using Xunit;
    using static SerializeKeys;

    public class HackAndSlashTest
    {
        private const int ExtendedWorldId = 10;
        private const int ExtendedStageIdOffset = 450;
        private const int ExtendedEntryMaterialId = 900001;
        private const int StageRewardBoostTotalPlayCount = 3;
        private const string WorldOpenHeader =
            "id,world_id,stage_end,prerequisite_open_id,min_block_index,fallback_block_index,effective_delay_block\n";

        private readonly Dictionary<string, string> _sheets;
        private readonly TableSheets _tableSheets;

        private readonly Address _agentAddress;

        private readonly Address _avatarAddress;
        private readonly AvatarState _avatarState;

        private readonly Address _inventoryAddress;
        private readonly Address _worldInformationAddress;
        private readonly Address _questListAddress;

        private readonly Address _rankingMapAddress;

        private readonly WeeklyArenaState _weeklyArenaState;
        private readonly IWorld _initialState;

        public HackAndSlashTest()
        {
            _sheets = TableSheetsImporter.ImportSheets();
            _tableSheets = new TableSheets(_sheets);

            var privateKey = new PrivateKey();
            _agentAddress = privateKey.PublicKey.Address;
            var agentState = new AgentState(_agentAddress);

            _avatarAddress = _agentAddress.Derive("avatar");
            var gameConfigState = new GameConfigState(_sheets[nameof(GameConfigSheet)]);
            _rankingMapAddress = _avatarAddress.Derive("ranking_map");
            _avatarState = AvatarState.Create(
                _avatarAddress,
                _agentAddress,
                0,
                _tableSheets.GetAvatarSheets(),
                _rankingMapAddress
            );
            _avatarState.level = 100;

            _inventoryAddress = _avatarAddress.Derive(LegacyInventoryKey);
            _worldInformationAddress = _avatarAddress.Derive(LegacyWorldInformationKey);
            _questListAddress = _avatarAddress.Derive(LegacyQuestListKey);
            agentState.avatarAddresses.Add(0, _avatarAddress);
            _weeklyArenaState = new WeeklyArenaState(0);
#pragma warning disable CS0618
            // Use of obsolete method Currency.Legacy(): https://github.com/planetarium/lib9c/discussions/1319
            var currency = Currency.Legacy("NCG", 2, null);
#pragma warning restore CS0618
            var goldCurrencyState = new GoldCurrencyState(currency);
            _initialState = new World(MockUtil.MockModernWorldState);
            _initialState = _initialState
                .SetLegacyState(Addresses.GoldCurrency, goldCurrencyState.Serialize())
                .SetLegacyState(_weeklyArenaState.address, _weeklyArenaState.Serialize())
                .SetAgentState(_agentAddress, agentState)
                .SetAvatarState(_avatarAddress, _avatarState)
                .SetLegacyState(gameConfigState.address, gameConfigState.Serialize())
                .SetActionPoint(_avatarAddress, DailyReward.ActionPointMax);

            foreach (var (key, value) in _sheets)
            {
                _initialState = _initialState
                    .SetLegacyState(Addresses.TableSheet.Derive(key), value.Serialize());
            }

            foreach (var address in _avatarState.combinationSlotAddresses)
            {
                var slotState = new CombinationSlotState(
                    address,
                    GameConfig.RequireClearedStageLevel.CombinationEquipmentAction);
                _initialState = _initialState.SetLegacyState(address, slotState.Serialize());
            }
        }

        [Theory]
        [InlineData(GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot, 1, 2, true)]
        [InlineData(GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot, 1, 1, true)]
        [InlineData(200, 1, GameConfig.RequireClearedStageLevel.ActionsInRankingBoard, true)]
        [InlineData(GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot, 1, 1, false)]
        [InlineData(200, 1, GameConfig.RequireClearedStageLevel.ActionsInRankingBoard, false)]
        public void Execute(int avatarLevel, int worldId, int stageId, bool isClearedBefore)
        {
            Assert.True(_tableSheets.WorldSheet.TryGetValue(worldId, out var worldRow));
            Assert.True(stageId >= worldRow.StageBegin);
            Assert.True(stageId <= worldRow.StageEnd);
            Assert.True(_tableSheets.StageSheet.TryGetValue(stageId, out _));

            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = avatarLevel;
            var clearedStageId = _tableSheets.StageSheet.First?.Id ?? 0;
            clearedStageId = isClearedBefore ? Math.Max(clearedStageId, stageId - 1) : stageId - 1;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var costumes = new List<Guid>();
            IRandom random = new TestRandom();
            if (avatarLevel >= GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot)
            {
                var costumeId = _tableSheets
                    .CostumeItemSheet
                    .Values
                    .First(r => r.ItemSubType == ItemSubType.FullCostume)
                    .Id;

                var costume = (Costume)ItemFactory.CreateItem(
                    _tableSheets.ItemSheet[costumeId],
                    random);
                previousAvatarState.inventory.AddItem(costume);
                costumes.Add(costume.ItemId);
            }

            var equipments = Doomfist.GetAllParts(_tableSheets, previousAvatarState.level);
            foreach (var equipment in equipments)
            {
                previousAvatarState.inventory.AddItem(equipment, iLock: null);
            }

            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };
            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var state = _initialState
                .SetAvatarState(_avatarAddress, previousAvatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize()));

            var action = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });

            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            var nextCpAccount = nextState.GetAccountState(Addresses.GetCpAccountAddress(BattleType.Adventure));
            var nextCpState = new CpState(nextCpAccount.GetState(_avatarAddress));

            Assert.True(nextCpState.Cp > 0);
            Assert.True(nextAvatarState.worldInformation.IsStageCleared(stageId));
            Assert.Equal(30, nextAvatarState.mailBox.Count);
        }

        [Fact]
        public void Execute_ExtendedWorld_CanPlayWithoutEntryCost()
        {
            const int normalFinalWorldId = 9;
            const int normalFinalStageId = 450;
            const int extendedStageId = ExtendedStageIdOffset + 1; // 451 (base stage 1)
            const int totalPlayCount = 3;

            var state = _initialState;
            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = 100;

            // Prepare WorldInformation: normal cleared up to final stage and trigger hard world unlock.
            var worldSheet = state.GetSheet<WorldSheet>();
            var worldUnlockSheet = state.GetSheet<WorldUnlockSheet>();
            avatarState.worldInformation = new WorldInformation(0, worldSheet, normalFinalStageId);
            avatarState.worldInformation.ClearStage(
                normalFinalWorldId,
                normalFinalStageId,
                1,
                worldSheet,
                worldUnlockSheet);

            // Prepare equipments.
            var equipments = Doomfist.GetAllParts(_tableSheets, avatarState.level).ToList();
            foreach (var equipment in equipments)
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            var stageRow = state.GetSheet<StageSheet>()[extendedStageId];
            var expectedEntryCostItemCount = stageRow.EntryCostItemId > 0
                ? checked(stageRow.EntryCostItemCount * totalPlayCount)
                : 0;

            if (stageRow.EntryCostItemId > 0 && expectedEntryCostItemCount > 0)
            {
                var materialItemSheet = state.GetSheet<MaterialItemSheet>();
                var entryCostRow = materialItemSheet[stageRow.EntryCostItemId];
                var entryCostItem = ItemFactory.CreateTradableMaterial(entryCostRow);
                avatarState.inventory.AddItem(entryCostItem, expectedEntryCostItemCount);
            }

            state = state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(normalFinalWorldId.Serialize()));

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = ExtendedWorldId,
                StageId = extendedStageId,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = totalPlayCount,
                EntryCostItemId = stageRow.EntryCostItemId,
                EntryCostItemCount = expectedEntryCostItemCount,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });

            // Lazy migration: world 10 should be synced to legacy `world_ids`.
            Assert.True(nextState.TryGetLegacyState(_avatarAddress.Derive("world_ids"), out List rawIds));
            var unlockedWorldIds = rawIds.ToList(StateExtensions.ToInteger);
            Assert.Contains(ExtendedWorldId, unlockedWorldIds);

            // WorldInformation should also contain world 10 as unlocked.
            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.True(nextAvatarState.worldInformation.TryGetWorld(ExtendedWorldId, out var extendedWorld));
            Assert.True(extendedWorld.IsUnlocked);
        }

        [Fact]
        public void Execute_StageFavReward_MintsFavByTotalPlayCount()
        {
            const int normalFinalWorldId = 9;
            const int normalFinalStageId = 450;
            const int extendedStageId = ExtendedStageIdOffset + 1; // 451 (base stage 1)
            const int totalPlayCount = 3;
            const string favTicker = "CRYSTAL";
            const int favAmountPerPlay = 1000;

            // Build a modified StageSheet where stage 451 has a deterministic FAV reward.
            var lines = _sheets[nameof(StageSheet)].Split('\n').ToList();
            var header = lines[0].TrimEnd('\r').Split(',').ToList();
            var ticker1Index = header.IndexOf("fungible_asset_reward_ticker_1");
            var ratio1Index = header.IndexOf("fungible_asset_reward_ratio_1");
            var min1Index = header.IndexOf("fungible_asset_reward_min_1");
            var max1Index = header.IndexOf("fungible_asset_reward_max_1");
            var favDropMinIndex = header.IndexOf("fav_drop_min");
            var favDropMaxIndex = header.IndexOf("fav_drop_max");
            for (var i = 1; i < lines.Count; i++)
            {
                var trimmed = lines[i].TrimEnd('\r');
                var comma = trimmed.IndexOf(',');
                if (comma >= 0 && trimmed.Substring(0, comma) == extendedStageId.ToString())
                {
                    var cols = trimmed.Split(',').ToList();
                    while (cols.Count < header.Count)
                    {
                        cols.Add(string.Empty);
                    }

                    if (ticker1Index >= 0)
                    {
                        cols[ticker1Index] = favTicker;
                    }

                    if (ratio1Index >= 0)
                    {
                        cols[ratio1Index] = "100";
                    }

                    if (min1Index >= 0)
                    {
                        cols[min1Index] = favAmountPerPlay.ToString();
                    }

                    if (max1Index >= 0)
                    {
                        cols[max1Index] = favAmountPerPlay.ToString();
                    }

                    for (var favIndex = 2; favIndex <= 5; favIndex++)
                    {
                        var t = header.IndexOf($"fungible_asset_reward_ticker_{favIndex}");
                        var r = header.IndexOf($"fungible_asset_reward_ratio_{favIndex}");
                        var mn = header.IndexOf($"fungible_asset_reward_min_{favIndex}");
                        var mx = header.IndexOf($"fungible_asset_reward_max_{favIndex}");
                        if (t >= 0)
                        {
                            cols[t] = string.Empty;
                        }

                        if (r >= 0)
                        {
                            cols[r] = string.Empty;
                        }

                        if (mn >= 0)
                        {
                            cols[mn] = string.Empty;
                        }

                        if (mx >= 0)
                        {
                            cols[mx] = string.Empty;
                        }
                    }

                    if (favDropMinIndex >= 0)
                    {
                        cols[favDropMinIndex] = "1";
                    }

                    if (favDropMaxIndex >= 0)
                    {
                        cols[favDropMaxIndex] = "1";
                    }

                    lines[i] = string.Join(",", cols);
                    break;
                }
            }

            var state = _initialState.SetLegacyState(
                Addresses.TableSheet.Derive(nameof(StageSheet)),
                string.Join('\n', lines).Serialize());

            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = 100;

            var worldSheet = state.GetSheet<WorldSheet>();
            var worldUnlockSheet = state.GetSheet<WorldUnlockSheet>();
            avatarState.worldInformation = new WorldInformation(0, worldSheet, normalFinalStageId);
            avatarState.worldInformation.ClearStage(
                normalFinalWorldId,
                normalFinalStageId,
                1,
                worldSheet,
                worldUnlockSheet);

            var equipments = Doomfist.GetAllParts(_tableSheets, avatarState.level).ToList();
            foreach (var equipment in equipments)
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            var stageRow = state.GetSheet<StageSheet>()[extendedStageId];
            var expectedEntryCostItemCount = stageRow.EntryCostItemId > 0
                ? checked(stageRow.EntryCostItemCount * totalPlayCount)
                : 0;

            if (stageRow.EntryCostItemId > 0 && expectedEntryCostItemCount > 0)
            {
                var materialItemSheet = state.GetSheet<MaterialItemSheet>();
                var entryCostRow = materialItemSheet[stageRow.EntryCostItemId];
                var entryCostItem = ItemFactory.CreateTradableMaterial(entryCostRow);
                avatarState.inventory.AddItem(entryCostItem, expectedEntryCostItemCount);
            }

            state = state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(normalFinalWorldId.Serialize()));
            state = AvatarCpBooster.Apply(state, _sheets, _avatarAddress);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = ExtendedWorldId,
                StageId = extendedStageId,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = totalPlayCount,
                EntryCostItemId = stageRow.EntryCostItemId,
                EntryCostItemCount = expectedEntryCostItemCount,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });

            var favCurrency = Currencies.GetCurrencyByTicker(favTicker);
            var recipient = Currencies.PickAddress(favCurrency, _agentAddress, _avatarAddress);
            var expectedBalance = favCurrency * checked(favAmountPerPlay * totalPlayCount);
            Assert.Equal(expectedBalance, nextState.GetBalance(recipient, favCurrency));
        }

        [Theory]
        [InlineData(0, 3)] // entryCostItemId not set (0)
        [InlineData(900001, 0)] // entryCostItemCount not set (0)
        [InlineData(900001, 2)] // entryCostItemCount off by one (expect 3, got 2)
        [InlineData(1, 3)] // wrong entryCostItemId
        public void Execute_ExtendedWorld_ThrowsInvalidActionField_WhenHardMaterialMismatch(
            int entryCostItemId, int entryCostItemCount)
        {
            const int normalFinalWorldId = 9;
            const int normalFinalStageId = 450;
            const int extendedStageId = ExtendedStageIdOffset + 1;
            const int totalPlayCount = 3;

            var state = _initialState;
            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = 100;

            var worldSheet = state.GetSheet<WorldSheet>();
            var worldUnlockSheet = state.GetSheet<WorldUnlockSheet>();
            avatarState.worldInformation = new WorldInformation(0, worldSheet, normalFinalStageId);
            avatarState.worldInformation.ClearStage(
                normalFinalWorldId, normalFinalStageId, 1, worldSheet, worldUnlockSheet);

            var equipments = Doomfist.GetAllParts(_tableSheets, avatarState.level).ToList();
            foreach (var equipment in equipments)
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            state = state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(normalFinalWorldId.Serialize()));

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = ExtendedWorldId,
                StageId = extendedStageId,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = totalPlayCount,
                EntryCostItemId = entryCostItemId,
                EntryCostItemCount = entryCostItemCount,
            };

            Assert.Throws<InvalidActionFieldException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                        BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                    }));
        }

        [Fact]
        public void Execute_World9_FinalStageClears_SyncsWorld10ToLegacyWorldIds()
        {
            const int worldId = 9;
            const int stageId = 450;

            // Override StageWaveSheet so stage 450 has trivially weak enemies,
            // making the battle deterministically winnable regardless of RNG.
            var waveLines = _sheets[nameof(StageWaveSheet)].Split('\n')
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();
            var weakWave = "450,{0},204010,1,1,,,,,,,,,,{1}";
            waveLines.RemoveAll(l => l.TrimEnd('\r').StartsWith("450,"));
            waveLines.Add(string.Format(weakWave, 1, 0));
            waveLines.Add(string.Format(weakWave, 2, 0));
            waveLines.Add(string.Format(weakWave, 3, 1));

            // Override StageSheet so stage 450 has zero enemy stat modifiers
            // (hp/atk/def/cri/hit/spd additional = 0) to ensure the battle is winnable.
            var stageLines = _sheets[nameof(StageSheet)].Split('\n').ToList();
            for (var i = 1; i < stageLines.Count; i++)
            {
                var trimmed = stageLines[i].TrimEnd('\r');
                var cols = trimmed.Split(',');
                if (cols.Length > 0 && cols[0] == "450")
                {
                    // Zero out enemy initial stat modifiers (columns 3-8).
                    for (var c = 3; c <= 8 && c < cols.Length; c++)
                    {
                        cols[c] = "0";
                    }

                    stageLines[i] = string.Join(",", cols);
                    break;
                }
            }

            var state = _initialState
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(StageWaveSheet)),
                    string.Join('\n', waveLines).Serialize())
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(StageSheet)),
                    string.Join('\n', stageLines).Serialize());

            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = 100;

            // Make world 9 playable up to the final stage.
            var worldSheet = state.GetSheet<WorldSheet>();
            avatarState.worldInformation = new WorldInformation(0, worldSheet, stageId - 1);

            // Prepare equipments.
            var equipments = Doomfist.GetAllParts(_tableSheets, avatarState.level).ToList();
            foreach (var equipment in equipments)
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            state = state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize()));

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });

            Assert.True(nextState.TryGetLegacyState(_avatarAddress.Derive("world_ids"), out List rawIds));
            var unlockedWorldIds = rawIds.ToList(StateExtensions.ToInteger);
            Assert.Contains(ExtendedWorldId, unlockedWorldIds);

            // WorldInformation should also contain world 10 as unlocked.
            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.True(nextAvatarState.worldInformation.TryGetWorld(ExtendedWorldId, out var extendedWorld));
            Assert.True(extendedWorld.IsUnlocked);
        }

        [Theory]
        [InlineData(4, 200)]
        public void Execute_With_UpdateQuestList(int worldId, int stageId)
        {
            var state = _initialState;

            // Remove stageId from WorldQuestSheet
            var worldQuestSheet = state.GetSheet<WorldQuestSheet>();
            var targetRow = worldQuestSheet.OrderedList.FirstOrDefault(e => e.Goal == stageId);
            Assert.NotNull(targetRow);
            // Update new AvatarState
            var avatarState = AvatarState.Create(
                _avatarAddress,
                _agentAddress,
                0,
                state.GetAvatarSheets(),
                _rankingMapAddress);
            avatarState.level = 400;
            avatarState.exp = state.GetSheet<CharacterLevelSheet>().OrderedList.First(e => e.Level == 400).Exp;
            avatarState.worldInformation = new WorldInformation(0, state.GetSheet<WorldSheet>(), stageId);

            var equipments = Doomfist.GetAllParts(_tableSheets, avatarState.level);
            foreach (var equipment in equipments)
            {
                avatarState.inventory.AddItem(equipment);
            }

            state = state
                .SetAvatarState(avatarState.address, avatarState);
            Assert.Equal(400, avatarState.level);
            Assert.True(avatarState.worldInformation.IsWorldUnlocked(worldId));
            Assert.True(avatarState.worldInformation.IsStageCleared(stageId));

            var avatarWorldQuests = avatarState.questList.OfType<WorldQuest>().ToList();
            Assert.Equal(worldQuestSheet.Count, avatarWorldQuests.Count);
            Assert.Empty(avatarState.questList.completedQuestIds);
            Assert.Equal(equipments.Count, avatarState.inventory.Items.Count);

            // HackAndSlash
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = avatarState.address,
            };

            avatarState = state.GetAvatarState(avatarState.address);
            avatarWorldQuests = avatarState.questList.OfType<WorldQuest>().ToList();
            Assert.DoesNotContain(avatarWorldQuests, e => e.Complete);

            state = state.SetLegacyState(
                _avatarAddress.Derive("world_ids"),
                List.Empty.Add(worldId.Serialize())
            );

            // Second Execute
            state = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                });

            avatarState = state.GetAvatarState(avatarState.address);
            avatarWorldQuests = avatarState.questList.OfType<WorldQuest>().ToList();
            Assert.Equal(worldQuestSheet.Count, avatarWorldQuests.Count);
            Assert.Single(avatarWorldQuests, e => e.Goal == stageId && e.Complete);
        }

        [Fact]
        public void MaxLevelTest()
        {
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            var maxLevel = _tableSheets.CharacterLevelSheet.Max(row => row.Value.Level);
            var expRow = _tableSheets.CharacterLevelSheet[maxLevel];
            var maxLevelExp = expRow.Exp;
            var requiredExp = expRow.ExpNeed;

            previousAvatarState.level = maxLevel;
            previousAvatarState.exp = maxLevelExp + requiredExp - 1;

            var stageId = 0;
            try
            {
                stageId = _tableSheets.StageSheet
                    .FirstOrDefault(
                        row =>
                            previousAvatarState.level - row.Value.Id <= StageRewardExpHelper.DifferLowerLimit ||
                            previousAvatarState.level - row.Value.Id > StageRewardExpHelper.DifferUpperLimit)
                    .Value.Id;
            }
            catch
            {
                // There is no stage that a avatar state which level is max can earning exp.
                return;
            }

            var worldRow = _tableSheets.WorldSheet
                .FirstOrDefault(
                    row => stageId >= row.Value.StageBegin &&
                        stageId <= row.Value.StageEnd);
            var worldId = worldRow.Value.Id;

            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                Math.Max(_tableSheets.StageSheet.First?.Id ?? 1, stageId));

            var state = _initialState.SetAvatarState(_avatarAddress, previousAvatarState);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                });

            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.Equal(maxLevelExp + requiredExp - 1, nextAvatarState.exp);
            Assert.Equal(previousAvatarState.level, nextAvatarState.level);
        }

        [Theory]
        [InlineData(ItemSubType.Weapon, GameConfig.MaxEquipmentSlotCount.Weapon)]
        [InlineData(ItemSubType.Armor, GameConfig.MaxEquipmentSlotCount.Armor)]
        [InlineData(ItemSubType.Belt, GameConfig.MaxEquipmentSlotCount.Belt)]
        [InlineData(ItemSubType.Necklace, GameConfig.MaxEquipmentSlotCount.Necklace)]
        [InlineData(ItemSubType.Ring, GameConfig.MaxEquipmentSlotCount.Ring)]
        public void MultipleEquipmentTest(ItemSubType type, int maxCount)
        {
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            var maxLevel = _tableSheets.CharacterLevelSheet.Max(row => row.Value.Level);
            var expRow = _tableSheets.CharacterLevelSheet[maxLevel];
            var maxLevelExp = expRow.Exp;

            previousAvatarState.level = maxLevel;
            previousAvatarState.exp = maxLevelExp;

            var weaponRows = _tableSheets
                .EquipmentItemSheet
                .Values
                .Where(r => r.ItemSubType == type)
                .Take(maxCount + 1);

            var equipments = new List<Guid>();
            foreach (var row in weaponRows)
            {
                var equipment = ItemFactory.CreateItem(
                        _tableSheets.EquipmentItemSheet[row.Id],
                        new TestRandom())
                    as Equipment;

                equipments.Add(equipment.ItemId);
                previousAvatarState.inventory.AddItem(equipment);
            }

            var state = _initialState.SetAvatarState(_avatarAddress, previousAvatarState);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equipments,
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var exec = Assert.Throws<DuplicateEquipmentException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<DuplicateEquipmentException>(exec);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Execute_Throw_FailedLoadStateException(bool empty)
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var state = empty
                ? new World(MockUtil.MockModernWorldState)
                : _initialState
                    .SetAvatarState(_avatarAddress, _avatarState)
                    .SetAccount(Addresses.Inventory, new Account(MockUtil.MockAccountState));

            var exec = Assert.Throws<FailedLoadStateException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<FailedLoadStateException>(exec);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(51)]
        public void ExecuteThrowSheetRowColumnException(int stageId)
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var exec = Assert.Throws<SheetRowColumnException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = _initialState,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<SheetRowColumnException>(exec);
        }

        [Fact]
        public void ExecuteThrowSheetRowNotFoundExceptionByStage()
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var state = _initialState;
            state = state.SetLegacyState(Addresses.TableSheet.Derive(nameof(StageSheet)), "test".Serialize());

            var exec = Assert.Throws<SheetRowNotFoundException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<SheetRowNotFoundException>(exec);
        }

        [Fact]
        public void ExecuteThrowFailedAddWorldException()
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var state = _initialState;
            var worldSheet = new WorldSheet();
            worldSheet.Set("test");
            var avatarState = new AvatarState(_avatarState)
            {
                worldInformation = new WorldInformation(0, worldSheet, false),
            };
            state = state.SetAvatarState(_avatarAddress, avatarState);

            Assert.False(avatarState.worldInformation.IsStageCleared(0));

            var exec = Assert.Throws<FailedAddWorldException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<FailedAddWorldException>(exec);
        }

        [Theory]
        // Try challenge Mimisbrunnr.
        [InlineData(GameConfig.MimisbrunnrWorldId, GameConfig.MimisbrunnrStartStageId, false)]
        // Unlock CRYSTAL first.
        [InlineData(2, 51, false)]
        [InlineData(2, 51, true)]
        public void Execute_Throw_InvalidWorldException(int worldId, int stageId, bool unlockedIdsExist)
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var state = _initialState;
            if (unlockedIdsExist)
            {
                state = state.SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize())
                );
            }

            var exec = Assert.Throws<InvalidWorldException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<InvalidWorldException>(exec);
        }

        [Fact]
        public void ExecuteThrowInvalidStageException()
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 3,
                AvatarAddress = _avatarAddress,
            };

            var avatarState = new AvatarState(_avatarState);
            avatarState.worldInformation.ClearStage(
                1,
                1,
                0,
                _tableSheets.WorldSheet,
                _tableSheets.WorldUnlockSheet
            );

            avatarState.worldInformation.TryGetWorld(1, out var world);

            Assert.True(world.IsStageCleared);
            Assert.True(avatarState.worldInformation.IsWorldUnlocked(1));

            var state = _initialState;
            state = state.SetAvatarState(_avatarAddress, avatarState);

            var exec = Assert.Throws<InvalidStageException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<InvalidStageException>(exec);
        }

        [Fact]
        public void ExecuteThrowInvalidStageExceptionUnlockedWorld()
        {
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 2,
                AvatarAddress = _avatarAddress,
            };

            _avatarState.worldInformation.TryGetWorld(1, out var world);
            Assert.False(world.IsStageCleared);

            var exec = Assert.Throws<InvalidStageException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = _initialState,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<InvalidStageException>(exec);
        }

        [Theory]
        [InlineData(ItemSubType.Weapon)]
        [InlineData(ItemSubType.Armor)]
        [InlineData(ItemSubType.Belt)]
        [InlineData(ItemSubType.Necklace)]
        [InlineData(ItemSubType.Ring)]
        public void ExecuteThrowInvalidEquipmentException(ItemSubType itemSubType)
        {
            var avatarState = new AvatarState(_avatarState);
            var equipRow = _tableSheets.EquipmentItemSheet.Values.First(r => r.ItemSubType == itemSubType);
            var equipment = ItemFactory.CreateItemUsable(equipRow, Guid.NewGuid(), 100);
            avatarState.inventory.AddItem(equipment);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>
                {
                    equipment.ItemId,
                },
                RuneInfos = new List<RuneSlotInfo>(),
                Foods = new List<Guid>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var state = _initialState.SetAvatarState(_avatarAddress, avatarState);

            var exec = Assert.Throws<RequiredBlockIndexException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<RequiredBlockIndexException>(exec);
        }

        [Theory]
        [InlineData(ItemSubType.Weapon)]
        [InlineData(ItemSubType.Armor)]
        [InlineData(ItemSubType.Belt)]
        [InlineData(ItemSubType.Necklace)]
        [InlineData(ItemSubType.Ring)]
        public void ExecuteThrowEquipmentSlotUnlockException(ItemSubType itemSubType)
        {
            var state = _initialState;
            var avatarState = new AvatarState(_avatarState)
            {
                level = 0,
            };
            state = state.SetAvatarState(_avatarAddress, avatarState);

            var equipRow = _tableSheets.EquipmentItemSheet.Values.First(r => r.ItemSubType == itemSubType);
            var equipment = ItemFactory.CreateItemUsable(equipRow, Guid.NewGuid(), 0);
            avatarState.inventory.AddItem(equipment);
            state = state.SetAvatarState(_avatarAddress, avatarState);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>
                {
                    equipment.ItemId,
                },
                RuneInfos = new List<RuneSlotInfo>(),
                Foods = new List<Guid>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var exec = Assert.Throws<EquipmentSlotUnlockException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<EquipmentSlotUnlockException>(exec);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5, 2)]
        [InlineData(120, 25)]
        public void ExecuteThrowNotEnoughActionPointException(int ap, int playCount = 1)
        {
            var avatarState = new AvatarState(_avatarState);

            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = playCount,
            };

            var state = _initialState;
            state = state.SetAvatarState(_avatarAddress, avatarState)
                .SetActionPoint(_avatarAddress, ap);

            var exec = Assert.Throws<NotEnoughActionPointException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<NotEnoughActionPointException>(exec);
        }

        [Fact]
        public void ExecuteWithoutPlayCount()
        {
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = 1;
            var clearedStageId = 0;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var costumes = new List<Guid>();
            var equipments = new List<Guid>();
            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };

            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var state = _initialState.SetAvatarState(_avatarAddress, previousAvatarState);

            var action = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments,
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = 1,
                });

            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.True(nextAvatarState.worldInformation.IsStageCleared(1));
        }

        [Theory]
        [InlineData(15)]
        [InlineData(30)]
        [InlineData(50)]
        [InlineData(75)]
        [InlineData(100)]
        [InlineData(120)]
        [InlineData(150)]
        [InlineData(200)]
        public void Execute_Throw_NotEnoughAvatarLevelException(int avatarLevel)
        {
            var avatarState = new AvatarState(_avatarState)
            {
                level = avatarLevel,
            };

            var state = _initialState;
            var itemIds = new[] { GameConfig.DefaultAvatarWeaponId, 40100000, };
            foreach (var itemId in itemIds)
            {
                foreach (var requirementRow in _tableSheets.ItemRequirementSheet.OrderedList
                    .Where(e => e.ItemId >= itemId && e.Level > avatarState.level)
                    .Take(3))
                {
                    var costumes = new List<Guid>();
                    var equipments = new List<Guid>();
                    var random = new TestRandom(DateTimeOffset.Now.Millisecond);
                    if (_tableSheets.EquipmentItemSheet.TryGetValue(requirementRow.ItemId, out var row))
                    {
                        var equipment = ItemFactory.CreateItem(row, random);
                        avatarState.inventory.AddItem(equipment);
                        equipments.Add(((INonFungibleItem)equipment).NonFungibleId);
                    }
                    else if (_tableSheets.CostumeItemSheet.TryGetValue(requirementRow.ItemId, out var row2))
                    {
                        var costume = ItemFactory.CreateItem(row2, random);
                        avatarState.inventory.AddItem(costume);
                        costumes.Add(((INonFungibleItem)costume).NonFungibleId);
                    }

                    state = state.SetAvatarState(_avatarAddress, avatarState)
                        .SetActionPoint(_avatarAddress, 99999999);

                    var action = new HackAndSlash
                    {
                        Costumes = costumes,
                        Equipments = equipments,
                        Foods = new List<Guid>(),
                        RuneInfos = new List<RuneSlotInfo>(),
                        WorldId = 1,
                        StageId = 1,
                        AvatarAddress = avatarState.address,
                    };

                    var exec = Assert.Throws<NotEnoughAvatarLevelException>(
                        () => action.Execute(
                            new ActionContext
                            {
                                PreviousState = state,
                                Signer = avatarState.agentAddress,
                                RandomSeed = random.Seed,
                            }));

                    SerializeException<NotEnoughAvatarLevelException>(exec);
                }
            }
        }

        [Fact]
        public void ExecuteThrowInvalidItemCountException()
        {
            var avatarState = new AvatarState(_avatarState)
            {
                level = 1,
            };

            var state = _initialState.SetActionPoint(_avatarAddress, 99999999);
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = avatarState.address,
                TotalPlayCount = 24,
                ApStoneCount = -1,
            };

            var exec = Assert.Throws<InvalidItemCountException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = avatarState.agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<InvalidItemCountException>(exec);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(-1, 0)]
        [InlineData(0, 1)]
        [InlineData(-1, 1)]
        public void ExecuteThrowPlayCountIsZeroException(int totalPlayCount, int apStoneCount)
        {
            var avatarState = new AvatarState(_avatarState)
            {
                level = 1,
            };

            var state = _initialState.SetActionPoint(_avatarAddress, 99999999);
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = avatarState.address,
                TotalPlayCount = totalPlayCount,
                ApStoneCount = apStoneCount,
            };

            var exec = Assert.Throws<PlayCountIsZeroException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = avatarState.agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<PlayCountIsZeroException>(exec);
        }

        [Fact]
        public void ExecuteThrowUsageLimitExceedException()
        {
            var state = _initialState;
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarState.address,
                TotalPlayCount = 1,
                ApStoneCount = 11,
            };

            var exec = Assert.Throws<UsageLimitExceedException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _avatarState.agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<UsageLimitExceedException>(exec);
        }

        [Fact]
        public void ExecuteThrowNotEnoughMaterialException()
        {
            var state = _initialState;
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = _avatarState.address,
                TotalPlayCount = 1,
                ApStoneCount = 1,
            };

            var exec = Assert.Throws<NotEnoughMaterialException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _avatarState.agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<NotEnoughMaterialException>(exec);
        }

        [Theory]
        [InlineData(1, 15)]
        [InlineData(2, 55)]
        [InlineData(3, 111)]
        [InlineData(4, 189)]
        [InlineData(4, 200)]
        [InlineData(5, 250)]
        [InlineData(6, 300)]
        public void CheckRewardItems(int worldId, int stageId)
        {
            Assert.True(_tableSheets.WorldSheet.TryGetValue(worldId, out var worldRow));
            Assert.True(stageId >= worldRow.StageBegin);
            Assert.True(stageId <= worldRow.StageEnd);
            Assert.True(_tableSheets.StageSheet.TryGetValue(stageId, out var stageRow));

            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = 400;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                stageId);

            var costumes = new List<Guid>();
            var random = new TestRandom();
            var costumeId = _tableSheets
                .CostumeItemSheet
                .Values
                .First(r => r.ItemSubType == ItemSubType.FullCostume)
                .Id;

            var costume = (Costume)ItemFactory.CreateItem(
                _tableSheets.ItemSheet[costumeId],
                random);
            previousAvatarState.inventory.AddItem(costume);
            costumes.Add(costume.ItemId);

            var equipments = Doomfist.GetAllParts(_tableSheets, previousAvatarState.level);
            foreach (var equipment in equipments)
            {
                previousAvatarState.inventory.AddItem(equipment);
            }

            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };
            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var state = _initialState
                .SetAvatarState(_avatarAddress, previousAvatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    Enumerable.Range(1, worldId).ToList().Select(i => i.Serialize()).Serialize())
                .SetActionPoint(_avatarAddress, 999999);

            var action = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = 1,
                });

            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.True(nextAvatarState.worldInformation.IsStageCleared(stageId));
            Assert.Equal(30, nextAvatarState.mailBox.Count);

            var prevItemMap = previousAvatarState.itemMap;
            var nextItemMap = nextAvatarState.itemMap;
            var totalCount = 0;
            // calculate get item count
            foreach (var kv in nextItemMap)
            {
                // exclude hourglass or appotion
                if (kv.Key is 400000 or 500000)
                {
                    continue;
                }

                var prevCount = prevItemMap.TryGetValue(kv.Key, out var value)
                    ? value
                    : 0;
                var nextCount = kv.Value;
                totalCount += nextCount - prevCount;
            }

            var questListCompletedQuestIds = nextAvatarState.questList.completedQuestIds;
            var completedQuest =
                nextAvatarState.questList.Where(i => questListCompletedQuestIds.Contains(i.Id));
            var questSum = 0;
            foreach (var quest in completedQuest)
            {
                foreach (var tuple in quest.Reward.ItemMap)
                {
                    // exclude hourglass or appotion
                    if (tuple.Item1 is 400000 or 500000)
                    {
                        continue;
                    }

                    questSum += tuple.Item2;
                }
            }

            var min = stageRow.Rewards.OrderBy(x => x.Min).First().Min;
            var max = stageRow.Rewards.OrderBy(x => x.Max).First().Max;
            var totalMin = min * stageRow.DropItemMin + questSum;
            var totalMax = max * stageRow.DropItemMax + questSum;
            // var totalCount = rewardItem.Sum(x => x.count);
            var materialItemSheet = _tableSheets.MaterialItemSheet;
            Assert.InRange(totalCount, totalMin, totalMax);

            var circleRow = materialItemSheet.Values.First(i => i.ItemSubType == ItemSubType.Circle);
            var circleRewardData = stageRow.Rewards.FirstOrDefault(reward => reward.ItemId == circleRow.Id);
            if (circleRewardData != null)
            {
                var circles = nextAvatarState.inventory.Items.Where(x => x.item.Id == circleRow.Id);
                Assert.All(circles, x => Assert.True(x.item is TradableMaterial));
            }
        }

        [Theory]
        [InlineData(false, false, false, false)]
        [InlineData(false, true, true, false)]
        [InlineData(false, true, true, true)]
        [InlineData(false, true, false, false)]
        [InlineData(true, false, false, false)]
        [InlineData(true, true, false, false)]
        [InlineData(true, true, true, false)]
        [InlineData(true, true, true, true)]
        public void CheckCrystalRandomSkillState(
            bool clear,
            bool skillStateExist,
            bool useCrystalSkill,
            bool setSkillByArgument)
        {
            const int worldId = 1;
            const int stageId = 10;
            const int clearedStageId = 9;
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = clear ? 400 : 1;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var costumes = new List<Guid>();
            var random = new TestRandom();
            var costumeId = _tableSheets
                .CostumeItemSheet
                .Values
                .First(r => r.ItemSubType == ItemSubType.FullCostume)
                .Id;

            var costume = (Costume)ItemFactory.CreateItem(
                _tableSheets.ItemSheet[costumeId],
                random);
            previousAvatarState.inventory.AddItem(costume);
            costumes.Add(costume.ItemId);

            var equipments = Doomfist.GetAllParts(_tableSheets, previousAvatarState.level);
            foreach (var equipment in equipments)
            {
                previousAvatarState.inventory.AddItem(equipment);
            }

            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };
            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var state = _initialState.SetAvatarState(_avatarAddress, previousAvatarState)
                .SetActionPoint(_avatarAddress, 999999);

            state = state.SetLegacyState(
                _avatarAddress.Derive("world_ids"),
                List.Empty.Add(worldId.Serialize())
            );

            var skillStateAddress = Addresses.GetSkillStateAddressFromAvatarAddress(_avatarAddress);
            CrystalRandomSkillState skillState = null;
            if (skillStateExist)
            {
                skillState = new CrystalRandomSkillState(skillStateAddress, stageId);
                if (useCrystalSkill)
                {
                    skillState.Update(int.MaxValue, _tableSheets.CrystalStageBuffGachaSheet);
                    skillState.Update(
                        _tableSheets.CrystalRandomBuffSheet
                            .Select(pair => pair.Value.Id).ToList());
                }

                state = state.SetLegacyState(skillStateAddress, skillState.Serialize());
            }

            int? stageBuffId = null;
            if (useCrystalSkill)
            {
                stageBuffId = skillState?.GetHighestRankSkill(_tableSheets.CrystalRandomBuffSheet);
                Assert.NotNull(stageBuffId);
            }

            if (clear)
            {
                previousAvatarState.EquipItems(costumes.Concat(equipments.Select(e => e.ItemId)));
            }

            var action = new HackAndSlash
            {
                Costumes = clear ? costumes : new List<Guid>(),
                Equipments = clear
                    ? equipments.Select(e => e.NonFungibleId).ToList()
                    : new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
                StageBuffId = setSkillByArgument
                    ? stageBuffId
                    : null,
            };

            var ctx = new ActionContext
            {
                PreviousState = state,
                Signer = _agentAddress,
                RandomSeed = 0,
                BlockIndex = 1,
            };
            var nextState = action.Execute(ctx);
            var skillsOnWaveStart = new List<Skill>();
            if (useCrystalSkill)
            {
                var skill = _tableSheets
                    .SkillSheet
                    .FirstOrDefault(
                        pair => pair.Key == _tableSheets
                            .CrystalRandomBuffSheet[stageBuffId.Value].SkillId);
                if (skill.Value != null)
                {
                    skillsOnWaveStart.Add(SkillFactory.GetV1(skill.Value, default, 100));
                }
            }

            var contextRandom = new TestRandom(ctx.RandomSeed);
            var simulator = new StageSimulatorV3(
                contextRandom,
                previousAvatarState,
                new List<Guid>(),
                null,
                skillsOnWaveStart,
                worldId,
                stageId,
                _tableSheets.StageSheet[stageId],
                _tableSheets.StageWaveSheet[stageId],
                false,
                StageRewardExpHelper.GetExp(previousAvatarState.level, stageId),
                _tableSheets.GetSimulatorSheets(),
                _tableSheets.EnemySkillSheet,
                _tableSheets.CostumeStatSheet,
                StageSimulatorV3.GetWaveRewards(
                    contextRandom,
                    _tableSheets.StageSheet[stageId],
                    _tableSheets.MaterialItemSheet));
            simulator.Simulate();
            var log = simulator.Log;
            var skillStateIValue =
                nextState.GetLegacyState(skillStateAddress);
            var serialized = skillStateIValue as List;
            Assert.NotNull(serialized);
            var nextSkillState = new CrystalRandomSkillState(skillStateAddress, serialized);
            Assert.Equal(skillStateAddress, nextSkillState.Address);
            if (log.IsClear)
            {
                Assert.Equal(stageId + 1, nextSkillState.StageId);
                Assert.Equal(0, nextSkillState.StarCount);
            }
            else
            {
                Assert.Equal(stageId, nextSkillState.StageId);
                skillState?.Update(log.clearedWaveNumber, _tableSheets.CrystalStageBuffGachaSheet);
                Assert.Equal(skillState?.StarCount ?? log.clearedWaveNumber, nextSkillState.StarCount);
            }

            Assert.Empty(nextSkillState.SkillIds);
        }

        [Theory]
        [InlineData(1, 24)]
        [InlineData(2, 24)]
        [InlineData(3, 30)]
        [InlineData(4, 30)]
        [InlineData(5, 40)]
        public void CheckUsedApByStaking(int level, int playCount)
        {
            const int worldId = 1;
            const int stageId = 5;
            const int clearedStageId = 4;
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = 400;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var stakeStateAddress = LegacyStakeState.DeriveAddress(_agentAddress);
            var stakeState = new LegacyStakeState(stakeStateAddress, 1);
            var requiredGold = _tableSheets.StakeRegularRewardSheet.OrderedRows
                .FirstOrDefault(r => r.Level == level)?.RequiredGold ?? 0;
            var context = new ActionContext();
            var state = _initialState
                .SetAvatarState(_avatarAddress, previousAvatarState)
                .SetActionPoint(_avatarAddress, 120)
                .SetLegacyState(stakeStateAddress, stakeState.SerializeV2())
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize()))
                .MintAsset(context, stakeStateAddress, requiredGold * _initialState.GetGoldCurrency());

            var expectedAp = state.GetActionPoint(_avatarAddress) -
                _tableSheets.StakeActionPointCoefficientSheet.GetActionPointByStaking(
                    _tableSheets.StageSheet[stageId].CostAP,
                    playCount,
                    level);
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
                StageBuffId = null,
                TotalPlayCount = playCount,
            };

            var ctx = new ActionContext
            {
                PreviousState = state,
                Signer = _agentAddress,
                RandomSeed = 0,
                BlockIndex = 1,
            };
            var nextState = action.Execute(ctx);
            Assert.Equal(expectedAp, nextState.GetActionPoint(_avatarAddress));
        }

        [Theory]
        [InlineData(1, 1, 24, 0)]
        [InlineData(1, 1, 25, 5)]
        [InlineData(2, 1, 24, 0)]
        [InlineData(2, 1, 25, 5)]
        [InlineData(3, 1, 30, 0)]
        [InlineData(3, 1, 31, 4)]
        [InlineData(4, 1, 30, 0)]
        [InlineData(4, 1, 31, 4)]
        [InlineData(5, 1, 40, 0)]
        [InlineData(5, 1, 41, 3)]
        public void CheckUsingApStoneWithStaking(int level, int apStoneCount, int totalRepeatCount, int expectedUsingAp)
        {
            const int worldId = 1;
            const int stageId = 5;
            const int clearedStageId = 4;
            const int itemId = 303100;
            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = 400;
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);
            var apStoneRow = _tableSheets.MaterialItemSheet.Values.First(
                r =>
                    r.ItemSubType == ItemSubType.ApStone);
            var apStone = ItemFactory.CreateTradableMaterial(apStoneRow);
            previousAvatarState.inventory.AddItem(apStone, apStoneCount);
            var stakeStateAddress = LegacyStakeState.DeriveAddress(_agentAddress);
            var stakeState = new LegacyStakeState(stakeStateAddress, 1);
            var requiredGold = _tableSheets.StakeRegularRewardSheet.OrderedRows
                .FirstOrDefault(r => r.Level == level)?.RequiredGold ?? 0;
            var context = new ActionContext();
            var state = _initialState
                .SetAvatarState(_avatarAddress, previousAvatarState)
                .SetActionPoint(_avatarAddress, expectedUsingAp)
                .SetLegacyState(stakeStateAddress, stakeState.SerializeV2())
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize()))
                .MintAsset(context, stakeStateAddress, requiredGold * _initialState.GetGoldCurrency());

            var itemCount = previousAvatarState.inventory.Items
                .FirstOrDefault(i => i.item.Id == itemId)?.count ?? 0;
            var expectedItemCount = itemCount + totalRepeatCount;
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
                StageBuffId = null,
                TotalPlayCount = totalRepeatCount,
                ApStoneCount = apStoneCount,
            };

            var ctx = new ActionContext
            {
                PreviousState = state,
                Signer = _agentAddress,
                RandomSeed = 0,
                BlockIndex = 1,
            };
            var nextState = action.Execute(ctx);
            var nextAvatar = nextState.GetAvatarState(_avatarAddress);
            Assert.Equal(expectedItemCount, nextAvatar.inventory.Items.First(i => i.item.Id == itemId).count);
            Assert.False(nextAvatar.inventory.HasItem(apStoneRow.Id));
            Assert.Equal(0, nextState.GetActionPoint(_avatarAddress));
        }

        [Fact]
        public void ExecuteThrowInvalidRepeatPlayException()
        {
            var avatarState = new AvatarState(_avatarState)
            {
                level = 1,
            };

            var apStoneRow = _tableSheets.MaterialItemSheet.Values.First(
                r =>
                    r.ItemSubType == ItemSubType.ApStone);
            var apStone = ItemFactory.CreateTradableMaterial(apStoneRow);
            avatarState.inventory.AddItem(apStone);
            var state = _initialState.SetAvatarState(_avatarAddress, avatarState)
                .SetActionPoint(_avatarAddress, 99999);
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = 1,
                StageId = 1,
                AvatarAddress = avatarState.address,
                TotalPlayCount = 1,
                ApStoneCount = 1,
            };

            var exec = Assert.Throws<InvalidRepeatPlayException>(
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = avatarState.agentAddress,
                        RandomSeed = 0,
                    }));

            SerializeException<InvalidRepeatPlayException>(exec);
        }

        [Fact]
        public void ExecuteTwoRepetitions()
        {
            var avatarLevel = 50;
            var worldId = 1;
            var stageId = 20;
            Assert.True(_tableSheets.WorldSheet.TryGetValue(worldId, out var worldRow));
            Assert.True(stageId >= worldRow.StageBegin);
            Assert.True(stageId <= worldRow.StageEnd);
            Assert.True(_tableSheets.StageSheet.TryGetValue(stageId, out _));

            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = avatarLevel;
            var clearedStageId = _tableSheets.StageSheet.First?.Id ?? 0;
            clearedStageId = Math.Max(clearedStageId, stageId - 1);
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var costumes = new List<Guid>();
            IRandom random = new TestRandom();
            if (avatarLevel >= GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot)
            {
                var costumeId = _tableSheets
                    .CostumeItemSheet
                    .Values
                    .First(r => r.ItemSubType == ItemSubType.FullCostume)
                    .Id;

                var costume = (Costume)ItemFactory.CreateItem(
                    _tableSheets.ItemSheet[costumeId],
                    random);
                previousAvatarState.inventory.AddItem(costume);
                costumes.Add(costume.ItemId);
            }

            var equipments = Doomfist.GetAllParts(_tableSheets, previousAvatarState.level);
            foreach (var equipment in equipments)
            {
                previousAvatarState.inventory.AddItem(equipment);
            }

            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };
            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var state = _initialState
                .SetAvatarState(_avatarAddress, previousAvatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(worldId.Serialize()));

            var allRuneState = state.GetRuneState(_avatarAddress, out _);
            if (!allRuneState.TryGetRuneState(30001, out _))
            {
                allRuneState.AddRuneState(new RuneState(30001, 1));
            }

            if (!allRuneState.TryGetRuneState(10002, out _))
            {
                allRuneState.AddRuneState(new RuneState(10002, 1));
            }

            state = state.SetRuneState(_avatarAddress, allRuneState);

            var action = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>()
                {
                    new (0, 30001),
                    new (1, 10002),
                },
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });

            var action2 = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>()
                {
                    new (0, 10002),
                    new (1, 30001),
                },
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            action2.Execute(
                new ActionContext
                {
                    PreviousState = nextState,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = ActionObsoleteConfig.V100301ExecutedBlockIndex,
                });
        }

        [Theory]
        [InlineData(0, 30001, 1, 30001, typeof(DuplicatedRuneIdException))]
        [InlineData(1, 10002, 1, 30001, typeof(DuplicatedRuneSlotIndexException))]
        public void ExecuteDuplicatedException(int slotIndex, int runeId, int slotIndex2, int runeId2, Type exception)
        {
            var avatarLevel = 50;
            var worldId = 1;
            var stageId = 20;
            Assert.True(_tableSheets.WorldSheet.TryGetValue(worldId, out var worldRow));
            Assert.True(stageId >= worldRow.StageBegin);
            Assert.True(stageId <= worldRow.StageEnd);
            Assert.True(_tableSheets.StageSheet.TryGetValue(stageId, out _));

            var previousAvatarState = _initialState.GetAvatarState(_avatarAddress);
            previousAvatarState.level = avatarLevel;
            var clearedStageId = _tableSheets.StageSheet.First?.Id ?? 0;
            clearedStageId = Math.Max(clearedStageId, stageId - 1);
            previousAvatarState.worldInformation = new WorldInformation(
                0,
                _tableSheets.WorldSheet,
                clearedStageId);

            var costumes = new List<Guid>();
            IRandom random = new TestRandom();
            if (avatarLevel >= GameConfig.RequireCharacterLevel.CharacterFullCostumeSlot)
            {
                var costumeId = _tableSheets
                    .CostumeItemSheet
                    .Values
                    .First(r => r.ItemSubType == ItemSubType.FullCostume)
                    .Id;

                var costume = (Costume)ItemFactory.CreateItem(
                    _tableSheets.ItemSheet[costumeId],
                    random);
                previousAvatarState.inventory.AddItem(costume);
                costumes.Add(costume.ItemId);
            }

            var equipments = Doomfist.GetAllParts(_tableSheets, previousAvatarState.level);
            foreach (var equipment in equipments)
            {
                previousAvatarState.inventory.AddItem(equipment);
            }

            var mailEquipmentRow = _tableSheets.EquipmentItemSheet.Values.First();
            var mailEquipment = ItemFactory.CreateItemUsable(mailEquipmentRow, default, 0);
            var result = new CombinationConsumable5.ResultModel
            {
                id = default,
                gold = 0,
                actionPoint = 0,
                recipeId = 1,
                materials = new Dictionary<Material, int>(),
                itemUsable = mailEquipment,
            };
            for (var i = 0; i < 100; i++)
            {
                var mail = new CombinationMail(result, i, default, 0);
                previousAvatarState.Update(mail);
            }

            var context = new ActionContext();
            var state = _initialState.SetAvatarState(_avatarAddress, previousAvatarState);

            state = state.SetLegacyState(
                _avatarAddress.Derive("world_ids"),
                List.Empty.Add(worldId.Serialize())
            );

            var ncgCurrency = state.GetGoldCurrency();
            state = state.MintAsset(context, _agentAddress, 99999 * ncgCurrency);

            var unlockRuneSlot = new UnlockRuneSlot()
            {
                AvatarAddress = _avatarAddress,
                SlotIndex = 1,
            };

            state = unlockRuneSlot.Execute(
                new ActionContext
                {
                    BlockIndex = 1,
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                });

            var action = new HackAndSlash
            {
                Costumes = costumes,
                Equipments = equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>()
                {
                    new (slotIndex, runeId),
                    new (slotIndex2, runeId2),
                },
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
            };

            Assert.Throws(
                exception,
                () => action.Execute(
                    new ActionContext
                    {
                        PreviousState = state,
                        Signer = _agentAddress,
                        RandomSeed = 0,
                    }));
        }

        [Theory]
        [InlineData(150, true)] // inside [100, 200)
        [InlineData(250, false)] // after the schedule ends
        public void Execute_AppliesScheduledStageRewardBoost(long blockIndex, bool scheduled)
        {
            const int stageId = ExtendedStageIdOffset + 1;
            var (state, prevMaterials) = PrepareStageRewardBoost(stageId);

            var plain = ExecuteStageRewardBoost(
                StageRewardBoostFixture.WithoutBoostSchedule(state),
                stageId,
                blockIndex);
            var patched = ExecuteStageRewardBoost(
                StageRewardBoostFixture.WithBoostSchedule(state, StageRewardBoostFixture.BoostCsv(stageId)),
                stageId,
                blockIndex);

            // The boost draws nothing, so every battle plays out the same.
            Assert.Equal(plain.Exp, patched.Exp);
            Assert.Equal(StageRewardBoostTotalPlayCount * 1000, plain.Fav.MajorUnit);
            if (!scheduled)
            {
                Assert.Equal(plain.Inventory, patched.Inventory);
                Assert.Equal(plain.Fav, patched.Fav);
                return;
            }

            Assert.Equal(plain.Fav * 2, patched.Fav);
            var gained = 0;
            foreach (var id in plain.Materials.Keys.Union(patched.Materials.Keys))
            {
                prevMaterials.TryGetValue(id, out var prev);
                plain.Materials.TryGetValue(id, out var plainCount);
                patched.Materials.TryGetValue(id, out var patchedCount);
                Assert.Equal(2 * (plainCount - prev), patchedCount - prev);
                gained += plainCount - prev;
            }

            Assert.True(gained > 0, "the stage should reward items");
        }

        [Fact]
        public void Execute_IsUnchangedWhenTheChainWasNeverPatchedWithBoostScheduleSheet()
        {
            const int stageId = ExtendedStageIdOffset + 1;
            var (state, _) = PrepareStageRewardBoost(stageId);
            const long blockIndex = 150;

            var unpatched = ExecuteStageRewardBoost(
                StageRewardBoostFixture.WithoutBoostSchedule(state),
                stageId,
                blockIndex);
            var empty = ExecuteStageRewardBoost(
                StageRewardBoostFixture.WithBoostSchedule(state, StageRewardBoostFixture.EmptyCsv),
                stageId,
                blockIndex);
            var unmatched = ExecuteStageRewardBoost(
                StageRewardBoostFixture.WithBoostSchedule(state, StageRewardBoostFixture.UnmatchedCsv(stageId)),
                stageId,
                blockIndex);

            foreach (var other in new[] { empty, unmatched })
            {
                Assert.Equal(unpatched.Inventory, other.Inventory);
                Assert.Equal(unpatched.Fav, other.Fav);
                Assert.Equal(unpatched.Exp, other.Exp);
            }
        }

        [Fact]
        public void Execute_ExtendsStoredWorldRange_WhenSheetGrows()
        {
            // The avatar's world 11 was stored when the sheet still ended at 520; the patched
            // sheet ends at 550 and the opening is applied.
            var state = WithWorldOpenSheets(
                WithStoredWorld11End(PrepareWorld11(clearedStageId: 520), storedEnd: 520, clearedStageId: 520),
                null,
                "1,11,550,,0,100,0\n",
                null);
            Assert.True(state.GetAvatarState(_avatarAddress).worldInformation.TryGetWorld(11, out var stored));
            Assert.Equal(520, stored.StageEnd);

            var next = PlayWorld11(state, 521);

            var worldInformation = next.GetAvatarState(_avatarAddress).worldInformation;
            Assert.True(worldInformation.TryGetWorld(11, out var world));
            Assert.Equal(550, world.StageEnd);
            Assert.True(worldInformation.IsStageCleared(521));
        }

        [Fact]
        public void Execute_ClearingLastStage_AddsNextWorld()
        {
            var state = WithWorldOpenSheets(
                WithWorldRows(
                    PrepareWorld11(clearedStageId: 549),
                    "11,Hard 2,501,550\n12,Hard 3,551,600\n",
                    "1011,11,550,12,0\n",
                    549,
                    550),
                null,
                "1,11,550,,0,100,0\n",
                null);

            var next = PlayWorld11(state, 550);

            var worldInformation = next.GetAvatarState(_avatarAddress).worldInformation;
            Assert.True(worldInformation.TryGetWorld(12, out var world12));
            Assert.True(world12.IsUnlocked);
            Assert.False(world12.IsStageCleared);
        }

        [Fact]
        public void Execute_ClearingLastStage_Throws_WhenUnlockRowPrecedesWorldRow()
        {
            // WorldUnlockSheet names world 12 but WorldSheet has no row for it yet.
            var state = WithWorldOpenSheets(
                WithWorldRows(
                    PrepareWorld11(clearedStageId: 549),
                    "11,Hard 2,501,550\n",
                    "1011,11,550,12,0\n",
                    549,
                    550),
                null,
                "1,11,550,,0,100,0\n",
                null);

            var exc = Assert.Throws<FailedToUnlockWorldException>(() => PlayWorld11(state, 550));
            Assert.Contains("12", exc.Message);
        }

        [Fact]
        public void Execute_EntersNewWorld_ClearedBeforeWorldRowExisted()
        {
            // Stage 550 was cleared before WorldSheet had world 12, so the avatar has no world 12.
            var state = WithWorldOpenSheets(
                WithWorldRows(
                    PrepareWorld11(clearedStageId: 550),
                    "11,Hard 2,501,550\n12,Hard 3,551,600\n",
                    "1011,11,550,12,0\n",
                    551),
                null,
                "1,11,550,,0,100,0\n2,12,600,,0,100,0\n",
                null);
            Assert.False(state.GetAvatarState(_avatarAddress).worldInformation.TryGetWorld(12, out _));

            // Entering a world needs it in world_ids, which only UnlockWorld adds (9->10 aside).
            state = new UnlockWorld
            {
                WorldIds = new List<int> { 12, },
                AvatarAddress = _avatarAddress,
            }.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = 100,
                });

            var next = PlayWorld11(state, 551, worldId: 12);

            var worldInformation = next.GetAvatarState(_avatarAddress).worldInformation;
            Assert.True(worldInformation.TryGetWorld(12, out var world12));
            Assert.True(world12.IsUnlocked);
            Assert.True(worldInformation.IsStageCleared(551));
        }

        [Fact]
        public void Execute_StageNotOpened_Throws()
        {
            var state = PrepareWorld11(clearedStageId: 520);
            Assert.Throws<StageNotOpenedException>(() => PlayWorld11(state, 521));

            // A pending opening (fallback still ahead) keeps it locked as well.
            var pending = WithWorldOpenSheets(state, null, "1,11,550,,0,1000000,0\n", null);
            Assert.Throws<StageNotOpenedException>(() => PlayWorld11(pending, 521));
        }

        [Fact]
        public void Execute_StageOpened_ByFallback()
        {
            const long blockIndex = 100;
            var state = WithWorldOpenSheets(
                PrepareWorld11(clearedStageId: 520),
                null,
                $"1,11,550,,0,{blockIndex},0\n",
                null);

            var next = PlayWorld11(state, 521, blockIndex: blockIndex);

            Assert.True(next.GetAvatarState(_avatarAddress).worldInformation.IsStageCleared(521));
        }

        [Fact]
        public void FirstClear_CountsOnce()
        {
            var state = WithWorldOpenSheets(
                PrepareWorld11(clearedStageId: 519),
                "1,STAGE_FIRST_CLEAR,520,520,0\n2,STAGE_PLAY,501,550,0\n",
                "1,11,550,,0,1000000,0\n",
                "1,1,1,100\n1,1,2,100\n");

            var first = PlayWorld11(state, 520);
            Assert.True(first.GetAvatarState(_avatarAddress).worldInformation.IsStageCleared(520));
            Assert.Equal(1, first.GetCounter(1));
            Assert.Equal(1, first.GetCounter(2));

            var again = PlayWorld11(first, 520);
            Assert.Equal(1, again.GetCounter(1));
            Assert.Equal(2, again.GetCounter(2));
            Assert.False(again.TryGetConfirmedBlock(1, out _));
        }

        [Fact]
        public void FirstClear_ReachesThreshold_ConfirmsOpen()
        {
            const long blockIndex = 100;
            var state = WithWorldOpenSheets(
                PrepareWorld11(clearedStageId: 519),
                "1,STAGE_FIRST_CLEAR,520,520,0\n",
                "1,11,550,,0,1000000,0\n",
                "1,1,1,1\n");

            var next = PlayWorld11(state, 520, blockIndex: blockIndex);

            Assert.True(next.TryGetConfirmedBlock(1, out var confirmed));
            Assert.Equal(blockIndex, confirmed);
        }

        /// <summary>
        /// A multi-play HackAndSlash that first-clears the stage counts the first clear once and
        /// the play counter by the number of battles won.
        /// </summary>
        [Fact]
        public void MultiHas_FirstClearCountsOnce_PlayCountsWins()
        {
            const int totalPlayCount = 3;
            var state = WithWorldOpenSheets(
                PrepareWorld11(clearedStageId: 519),
                "1,STAGE_FIRST_CLEAR,520,520,0\n2,STAGE_PLAY,501,550,0\n",
                "1,11,550,,0,1000000,0\n",
                "1,1,1,100\n1,1,2,100\n");

            var next = PlayWorld11(state, 520, totalPlayCount);

            Assert.True(next.GetAvatarState(_avatarAddress).worldInformation.IsStageCleared(520));
            Assert.Equal(1, next.GetCounter(1));
            Assert.Equal(totalPlayCount, next.GetCounter(2));
        }

        /// <summary>
        /// A lost battle counts neither as a first clear nor as a play.
        /// </summary>
        [Fact]
        public void LostBattle_DoesNotCount()
        {
            const int totalPlayCount = 3;
            // Stage 520 normally reuses stage 1's waves; give it stage 300's so an unequipped
            // level-1 avatar loses.
            var state = WithWorldOpenSheets(
                PrepareWorld11(clearedStageId: 519, level: 1)
                    .SetLegacyState(
                        Addresses.TableSheet.Derive(nameof(StageWaveSheet)),
                        CopyRows(_sheets[nameof(StageWaveSheet)], 300, 520, 521).Serialize()),
                "1,STAGE_FIRST_CLEAR,520,520,0\n2,STAGE_PLAY,501,550,0\n",
                "1,11,550,,0,1000000,0\n",
                "1,1,1,100\n1,1,2,100\n");

            var next = PlayWorld11(state, 520, totalPlayCount, equip: false);

            Assert.False(next.GetAvatarState(_avatarAddress).worldInformation.IsStageCleared(520));
            Assert.Equal(0, next.GetCounter(1));
            Assert.Equal(0, next.GetCounter(2));
            AssertAccountUnchanged(state, next, Addresses.GlobalCounter);
        }

        [Fact]
        public void LevelUpDuringBattle_UsesStartLevel()
        {
            const int startLevel = 100;
            var levelSheet = _tableSheets.CharacterLevelSheet;
            var state = WithWorldOpenSheets(
                PrepareWorld11(
                    clearedStageId: 519,
                    level: startLevel,
                    exp: levelSheet[startLevel + 1].Exp - 1),
                $"1,STAGE_FIRST_CLEAR,520,520,{startLevel + 1}\n2,STAGE_PLAY,501,550,{startLevel + 1}\n",
                "1,11,550,,0,1000000,0\n",
                "1,1,1,100\n1,1,2,100\n");

            var next = PlayWorld11(state, 520);

            Assert.True(next.GetAvatarState(_avatarAddress).level > startLevel);
            Assert.Equal(0, next.GetCounter(1));
            Assert.Equal(0, next.GetCounter(2));
            AssertAccountUnchanged(state, next, Addresses.GlobalCounter);
        }

        [Fact]
        public void Gate_WorldRowMissing_ExistingError()
        {
            var state = PrepareWorld11(clearedStageId: 520);
            var withoutWorld11 = state.SetLegacyState(
                Addresses.TableSheet.Derive(nameof(WorldSheet)),
                _sheets[nameof(WorldSheet)].Serialize());
            Assert.Throws<SheetRowNotFoundException>(() => PlayWorld11(withoutWorld11, 521));

            // Out of the world's range still fails the range check before the gate.
            Assert.Throws<SheetRowColumnException>(() => PlayWorld11(state, 551));
        }

        [Fact]
        public void NoWorldOpenSheets_StateIdenticalToBefore()
        {
            var state = PrepareWorld11(clearedStageId: 519);

            var next = PlayWorld11(state, 520, totalPlayCount: 3);

            Assert.True(next.GetAvatarState(_avatarAddress).worldInformation.IsStageCleared(520));
            AssertAccountUnchanged(state, next, Addresses.GlobalCounter);
            AssertAccountUnchanged(state, next, Addresses.WorldOpen);
        }

        private static void AssertAccountUnchanged(IWorld before, IWorld after, Address account) =>
            Assert.Equal(
                before.GetAccountState(account).Trie.Hash,
                after.GetAccountState(account).Trie.Hash);

        private static string CopyRows(string csv, int sourceId, params int[] targetIds)
        {
            var lines = csv.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
            var source = lines.Where(l => l.Split(',')[0] == sourceId.ToString()).ToList();
            // Replace rows that already exist under a target id (e.g. live StageSheet now ships
            // stages 501-520) instead of adding duplicate keys.
            var targets = targetIds.Select(t => t.ToString()).ToHashSet();
            lines = lines.Where((l, i) => i == 0 || !targets.Contains(l.Split(',')[0])).ToList();
            foreach (var target in targetIds)
            {
                lines.AddRange(source.Select(l => target + l.Substring(l.IndexOf(','))));
            }

            return string.Join("\n", lines) + "\n";
        }

        private static IWorld WithWorldOpenSheets(IWorld state, string counters, string opens, string conds)
        {
            if (counters is not null)
            {
                state = state.SetLegacyState(
                    Addresses.GetSheetAddress<GlobalCounterSheet>(),
                    (Text)("id,type,target_begin,target_end,min_avatar_level\n" + counters));
            }

            if (opens is not null)
            {
                state = state.SetLegacyState(
                    Addresses.GetSheetAddress<WorldOpenSheet>(),
                    (Text)(WorldOpenHeader + opens));
            }

            if (conds is not null)
            {
                state = state.SetLegacyState(
                    Addresses.GetSheetAddress<WorldOpenConditionSheet>(),
                    (Text)("open_id,condition_group,counter_id,threshold\n" + conds));
            }

            return state;
        }

        private static void SerializeException<T>(Exception exec)
            where T : Exception
        {
            var formatter = new BinaryFormatter();
            using var ms = new MemoryStream();
            formatter.Serialize(ms, exec);

            ms.Seek(0, SeekOrigin.Begin);
            var deserialized = (T)formatter.Deserialize(ms);

            Assert.Equal(exec.Message, deserialized.Message);
        }

        private static Dictionary<int, int> CountMaterials(AvatarState avatarState) =>
            avatarState.inventory.Items
                .Where(i => i.item is Material)
                .GroupBy(i => i.item.Id)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.count));

        /// <summary>
        /// An avatar that wins every play of <paramref name="stageId"/>, which grants 1000 crystal
        /// per clear, with every quest removed so that only stage rewards reach the inventory.
        /// </summary>
        private (IWorld State, Dictionary<int, int> Materials) PrepareStageRewardBoost(int stageId)
        {
            const int normalFinalWorldId = 9;
            const int normalFinalStageId = 450;
            var state = _initialState.SetLegacyState(
                Addresses.TableSheet.Derive(nameof(StageSheet)),
                StageRewardBoostFixture.WithFavReward(_sheets[nameof(StageSheet)], stageId, 1000).Serialize());
            foreach (var name in new[]
                     {
                         nameof(WorldQuestSheet), nameof(CollectQuestSheet), nameof(CombinationQuestSheet),
                         nameof(TradeQuestSheet), nameof(MonsterQuestSheet), nameof(ItemEnhancementQuestSheet),
                         nameof(GeneralQuestSheet), nameof(ItemGradeQuestSheet), nameof(ItemTypeCollectQuestSheet),
                         nameof(GoldQuestSheet), nameof(CombinationEquipmentQuestSheet),
                     })
            {
                var header = _sheets[name].Split('\n')[0].TrimEnd('\r');
                state = state.SetLegacyState(Addresses.TableSheet.Derive(name), header.Serialize());
            }

            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = 100;
            avatarState.questList = new QuestList(
                state.GetQuestSheet(),
                state.GetSheet<QuestRewardSheet>(),
                state.GetSheet<QuestItemRewardSheet>(),
                state.GetSheet<EquipmentItemRecipeSheet>(),
                state.GetSheet<EquipmentItemSubRecipeSheet>());
            var worldSheet = state.GetSheet<WorldSheet>();
            avatarState.worldInformation = new WorldInformation(0, worldSheet, normalFinalStageId);
            avatarState.worldInformation.ClearStage(
                normalFinalWorldId,
                normalFinalStageId,
                1,
                worldSheet,
                state.GetSheet<WorldUnlockSheet>());

            foreach (var equipment in Doomfist.GetAllParts(_tableSheets, avatarState.level))
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            var stageRow = state.GetSheet<StageSheet>()[stageId];
            if (stageRow.EntryCostItemId > 0)
            {
                var entryCostRow = state.GetSheet<MaterialItemSheet>()[stageRow.EntryCostItemId];
                avatarState.inventory.AddItem(
                    ItemFactory.CreateTradableMaterial(entryCostRow),
                    stageRow.EntryCostItemCount * StageRewardBoostTotalPlayCount);
            }

            state = state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(normalFinalWorldId.Serialize()));
            state = AvatarCpBooster.Apply(state, _sheets, _avatarAddress);
            return (state, CountMaterials(state.GetAvatarState(_avatarAddress)));
        }

        private (IValue Inventory, Dictionary<int, int> Materials, FungibleAssetValue Fav, long Exp)
            ExecuteStageRewardBoost(IWorld state, int stageId, long blockIndex)
        {
            var avatarState = state.GetAvatarState(_avatarAddress);
            var stageRow = state.GetSheet<StageSheet>()[stageId];
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = avatarState.inventory.Equipments.Select(e => e.NonFungibleId).ToList(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = ExtendedWorldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = StageRewardBoostTotalPlayCount,
                EntryCostItemId = stageRow.EntryCostItemId,
                EntryCostItemCount = stageRow.EntryCostItemId > 0
                    ? stageRow.EntryCostItemCount * StageRewardBoostTotalPlayCount
                    : 0,
            };

            var nextState = action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = blockIndex,
                });

            var nextAvatarState = nextState.GetAvatarState(_avatarAddress);
            Assert.True(nextAvatarState.worldInformation.IsStageCleared(stageId));
            var favCurrency = Currencies.GetCurrencyByTicker(StageRewardBoostFixture.FavTicker);
            var recipient = Currencies.PickAddress(favCurrency, _agentAddress, _avatarAddress);
            return (
                nextAvatarState.inventory.Serialize(),
                CountMaterials(nextAvatarState),
                nextState.GetBalance(recipient, favCurrency),
                nextAvatarState.exp);
        }

        /// <summary>
        /// Rebuilds the avatar's world information from a sheet where world 11 ends at
        /// <paramref name="storedEnd"/>, as for an avatar created before the sheet grew.
        /// </summary>
        private IWorld WithStoredWorld11End(IWorld state, int storedEnd, int clearedStageId)
        {
            var sheet = new WorldSheet();
            sheet.Set(_sheets[nameof(WorldSheet)].TrimEnd() + $"\n11,Hard 2,501,{storedEnd}\n");
            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.worldInformation = new WorldInformation(0, sheet, clearedStageId);
            return state.SetAvatarState(_avatarAddress, avatarState);
        }

        /// <summary>
        /// Rewrites WorldSheet as the base sheet plus <paramref name="worldRows"/> and
        /// WorldUnlockSheet as the base sheet plus <paramref name="unlockRows"/>, and rewrites the
        /// stage, wave and crystal buff sheets with stage 1 copied into <paramref name="stageIds"/>
        /// only (dropping the stages <see cref="PrepareWorld11"/> copied).
        /// </summary>
        private IWorld WithWorldRows(IWorld state, string worldRows, string unlockRows, params int[] stageIds)
        {
            state = state
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(WorldSheet)),
                    (_sheets[nameof(WorldSheet)].TrimEnd() + "\n" + worldRows).Serialize())
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(WorldUnlockSheet)),
                    (_sheets[nameof(WorldUnlockSheet)].TrimEnd() + "\n" + unlockRows).Serialize());
            foreach (var name in new[] { nameof(StageSheet), nameof(StageWaveSheet), nameof(CrystalStageBuffGachaSheet) })
            {
                state = state.SetLegacyState(
                    Addresses.TableSheet.Derive(name),
                    CopyRows(_sheets[name], 1, stageIds).Serialize());
            }

            return state;
        }

        /// <summary>
        /// World 11 spanning 501-550 with stages 520-521 copied from stage 1 (stage, wave and
        /// crystal buff rows), and an avatar that
        /// cleared up to <paramref name="clearedStageId"/> and unlocked world 11.
        /// </summary>
        private IWorld PrepareWorld11(int clearedStageId, int level = 100, long exp = -1)
        {
            var state = _initialState
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(WorldSheet)),
                    (_sheets[nameof(WorldSheet)].TrimEnd() + "\n11,Hard 2,501,550\n").Serialize())
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(StageSheet)),
                    CopyRows(_sheets[nameof(StageSheet)], 1, 520, 521).Serialize())
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(StageWaveSheet)),
                    CopyRows(_sheets[nameof(StageWaveSheet)], 1, 520, 521).Serialize())
                .SetLegacyState(
                    Addresses.TableSheet.Derive(nameof(CrystalStageBuffGachaSheet)),
                    CopyRows(_sheets[nameof(CrystalStageBuffGachaSheet)], 1, 520, 521).Serialize());

            var avatarState = state.GetAvatarState(_avatarAddress);
            avatarState.level = level;

            // Battles recompute the level from exp, so keep the two consistent.
            avatarState.exp = exp >= 0 ? exp : _tableSheets.CharacterLevelSheet[level].Exp;

            avatarState.worldInformation = new WorldInformation(
                0,
                state.GetSheet<WorldSheet>(),
                clearedStageId);
            foreach (var equipment in Doomfist.GetAllParts(_tableSheets, level))
            {
                avatarState.inventory.AddItem(equipment, iLock: null);
            }

            return state
                .SetAvatarState(_avatarAddress, avatarState)
                .SetLegacyState(
                    _avatarAddress.Derive("world_ids"),
                    List.Empty.Add(11.Serialize()));
        }

        private IWorld PlayWorld11(
            IWorld state,
            int stageId,
            int totalPlayCount = 1,
            long blockIndex = 100,
            bool equip = true,
            int worldId = 11)
        {
            var avatarState = state.GetAvatarState(_avatarAddress);
            var action = new HackAndSlash
            {
                Costumes = new List<Guid>(),
                Equipments = equip
                    ? avatarState.inventory.Equipments.Select(e => e.NonFungibleId).ToList()
                    : new List<Guid>(),
                Foods = new List<Guid>(),
                RuneInfos = new List<RuneSlotInfo>(),
                WorldId = worldId,
                StageId = stageId,
                AvatarAddress = _avatarAddress,
                TotalPlayCount = totalPlayCount,
            };

            return action.Execute(
                new ActionContext
                {
                    PreviousState = state,
                    Signer = _agentAddress,
                    RandomSeed = 0,
                    BlockIndex = blockIndex,
                });
        }
    }
}
