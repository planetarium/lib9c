import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectGameActionRecord,
  expectInteger,
  expectText,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type CreateAvatarArgs = {
  index: bigint;
  hair: bigint;
  lens: bigint;
  ear: bigint;
  tail: bigint;
  name: string;
} & GameActionArgs;

const INT32_MIN = -2147483648n;
const INT32_MAX = 2147483647n;

/**
 * The `CreateAvatar` action is used to create a new avatar that owned by agent.
 */
export class CreateAvatar extends GameAction {
  protected readonly type_id: string = "create_avatar11";

  public readonly index: bigint;
  public readonly hair: bigint;
  public readonly lens: bigint;
  public readonly ear: bigint;
  public readonly tail: bigint;
  public readonly name: string;

  constructor({ id, index, hair, lens, ear, tail, name }: CreateAvatarArgs) {
    super({ id });

    this.index = index;
    this.hair = hair;
    this.lens = lens;
    this.ear = ear;
    this.tail = tail;
    this.name = name;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["index", this.index],
      ["hair", this.hair],
      ["lens", this.lens],
      ["ear", this.ear],
      ["tail", this.tail],
      ["name", this.name],
    ]);
  }

  /**
   * Strictly decode the `values` of a `create_avatar11` action
   * (`CreateAvatar.LoadPlainValueInternal`). Unlike most actions, the numbers
   * are bencodex **integers** (`(int)(Integer)`), not text.
   *
   * Stricter than lib9c: a negative hair/lens/ear/tail is refused, because
   * lib9c silently turns it into 0, so it would show a look the avatar never
   * gets.
   * @throws ActionDecodeError
   */
  static decode(values: Value): CreateAvatar {
    const what = "create_avatar11";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["index", "hair", "lens", "ear", "tail", "name"],
      what,
    );
    const int32 = (key: string, min: bigint): bigint => {
      const n = expectInteger(d.get(key), `${what}.${key}`);
      if (n < min || n > INT32_MAX) fail(`${what}.${key}: out of range`);
      return n;
    };
    return new CreateAvatar({
      id,
      index: int32("index", INT32_MIN),
      hair: int32("hair", 0n),
      lens: int32("lens", 0n),
      ear: int32("ear", 0n),
      tail: int32("tail", 0n),
      name: expectText(d.get("name"), `${what}.name`),
    });
  }
}
