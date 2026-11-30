import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  EventDungeonBattleSweep,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import {
  NON_CANONICAL_INTS,
  badAddress21,
  gameActionCommonRejections,
  guidListRejections,
  runRejections,
  runRoundTrips,
  runeListRejections,
  setKey,
  valuesOf,
} from "./arena_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("7c9e6679-7425-40de-944b-e07fc1f90ae7");
const g1 = uuidToGuidBytes("00000001-0000-0000-0000-000000000000");
const g2 = uuidToGuidBytes("01000000-0000-0000-0000-000000000000");

const make = (playCount: bigint, full: boolean) => () =>
  new EventDungeonBattleSweep({
    id,
    avatarAddress,
    eventScheduleId: 1001n,
    eventDungeonId: 10010001n,
    eventDungeonStageId: 10010001n,
    equipments: full ? [g2, g1] : [],
    costumes: full ? [g1] : [],
    foods: full ? [g2] : [],
    runeInfos: full
      ? [new RuneSlotInfo(2n, 20001n), new RuneSlotInfo(0n, 10001n)]
      : [],
    playCount,
  });

const cases = [make(1n, false), make(100n, true), make(7n, true)];

describe("EventDungeonBattleSweep", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  test("values.l is the 9-element positional list in lib9c order", () => {
    const l = valuesOf(cases[1]()).get("l") as Value[];
    expect(l.length).toBe(9);
    expect(l[4]).toEqual([g1, g2]);
    expect(l[7]).toEqual([
      ["0", "10001"],
      ["2", "20001"],
    ]);
    expect(l[8]).toBe("100");
  });

  runRoundTrips("event_dungeon_battle_sweep", cases, (d, a) => {
    expect(Buffer.from(d.id)).toEqual(Buffer.from(a.id));
    expect(d.avatarAddress.toHex()).toBe(a.avatarAddress.toHex());
    expect(d.eventScheduleId).toBe(a.eventScheduleId);
    expect(d.eventDungeonId).toBe(a.eventDungeonId);
    expect(d.eventDungeonStageId).toBe(a.eventDungeonStageId);
    expect(d.playCount).toBe(a.playCount);
    expect(d.equipments.length).toBe(a.equipments.length);
    expect(d.runeInfos.length).toBe(a.runeInfos.length);
  });

  const values = valuesOf(cases[1]());
  const l = values.get("l") as Value[];
  const putAt = (i: number) => (x: Value) => {
    const copy = [...l];
    copy[i] = x;
    return setKey(values, "l", copy);
  };
  runRejections("event_dungeon_battle_sweep", [
    ...gameActionCommonRejections(values),
    [
      "a missing l",
      () => new BencodexDictionary([["id", values.get("id") as Value]]),
    ],
    ["l: a 10th element", () => setKey(values, "l", [...l, "0"])],
    ["l: only 8 elements", () => setKey(values, "l", l.slice(0, 8))],
    ["l: a dictionary", () => setKey(values, "l", new BencodexDictionary([]))],
    ["l[0]: 21-byte address", () => putAt(0)(badAddress21)],
    ["l[1]: Integer", () => putAt(1)(1001n)],
    ["l[3]: out of int32", () => putAt(3)("-2147483649")],
    ["playCount 0", () => putAt(8)("0")],
    ["playCount -1", () => putAt(8)("-1")],
    ["playCount 101", () => putAt(8)("101")],
    ["playCount Integer", () => putAt(8)(5n)],
    ...NON_CANONICAL_INTS.map(
      (t) =>
        [`playCount non-canonical ${JSON.stringify(t)}`, () => putAt(8)(t)] as [
          string,
          () => Value,
        ],
    ),
    ...guidListRejections(values, "l[4]", putAt(4)),
    ...guidListRejections(values, "l[5]", putAt(5)),
    ...guidListRejections(values, "l[6]", putAt(6)),
    ...runeListRejections(values, "l[7]", putAt(7)),
    // event_dungeon_battle6 puts a boolean at l[7] and runes at l[8].
    [
      "the battle6 layout",
      () => setKey(values, "l", [...l.slice(0, 7), false, l[7]]),
    ],
  ]);
});
