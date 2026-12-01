import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectDictionary,
  expectGameActionRecord,
  expectList,
  expectText,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * `ClaimItems.MaxClaimDataCount`: lib9c refuses more claim data entries as
 * the first step of `Execute`.
 */
const MAX_CLAIM_DATA_COUNT = 100;

/**
 * The list of claim data pairs.
 * The first element of the pair is the address of the avatar to claim the item,
 * and the second element is the list of the amount of item tokens to convert.
 */
export type ClaimData = [Address, FungibleAssetValue[]][];

/**
 * The arguments of the `ClaimItems` action.
 */
export type ClaimItemsArgs = {
  /**
   * The payload of the action.
   */
  claimData: ClaimData;

  /**
   * The memo of the action. If it is not provided, it is set to `null`.
   */
  memo?: string;
} & GameActionArgs;

/**
 * The `ClaimItems` action is used to convert an item token to an item.
 */
export class ClaimItems extends GameAction {
  protected readonly type_id: string = "claim_items";

  /**
   * The payload of the action.
   */
  public readonly claimData: ClaimData;

  /**
   * The memo of the action.
   */
  public readonly memo: string | null;

  /**
   * Create a new `ClaimItems` action.
   * @param params The arguments of the `ClaimItems` action.
   * @example
   * ```typescript
   * new ClaimItems({
        claimData: [
          [
            Address.fromHex("0x2cBaDf26574756119cF705289C33710F27443767"),
            [
              fav(
                {
                  ticker: "FAV__CRYSTAL",
                  decimalPlaces: 18,
                  minters: null,
                  maximumSupply: null,
                  totalSupplyTrackable: false,
                },
                1,
              ),
            ],
          ],
        ],
      })
   * ```
   */
  constructor({ claimData, memo, id }: ClaimItemsArgs) {
    super({ id });

    this.claimData = claimData;
    this.memo = memo || null;
  }

  protected plain_value_internal(): Dictionary {
    const params: [Key, Value][] = [
      [
        "cd",
        this.claimData.map(([address, fungibleAssetValues]) => [
          address.toBytes(),
          fungibleAssetValues.map((fav) => encodeFungibleAssetValue(fav)),
        ]),
      ],
    ];

    if (this.memo !== null) {
      params.push(["m", this.memo]);
    }
    return new BencodexDictionary(params);
  }

  /**
   * Strictly decodes the `values` of a `claim_items` action:
   * `{"id": Guid, "cd": [[Address, [FAV, ...]], ...], "m"?: text}`.
   * Stricter than lib9c: each claim data entry has exactly two elements, at
   * most 100 entries (lib9c's execution limit), every amount is positive
   * (Libplanet burns only positive amounts), and `m`, when present, is
   * non-empty text (lib9c throws on load otherwise).
   * @throws ActionDecodeError
   */
  static decode(values: Value): ClaimItems {
    const what = "claim_items.values";
    const keys = expectDictionary(values, what).has("m") ? ["cd", "m"] : ["cd"];
    const { values: d, id } = expectGameActionRecord(values, keys, what);
    const entries = expectList(d.get("cd"), `${what}.cd`, {
      max: MAX_CLAIM_DATA_COUNT,
    });
    const claimData: ClaimData = entries.map((entry, i) => {
      const w = `${what}.cd[${i}]`;
      const pair = expectList(entry, w, { length: 2 });
      const amounts = expectList(pair[1], `${w}[1]`).map((v, j) => {
        const amount = decodeFungibleAssetValue(v, `${w}[1][${j}]`);
        if (amount.rawValue <= 0n) fail(`${w}[1][${j}]: must be positive`);
        return amount;
      });
      return [expectAddress(pair[0], `${w}[0]`), amounts];
    });
    let memo: string | undefined;
    if (d.has("m")) {
      memo = expectText(d.get("m"), `${what}.m`);
      if (memo === "") fail(`${what}.m: must not be empty`);
    }
    return new ClaimItems({ id, claimData, memo });
  }
}
