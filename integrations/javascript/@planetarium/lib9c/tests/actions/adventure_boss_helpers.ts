import { Buffer } from "buffer";
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
  areValuesEqual,
  decode,
  encode,
} from "@planetarium/bencodex";
import { expect } from "vitest";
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

/** The `values` dictionary of an action. */
export function valuesOf(action: PolymorphicAction): Dictionary {
  const d = decode(action.serialize()) as Dictionary;
  return d.get("values") as Dictionary;
}

/** `values` with `key` set (added or replaced) to `value`. */
export function withKey(d: Dictionary, key: Key, value: Value): Dictionary {
  const entries = [...d].filter(([k]) => k !== key);
  return new BencodexDictionary([...entries, [key, value]]);
}

/** `values` without `key`. */
export function withoutKey(d: Dictionary, key: Key): Dictionary {
  return new BencodexDictionary([...d].filter(([k]) => k !== key));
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

/** Decodes bytes produced by another encoder (hex) and checks the re-encoding. */
export function decodeHex<T extends PolymorphicAction>(
  hex: string,
  cls: abstract new (...args: never[]) => T,
): T {
  const bytes = new Uint8Array(Buffer.from(hex, "hex"));
  const decoded = decodeAction(bytes);
  expect(decoded).toBeInstanceOf(cls);
  expect(Buffer.from(decoded.serialize()).toString("hex")).toBe(hex);
  return decoded as T;
}

/** Common shape-tampering refusals for a guid list field. */
export function refuseGuidListTampering(
  typeId: string,
  values: Dictionary,
  key: string,
  sortedGuids: readonly Uint8Array[],
): void {
  // Not a list.
  expectRefused(typeId, withKey(values, key, sortedGuids[0]));
  // Wrong-length guid.
  expectRefused(typeId, withKey(values, key, [new Uint8Array(15)]));
  expectRefused(typeId, withKey(values, key, [new Uint8Array(17)]));
  // Text instead of binary.
  expectRefused(typeId, withKey(values, key, ["guid"]));
  // Duplicate.
  expectRefused(typeId, withKey(values, key, [sortedGuids[0], sortedGuids[0]]));
  // Unsorted.
  expectRefused(typeId, withKey(values, key, [sortedGuids[1], sortedGuids[0]]));
}

/** Common shape-tampering refusals for a rune slot list field `r`. */
export function refuseRuneListTampering(
  typeId: string,
  values: Dictionary,
): void {
  // Extra element in a slot.
  expectRefused(typeId, withKey(values, "r", [["1", "10001", "x"]]));
  // Missing element.
  expectRefused(typeId, withKey(values, "r", [["1"]]));
  // Integer instead of Text.
  expectRefused(typeId, withKey(values, "r", [[1n, 10001n]]));
  // Non-canonical int text.
  for (const t of [" 1", "01", "+1", "1.0", "2147483648"]) {
    expectRefused(typeId, withKey(values, "r", [[t, "10001"]]));
    expectRefused(typeId, withKey(values, "r", [["1", t]]));
  }
  // Duplicate slot index.
  expectRefused(
    typeId,
    withKey(values, "r", [
      ["1", "10001"],
      ["1", "10002"],
    ]),
  );
  // Unsorted slots.
  expectRefused(
    typeId,
    withKey(values, "r", [
      ["3", "30001"],
      ["1", "10001"],
    ]),
  );
  // Not a list.
  expectRefused(typeId, withKey(values, "r", "1"));
}

/** Common refusals for a GameAction `id`. */
export function refuseIdTampering(typeId: string, values: Dictionary): void {
  expectRefused(typeId, withoutKey(values, "id"));
  expectRefused(typeId, withKey(values, "id", new Uint8Array(15)));
  expectRefused(typeId, withKey(values, "id", new Uint8Array(17)));
  expectRefused(typeId, withKey(values, "id", "id"));
}

/** Common refusals for an Address field. */
export function refuseAddressTampering(
  typeId: string,
  values: Dictionary,
  key: string,
): void {
  expectRefused(typeId, withoutKey(values, key));
  expectRefused(typeId, withKey(values, key, new Uint8Array(19)));
  expectRefused(typeId, withKey(values, key, new Uint8Array(21)));
  expectRefused(typeId, withKey(values, key, "0x00"));
}

/** Common refusals for an Integer (int32) season field. */
export function refuseSeasonTampering(
  typeId: string,
  values: Dictionary,
  key: string,
): void {
  expectRefused(typeId, withoutKey(values, key));
  expectRefused(typeId, withKey(values, key, "3"));
  expectRefused(typeId, withKey(values, key, 2147483648n));
  expectRefused(typeId, withKey(values, key, -2147483649n));
  expectRefused(typeId, withKey(values, key, null));
}
