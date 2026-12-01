// Shared helpers for the arena-group decoder tests (round trip + tampering).
// They register vitest tests, so biome treats this as a test file; the one
// export statement at the bottom is deliberate.
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
  areValuesEqual,
  encode,
} from "@planetarium/bencodex";
import { expect, test } from "vitest";
import {
  ActionDecodeError,
  type PolymorphicAction,
  decodeAction,
} from "../../src/index.js";

function valuesOf(action: PolymorphicAction): Dictionary {
  return (action.bencode() as Dictionary).get("values") as Dictionary;
}

function wrap(typeId: string, values: Value): Value {
  return new BencodexDictionary([
    ["type_id", typeId],
    ["values", values],
  ]);
}

function setKey(d: Dictionary, key: Key, v: Value): Dictionary {
  return new BencodexDictionary([
    ...[...d.entries()].filter(([k]) => k !== key),
    [key, v],
  ]);
}

function dropKey(d: Dictionary, key: Key): Dictionary {
  return new BencodexDictionary([...d.entries()].filter(([k]) => k !== key));
}

/** Round-trips each case through bytes and `decodeAction`. */
function runRoundTrips<T extends PolymorphicAction>(
  name: string,
  cases: (() => T)[],
  check: (decoded: T, original: T) => void,
) {
  cases.forEach((make, i) => {
    test(`${name} round trip ${i}`, () => {
      const action = make();
      const decoded = decodeAction(action.serialize()) as T;
      expect(decoded.constructor).toBe(action.constructor);
      expect(areValuesEqual(decoded.bencode(), action.bencode())).toBe(true);
      expect(Buffer.from(decoded.serialize())).toEqual(
        Buffer.from(action.serialize()),
      );
      check(decoded, action);
    });
  });
}

/** Each tampered `values` (with the type_id) must be refused. */
function runRejections(typeId: string, cases: [string, () => Value][]) {
  for (const [label, make] of cases) {
    test(`${typeId} refuses ${label}`, () => {
      const action = wrap(typeId, make());
      expect(() => decodeAction(action)).toThrow(ActionDecodeError);
      expect(() => decodeAction(encode(action))).toThrow(ActionDecodeError);
    });
  }
}

const badAddress19 = new Uint8Array(19);
const badAddress21 = new Uint8Array(21);
const badGuid15 = new Uint8Array(15);
const badGuid17 = new Uint8Array(17);

/** Non-canonical int texts lib9c's `int.Parse` would still accept. */
const NON_CANONICAL_INTS = [" 1", "01", "+1", "1 ", "-0"];

/** Tamper cases common to every GameAction: id and extra key. */
function gameActionCommonRejections(
  values: Dictionary,
): [string, () => Value][] {
  return [
    ["an extra key", () => setKey(values, "x", "1")],
    ["a binary extra key", () => setKey(values, new Uint8Array([1]), "1")],
    ["a missing id", () => dropKey(values, "id")],
    ["a 15-byte id", () => setKey(values, "id", badGuid15)],
    ["a 17-byte id", () => setKey(values, "id", badGuid17)],
    ["a text id", () => setKey(values, "id", "id")],
    ["values as a list", () => [...values.values()]],
    ["values as null", () => null],
  ];
}

/** Tamper cases for a sorted Guid list held at `values[key]`. */
function guidListRejections(
  values: Dictionary,
  key: string,
  put: (list: Value) => Value = (list) => setKey(values, key, list),
): [string, () => Value][] {
  const lo = Uint8Array.from({ length: 16 }, () => 0x01);
  const hi = Uint8Array.from({ length: 16 }, () => 0xfe);
  return [
    [`${key}: unsorted guids`, () => put([hi, lo])],
    [`${key}: duplicate guids`, () => put([lo, lo])],
    [`${key}: a 15-byte guid`, () => put([badGuid15])],
    [`${key}: a 17-byte guid`, () => put([badGuid17])],
    [`${key}: a text guid`, () => put(["guid"])],
    [`${key}: not a list`, () => put(lo)],
    [`${key}: null`, () => put(null)],
  ];
}

/** Tamper cases for rune slots held at `values[key]`. */
function runeListRejections(
  values: Dictionary,
  key: string,
  put: (list: Value) => Value = (list) => setKey(values, key, list),
): [string, () => Value][] {
  return [
    [
      `${key}: unsorted slots`,
      () =>
        put([
          ["2", "10"],
          ["1", "20"],
        ]),
    ],
    [
      `${key}: duplicate slots`,
      () =>
        put([
          ["1", "10"],
          ["1", "20"],
        ]),
    ],
    [`${key}: Integer slot`, () => put([[1n, "10"]])],
    [`${key}: Integer rune id`, () => put([["1", 10n]])],
    [`${key}: three-element slot`, () => put([["1", "10", "0"]])],
    [`${key}: one-element slot`, () => put([["1"]])],
    [`${key}: non-canonical slot " 1"`, () => put([[" 1", "10"]])],
    [`${key}: non-canonical rune id "010"`, () => put([["1", "010"]])],
    [`${key}: slot out of int32`, () => put([["2147483648", "10"]])],
    [`${key}: dictionary slot`, () => put([new BencodexDictionary([])])],
    [`${key}: not a list`, () => put("1")],
  ];
}

// biome-ignore lint/suspicious/noExportsInTest: shared helpers for the arena-group tests
export {
  valuesOf,
  wrap,
  setKey,
  dropKey,
  runRoundTrips,
  runRejections,
  badAddress19,
  badAddress21,
  badGuid15,
  badGuid17,
  NON_CANONICAL_INTS,
  gameActionCommonRejections,
  guidListRejections,
  runeListRejections,
};
