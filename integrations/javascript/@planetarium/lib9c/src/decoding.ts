import { Address } from "@planetarium/account";
import {
  type Dictionary,
  type Key,
  type Value,
  areValuesEqual,
  encode,
  isDictionary,
} from "@planetarium/bencodex";
import {
  type Currency,
  type FungibleAssetValue,
  encodeCurrency,
} from "@planetarium/tx";
import { MINTERLESS_NCG, NCG } from "./models/currencies.js";

/**
 * Thrown when a value is not exactly the shape an action decoder expects.
 * Decoders are strict on purpose: a value they do not fully understand must
 * never be shown to a user as if it were understood.
 */
export class ActionDecodeError extends Error {
  constructor(message: string, options?: { cause?: unknown }) {
    super(message, options);
    this.name = "ActionDecodeError";
  }
}

export function fail(message: string, cause?: unknown): never {
  throw new ActionDecodeError(
    message,
    cause === undefined ? undefined : { cause },
  );
}

const isBytes = (v: unknown): v is Uint8Array => v instanceof Uint8Array;

/** The range of a .NET `int` (`Int32.MinValue`, `Int32.MaxValue`). */
export const INT32_MIN = -2147483648;
export const INT32_MAX = 2147483647;

/** Unsigned, lexicographic byte order (shorter first on a common prefix). */
export function compareBytes(a: Uint8Array, b: Uint8Array): number {
  const n = Math.min(a.length, b.length);
  for (let i = 0; i < n; i++) {
    if (a[i] !== b[i]) return a[i] < b[i] ? -1 : 1;
  }
  return a.length === b.length ? 0 : a.length < b.length ? -1 : 1;
}

/** Whether two byte strings are equal, byte for byte. */
export function bytesEqual(a: Uint8Array, b: Uint8Array): boolean {
  return compareBytes(a, b) === 0;
}

export function expectDictionary(
  v: Value | undefined,
  what: string,
): Dictionary {
  if (!isDictionary(v)) fail(`${what}: expected a dictionary`);
  return v as Dictionary;
}

/**
 * A dictionary with exactly these keys (all text). Missing or extra keys fail.
 */
export function expectRecord(
  v: Value | undefined,
  keys: readonly string[],
  what: string,
): Dictionary {
  const d = expectDictionary(v, what);
  for (const k of d.keys()) {
    if (typeof k !== "string" || !keys.includes(k)) {
      fail(
        `${what}: unexpected key ${
          typeof k === "string" ? JSON.stringify(k) : "(binary)"
        }`,
      );
    }
  }
  for (const k of keys) {
    if (!d.has(k)) fail(`${what}: missing key ${JSON.stringify(k)}`);
  }
  return d;
}

export function field(d: Dictionary, key: Key): Value {
  const v = d.get(key);
  if (v === undefined)
    fail(
      `missing key ${
        typeof key === "string" ? JSON.stringify(key) : "(binary)"
      }`,
    );
  return v as Value;
}

export function expectList(
  v: Value | undefined,
  what: string,
  opts: { length?: number; min?: number; max?: number } = {},
): readonly Value[] {
  if (!Array.isArray(v)) fail(`${what}: expected a list`);
  const list = v as readonly Value[];
  if (opts.length !== undefined && list.length !== opts.length) {
    fail(`${what}: expected ${opts.length} elements, got ${list.length}`);
  }
  if (opts.min !== undefined && list.length < opts.min) {
    fail(`${what}: expected at least ${opts.min} elements`);
  }
  if (opts.max !== undefined && list.length > opts.max) {
    fail(`${what}: expected at most ${opts.max} elements`);
  }
  return list;
}

export function expectText(v: Value | undefined, what: string): string {
  if (typeof v !== "string") fail(`${what}: expected text`);
  return v as string;
}

export function expectBoolean(v: Value | undefined, what: string): boolean {
  if (typeof v !== "boolean") fail(`${what}: expected a boolean`);
  return v as boolean;
}

export function expectInteger(v: Value | undefined, what: string): bigint {
  if (typeof v !== "bigint") fail(`${what}: expected an integer`);
  return v as bigint;
}

