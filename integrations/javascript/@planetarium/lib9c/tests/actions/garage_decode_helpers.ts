import { Buffer } from "buffer";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  areValuesEqual,
  encode,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeCurrency,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import { expect } from "vitest";
import {
  ActionDecodeError,
  CRYSTAL,
  type HashDigest,
  NCG,
  type PolymorphicAction,
  decodeAction,
  fav,
} from "../../src/index.js";

/** `{type_id, values}` with the given values. */
export function actionWith(typeId: string, values: Value): Value {
  return new BencodexDictionary([
    ["type_id", typeId],
    ["values", values],
  ]);
}

/** The `values` of an action, as produced by its `bencode()`. */
export function valuesOf(action: PolymorphicAction): Value {
  return (action.bencode() as Dictionary).get("values") as Value;
}

/** The action, decoded back from its bytes, re-encodes to the same value. */
export function expectRoundTrip<T extends PolymorphicAction>(action: T): T {
  const decoded = decodeAction(action.serialize());
  expect(decoded).toBeInstanceOf(action.constructor);
  expect(areValuesEqual(decoded.bencode(), action.bencode())).toBe(true);
  return decoded as T;
}

export function expectRejected(value: Value): void {
  expect(() => decodeAction(value)).toThrow(ActionDecodeError);
}

/** A copy of a dictionary with some keys replaced (or removed with `undefined`). */
export function withKeys(
  d: Value,
  changes: Record<string, Value | undefined>,
): Value {
  const entries = [...(d as Dictionary).entries()].filter(
    ([k]) => !(typeof k === "string" && k in changes),
  );
  for (const [k, v] of Object.entries(changes)) {
    if (v !== undefined) entries.push([k, v]);
  }
  return new BencodexDictionary(entries);
}

/** A copy of the garage `values` (`{id, l}`) with `l` rewritten. */
export function withL(values: Value, edit: (l: Value[]) => void): Value {
  const l = [...((values as Dictionary).get("l") as Value[])];
  edit(l);
  return withKeys(values, { l });
}

/** A currency dictionary with an extra key lib9c would ignore. */
export const tamperedCurrencyFav = (): Value => {
  const [currency, raw] = encodeFungibleAssetValue(fav(NCG, 1)) as [
    Dictionary,
    bigint,
  ];
  return [withKeys(currency, { extra: true }), raw];
};

/** CRYSTAL written with the legacy `decimals` key instead of `decimalPlaces`. */
export const legacyCurrencyFav = (): Value => {
  const currency = encodeCurrency(CRYSTAL) as Dictionary;
  return [
    withKeys(currency, { decimalPlaces: undefined, decimals: 18n }),
    10n ** 18n,
  ];
};

export const encodedFav = (n: number, currency = NCG): Value =>
  encodeFungibleAssetValue(fav(currency, n));

export const hex = (b: Uint8Array): string => Buffer.from(b).toString("hex");

/** A comparable form of a fungible asset value. */
export const favHex = (v: FungibleAssetValue): string =>
  hex(encode(encodeFungibleAssetValue(v)));

/** A comparable form of `[fungibleId, count]` pairs. */
export const itemsHex = (
  xs: readonly [HashDigest<"SHA256">, bigint][] | null,
): [string, bigint][] | null =>
  xs === null ? null : xs.map(([f, c]) => [hex(f.toBytes()), c]);

/** A comparable form of `[address, fav]` pairs. */
export const balancesHex = (
  xs: readonly [{ toHex(): string }, FungibleAssetValue][] | null,
): [string, string][] | null =>
  xs === null ? null : xs.map(([a, v]) => [a.toHex(), favHex(v)]);
