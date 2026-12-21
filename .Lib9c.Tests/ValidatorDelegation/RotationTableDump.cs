#nullable enable
namespace Lib9c.Tests.ValidatorDelegation
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.Loader;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Reads the validator consensus key rotation table out of a built artifact (a plugin zip,
    /// a directory, or a <c>Lib9c.dll</c>) so that a person can compare it with the intended
    /// table before releasing the artifact.
    /// <para>
    /// The artifact's <c>Lib9c.dll</c> is loaded into an isolated, collectible
    /// <see cref="AssemblyLoadContext"/> together with the assemblies next to it, and the table
    /// is read by reflection, so it also works for artifacts built from older versions of the
    /// table (e.g. without the explicit operator field).
    /// </para>
    /// </summary>
    public static class RotationTableDump
    {
        /// <summary>
        /// The values of the internal network's rotation (rehearsal on 2026-12-21): the new
        /// consensus public keys and the reward recipients of OdinInternal and
        /// HeimdallInternal.  A mainnet artifact with any of them would rotate the mainnet
        /// validators to keys that only the internal network uses.
        /// </summary>
        public static readonly IReadOnlyList<string> InternalNetworkValues = new[]
        {
            "023eb4780cdccf384b0cb9058a565ee6145ef0373a80e9a07022046b1e102b9fdd",
            "02d326843ce8b0ae87e4cdc1f31cfb9361f33c763ae1e9e6c30bb27e57e6970c97",
            "0xA1871534a951fA8E2Ee540f175DC7F154d77E59e",
            "0x39d493363CB6eD88f96235Feb699Edf76020F749",
        };

        /// <summary>
        /// The values of the mainnet rotation (2026-12-22): the new consensus public keys and
        /// the reward recipients of Odin and Heimdall, and the new patch operator.  An internal
        /// network artifact with any of them would carry the mainnet table: built from the
        /// wrong branch, it would read the internal network's state with the mainnet's
        /// addresses.  (The old keys and the validator operators are shared by both networks,
        /// so they are not listed.)
        /// </summary>
        public static readonly IReadOnlyList<string> MainnetValues = new[]
        {
            "020742b8dcaf67ebd14ce65540c9977d02fe7a93619d603256f60a88a891314f16",
            "0322376c56653c2b5fbd65c77ae3e204fac0518ad7daebfc4c1e9e3c6757e19f33",
            "0x6A4Ce881CCBE8DC00d292fDfB489fc5bFCc44Cb8",
            "0x0AeFf2a54aB390f86397F132f9Ce4e3639e94897",
            "0x49Fb820E1BABF27216e83DfC9fF476266Dec77CB",
        };

        private const string TableTypeName = "Nekoyume.ValidatorDelegation.ConsensusKeyRotation";

        private const string OperatorTableTypeName = "Nekoyume.Action.PatchOperatorRotation";

        /// <summary>
        /// Judges a dumped table: its fingerprint must be <paramref name="expectedFingerprint"/>
        /// (if given), and it must not have a value of the internal network (unless
        /// <paramref name="allowInternal"/>).  With <paramref name="allowInternal"/> (an
        /// internal artifact) it must not have a value of the mainnet
        /// (<see cref="MainnetValues"/>) instead.
        /// </summary>
        /// <param name="lines">The entries from <see cref="Dump"/>.</param>
        /// <param name="expectedFingerprint">The expected <see cref="Fingerprint"/>, or
        /// <see langword="null"/> not to check it.</param>
        /// <param name="allowInternal">Whether the internal network's values are allowed
        /// (when checking an internal artifact).</param>
        /// <returns>The problems; empty if the table passes.</returns>
        public static IReadOnlyList<string> Verify(
            IReadOnlyList<string> lines, string? expectedFingerprint, bool allowInternal)
            => Verify(lines, expectedFingerprint, allowInternal, hasOperatorTable: true);

        /// <inheritdoc cref="Verify(IReadOnlyList{string}, string?, bool)"/>
        /// <param name="lines">The entries from <see cref="Dump(string)"/>.</param>
        /// <param name="expectedFingerprint">The expected fingerprint, or
        /// <see langword="null"/>.</param>
        /// <param name="allowInternal">Whether the internal network's values, and an artifact
        /// built before the patch operator rotation table, are allowed.</param>
        /// <param name="hasOperatorTable">Whether the artifact has the patch operator rotation
        /// table.  A mainnet artifact without it would keep the leaked operator.</param>
        public static IReadOnlyList<string> Verify(
            IReadOnlyList<string> lines,
            string? expectedFingerprint,
            bool allowInternal,
            bool hasOperatorTable)
        {
            var problems = new List<string>();
            if (!hasOperatorTable && !allowInternal)
            {
                problems.Add("the patch operator rotation table is absent (an older build)");
            }

            var fingerprint = Fingerprint(lines);
            if (!string.IsNullOrEmpty(expectedFingerprint)
                && !string.Equals(
                    fingerprint, expectedFingerprint.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(
                    $"table fingerprint {fingerprint} is not the expected {expectedFingerprint}");
            }

            if (!allowInternal)
            {
                // Every chain of the consensus key table must rotate its patch operator once in
                // this hard fork: exactly one patch-operator line per consensus operator, and
                // none for another chain.
                var operators = lines
                    .Where(line => line.StartsWith("operator=", StringComparison.Ordinal))
                    .Select(line => Field(line, "operator"))
                    .Distinct()
                    .ToList();
                var chains = lines
                    .Where(line => line.StartsWith("patch-operator ", StringComparison.Ordinal))
                    .Select(line => Field(line, "chain"))
                    .ToList();
                foreach (var op in operators)
                {
                    var count = chains.Count(c => c == op);
                    if (count != 1)
                    {
                        problems.Add(
                            $"the chain of {op} has {count} patch-operator entries, not 1");
                    }
                }

                foreach (var chain in chains.Distinct().Where(c => !operators.Contains(c)))
                {
                    problems.Add(
                        $"a patch-operator entry for {chain} has no consensus key rotation");
                }

                foreach (var value in InternalNetworkValues)
                {
                    if (lines.Any(line => line.Contains(value, StringComparison.OrdinalIgnoreCase)))
                    {
                        problems.Add($"internal network value found: {value}");
                    }
                }
            }
            else
            {
                // An internal (or older) artifact must not carry the mainnet table.
                foreach (var value in MainnetValues)
                {
                    if (lines.Any(line => line.Contains(value, StringComparison.OrdinalIgnoreCase)))
                    {
                        problems.Add($"mainnet value found in an internal artifact: {value}");
                    }
                }
            }

            return problems;
        }

        /// <summary>
        /// Reads the table of the artifact at <paramref name="path"/>.
        /// </summary>
        /// <param name="path">A plugin zip, a directory that has <c>Lib9c.dll</c>, or the path
        /// of a <c>Lib9c.dll</c>.</param>
        /// <returns>The entries in the canonical form of <see cref="Describe"/>.</returns>
        public static IReadOnlyList<string> Dump(string path) => Dump(path, out _);

        /// <summary>
        /// Reads the tables of the artifact at <paramref name="path"/>: the consensus key
        /// rotation entries (<see cref="Describe"/>), then the patch operator rotation entries
        /// (<see cref="DescribeOperators"/>).
        /// </summary>
        /// <param name="path">A plugin zip, a directory that has <c>Lib9c.dll</c>, or the path
        /// of a <c>Lib9c.dll</c>.</param>
        /// <param name="hasOperatorTable">Whether the artifact has the patch operator rotation
        /// table at all (artifacts built before it do not).</param>
        /// <returns>The entry lines.</returns>
        public static IReadOnlyList<string> Dump(string path, out bool hasOperatorTable)
        {
            string? extracted = null;
            try
            {
                string directory;
                if (Directory.Exists(path))
                {
                    directory = path;
                }
                else if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    extracted = Path.Combine(
                        Path.GetTempPath(), "rotation-table-" + Guid.NewGuid().ToString("N"));
                    ZipFile.ExtractToDirectory(path, extracted);
                    directory = extracted;
                }
                else
                {
                    directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                }

                var lib9c = Path.Combine(directory, "Lib9c.dll");
                if (!File.Exists(lib9c))
                {
                    throw new FileNotFoundException("Lib9c.dll is not in the artifact.", lib9c);
                }

                return DumpIsolated(directory, lib9c, out hasOperatorTable);
            }
            finally
            {
                if (extracted is not null && Directory.Exists(extracted))
                {
                    Directory.Delete(extracted, recursive: true);
                }
            }
        }

        /// <summary>
        /// Formats rotation entries (of any version of <c>ConsensusKeyRotation.Entry</c>) in a
        /// canonical form, one line per entry in table order.
        /// </summary>
        /// <param name="entries">The entries.</param>
        /// <returns>The lines.</returns>
        public static IReadOnlyList<string> Describe(IEnumerable entries)
        {
            var lines = new List<string>();
            foreach (var entry in entries)
            {
                var type = entry!.GetType();
                object Get(string name) => type.GetProperty(name)?.GetValue(entry)
                    ?? throw new InvalidOperationException($"The entry has no {name}.");

                lines.Add(
                    $"operator={Get("Operator")} " +
                    $"old={PublicKeyHex(Get("OldPublicKey"))} " +
                    $"new={PublicKeyHex(Get("NewPublicKey"))} " +
                    $"recipient={Get("RewardRecipient")} " +
                    $"activation={Get("ActivationHeight")}");
            }

            return lines;
        }

        /// <summary>
        /// Formats patch operator rotation entries in a canonical form, one line per entry in
        /// table order, prefixed with <c>patch-operator</c>.
        /// </summary>
        /// <param name="entries">The entries.</param>
        /// <returns>The lines.</returns>
        public static IReadOnlyList<string> DescribeOperators(IEnumerable entries)
        {
            var lines = new List<string>();
            foreach (var entry in entries)
            {
                var type = entry!.GetType();
                object Get(string name) => type.GetProperty(name)?.GetValue(entry)
                    ?? throw new InvalidOperationException($"The entry has no {name}.");

                lines.Add(
                    $"patch-operator chain={Get("ChainValidator")} " +
                    $"old={Get("OldOperator")} " +
                    $"new={Get("NewOperator")} " +
                    $"admin={Get("AdminAddress")} " +
                    $"admin-valid-until={Get("AdminValidUntil")} " +
                    $"activation={Get("ActivationHeight")}");
            }

            return lines;
        }

        /// <summary>
        /// The SHA-256 of the lines joined by <c>\n</c>, in lowercase hex.  Two artifacts with
        /// the same fingerprint have the same table.
        /// </summary>
        /// <param name="lines">The lines from <see cref="Describe"/>.</param>
        /// <returns>The fingerprint.</returns>
        public static string Fingerprint(IReadOnlyList<string> lines)
        {
            using var sha256 = SHA256.Create();
            var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
            return string.Concat(hash.Select(b => b.ToString("x2")));
        }

        /// <summary>
        /// The SHA-256 of a file, in lowercase hex.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The hash.</returns>
        public static string FileSha256(string path)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(path);
            return string.Concat(sha256.ComputeHash(stream).Select(b => b.ToString("x2")));
        }

        /// <summary>
        /// Formats a report for a person: the artifact, its hash, the number of entries, the
        /// fingerprint and the entries.
        /// </summary>
        /// <param name="path">The artifact.</param>
        /// <param name="lines">The entries from <see cref="Dump(string)"/>.</param>
        /// <param name="hasOperatorTable">Whether the artifact has the patch operator rotation
        /// table.</param>
        /// <returns>The report.</returns>
        public static string Report(
            string path, IReadOnlyList<string> lines, bool hasOperatorTable = true)
        {
            var builder = new StringBuilder();
            builder.AppendLine($"artifact: {Path.GetFullPath(path)}");
            if (File.Exists(path))
            {
                builder.AppendLine($"artifact sha256: {FileSha256(path)}");
            }

            builder.AppendLine($"entries: {lines.Count}");
            if (!hasOperatorTable)
            {
                builder.AppendLine("patch-operator table: absent (built before it)");
            }

            builder.AppendLine($"table fingerprint: {Fingerprint(lines)}");
            foreach (var line in lines)
            {
                builder.AppendLine(line);
            }

            return builder.ToString();
        }

        private static IReadOnlyList<string> DumpIsolated(
            string directory, string lib9c, out bool hasOperatorTable)
        {
            var context = new DirectoryLoadContext(directory);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(lib9c));
                var lines = Describe(ReadEntries(assembly.GetType(TableTypeName, throwOnError: true)!))
                    .ToList();
                var operatorType = assembly.GetType(OperatorTableTypeName, throwOnError: false);
                hasOperatorTable = operatorType is not null;
                if (operatorType is not null)
                {
                    lines.AddRange(DescribeOperators(ReadEntries(operatorType)));
                }

                return lines;
            }
            finally
            {
                context.Unload();
            }
        }

        private static string Field(string line, string name)
            => line.Split(' ')
                .Select(token => token.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0] == name)
                .Select(pair => pair[1])
                .FirstOrDefault() ?? string.Empty;

        private static IEnumerable ReadEntries(Type type)
        {
            var property = type.GetProperty("Entries", BindingFlags.Public | BindingFlags.Static)
                ?? throw new InvalidOperationException($"{type} has no Entries.");
            return (IEnumerable)property.GetValue(null)!;
        }

        private static string PublicKeyHex(object publicKey)
        {
            var toHex = publicKey.GetType().GetMethod("ToHex", new[] { typeof(bool) })
                ?? throw new InvalidOperationException("The public key has no ToHex(bool).");
            return (string)toHex.Invoke(publicKey, new object[] { true })!;
        }

        private sealed class DirectoryLoadContext : AssemblyLoadContext
        {
            private readonly string _directory;

            public DirectoryLoadContext(string directory)
                : base("rotation-table-dump", isCollectible: true)
            {
                _directory = directory;
            }

            protected override Assembly? Load(AssemblyName assemblyName)
            {
                // The artifact's own assemblies first, so that its Lib9c reads its own table;
                // the rest (framework) from the default context.
                var candidate = Path.Combine(_directory, assemblyName.Name + ".dll");
                return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
            }
        }
    }
}
