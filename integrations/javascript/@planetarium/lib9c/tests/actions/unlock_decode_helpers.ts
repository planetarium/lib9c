import {
  BencodexDictionary,
  type Value,
  areValuesEqual,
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

export const bytes = (n: number, fill = 0x11): Uint8Array =>
  new Uint8Array(n).fill(fill);

export const guidA = Uint8Array.from([
  0x6b, 0x2b, 0x67, 0x0b, 0x0c, 0x1d, 0x4c, 0x49, 0x8a, 0x6e, 0x3c, 0x22, 0x1d,
  0x5e, 0x4f, 0x01,
]);

/** Non-canonical or out-of-range int Text values lib9c `int` fields refuse. */
export const badIntTexts: readonly string[] = [
  " 1",
  "1 ",
  "01",
  "+1",
  "-0",
  "1.0",
  "0x1",
  "",
  "2147483648",
  "-2147483649",
];
