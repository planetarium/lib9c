import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { execa } from "execa";
import { expect, test } from "vitest";
import type { PolymorphicAction } from "../../src/index.js";

type ActionFn = () => PolymorphicAction;

/**
 * Each case runs `dotnet run ... action analyze`, which takes several seconds,
 * more on a loaded machine. Only these C# cross-checks get the long timeout.
 */
const CSHARP_CHECK_TIMEOUT_MS = 300_000;

export function runTests(
  name: string,
  cases: (PolymorphicAction | ActionFn)[],
) {
  for (let i = 0; i < cases.length; i++) {
    test(`${name} ${i}`, { timeout: CSHARP_CHECK_TIMEOUT_MS }, async () => {
      const action =
        typeof cases[i] === "function"
          ? (cases[i] as ActionFn)()
          : (cases[i] as PolymorphicAction);
      const bytes = action.serialize();

      // Passed as a file, not stdin: `action analyze -` decodes stdin with a
      // single read, which a large action (over ~8 KiB) can outrun.
      const tempdir = await mkdtemp(join(tmpdir(), "lib9c.js-testdump-"));
      const dumpPath = join(tempdir, "action");
      await writeFile(dumpPath, bytes);

      const args = [
        "run",
        "--no-build",
        "--project",
        join(
          __dirname,
          "..",
          "..",
          "..",
          "..",
          "..",
          "..",
          ".Lib9c.Tools",
          "Lib9c.Tools.csproj",
        ),
        "--",
        "action",
        "analyze",
        dumpPath,
      ];
      try {
        const { exitCode } = await execa("dotnet", args);
        expect(exitCode).eq(0);
        // Kept only on failure, so the case can be re-run by hand.
        await rm(tempdir, { recursive: true, force: true });
      } catch (error: unknown) {
        const e = error as {
          message: string;
        };
        if (/Failed to initiate an action with the file/g.test(e.message)) {
          expect.fail(
            `The test case is failed to instantiate your commit.
You can debug by running the Lib9c.Tools project with following arguments:
'action analyze ${dumpPath}'`,
          );
        } else {
          expect.fail(`Unknown error occurred: ${e.message}`);
        }
      }
    });
  }
}
