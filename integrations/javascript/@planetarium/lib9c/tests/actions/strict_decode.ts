import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  areValuesEqual,
  isDictionary,
} from "@planetarium/bencodex";
import { expect, test } from "vitest";
import {
  ActionDecodeError,
  type PolymorphicAction,
  decodeAction,
} from "../../src/index.js";

/** A path into an action's `values` (dictionary keys and list indexes). */
export type Path = readonly (string | number)[];

/** Marker for `edit`: remove the key / list element at the path. */
export const REMOVE = Symbol("remove");

/** A copy of `value` with the node at `path` replaced (or removed). */
export function edit(
  value: Value,
  path: Path,
  replacement: Value | typeof REMOVE,
): Value {
  if (path.length === 0) {
    if (replacement === REMOVE) throw new Error("cannot remove the root");
    return replacement;
  }
  const [head, ...rest] = path;
  if (typeof head === "number") {
    if (!Array.isArray(value)) throw new Error("not a list");
    const list = [...(value as Value[])];
    if (rest.length === 0 && replacement === REMOVE) {
      list.splice(head, 1);
    } else {
      list[head] = edit(list[head], rest, replacement);
    }
    return list;
  }
  if (!isDictionary(value)) throw new Error("not a dictionary");
  const d = value as Dictionary;
  const entries = [...d.entries()].filter(
    ([k]) => !(rest.length === 0 && replacement === REMOVE && k === head),
  );
  if (!d.has(head)) {
    if (rest.length > 0) throw new Error(`no key ${head}`);
    if (replacement === REMOVE) return value;
    return new BencodexDictionary([...entries, [head, replacement]]);
  }
  return new BencodexDictionary(
    entries.map(([k, v]) => [k, k === head ? edit(v, rest, replacement) : v]),
  );
}

/** The node at `path`. */
export function at(value: Value, path: Path): Value {
  let v: Value = value;
  for (const p of path) {
    v =
      typeof p === "number"
        ? (v as Value[])[p]
        : ((v as Dictionary).get(p) as Value);
  }
  return v;
}

/** The whole action (`{type_id, values}`) with `values` edited. */
export function tamper(
  action: PolymorphicAction,
  path: Path,
  replacement: Value | typeof REMOVE,
): Value {
  return edit(action.bencode(), ["values", ...path], replacement);
}

export function expectRejected(input: Value | Uint8Array) {
  expect(() => decodeAction(input)).toThrow(ActionDecodeError);
}

/** Decodes the serialized action and checks it re-encodes identically. */
export function roundTrip<T extends PolymorphicAction>(action: T): T {
  const decoded = decodeAction(action.serialize());
  expect(decoded.constructor).toBe(action.constructor);
  expect(areValuesEqual(decoded.bencode(), action.bencode())).toBe(true);
  return decoded as T;
}

export const NON_CANONICAL_INT_TEXTS = [
  " 1",
  "1 ",
  "01",
  "+1",
  "-0",
  "1.0",
  "",
  "2147483648",
  "-2147483649",
];

/** The kinds of fields an action's `values` has, by path. */
export type FieldSpec = {
  /** Every key of `values` (missing / extra key tests). */
  keys: readonly string[];
  intText?: readonly Path[];
  address?: readonly Path[];
  /** Guid lists lib9c serializes sorted (`OrderBy(guid)`). */
  sortedGuidLists?: readonly Path[];
  /** Guid lists lib9c serializes in the given order. */
  unsortedGuidLists?: readonly Path[];
  runeLists?: readonly Path[];
  boolean?: readonly Path[];
};

const g = (b: number) => new Uint8Array(16).fill(b);

/**
 * Registers the rejection tests every strict decoder must pass. `sample` must
 * have at least two elements in every Guid list and two rune slots in every
 * rune list.
 */
