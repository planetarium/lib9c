import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, test } from "vitest";
import { QuitGuild } from "../../src/index.js";
import { runTests } from "./common.js";
import { expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "quit_guild";

describe("QuitGuild", () => {
  runTests("valid case", [new QuitGuild()]);

  describe("decode", () => {
    test("round-trips", () => {
      roundTrip(new QuitGuild(), QuitGuild);
    });

    test.each<[string, Value]>([
      ["an empty dictionary", new BencodexDictionary([])],
      ["an empty list", []],
      ["a list holding null", [null]],
      ["empty text", ""],
      ["empty binary", new Uint8Array(0)],
      ["false", false],
      ["zero", 0n],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
