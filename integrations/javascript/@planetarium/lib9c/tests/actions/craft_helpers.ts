import { Buffer } from "buffer";
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
  areValuesEqual,
  encode,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import { expect } from "vitest";
import {
  ActionDecodeError,
  type PolymorphicAction,
  decodeAction,
} from "../../src/index.js";

/** Hex of bytes, to compare a `Buffer` with a plain `Uint8Array`. */
export const hex = (bytes: Uint8Array): string =>
  Buffer.from(bytes).toString("hex");

/** Two amounts encode to the same value. */
export function expectSameAmount(
  actual: FungibleAssetValue,
  expected: FungibleAssetValue,
): void {
  expect(
    areValuesEqual(
      encodeFungibleAssetValue(actual),
      encodeFungibleAssetValue(expected),
    ),
  ).toBe(true);
}

/** The `values` dictionary of an action. */
export function valuesOf(action: PolymorphicAction): Dictionary {
  return (action.bencode() as Dictionary).get("values") as Dictionary;
}

/** A copy of `d` with `key` set to `value` (added when missing). */
export function withKey(d: Dictionary, key: Key, value: Value): Dictionary {
  return new BencodexDictionary([
    ...[...d.entries()].filter(([k]) => k !== key),
    [key, value],
  ]);
}

/** A copy of `d` without `key`. */
export function withoutKey(d: Dictionary, key: Key): Dictionary {
  return new BencodexDictionary([...d.entries()].filter(([k]) => k !== key));
}

/**
 * Decodes `action.serialize()` with `decodeAction` and checks that it
 * re-encodes to the same value and is an instance of `cls`.
 */
export function expectRoundTrip<T extends PolymorphicAction>(
  action: T,
  cls: abstract new (...args: never[]) => T,
): T {
  const decoded = decodeAction(action.serialize());
  expect(decoded).toBeInstanceOf(cls);
  expect(areValuesEqual(decoded.bencode(), action.bencode())).toBe(true);
  return decoded as T;
}

/**
 * `values` is refused both by the action's own decoder and by
 * `decodeAction` (as a value and as bytes).
 */
export function expectRefused(
  typeId: string,
  decode: (values: Value) => unknown,
  values: Value,
): void {
  expect(() => decode(values)).toThrow(ActionDecodeError);
  const action = new BencodexDictionary([
    ["type_id", typeId],
    ["values", values],
  ]);
  expect(() => decodeAction(action)).toThrow(ActionDecodeError);
  expect(() => decodeAction(encode(action))).toThrow(ActionDecodeError);
}

/** Non-canonical int texts lib9c's `int.Parse` would still accept. */
export const NON_CANONICAL_INT_TEXTS = [" 1", "1 ", "01", "+1", "-0", "1.0"];

/**
 * Decode cases shared by the `GameAction`s whose values are only an avatar
 * address under `key` (`daily_reward7`, `claim_stake_reward9`,
 * `charge_action_point3`), as `[name, check]` pairs for `test.each`.
 */
export function avatarOnlyDecodeCases<
  T extends PolymorphicAction & { avatarAddress: { toHex(): string } },
>(
  typeId: string,
  key: string,
  make: () => T,
  cls: abstract new (...args: never[]) => T,
  decode: (values: Value) => unknown,
): [string, () => void][] {
  const refuse = (values: Value) => expectRefused(typeId, decode, values);
  const base = () => valuesOf(make());
  return [
    [
      "round-trips",
      () => {
        const action = make();
        const decoded = expectRoundTrip(action, cls);
        expect(decoded.avatarAddress.toHex()).toBe(
          action.avatarAddress.toHex(),
        );
      },
    ],
    ["refuses an extra key", () => refuse(withKey(base(), "x", null))],
    ["refuses a missing key", () => refuse(withoutKey(base(), key))],
    ["refuses a missing id", () => refuse(withoutKey(base(), "id"))],
    [
      "refuses an id of the wrong length",
      () => refuse(withKey(base(), "id", new Uint8Array(15))),
    ],
    [
      "refuses an address of the wrong length",
      () => refuse(withKey(base(), key, new Uint8Array(21))),
    ],
    [
      "refuses an address as text",
      () => refuse(withKey(base(), key, make().avatarAddress.toHex())),
    ],
    ["refuses a non-dictionary", () => refuse([base()])],
  ];
}