export function strictDecodingTests(
  sample: PolymorphicAction,
  spec: FieldSpec,
) {
  const label = (p: Path) => p.join(".");

  test("the sample round-trips", () => roundTrip(sample));

  test("an extra key is refused", () =>
    expectRejected(tamper(sample, ["extra"], "x")));
  test("a non-dictionary values is refused", () => {
    expectRejected(edit(sample.bencode(), ["values"], []));
    expectRejected(edit(sample.bencode(), ["values"], null));
  });
  test("a malformed id is refused", () => {
    expectRejected(tamper(sample, ["id"], new Uint8Array(15)));
    expectRejected(tamper(sample, ["id"], new Uint8Array(17)));
    expectRejected(tamper(sample, ["id"], REMOVE));
  });
  test.each(spec.keys.map((k) => [k]))("missing key %s is refused", (k) =>
    expectRejected(tamper(sample, [k], REMOVE)),
  );

  for (const p of spec.intText ?? []) {
    test(`${label(p)}: Integer instead of Text is refused`, () =>
      expectRejected(tamper(sample, p, 1n)));
    test(`${label(p)}: Null is refused`, () =>
      expectRejected(tamper(sample, p, null)));
    test.each(NON_CANONICAL_INT_TEXTS.map((t) => [t]))(
      `${label(p)}: non-canonical %j is refused`,
      (t) => expectRejected(tamper(sample, p, t)),
    );
  }

  for (const p of spec.address ?? []) {
    test(`${label(p)}: wrong address lengths are refused`, () => {
      expectRejected(tamper(sample, p, new Uint8Array(19)));
      expectRejected(tamper(sample, p, new Uint8Array(21)));
      expectRejected(
        tamper(sample, p, "0x0000000000000000000000000000000000000000"),
      );
    });
  }

  for (const p of [
    ...(spec.sortedGuidLists ?? []),
    ...(spec.unsortedGuidLists ?? []),
  ]) {
    test(`${label(p)}: malformed elements are refused`, () => {
      expectRejected(tamper(sample, [...p, 0], new Uint8Array(15)));
      expectRejected(tamper(sample, [...p, 0], new Uint8Array(17)));
      expectRejected(tamper(sample, [...p, 0], "guid"));
      expectRejected(tamper(sample, p, null));
      expectRejected(tamper(sample, p, new BencodexDictionary()));
    });
    test(`${label(p)}: a duplicate id is refused`, () => {
      const list = at(sample.bencode(), ["values", ...p]) as Value[];
      expectRejected(tamper(sample, p, [...list, list[0]]));
      expectRejected(tamper(sample, p, [list[0], ...list]));
    });
  }
  for (const p of spec.sortedGuidLists ?? []) {
    test(`${label(p)}: an unsorted list is refused`, () => {
      const list = at(sample.bencode(), ["values", ...p]) as Value[];
      expectRejected(tamper(sample, p, [...list].reverse()));
    });
    test(`${label(p)}: an empty list is accepted`, () =>
      expect(() => decodeAction(tamper(sample, p, []))).not.toThrow());
  }
  for (const p of spec.unsortedGuidLists ?? []) {
    test(`${label(p)}: an unsorted list is accepted and kept in order`, () => {
      const list = at(sample.bencode(), ["values", ...p]) as Value[];
      const input = tamper(sample, p, [...list, g(0)].reverse());
      const decoded = decodeAction(input);
      expect(areValuesEqual(decoded.bencode(), input)).toBe(true);
    });
  }

  for (const p of spec.runeLists ?? []) {
    test(`${label(p)}: malformed rune slots are refused`, () => {
      expectRejected(tamper(sample, [...p, 0], ["0"]));
      expectRejected(tamper(sample, [...p, 0], ["0", "1", "2"]));
      expectRejected(tamper(sample, [...p, 0], [0n, "1"]));
      expectRejected(tamper(sample, [...p, 0], ["0", 1n]));
      expectRejected(tamper(sample, [...p, 0], ["00", "1"]));
      expectRejected(tamper(sample, [...p, 0], ["0", " 1"]));
      expectRejected(tamper(sample, [...p, 0], new BencodexDictionary()));
      expectRejected(tamper(sample, p, null));
    });
    test(`${label(p)}: unsorted or duplicate slots are refused`, () => {
      const list = at(sample.bencode(), ["values", ...p]) as Value[];
      expectRejected(tamper(sample, p, [...list].reverse()));
      expectRejected(tamper(sample, p, [...list, list[list.length - 1]]));
      expectRejected(
        tamper(sample, p, [...list, [(list[0] as Value[])[0], "99"]]),
      );
    });
    test(`${label(p)}: an empty list is accepted`, () =>
      expect(() => decodeAction(tamper(sample, p, []))).not.toThrow());
  }

  for (const p of spec.boolean ?? []) {
    test(`${label(p)}: non-boolean is refused`, () => {
      expectRejected(tamper(sample, p, 1n));
      expectRejected(tamper(sample, p, "true"));
      expectRejected(tamper(sample, p, null));
    });
  }
}