/**
 * A lib9c `int` serialized as a Bencodex **Integer** (`(Integer)x`, or
 * `List.Add(int)`), as opposed to the decimal Text of
 * `StateExtensions.Serialize(int)` (see `expectIntText`). lib9c reads it back
 * with the `Integer` → `int` conversion, which throws `OverflowException`
 * outside the int32 range, so that range is always enforced. `range`
 * narrows it further.
 * @throws ActionDecodeError
 */
export function expectInt32Integer(
  v: Value | undefined,
  what: string,
  range: { min?: number; max?: number } = {},
): number {
  const n = expectInteger(v, what);
  if (n < BigInt(INT32_MIN) || n > BigInt(INT32_MAX)) {
    fail(`${what}: out of range`);
  }
  if (range.min !== undefined && n < BigInt(range.min)) {
    fail(`${what}: out of range`);
  }
  if (range.max !== undefined && n > BigInt(range.max)) {
    fail(`${what}: out of range`);
  }
  return Number(n);
}

/**
 * Fails when `items` has the same key twice.
 * @throws ActionDecodeError
 */
export function expectDistinct<T>(
  items: readonly T[],
  key: (item: T) => string | number,
  what: string,
): void {
  const seen = new Set<string | number>();
  for (const item of items) {
    const k = key(item);
    if (seen.has(k)) fail(`${what}: duplicate ${JSON.stringify(k)}`);
    seen.add(k);
  }
}

export function expectNull(v: Value | undefined, what: string): null {
  if (v !== null) fail(`${what}: expected null`);
  return null;
}

export function expectBinary(
  v: Value | undefined,
  what: string,
  length?: number,
): Uint8Array {
  if (!isBytes(v)) fail(`${what}: expected binary`);
  const b = v as Uint8Array;
  if (length !== undefined && b.length !== length) {
    fail(`${what}: expected ${length} bytes, got ${b.length}`);
  }
  return b;
}

export function expectAddress(v: Value | undefined, what: string): Address {
  return Address.fromBytes(expectBinary(v, what, 20));
}

/** A .NET Guid (16 bytes, `Guid.ToByteArray()` order). */
export function expectGuid(v: Value | undefined, what: string): Uint8Array {
  return expectBinary(v, what, 16);
}

/**
 * lib9c serializes `int` as decimal **text** (`StateExtensions.Serialize(int)`).
 * Only the canonical form is accepted ("12", "-3", "0"; not " 12", "+12",
 * "012"), because the decoded value is shown to a user.
 */
export function expectIntText(
  v: Value | undefined,
  what: string,
  range: { min?: number; max?: number } = {},
): number {
  const t = expectText(v, what);
  if (!/^(0|-?[1-9][0-9]{0,9})$/.test(t))
    fail(`${what}: not a canonical integer`);
  const n = Number(t);
  const min = range.min ?? INT32_MIN;
  const max = range.max ?? INT32_MAX;
  if (!Number.isSafeInteger(n) || n < min || n > max) {
    fail(`${what}: out of range`);
  }
  return n;
}

/** A lib9c enum serialized by name (`ToString()`); only these exact names. */
export function expectEnumName<T extends string>(
  v: Value | undefined,
  names: readonly T[],
  what: string,
): T {
  const t = expectText(v, what);
  if (!(names as readonly string[]).includes(t)) fail(`${what}: unknown value`);
  return t as T;
}

/**
 * A Libplanet `Currency` dictionary. Strict: it must re-encode to exactly the
 * same value (no legacy `decimals` key, no unknown keys).
 */
