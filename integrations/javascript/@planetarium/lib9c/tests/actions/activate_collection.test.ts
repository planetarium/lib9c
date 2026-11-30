import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  ActivateCollection,
  type CollectionData,
  MAX_COLLECTION_DATA_COUNT,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "activate_collection";
const guid = (n: number) => bytes(16, n);
const fungible = (itemId: number, itemCount: number) =>
  ({ type: "fungible", itemId, itemCount }) as const;
const nonFungible = (
  itemId: number,
  nonFungibleId: Uint8Array,
  level = 0,
  skillContains = false,
) =>
  ({
    type: "nonFungible",
    itemId,
    itemCount: 1,
    nonFungibleId,
    level,
    skillContains,
  }) as const;
const ten: CollectionData[] = Array.from(
  { length: MAX_COLLECTION_DATA_COUNT },
  (_, i) => ({
    collectionId: i + 1,
    materials: [nonFungible(10110000, guid(i + 1))],
  }),
);
const cases = () => [
  new ActivateCollection({
    id: guidA,
    avatarAddress,
    collectionData: [
      {
        collectionId: 1,
        materials: [
          fungible(800201, 10),
          nonFungible(10110000, guid(1), 3, true),
          nonFungible(40100000, guid(2)),
        ],
      },
    ],
  }),
  new ActivateCollection({
    avatarAddress,
    collectionData: [
      { collectionId: 2, materials: [fungible(800201, 1)] },
      { collectionId: 3, materials: [] },
    ],
  }),
  new ActivateCollection({ avatarAddress, collectionData: [] }),
  new ActivateCollection({ avatarAddress, collectionData: ten }),
];

describe("ActivateCollection", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, ActivateCollection);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.collectionData).toEqual(action.collectionData);
    });

    const a = avatarAddress.toBytes();
    const v = (c: Value, addr: Value = a, extra: [string, Value][] = []) =>
      new BencodexDictionary([["id", guidA], ["a", addr], ["c", c], ...extra]);
    const nf = (
      id: Value = guid(1),
      count: Value = 1n,
      level: Value = 0n,
      skill: Value = false,
      type: Value = 1n,
    ): Value => [type, 10110000n, count, id, level, skill];
    const f = (count: Value = 10n, type: Value = 0n): Value => [
      type,
      800201n,
      count,
    ];
    const one = (...materials: Value[]): Value => [[1n, materials]];
    test.each<[string, Value]>([
      ["an extra key", v(one(f()), a, [["x", 1n]])],
      [
        "a missing id",
        new BencodexDictionary([
          ["a", a],
          ["c", one(f())],
        ]),
      ],
      [
        "a missing c",
        new BencodexDictionary([
          ["id", guidA],
          ["a", a],
        ]),
      ],
      ["a 19-byte address", v(one(f()), bytes(19))],
      ["c as a dictionary", v(new BencodexDictionary([["1", []]]))],
      [
        `${MAX_COLLECTION_DATA_COUNT + 1} collections`,
        v(
          Array.from({ length: MAX_COLLECTION_DATA_COUNT + 1 }, (_, i) => [
            BigInt(i + 1),
            [],
          ]),
        ),
      ],
      [
        "a duplicated collection id",
        v([
          [1n, [f()]],
          [1n, [f()]],
        ]),
      ],
      ["a collection with an extra element", v([[1n, [f()], 0n]])],
      ["a collection with a missing element", v([[1n]])],
      ["a text collection id", v([["1", [f()]]])],
      ["an int32-overflowing collection id", v([[2147483648n, [f()]]])],
      ["materials as a dictionary", v([[1n, new BencodexDictionary([])]])],
      ["an unknown material type", v(one(nf(guid(1), 1n, 0n, false, 5n)))],
      ["a negative material type", v(one(f(10n, -1n)))],
      ["a text material type", v(one(f(10n, "0")))],
      ["an empty material", v(one([]))],
      ["a fungible with an extra element", v(one([0n, 800201n, 10n, 0n]))],
      ["a fungible with a missing element", v(one([0n, 800201n]))],
      ["a fungible zero count", v(one(f(0n)))],
      ["a fungible negative count", v(one(f(-10n)))],
      ["a fungible text count", v(one(f("10")))],
      ["a fungible overflowing count", v(one(f(1n << 31n)))],
      ["a non-fungible missing element", v(one((nf() as Value[]).slice(0, 5)))],
      ["a non-fungible extra element", v(one([...(nf() as Value[]), 0n]))],
      ["a non-fungible in fungible form", v(one([1n, 10110000n, 1n]))],
      [
        "a fungible in non-fungible form",
        v(one(nf(guid(1), 1n, 0n, false, 0n))),
      ],
      ["a non-fungible zero count", v(one(nf(guid(1), 0n)))],
      ["a non-fungible negative count", v(one(nf(guid(1), -1n)))],
      ["a 15-byte non-fungible id", v(one(nf(bytes(15))))],
      ["a 17-byte non-fungible id", v(one(nf(bytes(17))))],
      ["a text non-fungible id", v(one(nf("x")))],
      ["a text level", v(one(nf(guid(1), 1n, "0")))],
      ["an Integer skillContains", v(one(nf(guid(1), 1n, 0n, 1n)))],
      ["a non-fungible burned twice in one collection", v(one(nf(), nf()))],
      [
        "a non-fungible burned in two collections",
        v([
          [1n, [nf()]],
          [2n, [nf()]],
        ]),
      ],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
