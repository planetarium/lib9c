import { describe, expect, test } from "vitest";
import { uuidToGuidBytes } from "../../src/actions/common.js";
import { CreateAvatar } from "../../src/actions/create_avatar.js";
import { runTests } from "./common.js";
import {
  expectRefused,
  expectRoundTrip,
  hex,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";

describe("CreateAvatar", () => {
  describe("odin", () => {
    runTests("valid case", [
      new CreateAvatar({
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        index: 0n,
        hair: 0n,
        ear: 0n,
        lens: 0n,
        tail: 0n,
        name: "gae-ddong-i",
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new CreateAvatar({
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        index: 0n,
        hair: 0n,
        ear: 0n,
        lens: 0n,
        tail: 0n,
        name: "gae-ddong-i",
      }),
    ]);
  });

  const cases = [
    new CreateAvatar({
      id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
      index: 2n,
      hair: 3n,
      ear: 1n,
      lens: 4n,
      tail: 2147483647n,
      name: "Avatar01",
    }),
    new CreateAvatar({
      id: uuidToGuidBytes("97b69171-6482-4e11-b2c9-1c671615321b"),
      index: 0n,
      hair: 0n,
      ear: 0n,
      lens: 0n,
      tail: 0n,
      name: "",
    }),
  ];
  runTests("decode cases", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, CreateAvatar);
      expect(decoded.index).toBe(c.index);
      expect(decoded.hair).toBe(c.hair);
      expect(decoded.lens).toBe(c.lens);
      expect(decoded.ear).toBe(c.ear);
      expect(decoded.tail).toBe(c.tail);
      expect(decoded.name).toBe(c.name);
      expect(hex(decoded.id)).toBe(hex(c.id));
    });

    const base = valuesOf(cases[0]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("create_avatar11", CreateAvatar.decode, values);

    test("refuses an extra key", () => refuse(withKey(base, "x", 0n)));
    test.each(["id", "index", "hair", "lens", "ear", "tail", "name"])(
      "refuses a missing %s",
      (k) => refuse(withoutKey(base, k)),
    );
    test.each(["index", "hair", "lens", "ear", "tail"])(
      "refuses %s as text (it is an integer)",
      (k) => refuse(withKey(base, k, "1")),
    );
    test("refuses name as an integer", () => refuse(withKey(base, "name", 1n)));
    test.each(["index", "hair", "lens", "ear", "tail"])(
      "refuses %s beyond int32",
      (k) => refuse(withKey(base, k, 2147483648n)),
    );
    test("refuses index below int32", () =>
      refuse(withKey(base, "index", -2147483649n)));
    test.each(["hair", "lens", "ear", "tail"])(
      "refuses a negative %s (lib9c would show 0)",
      (k) => refuse(withKey(base, k, -1n)),
    );
    test("refuses an id of the wrong length", () =>
      refuse(withKey(base, "id", new Uint8Array(17))));
  });
});
