import type { Value } from "@planetarium/bencodex";
import { expectInteger, fail } from "./decoding.js";

const INT32_MIN = -2147483648;
const INT32_MAX = 2147483647;

/**
 * A lib9c `int` serialized as a Bencodex **Integer** (`(Integer)x`, or
 * `List.Add(int)`), as opposed to the decimal Text of
 * `StateExtensions.Serialize(int)` (see `expectIntText`). lib9c reads it back
 * with the `Integer` → `int` conversion, which throws outside the int32
 * range, so that range is always enforced.
 */
export function expectInt32(
  v: Value | undefined,
  what: string,
  range: { min?: number; max?: number } = {},
): number {
  const i = expectInteger(v, what);
  const min = range.min ?? INT32_MIN;
  const max = range.max ?? INT32_MAX;
  if (i < BigInt(min) || i > BigInt(max)) fail(`${what}: out of range`);
  return Number(i);
}

/** Fails when `items` has the same key twice. */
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
