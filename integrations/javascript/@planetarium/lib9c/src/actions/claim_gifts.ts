import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectIntText,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `ClaimGifts` action.
 */
export type ClaimGiftsArgs = {
  /**
   * The avatar that receives the gift. It must belong to the signer.
   */
  avatarAddress: Address;

  /**
   * The id of the gift in `ClaimableGiftsSheet`.
   */
  giftId: number;
} & GameActionArgs;

/**
 * The `ClaimGifts` action (`claim_gifts`). Claims the items of one row of
 * `ClaimableGiftsSheet` into the avatar's inventory, once per avatar.
 * `values` is `{"id": Guid, "aa": Address, "gi": int text}`.
 */
export class ClaimGifts extends GameAction {
  protected readonly type_id: string = "claim_gifts";

  /**
   * The avatar that receives the gift.
   */
  public readonly avatarAddress: Address;

  /**
   * The id of the gift in `ClaimableGiftsSheet`.
   */
  public readonly giftId: number;

  constructor({ avatarAddress, giftId, id }: ClaimGiftsArgs) {
    super({ id });

    if (!Number.isSafeInteger(giftId)) {
      throw new RangeError("'giftId' must be an integer.");
    }

    this.avatarAddress = avatarAddress;
    this.giftId = giftId;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["aa", this.avatarAddress.toBytes()],
      ["gi", this.giftId.toString()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `claim_gifts` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): ClaimGifts {
    const what = "claim_gifts.values";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["aa", "gi"],
      what,
    );
    return new ClaimGifts({
      id,
      avatarAddress: expectAddress(d.get("aa"), `${what}.aa`),
      giftId: expectIntText(d.get("gi"), `${what}.gi`),
    });
  }
}
