/**
 * Names of lib9c `Nekoyume.Model.Item.ItemSubType`, in declaration order
 * (`Lib9c/Model/Item/ItemType.cs`). lib9c serializes the enum by name
 * (`ToString()`), so these are the only accepted values.
 */
export const ITEM_SUB_TYPES = [
  "Food",
  "FullCostume",
  "HairCostume",
  "EarCostume",
  "EyeCostume",
  "TailCostume",
  "Weapon",
  "Armor",
  "Belt",
  "Necklace",
  "Ring",
  "EquipmentMaterial",
  "FoodMaterial",
  "MonsterPart",
  "NormalMaterial",
  "Hourglass",
  "ApStone",
  "Chest",
  "Title",
  "Aura",
  "Grimoire",
  "Scroll",
  "Circle",
] as const;

export type ItemSubType = (typeof ITEM_SUB_TYPES)[number];
