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
import { expectAddress, expectList, expectRecord } from "../decoding.js";
import { PolymorphicAction } from "./common.js";
import { decodeTransferAmount, decodeTransferMemo } from "./transfer_asset.js";

/** `TransferAssets.RecipientsCapacity`. */
export const TRANSFER_ASSETS_RECIPIENTS_CAPACITY = 100;

/**
 * The arguments of the `TransferAssets` action.
 */
export type TransferAssetsArgs = {
  /**
   * The sender of the fungible assets. It must be the same with the signer.
   */
  sender: Address;

  /**
   * The list of pairs where the first element is the recipient's address and the second element is the amount of fungible assets to transfer.
   */
  recipients: [Address, FungibleAssetValue][];

  /**
   * A memo to be attached to the @see TransferAssets action.
   */
  memo?: string | null;
};

/**
 * The `TransferAssets` action is used to transfer fungible assets from one address to multiple recipients at once.
 */
export class TransferAssets extends PolymorphicAction {
  protected readonly type_id: string = "transfer_assets3";

  public readonly sender: Address;
  public readonly recipients: [Address, FungibleAssetValue][];
  public readonly memo: string | null;

  /**
   * Create a new `TransferAssets` action.
   * @param params The parameters to create the action.
   * @example Send 2 NCG to two addresses:
   * ```typescript
   * const agentAddresses = [
   *   Address.fromHex("0xfee0bfb15fb3fe521560cbdb308ece4457d13cfa", true),
   *   Address.fromHex("0x491d9842ed8f1b5d291272cf9e7b66a7b7c90cda", true),
   * ];
   * new TransferAssets({
   *   sender: agentAddress,
   *   recipients: agentAddresses.map((address) => [address, fav(NCG, 2)])
   * }),
   * ```
   */
  constructor({ sender, recipients, memo }: TransferAssetsArgs) {
    super();

    this.sender = sender;
    this.recipients = recipients;
    this.memo = memo ?? null;
  }

  protected plain_value(): Dictionary {
    const params: [Key, Value][] = [
      ["sender", this.sender.toBytes()],
      [
        "recipients",
        this.recipients.map(([address, amount]) => [
          address.toBytes(),
          encodeFungibleAssetValue(amount),
        ]),
      ],
    ];

    if (this.memo !== null) {
      params.push(["memo", this.memo]);
    }

    return new BencodexDictionary(params);
  }

  /**
   * Strictly decode the `values` of a `transfer_assets3` action
   * (`TransferAssets.LoadPlainValue`): exactly `sender`, `recipients` (a list
   * of `[address, amount]`) and an optional text `memo` of at most 80 UTF-16
   * code units. There is no `id`.
   *
   * Stricter than lib9c: more than 100 recipients (refused by lib9c when
   * executing), a recipient pair with extra elements (ignored by lib9c) and
   * an amount of zero or less (refused by Libplanet when executing) are
   * refused.
   * @throws ActionDecodeError
   */
  static decode(values: Value): TransferAssets {
    const what = "transfer_assets3";
    const keys = ["sender", "recipients"];
    if (isDictionary(values) && values.has("memo")) keys.push("memo");
    const d = expectRecord(values, keys, what);
    const recipients = expectList(d.get("recipients"), `${what}.recipients`, {
      max: TRANSFER_ASSETS_RECIPIENTS_CAPACITY,
    }).map((v, i): [Address, FungibleAssetValue] => {
      const at = `${what}.recipients[${i}]`;
      const pair = expectList(v, at, { length: 2 });
      return [
        expectAddress(pair[0], `${at}[0]`),
        decodeTransferAmount(pair[1], `${at}[1]`),
      ];
    });
    return new TransferAssets({
      sender: expectAddress(d.get("sender"), `${what}.sender`),
      recipients,
      memo: d.has("memo") ? decodeTransferMemo(d.get("memo"), what) : null,
    });
  }
}