export function decodeCurrency(
  v: Value | undefined,
  what = "currency",
): Currency {
  const d = expectDictionary(v, what);
  const ticker = expectText(d.get("ticker"), `${what}.ticker`);
  const dp = expectBinary(d.get("decimalPlaces"), `${what}.decimalPlaces`, 1);
  const rawMinters = d.get("minters");
  let minters: Set<Uint8Array> | null = null;
  if (rawMinters !== null) {
    const list = expectList(rawMinters, `${what}.minters`).map((m, i) =>
      expectBinary(m, `${what}.minters[${i}]`, 20),
    );
    // Libplanet reads minters into a set (`ToImmutableHashSet()`), so
    // `[A, A]` is the same currency as `[A]` on chain. A `Set<Uint8Array>`
    // compares by reference and `encodeCurrency` only sorts, so a duplicate
    // would survive the re-encoding check below and make `isSameCurrency`
    // (and `isNcg`) disagree with the chain. Only the strictly ascending
    // order Libplanet writes is accepted. An empty list stays allowed: it is
    // a different currency from `null` (no minter) in Libplanet as well.
    for (let i = 1; i < list.length; i++) {
      const c = compareBytes(list[i - 1], list[i]);
      if (c === 0) fail(`${what}.minters: duplicate minter`);
      if (c > 0) fail(`${what}.minters: not in the canonical (sorted) order`);
    }
    minters = new Set(list);
  }
  const trackable = d.has("totalSupplyTrackable")
    ? expectBoolean(
        d.get("totalSupplyTrackable"),
        `${what}.totalSupplyTrackable`,
      )
    : false;
  const maximumSupply = d.has("maximumSupplyMajor")
    ? {
        major: expectInteger(
          d.get("maximumSupplyMajor"),
          `${what}.maximumSupplyMajor`,
        ),
        minor: expectInteger(
          d.get("maximumSupplyMinor"),
          `${what}.maximumSupplyMinor`,
        ),
      }
    : null;
  // Libplanet refuses a maximum supply on an untracked currency, and
  // `encodeCurrency` would throw a TypeError for it.
  if (maximumSupply !== null && !trackable) {
    fail(`${what}: a maximum supply requires totalSupplyTrackable`);
  }
  const currency: Currency = {
    ticker,
    decimalPlaces: dp[0],
    minters,
    totalSupplyTrackable: trackable,
    maximumSupply,
  };
  let encoded: Value;
  try {
    encoded = encodeCurrency(currency);
  } catch (e) {
    fail(`${what}: ${e instanceof Error ? e.message : String(e)}`, e);
  }
  if (!areValuesEqual(encoded, v as Value)) {
    fail(`${what}: not a canonical currency`);
  }
  return currency;
}

/**
 * A Libplanet `FungibleAssetValue`: `[currency, rawValue]`, exactly. The
 * currency is checked to be canonical by `decodeCurrency`, and an Integer has
 * a single value form, so the pair re-encodes to the input as is. The sign is
 * not checked here; each action decides which amounts it accepts.
 */
export function decodeFungibleAssetValue(
  v: Value | undefined,
  what = "amount",
): FungibleAssetValue {
  const list = expectList(v, what, { length: 2 });
  return {
    currency: decodeCurrency(list[0], `${what}.currency`),
    rawValue: expectInteger(list[1], `${what}.rawValue`),
  };
}

/**
 * The `values` of a `GameAction`: a dictionary with exactly `keys` plus `id`
 * (16-byte Guid). Returns the dictionary and the id.
 */
export function expectGameActionRecord(
  v: Value | undefined,
  keys: readonly string[],
  what: string,
): { values: Dictionary; id: Uint8Array } {
  const d = expectRecord(v, [...keys, "id"], what);
  return { values: d, id: expectGuid(d.get("id"), `${what}.id`) };
}

/**
 * Whether `a` and `b` are the same currency on chain: their Bencodex
 * encodings (ticker, decimal places, minters, maximum supply and total supply
 * tracking) are byte for byte equal. A currency with the same ticker but a
 * different minter is a different currency.
 */
export function isSameCurrency(a: Currency, b: Currency): boolean {
  return bytesEqual(encode(encodeCurrency(a)), encode(encodeCurrency(b)));
}

/**
 * Whether `currency` is exactly NCG as one of the networks defines it: `NCG`
 * (Odin, with its minter) or `MINTERLESS_NCG` (Heimdall). Any other "NCG"
 * (another minter, more minters, other decimal places) is not.
 */
export function isNcg(currency: Currency): boolean {
  return (
    isSameCurrency(currency, NCG) || isSameCurrency(currency, MINTERLESS_NCG)
  );
}
