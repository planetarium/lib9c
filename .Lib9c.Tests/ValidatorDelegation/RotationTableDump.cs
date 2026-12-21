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
        private const string TableTypeName = "Nekoyume.ValidatorDelegation.ConsensusKeyRotation";

        /// <summary>
        /// Reads the table of the artifact at <paramref name="path"/>.
        /// </summary>
        /// <param name="path">A plugin zip, a directory that has <c>Lib9c.dll</c>, or the path
        /// of a <c>Lib9c.dll</c>.</param>
        /// <returns>The entries in the canonical form of <see cref="Describe"/>.</returns>
        public static IReadOnlyList<string> Dump(string path)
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

                return DumpIsolated(directory, lib9c);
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
        /// <param name="lines">The entries from <see cref="Dump"/>.</param>
        /// <returns>The report.</returns>
        public static string Report(string path, IReadOnlyList<string> lines)
        {
            var builder = new StringBuilder();
            builder.AppendLine($"artifact: {Path.GetFullPath(path)}");
            if (File.Exists(path))
            {
                builder.AppendLine($"artifact sha256: {FileSha256(path)}");
            }

            builder.AppendLine($"entries: {lines.Count}");
            builder.AppendLine($"table fingerprint: {Fingerprint(lines)}");
            foreach (var line in lines)
            {
                builder.AppendLine(line);
            }

            return builder.ToString();
        }

        private static IReadOnlyList<string> DumpIsolated(string directory, string lib9c)
        {
            var context = new DirectoryLoadContext(directory);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(lib9c));
                var type = assembly.GetType(TableTypeName, throwOnError: true)!;
                var property = type.GetProperty(
                    "Entries", BindingFlags.Public | BindingFlags.Static)
                    ?? throw new InvalidOperationException("The table has no Entries.");
                var entries = (IEnumerable)property.GetValue(null)!;
                return Describe(entries);
            }
            finally
            {
                context.Unload();
            }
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
