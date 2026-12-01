export {
  rawAction,
  roundTrip,
  expectRefused,
  bytes,
} from "./decode_helpers.js";

export const guidA = Uint8Array.from([
  0x6b, 0x2b, 0x67, 0x0b, 0x0c, 0x1d, 0x4c, 0x49, 0x8a, 0x6e, 0x3c, 0x22, 0x1d,
  0x5e, 0x4f, 0x01,
]);

/** Non-canonical or out-of-range int Text values lib9c `int` fields refuse. */
export const badIntTexts: readonly string[] = [
  " 1",
  "1 ",
  "01",
  "+1",
  "-0",
  "1.0",
  "0x1",
  "",
  "2147483648",
  "-2147483649",
];
