import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    cache: false,
    // The C# cross-checks (`dotnet run ... action analyze`) take several
    // seconds each, more on a loaded machine.
    testTimeout: 300_000,
  },
});
