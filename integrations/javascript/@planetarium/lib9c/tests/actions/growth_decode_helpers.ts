import { Buffer } from "buffer";
import {
  BencodexDictionary,
  type Dictionary,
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

/** `{type_id, values}` with arbitrary (possibly tampered) values. */
export function rawAction(typeId: string, values: Value): BencodexDictionary {
  return new BencodexDictionary([
    ["type_id", typeId],
    ["values", values],
  ]);
}

/** Decodes the serialized action and checks it re-encodes identically. */
export function roundTrip<T extends PolymorphicAction>(
  action: T,
  cls: abstract new (...args: never[]) => T,
): T {
  const decoded = decodeAction(action.serialize());
  expect(decoded).toBeInstanceOf(cls);
  expect(areValuesEqual(decoded.bencode(), action.bencode())).toBe(true);
  return decoded as T;
}

/** Both the value form and the byte form must be refused. */
export function expectRefused(typeId: string, values: Value): void {
  const action = rawAction(typeId, values);
  expect(() => decodeAction(action)).toThrow(ActionDecodeError);
  expect(() => decodeAction(encode(action))).toThrow(ActionDecodeError);
}

/** The `values` dictionary of an action. */
export function valuesOf(action: PolymorphicAction): Dictionary {
  return (action.bencode() as Dictionary).get("values") as Dictionary;
}

/** A copy of `d` with `key` set to `value`. */
export function withKey(
  d: Dictionary,
  key: string | Uint8Array,
  value: Value,
): BencodexDictionary {
  const entries = [...d.entries()].filter(([k]) => k !== key);
  return new BencodexDictionary([...entries, [key, value]]);
}

/** A copy of `d` without `key`. */
export function withoutKey(d: Dictionary, key: string): BencodexDictionary {
  return new BencodexDictionary([...d.entries()].filter(([k]) => k !== key));
}

export const bytes = (n: number, fill = 0x11): Uint8Array =>
  new Uint8Array(n).fill(fill);

/** Text ints lib9c's `int.Parse` reads (or that overflow) but are not canonical. */
export const NON_CANONICAL_INT_TEXTS = [
  " 1",
  "1 ",
  "01",
  "+1",
  "-0",
  "1.0",
  "1e1",
  "",
  "2147483648",
  "-2147483649",
];

/**
 * Refusals every `GameAction` decoder must make: a key added, each key
 * dropped, a binary key, a malformed `id`, the address key malformed, and
 * `values` that are not a dictionary.
 */
export function gameActionRefusals(
  typeId: string,
  base: Dictionary,
  addressKey: string,
): void {
  const cases: [string, Value][] = [
    ["an extra key", withKey(base, "x", 1n)],
    ["an extra binary key", withKey(base, new Uint8Array([0x78]), 1n)],
    ...[...base.keys()].map(
      (k) =>
        [`a missing ${String(k)}`, withoutKey(base, k as string)] as [
          string,
          Value,
        ],
    ),
    ["a 15-byte id", withKey(base, "id", bytes(15))],
    ["a 17-byte id", withKey(base, "id", bytes(17))],
    ["a text id", withKey(base, "id", "00000000-0000-0000-0000-000000000000")],
    ["a null id", withKey(base, "id", null)],
    ["a 19-byte address", withKey(base, addressKey, bytes(19))],
    ["a 21-byte address", withKey(base, addressKey, bytes(21))],
    [
      "a text address",
      withKey(base, addressKey, "0x2cBaDf26574756119cF705289C33710F27443767"),
    ],
    ["a null address", withKey(base, addressKey, null)],
    ["a list", [...base.values()]],
    ["null", null],
    ["an empty dictionary", new BencodexDictionary([])],
  ];
  test.each(cases)("refuses %s", (_name, values) =>
    expectRefused(typeId, values),
  );
}

/** Refusals for a lib9c `int` serialized as text (`int.Serialize()`). */
export function intTextRefusals(
  typeId: string,
  base: Dictionary,
  key: string,
): void {
  test.each<[string, Value]>([
    ...NON_CANONICAL_INT_TEXTS.map(
      (t) =>
        [`${key} = ${JSON.stringify(t)}`, withKey(base, key, t)] as [
          string,
          Value,
        ],
    ),
    [`${key} as an integer`, withKey(base, key, 1n)],
    [`${key} as null`, withKey(base, key, null)],
    [`${key} as binary`, withKey(base, key, new Uint8Array([0x31]))],
  ])("refuses %s", (_name, values) => expectRefused(typeId, values));
}

/** Refusals for a lib9c `int` serialized as a Bencodex Integer. */
export function int32IntegerRefusals(
  typeId: string,
  base: Dictionary,
  key: string,
): void {
  test.each<[string, Value]>([
    [`${key} as text`, withKey(base, key, "1")],
    [`${key} as null`, withKey(base, key, null)],
    [`${key} as a boolean`, withKey(base, key, true)],
    [`${key} above int32`, withKey(base, key, 2147483648n)],
    [`${key} below int32`, withKey(base, key, -2147483649n)],
  ])("refuses %s", (_name, values) => expectRefused(typeId, values));
}

/** Hex of bytes, so a `Buffer` and a `Uint8Array` compare equal. */
export const hex = (b: Uint8Array): string => Buffer.from(b).toString("hex");
