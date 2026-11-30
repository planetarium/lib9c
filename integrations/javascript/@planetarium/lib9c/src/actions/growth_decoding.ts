import type { Value } from "@planetarium/bencodex";
import { expectInteger, fail } from "../decoding.js";

const INT32_MIN = -2147483648n;
const INT32_MAX = 2147483647n;

/**
 * A C# `int` that lib9c serializes as a Bencodex **Integer** (`(Integer)x`)
 * and reads back with the implicit `Integer → int` conversion, which throws
 * outside the int32 range. Optionally narrowed further.
 */
export function expectInt32Integer(
  v: Value | undefined,
  what: string,
  range: { min?: number; max?: number } = {},
): number {
  const n = expectInteger(v, what);
  const min = range.min !== undefined ? BigInt(range.min) : INT32_MIN;
  const max = range.max !== undefined ? BigInt(range.max) : INT32_MAX;
  if (n < INT32_MIN || n > INT32_MAX || n < min || n > max) {
    fail(`${what}: out of range`);
  }
  return Number(n);
}

/** `SummonHelper.AllowedSummonCount`: the only counts a summon accepts. */
export const ALLOWED_SUMMON_COUNTS: readonly number[] = [1, 10, 100];

export function checkSummonCount(n: number, what: string): number {
  if (!ALLOWED_SUMMON_COUNTS.includes(n)) {
    fail(`${what}: must be one of ${ALLOWED_SUMMON_COUNTS.join(", ")}`);
  }
  return n;
}

/**
 * Byte positions of a `Guid.ToByteArray()` in the order .NET `Guid.CompareTo`
 * compares them: `_a` (uint, little-endian bytes 0-3), `_b`, `_c` (ushort,
 * little-endian), then bytes 8-15. This is the lexicographic order of the
 * canonical `xxxxxxxx-xxxx-...` string.
 */
const DOTNET_GUID_ORDER = [
  3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15,
];

/** .NET `Guid.CompareTo` over `Guid.ToByteArray()` bytes. */
export function compareDotnetGuid(a: Uint8Array, b: Uint8Array): number {
  for (const i of DOTNET_GUID_ORDER) {
    if (a[i] !== b[i]) return a[i] < b[i] ? -1 : 1;
  }
  return 0;
}
