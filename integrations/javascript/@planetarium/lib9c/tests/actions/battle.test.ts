import { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  Battle,
  RuneSlotInfo,
  compareGuidBytes,
  uuidToGuidBytes,
} from "../../src/index.js";
import {
  NON_CANONICAL_INTS,
  badAddress19,
  badAddress21,
  dropKey,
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

const enemyAddress = Address.fromHex(
  "0x5BE8dBc1ae7b2e3B2f6c2C0a4F4a4F1a9fD5Ab10",
);
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
// String order: g1 < g2 < g3, but the raw bytes of g2 sort before g1.
const g1 = uuidToGuidBytes("00000001-0000-0000-0000-000000000000");
const g2 = uuidToGuidBytes("01000000-0000-0000-0000-000000000000");
const g3 = uuidToGuidBytes("ffffffff-0000-0000-0000-000000000000");
const memo = "eyJhbGciOiJSUzI1NiJ9.eyJiaWQiOjEyMywiZXhwIjoxNzAwMDAwMDAwfQ.c2ln";

const cases: (() => Battle)[] = [
  () =>
    new Battle({
      id,
      myAvatarAddress: avatarAddress,
      enemyAvatarAddress: enemyAddress,
      memo,
      arenaProvider: "PLANETARIUM",
      chargeAp: false,
      costumes: [],
      equipments: [],
      runeInfos: [],
    }),
  () =>
    new Battle({
      id,
      myAvatarAddress: avatarAddress,
      enemyAvatarAddress: enemyAddress,
      memo: "",
      arenaProvider: "PLANETARIUM",
      chargeAp: true,
      // Given unsorted; serialized in .NET Guid order like lib9c.
      costumes: [g3, g1],
      equipments: [g2, g3, g1],
      runeInfos: [
        new RuneSlotInfo(5n, 30001n),
        new RuneSlotInfo(0n, 10001n),
        new RuneSlotInfo(2n, 20001n),
      ],
    }),
];

describe("Battle", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  test("lists are serialized in lib9c order", () => {
    const v = valuesOf(cases[1]());
    expect(v.get("es")).toEqual([g1, g2, g3]);
    expect(v.get("cs")).toEqual([g1, g3]);
    expect(v.get("ri")).toEqual([
      ["0", "10001"],
      ["2", "20001"],
      ["5", "30001"],
    ]);
    expect(compareGuidBytes(g1, g2)).toBe(-1);
  });

  runRoundTrips("battle", cases, (d, a) => {
    expect(Buffer.from(d.id)).toEqual(Buffer.from(a.id));
    expect(d.myAvatarAddress.toHex()).toBe(a.myAvatarAddress.toHex());
    expect(d.enemyAvatarAddress.toHex()).toBe(a.enemyAvatarAddress.toHex());
    expect(d.memo).toBe(a.memo);
    expect(d.arenaProvider).toBe("PLANETARIUM");
    expect(d.chargeAp).toBe(a.chargeAp);
    expect(d.equipments.length).toBe(a.equipments.length);
    expect(d.runeInfos.map((r) => r.slotIndex)).toEqual(
      [...a.runeInfos.map((r) => r.slotIndex)].sort((x, y) =>
        x < y ? -1 : x > y ? 1 : 0,
      ),
    );
  });

  const values = valuesOf(cases[1]());
  runRejections("battle", [
    ...gameActionCommonRejections(values),
    ...["maa", "eaa", "m", "arp", "cha", "cs", "es", "ri"].map(
      (k) =>
        [`a missing ${k}`, () => dropKey(values, k)] as [string, () => Value],
    ),
    ["maa: 19 bytes", () => setKey(values, "maa", badAddress19)],
    ["eaa: 21 bytes", () => setKey(values, "eaa", badAddress21)],
    ["maa: text", () => setKey(values, "maa", avatarAddress.toHex())],
    ["m: binary", () => setKey(values, "m", new Uint8Array([0x61]))],
    ["m: null", () => setKey(values, "m", null)],
    ["arp: unknown provider", () => setKey(values, "arp", "OTHER")],
    ["arp: lower case", () => setKey(values, "arp", "planetarium")],
    ["arp: enum number", () => setKey(values, "arp", "0")],
    ["arp: padded", () => setKey(values, "arp", " PLANETARIUM")],
    ["arp: Integer", () => setKey(values, "arp", 0n)],
    ["cha: text", () => setKey(values, "cha", "true")],
    ["cha: Integer", () => setKey(values, "cha", 1n)],
    ...guidListRejections(values, "cs"),
    ...guidListRejections(values, "es"),
    ...runeListRejections(values, "ri"),
    ...NON_CANONICAL_INTS.map(
      (t) =>
        [
          `ri: non-canonical ${JSON.stringify(t)}`,
          () => setKey(values, "ri", [[t, "1"]]),
        ] as [string, () => Value],
    ),
  ]);
});
