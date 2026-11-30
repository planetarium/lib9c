import type { Address } from "@planetarium/account";
import {
  type FungibleAssetValue,
  encodeCurrency,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  MINTERLESS_NCG,
  NCG,
  TransferAssets,
  fav,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import {
  expectRefused,
  expectRoundTrip,
  expectSameAmount,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { agentAddress, patronAddress, validatorAddress } from "./fixtures.js";

describe("TransferAssets", () => {
  describe("odin", () => {
    runTests("valid case", [
      new TransferAssets({
        sender: agentAddress,
        recipients: [],
      }),
      new TransferAssets({
        sender: agentAddress,
        recipients: [[agentAddress, fav(NCG, 2)]],
      }),
      new TransferAssets({
        sender: agentAddress,
        recipients: [
          [agentAddress, fav(NCG, 2)],
          [agentAddress, fav(NCG, 2)],
          [agentAddress, fav(NCG, 2)],
        ],
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new TransferAssets({
        sender: agentAddress,
        recipients: [],
      }),
      new TransferAssets({
        sender: agentAddress,
        recipients: [[agentAddress, fav(MINTERLESS_NCG, 2)]],
      }),
      new TransferAssets({
        sender: agentAddress,
        recipients: [
          [agentAddress, fav(MINTERLESS_NCG, 2)],
          [agentAddress, fav(MINTERLESS_NCG, 2)],
          [agentAddress, fav(MINTERLESS_NCG, 2)],
        ],
      }),
    ]);
  });

  const manyRecipients = (n: number): [Address, FungibleAssetValue][] =>
    Array.from({ length: n }, () => [patronAddress, fav(NCG, 1)]);
  const cases = [
    new TransferAssets({ sender: agentAddress, recipients: [] }),
    new TransferAssets({
      sender: agentAddress,
      recipients: [
        [patronAddress, fav(NCG, 2)],
        [validatorAddress, fav(CRYSTAL, "0.5")],
      ],
      memo: "memo",
    }),
    new TransferAssets({
      sender: agentAddress,
      recipients: manyRecipients(50),
      memo: "a".repeat(80),
    }),
  ];
  // 100 recipients serialize to more than 8 KiB, which `action analyze -`
  // cannot read from stdin in one piece; it is only round-tripped here.
  const maxCase = new TransferAssets({
    sender: agentAddress,
    recipients: manyRecipients(100),
    memo: "a".repeat(80),
  });
  runTests("decode cases", cases);

  describe("decode", () => {
    test.each([...cases, maxCase].map((c, i) => [i, c]))(
      "round-trips case %i",
      (_i, c) => {
        const decoded = expectRoundTrip(c, TransferAssets);
        expect(decoded.sender.toHex()).toBe(c.sender.toHex());
        expect(decoded.recipients.length).toBe(c.recipients.length);
        decoded.recipients.forEach(([address, amount], i) => {
          expect(address.toHex()).toBe(c.recipients[i][0].toHex());
          expectSameAmount(amount, c.recipients[i][1]);
        });
        expect(decoded.memo).toBe(c.memo);
      },
    );

    const base = valuesOf(cases[1]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("transfer_assets3", TransferAssets.decode, values);
    const pair = (n: bigint | string) => [
      patronAddress.toBytes(),
      [encodeCurrency(NCG), n],
    ];

    test("refuses an extra key", () => refuse(withKey(base, "x", "")));
    test("refuses an id", () =>
      refuse(
        withKey(
          base,
          "id",
          uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        ),
      ));
    test.each(["sender", "recipients"])("refuses a missing %s", (k) =>
      refuse(withoutKey(base, k)),
    );
    test("refuses 101 recipients", () =>
      refuse(
        withKey(
          base,
          "recipients",
          Array.from({ length: 101 }, () => pair(1n)) as never,
        ),
      ));
    test("refuses a recipient pair with an extra element", () =>
      refuse(withKey(base, "recipients", [[...pair(1n), null]] as never)));
    test("refuses a recipient pair with one element", () =>
      refuse(withKey(base, "recipients", [[patronAddress.toBytes()]])));
    test.each([0n, -100n])("refuses an amount of %s", (n) =>
      refuse(withKey(base, "recipients", [pair(n)] as never)),
    );
    test("refuses an amount as text", () =>
      refuse(withKey(base, "recipients", [pair("100")] as never)));
    test("refuses an amount with an extra element", () =>
      refuse(
        withKey(base, "recipients", [
          [
            patronAddress.toBytes(),
            [
              ...(encodeFungibleAssetValue(fav(NCG, 1)) as unknown[]),
              0n,
            ] as never,
          ],
        ]),
      ));
    test("refuses a recipient address of the wrong length", () =>
      refuse(
        withKey(base, "recipients", [
          [new Uint8Array(19), encodeFungibleAssetValue(fav(NCG, 1))],
        ]),
      ));
    test("refuses a memo longer than 80 code units", () =>
      refuse(withKey(base, "memo", "a".repeat(81))));
    test("refuses a null memo", () => refuse(withKey(base, "memo", null)));
    test("refuses a sender of the wrong length", () =>
      refuse(withKey(base, "sender", new Uint8Array(21))));
  });
});
