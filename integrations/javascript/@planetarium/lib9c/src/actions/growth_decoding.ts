import { fail } from "../decoding.js";

/** `SummonHelper.AllowedSummonCount`: the only counts a summon accepts. */
export const ALLOWED_SUMMON_COUNTS: readonly number[] = [1, 10, 100];

export function checkSummonCount(n: number, what: string): number {
  if (!ALLOWED_SUMMON_COUNTS.includes(n)) {
    fail(`${what}: must be one of ${ALLOWED_SUMMON_COUNTS.join(", ")}`);
  }
  return n;
}
