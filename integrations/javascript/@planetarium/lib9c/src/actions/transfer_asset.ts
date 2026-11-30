import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
  isDictionary,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectRecord,
  expectText,
  fail,
} from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/** `TransferAsset.MemoMaxLength`: in UTF-16 code units, like .NET `string.Length`. */
export const TRANSFER_MEMO_MAX_LENGTH = 80;

/**
 * The arguments of the `TransferAsset` action.
 */
export type TransferAssetArgs = {
  /**
   * The sender of the fungible asset. It must be the same with the signer.
   */
  sender: Address;

  /**
   * The recipient of the fungible asset.
   */
  recipient: Address;

  /**
   * The amount of the fungible asset to transfer.
   */
  amount: FungibleAssetValue;

  /**
   * A memo to be attached to the @see TransferAsset action.
   * In the WNCG bridge case, it should have an Ethereum address to receive WNCG.
   */
  memo?: string | null;

  /**
   * Ignored. Kept only so code written for earlier versions, which sent an
   * `id`, still type-checks.
   * @deprecated lib9c's `TransferAsset` is an `ActionBase` and has no `id`;
   * it is no longer serialized.
   */
  id?: Uint8Array;
};

/**
 * The `TransferAsset` action is used to transfer a fungible asset from one address to another.
 *
 * lib9c's `TransferAsset` is an `ActionBase`, not a `GameAction`: its values
 * have no `id`.
 */
export class TransferAsset extends PolymorphicAction {
  protected readonly type_id: string = "transfer_asset5";

  public readonly sender: Address;
  public readonly recipient: Address;
  public readonly amount: FungibleAssetValue;
  public readonly memo: string | null;

  /**
   * Create a new `TransferAsset` action.
   * @param params The parameters to create the action.
   * @example
   * ```typescript
   * new TransferAsset({
   *   sender: Address.fromHex('0x491d9842ed8f1b5d291272cf9e7b66a7b7c90cda', true),
   *   recipient: Address.fromHex('0xfee0bfb15fb3fe521560cbdb308ece4457d13cfa', true),
   *   amount: fav(NCG, 2),
   * })
   * ```
   */
  constructor({ sender, recipient, amount, memo }: TransferAssetArgs) {
    super();

    this.sender = sender;
    this.recipient = recipient;
    this.amount = amount;
    this.memo = memo ?? null;
  }

  protected plain_value(): Dictionary {
    const params: [Key, Value][] = [
      ["sender", this.sender.toBytes()],
      ["recipient", this.recipient.toBytes()],
      ["amount", encodeFungibleAssetValue(this.amount)],
    ];

    if (this.memo !== null) {
      params.push(["memo", this.memo]);
    }

    return new BencodexDictionary(params);
  }

  /**
   * Strictly decode the `values` of a `transfer_asset5` action
   * (`TransferAsset.LoadPlainValue`): exactly `sender`, `recipient`, `amount`
   * and an optional text `memo` of at most 80 UTF-16 code units (lib9c
   * throws `MemoLengthOverflowException` when loading). There is no `id`.
   *
   * Stricter than lib9c: an amount of zero or less is refused (Libplanet
   * refuses it when executing).
   * @throws ActionDecodeError
   */
  static decode(values: Value): TransferAsset {
    const what = "transfer_asset5";
    const keys = ["sender", "recipient", "amount"];
    if (isDictionary(values) && values.has("memo")) keys.push("memo");
    const d = expectRecord(values, keys, what);
    return new TransferAsset({
      sender: expectAddress(d.get("sender"), `${what}.sender`),
      recipient: expectAddress(d.get("recipient"), `${what}.recipient`),
      amount: decodeTransferAmount(d.get("amount"), `${what}.amount`),
      memo: d.has("memo") ? decodeTransferMemo(d.get("memo"), what) : null,
    });
  }
}

/** A positive, canonical `FungibleAssetValue`. */
export function decodeTransferAmount(
  v: Value | undefined,
  what: string,
): FungibleAssetValue {
  const amount = decodeFungibleAssetValue(v, what);
  if (amount.rawValue <= 0n) fail(`${what}: must be greater than zero`);
  return amount;
}

/** A text memo of at most 80 UTF-16 code units. */
export function decodeTransferMemo(v: Value | undefined, what: string): string {
  const memo = expectText(v, `${what}.memo`);
  if (memo.length > TRANSFER_MEMO_MAX_LENGTH) {
    fail(`${what}.memo: longer than ${TRANSFER_MEMO_MAX_LENGTH}`);
  }
  return memo;
}
