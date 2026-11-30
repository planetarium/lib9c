import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  expectAddress,
  expectGameActionRecord,
  expectList,
} from "../decoding.js";
import type { HashDigest } from "../models/hashdigest.js";
import { GameAction, type GameActionArgs } from "./common.js";
import {
  decodeAddressAndFungibleAssetValue,
  decodeFungibleIdAndCount,
  decodeGarageMemo,
  decodeNullableGarageList,
  nonEmptyOrNull,
  rejectDuplicateBalances,
  rejectDuplicateFungibleIds,
} from "./garage_decoding.js";

/**
 * The arguments of the `UnloadFromMyGarages` action.
 */
export type UnloadFromMyGaragesArgs = {
  /**
   * The avatar that receives the unloaded items (and a mail about them).
   * lib9c does not check that it belongs to the signer.
   */
  recipientAvatarAddress: Address;

  /**
   * Pairs of the address to receive and the amount to move there from the
   * signer's garage balance. lib9c does not check who owns the address.
   */
  fungibleAssetValues?: [Address, FungibleAssetValue][];

  /**
   * Pairs of the item's fungible id and the count to unload into the
   * recipient avatar's inventory.
   */
  fungibleIdAndCounts?: [HashDigest<"SHA256">, bigint][];

  /**
   * The memo of the action. An empty memo is the same as no memo.
   */
  memo?: string;
} & GameActionArgs;

/**
 * The `UnloadFromMyGarages` action moves fungible asset values and items out
 * of the signer's garages.
 * @see LoadIntoMyGarages
 */
export class UnloadFromMyGarages extends GameAction {
  protected readonly type_id: string = "unload_from_my_garages";

  public readonly recipientAvatarAddress: Address;
  public readonly fungibleAssetValues: [Address, FungibleAssetValue][] | null;
  public readonly fungibleIdAndCounts: [HashDigest<"SHA256">, bigint][] | null;
  public readonly memo: string | null;

  /**
   * Create a new `UnloadFromMyGarages` action.
   * @param params The arguments of the `UnloadFromMyGarages` action.
   */
  constructor({
    recipientAvatarAddress,
    fungibleAssetValues,
    fungibleIdAndCounts,
    memo,
    id,
  }: UnloadFromMyGaragesArgs) {
    super({ id });

    this.recipientAvatarAddress = recipientAvatarAddress;
    this.fungibleAssetValues = nonEmptyOrNull(fungibleAssetValues);
    this.fungibleIdAndCounts = nonEmptyOrNull(fungibleIdAndCounts);
    this.memo = memo || null;
  }

  /**
   * Decode the `values` of an `unload_from_my_garages` action
   * (`UnloadFromMyGarages.LoadPlainValueInternal`):
   * `{id, l: [recipientAvatar, null | [[balanceAddr, fav], ...], null | [[fungibleId, count], ...], null | memo]}`.
   * Strict: an empty list, a zero or negative amount or count, a repeated
   * (address, currency) pair or fungible id and an empty memo are refused
   * because lib9c would rewrite them (see `garage_decoding.ts`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): UnloadFromMyGarages {
    const what = "unload_from_my_garages";
    const { values: d, id } = expectGameActionRecord(values, ["l"], what);
    const l = expectList(d.get("l"), `${what}.l`, { length: 4 });
    const fungibleAssetValues = decodeNullableGarageList(
      l[1],
      `${what}.l[1]`,
      decodeAddressAndFungibleAssetValue,
    );
    rejectDuplicateBalances(fungibleAssetValues, `${what}.l[1]`);
    const fungibleIdAndCounts = decodeNullableGarageList(
      l[2],
      `${what}.l[2]`,
      decodeFungibleIdAndCount,
    );
    rejectDuplicateFungibleIds(fungibleIdAndCounts, `${what}.l[2]`);
    return new UnloadFromMyGarages({
      id,
      recipientAvatarAddress: expectAddress(l[0], `${what}.l[0]`),
      fungibleAssetValues: fungibleAssetValues ?? undefined,
      fungibleIdAndCounts: fungibleIdAndCounts ?? undefined,
      memo: decodeGarageMemo(l[3], `${what}.l[3]`) ?? undefined,
    });
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      [
        "l",
        [
          this.recipientAvatarAddress.toBytes(),
          this.fungibleAssetValues !== null
            ? this.fungibleAssetValues.map(([address, value]) => [
                address.toBytes(),
                encodeFungibleAssetValue(value),
              ])
            : null,
          this.fungibleIdAndCounts !== null
            ? this.fungibleIdAndCounts.map(([fungibleId, count]) => [
                fungibleId.toBytes(),
                count,
              ])
            : null,
          this.memo,
        ],
      ],
    ]);
  }
}
