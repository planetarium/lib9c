import { Buffer } from "buffer";
import { mkdtemp, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  encode,
} from "@planetarium/bencodex";
import type { Currency, FungibleAssetValue } from "@planetarium/tx";
import { encodeCurrency, encodeFungibleAssetValue } from "@planetarium/tx";
import { execa } from "execa";
import { expect } from "vitest";
import {
  ActionDecodeError,
  AssetInfo,
  FavProductInfo,
  ItemProductInfo,
  MINTERLESS_NCG,
  NCG,
  type PolymorphicAction,
  RegisterInfo,
  decodeAction,
  fav,
  uuidToGuidBytes,
} from "../../src/index.js";
import {
  agentAddress,
  avatarAddress,
  patronAddress,
  validatorAddress,
} from "./fixtures.js";

export const sellerAgent = patronAddress;
export const sellerAvatar = validatorAddress;

export const RUNE_GOLDENLEAF: Currency = {
  ticker: "RUNE_GOLDENLEAF",
  decimalPlaces: 0,
  minters: null,
  maximumSupply: null,
  totalSupplyTrackable: false,
};

export const guid = (n: number): Uint8Array =>
  uuidToGuidBytes(
    `${n.toString(16).padStart(8, "0")}-1234-5678-9abc-def012345678`,
  );

export const itemRegister = (
  n: number,
  opts: { type?: "Fungible" | "NonFungible"; count?: number } = {},
) =>
  new RegisterInfo({
    avatarAddress,
    price: fav(NCG, 100 + n),
    type: opts.type ?? "NonFungible",
    tradableId: guid(1000 + n),
    itemCount: opts.count ?? 1,
  });

export const assetRegister = (n: number) =>
  new AssetInfo({
    avatarAddress,
    price: fav(NCG, 5 + n),
    asset: fav(RUNE_GOLDENLEAF, 3 + n),
  });

/** A product someone else sells (for buying). */
export const itemProduct = (
  n: number,
  opts: {
    type?: "Fungible" | "NonFungible";
    legacy?: boolean;
    own?: boolean;
  } = {},
) =>
  new ItemProductInfo({
    productId: guid(n),
    price: fav(opts.legacy ? MINTERLESS_NCG : NCG, 100 + n),
    agentAddress: opts.own ? agentAddress : sellerAgent,
    avatarAddress: opts.own ? avatarAddress : sellerAvatar,
    type: opts.type ?? "NonFungible",
    legacy: opts.legacy ?? false,
    itemSubType: opts.type === "Fungible" ? "EquipmentMaterial" : "Weapon",
    tradableId: guid(1000 + n),
  });

export const favProduct = (n: number, opts: { own?: boolean } = {}) =>
  new FavProductInfo({
    productId: guid(n),
    price: fav(NCG, 5 + n),
    agentAddress: opts.own ? agentAddress : sellerAgent,
    avatarAddress: opts.own ? avatarAddress : sellerAvatar,
  });

/** Bytes as hex, so Buffer and Uint8Array compare equal. */
export const hex = (b: Uint8Array): string => Buffer.from(b).toString("hex");

/** An amount as hex of its encoding. */
export const favHex = (v: FungibleAssetValue): string =>
  hex(encode(encodeFungibleAssetValue(v)));

const typeIdOf = (action: PolymorphicAction): string =>
  (action.bencode() as Dictionary).get("type_id") as string;

/** The action's `values` as a plain object (key → value). */
export const valuesOf = (action: PolymorphicAction): Record<string, Value> => {
  const v = (action.bencode() as Dictionary).get("values") as Dictionary;
  return Object.fromEntries([...v.entries()].map(([k, x]) => [k as string, x]));
};

/** The whole action with its `values` replaced. */
export const withValues = (
  action: PolymorphicAction,
  values: Record<string, Value>,
): Value =>
  new BencodexDictionary([
    ["type_id", typeIdOf(action)],
    ["values", new BencodexDictionary(Object.entries(values))],
  ]);

/** The whole action with one value replaced (or removed with `undefined`). */
export const tamper = (
  action: PolymorphicAction,
  key: string,
  f: (v: Value) => Value | undefined,
): Value => {
  const values = valuesOf(action);
  const next = f(values[key]);
  if (next === undefined) delete values[key];
  else values[key] = next;
  return withValues(action, values);
};

/** A list with element `i` replaced. */
export const setAt = (
  list: Value,
  i: number,
  f: (v: Value) => Value,
): Value[] => {
  const copy = [...(list as Value[])];
  copy[i] = f(copy[i]);
  return copy;
};

/** An NCG currency dictionary with an extra key lib9c would ignore. */
export const currencyWithUnknownKey = (): Value =>
  new BencodexDictionary([
    ...(encodeCurrency(NCG) as Dictionary).entries(),
    ["memo", "fake"],
  ]);

/** A named check, for `test.each(...)("%s", (_name, run) => run())`. */
export type Check = [string, () => void | Promise<void>];

/** Round trip: decode the serialized action, check bytes and class. */
export function roundTrip<T extends PolymorphicAction>(
  name: string,
  cases: (() => T)[],
  check: (original: T, decoded: T) => void,
): Check[] {
  return cases.map((make, i) => [
    `${name} ${i}`,
    () => {
      const original = make();
      const decoded = decodeAction(original.serialize()) as T;
      expect(decoded.constructor).toBe(original.constructor);
      expect(hex(decoded.serialize())).toBe(hex(original.serialize()));
      check(original, decoded);
    },
  ]);
}

/** Every case must be refused with `ActionDecodeError`. */
export function rejects(cases: [string, () => Value][]): Check[] {
  return cases.map(([name, make]) => [
    `refuses: ${name}`,
    () => expect(() => decodeAction(make())).toThrow(ActionDecodeError),
  ]);
}

/**
 * Like `runTests` (C# `action analyze` must read it), but through a file
 * instead of stdin: the tool decodes stdin with a single read, which a large
 * action (tens of KB) can outrun under load ("The byte stream terminates").
 */
export function csharpReadsFile(
  name: string,
  cases: (() => PolymorphicAction)[],
): Check[] {
  return cases.map((make, i) => [
    `${name} ${i}`,
    async () => {
      const dir = await mkdtemp(join(tmpdir(), "lib9c.js-market-"));
      const path = join(dir, "action");
      await writeFile(path, make().serialize());
      const project = join(
        __dirname,
        "..",
        "..",
        "..",
        "..",
        "..",
        "..",
        ".Lib9c.Tools",
        "Lib9c.Tools.csproj",
      );
      const { exitCode } = await execa("dotnet", [
        "run",
        "--no-build",
        "--project",
        project,
        "--",
        "action",
        "analyze",
        path,
      ]);
      expect(exitCode).eq(0);
    },
  ]);
}
