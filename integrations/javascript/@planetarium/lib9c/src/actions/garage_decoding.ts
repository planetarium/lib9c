import { Buffer } from "buffer";
import type { Address } from "@planetarium/account";
import { type Value, encode } from "@planetarium/bencodex";
import {
  type Currency,
  type FungibleAssetValue,
  encodeCurrency,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectBinary,
  expectInteger,
  expectList,
  expectText,
  fail,
} from "../decoding.js";
import { HashDigest } from "../models/hashdigest.js";

/*
 * Shared strict decoding for the garage actions (`load_into_my_garages`,
 * `unload_from_my_garages`, `deliver_to_others_garages`).
 *
 * lib9c normalizes these lists when it reads them (`GarageUtils.MergeAndSort`,
 * `DeliverToOthersGarages.SetInternal`): an empty list becomes null, entries
 * with the same key are summed and zero entries are dropped. So its canonical
 * form never has an empty list, a duplicate key or a zero amount, and those
 * are refused here (a duplicate could also hide part of the total from a
 * display that keys entries by item or currency). The order lib9c sorts into
 * is not checked: for amounts it depends on `BigInteger.GetHashCode()`, which
 * .NET randomizes per process, and the order does not change the result.
 */

const INT32_MAX = 2147483647n;

const currencyKey = (c: Currency): string =>
  Buffer.from(encode(encodeCurrency(c))).toString("hex");

const addressKey = (a: Address): string =>
  Buffer.from(a.toBytes()).toString("hex");

/** Null, or a list with at least one element. */
export function decodeNullableGarageList<T>(
  v: Value | undefined,
  what: string,
  decodeElement: (e: Value, what: string) => T,
): T[] | null {
  if (v === null) return null;
  const list = expectList(v, what, { min: 1 });
  return list.map((e, i) => decodeElement(e, `${what}[${i}]`));
}

/** An amount lib9c keeps after merging: strictly positive. */
export function decodePositiveFungibleAssetValue(
  v: Value | undefined,
  what: string,
): FungibleAssetValue {
  const value = decodeFungibleAssetValue(v, what);
  if (value.rawValue <= 0n) fail(`${what}: amount must be positive`);
  return value;
}

/** `HashDigest<SHA256>`: a 32-byte binary (`StateExtensions.ToItemId`). */
export function decodeFungibleId(
  v: Value | undefined,
  what: string,
): HashDigest<"SHA256"> {
  return new HashDigest("SHA256", expectBinary(v, what, 32));
}

/** `[fungibleId, count]`; count is an `Integer` cast to `int` (1..int32 max). */
export function decodeFungibleIdAndCount(
  v: Value,
  what: string,
): [HashDigest<"SHA256">, bigint] {
  const pair = expectList(v, what, { length: 2 });
  const fungibleId = decodeFungibleId(pair[0], `${what}[0]`);
  const count = expectInteger(pair[1], `${what}[1]`);
  if (count <= 0n || count > INT32_MAX) fail(`${what}[1]: count out of range`);
  return [fungibleId, count];
}

/** `[balanceAddress, amount]`. */
export function decodeAddressAndFungibleAssetValue(
  v: Value,
  what: string,
): [Address, FungibleAssetValue] {
  const pair = expectList(v, what, { length: 2 });
  return [
    expectAddress(pair[0], `${what}[0]`),
    decodePositiveFungibleAssetValue(pair[1], `${what}[1]`),
  ];
}

export function rejectDuplicateFungibleIds(
  items: readonly [HashDigest<"SHA256">, bigint][] | null,
  what: string,
): void {
  if (items === null) return;
  const seen = new Set<string>();
  for (const [fungibleId] of items) {
    const key = Buffer.from(fungibleId.toBytes()).toString("hex");
    if (seen.has(key)) fail(`${what}: duplicate fungible id ${key}`);
    seen.add(key);
  }
}

export function rejectDuplicateCurrencies(
  values: readonly FungibleAssetValue[] | null,
  what: string,
): void {
  if (values === null) return;
  const seen = new Set<string>();
  for (const value of values) {
    const key = currencyKey(value.currency);
    if (seen.has(key)) fail(`${what}: duplicate currency`);
    seen.add(key);
  }
}

export function rejectDuplicateBalances(
  values: readonly [Address, FungibleAssetValue][] | null,
  what: string,
): void {
  if (values === null) return;
  const seen = new Set<string>();
  for (const [address, value] of values) {
    const key = `${addressKey(address)}:${currencyKey(value.currency)}`;
    if (seen.has(key)) fail(`${what}: duplicate address and currency`);
    seen.add(key);
  }
}

/**
 * Null or non-empty text. lib9c writes an empty memo as null
 * (`string.IsNullOrEmpty(Memo)`), so an empty text is not canonical.
 */
export function decodeGarageMemo(
  v: Value | undefined,
  what: string,
): string | null {
  if (v === null) return null;
  const memo = expectText(v, what);
  if (memo.length === 0) fail(`${what}: an empty memo must be null`);
  return memo;
}

/** lib9c treats an empty list as no list at all. */
export const nonEmptyOrNull = <T>(xs: T[] | undefined | null): T[] | null =>
  xs && xs.length > 0 ? xs : null;
