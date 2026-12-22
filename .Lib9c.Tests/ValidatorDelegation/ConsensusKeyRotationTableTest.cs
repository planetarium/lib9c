#nullable enable
namespace Lib9c.Tests.ValidatorDelegation
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Nekoyume.Action;
    using Nekoyume.ValidatorDelegation;
    using Xunit;
    using Xunit.Abstractions;

    /// <summary>
    /// Guards the built-in validator consensus key rotation table of this branch.
    /// <para>
    /// The table is network specific: the internal network and the mainnet share the old
    /// public keys, so an artifact with the wrong table rotates the wrong keys.  The table of
    /// this branch is pinned here, and the values of the internal network must never be in it.
    /// </para>
    /// </summary>
    public class ConsensusKeyRotationTableTest
    {
        /// <summary>
        /// The pinned table of this branch, in the form of <see cref="RotationTableDump.Describe"/>.
        /// Change it only together with <c>ConsensusKeyRotation.DefaultEntries</c>, after
        /// checking every value against the key ceremony record.
        /// </summary>
        /// <remarks>The mainnet table (2026-12 rotation).</remarks>
        private static readonly string[] PinnedTable =
        {
            "operator=0x8E1b572db70aB80bb02783A0D2c594A0edE6db28 old=03a0f95711564d10c60ba1889d068c26cb8e5fcd5211d5aeb8810e133d629aa306 new=020742b8dcaf67ebd14ce65540c9977d02fe7a93619d603256f60a88a891314f16 recipient=0x6A4Ce881CCBE8DC00d292fDfB489fc5bFCc44Cb8 activation=20725287",
            "operator=0x088d96AF8e90b8B2040AeF7B3BF7d375C9E421f7 old=03e3121bba80e0e9599c75d59c911bb3f9dfe90d3fe7193db1085a0b0d95d0ed7e new=0322376c56653c2b5fbd65c77ae3e204fac0518ad7daebfc4c1e9e3c6757e19f33 recipient=0x0AeFf2a54aB390f86397F132f9Ce4e3639e94897 activation=12215110",
        };

        /// <summary>
        /// The pinned patch operator rotation table of this branch, in the form of
        /// <see cref="RotationTableDump.DescribeOperators"/>.  Change it only together with
        /// <c>PatchOperatorRotation.DefaultEntries</c>.
        /// </summary>
        /// <remarks>The mainnet table (2026-12 rotation).</remarks>
        private static readonly string[] PinnedOperatorTable =
        {
            "patch-operator chain=0x8E1b572db70aB80bb02783A0D2c594A0edE6db28 old=0x3fe3106a3547488e157AED606587580e80375295 new=0x49Fb820E1BABF27216e83DfC9fF476266Dec77CB admin=0xa1ef9701F151244F9aA7131639990c4664d2aEeF admin-valid-until=20000000 activation=20725287",
            "patch-operator chain=0x088d96AF8e90b8B2040AeF7B3BF7d375C9E421f7 old=0x3fe3106a3547488e157AED606587580e80375295 new=0x49Fb820E1BABF27216e83DfC9fF476266Dec77CB admin=0xb370948765159F6064f2E8EfC0eB1933CD6f2922 admin-valid-until=20000000 activation=12215110",
        };

        /// <summary>
        /// The validator operator of Odin (mainnet and internal network alike).
        /// </summary>
        private static readonly Libplanet.Crypto.Address OdinValidator =
            new Libplanet.Crypto.Address("0x8E1b572db70aB80bb02783A0D2c594A0edE6db28");

        /// <summary>
        /// The validator operator of Heimdall (mainnet and internal network alike).
        /// </summary>
        private static readonly Libplanet.Crypto.Address HeimdallValidator =
            new Libplanet.Crypto.Address("0x088d96AF8e90b8B2040AeF7B3BF7d375C9E421f7");

        private readonly ITestOutputHelper _output;

        public ConsensusKeyRotationTableTest(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void DefaultTable_MatchesPinnedTable()
        {
            Assert.Equal(PinnedTable, RotationTableDump.Describe(ConsensusKeyRotation.DefaultTable));
        }

        [Fact]
        public void DefaultOperatorTable_MatchesPinnedTable()
        {
            Assert.Equal(
                PinnedOperatorTable,
                RotationTableDump.DescribeOperators(PatchOperatorRotation.DefaultTable));
            Assert.Equal(
                RotationTableDump.Fingerprint(PinnedTable.Concat(PinnedOperatorTable).ToList()),
                RotationTableDump.Fingerprint(AllDefaultLines()));
        }

        [Fact]
        public void DefaultTable_HasNoInternalNetworkValue()
        {
            var lines = AllDefaultLines();
            foreach (var value in RotationTableDump.InternalNetworkValues)
            {
                Assert.DoesNotContain(
                    lines,
                    line => line.Contains(value, StringComparison.OrdinalIgnoreCase));
            }
        }

        [Fact]
        public void DefaultTable_IsConsistent()
        {
            ConsensusKeyRotation.Validate(ConsensusKeyRotation.DefaultTable.ToArray());
            PatchOperatorRotation.Validate(
                PatchOperatorRotation.DefaultTable.ToArray(),
                ConsensusKeyRotation.DefaultTable.ToArray());
            Assert.Null(PatchOperatorRotation.CheckDefaultTable());
        }

        /// <summary>
        /// When the tables are filled, every height is in its planet's range (Odin above
        /// 20,700,000; Heimdall between 12,200,000 and 20,000,000, so the two cannot be
        /// swapped), and every patch operator entry has the height of a consensus key rotation
        /// of the same chain.  Empty tables pass.
        /// </summary>
        [Fact]
        public void DefaultTable_HeightsAreInThePlanetsRanges()
        {
            var problems = HeightProblems(
                ConsensusKeyRotation.DefaultTable.Select(e => (e.Operator, e.ActivationHeight)),
                PatchOperatorRotation.DefaultTable.Select(e => (e.ChainValidator, e.ActivationHeight)));
            Assert.Empty(problems);
        }

        /// <summary>
        /// The range check itself, on made-up tables: it catches swapped planets, a past or a
        /// zero height and an operator height that differs from its chain's.
        /// </summary>
        [Fact]
        public void HeightProblems_CatchesWrongHeights()
        {
            var other = new Libplanet.Crypto.PrivateKey().Address;
            Assert.Empty(HeightProblems(
                new[] { (OdinValidator, 20_725_287L), (HeimdallValidator, 12_215_110L) },
                new[] { (OdinValidator, 20_725_287L), (HeimdallValidator, 12_215_110L) }));

            // An entry of another chain (a sample table) is not range-checked.
            Assert.Empty(HeightProblems(new[] { (other, 100L) }, new[] { (other, 100L) }));

            // Swapped planets.
            var swapped = HeightProblems(
                new[] { (OdinValidator, 12_215_110L), (HeimdallValidator, 20_725_287L) },
                Array.Empty<(Libplanet.Crypto.Address, long)>());
            Assert.Equal(2, swapped.Count);

            // Zero (an unfilled height), and a Heimdall height above its admin expiry.
            var outOfRange = HeightProblems(
                new[] { (OdinValidator, 0L), (HeimdallValidator, 20_000_000L) },
                Array.Empty<(Libplanet.Crypto.Address, long)>());
            Assert.Equal(2, outOfRange.Count);

            // The operator table's height differs from the consensus table's.
            Assert.Single(HeightProblems(
                new[] { (OdinValidator, 20_725_287L) },
                new[] { (OdinValidator, 20_725_288L) }));

            // An operator entry without a consensus entry of its chain.
            Assert.Single(HeightProblems(
                new[] { (OdinValidator, 20_725_287L) },
                new[] { (HeimdallValidator, 12_215_110L) }));
        }

        [Fact]
        public void CheckDefaultTable_ReportsWithoutThrowing()
        {
            Assert.Null(ConsensusKeyRotation.CheckDefaultTable());
            var key = new Libplanet.Crypto.PrivateKey();
            var problem = ConsensusKeyRotation.Check(new[]
            {
                new ConsensusKeyRotation.Entry(
                    new Libplanet.Crypto.PrivateKey().Address,
                    key.PublicKey,
                    new Libplanet.Crypto.PrivateKey().PublicKey,
                    new Libplanet.Crypto.PrivateKey().Address,
                    1),
            });
            Assert.Contains("first rotation", problem);

            // Called when a node builds its policy; it only logs.
            Nekoyume.Blockchain.Policy.BlockPolicySource.ReportRotationTableProblem();
        }

        [Fact]
        public void Dump_ReadsTheBuiltLib9c()
        {
            // The dump tool reads the table of the Lib9c.dll next to the tests in an isolated
            // load context; it must give the same table as the one loaded in this process.
            var lib9c = typeof(ConsensusKeyRotation).Assembly.Location;

            var dumped = RotationTableDump.Dump(lib9c, out var hasOperatorTable);

            Assert.True(hasOperatorTable);
            Assert.Equal(AllDefaultLines(), dumped);
            _output.WriteLine(RotationTableDump.Report(lib9c, dumped));
        }

        [Fact]
        public void Verify_JudgesFingerprintAndInternalValues()
        {
            var internalLine =
                "operator=0x8E1b572db70aB80bb02783A0D2c594A0edE6db28 old=03a0f95711564d10c60ba" +
                "1889d068c26cb8e5fcd5211d5aeb8810e133d629aa306 new=023eb4780cdccf384b0cb9058a5" +
                "65ee6145ef0373a80e9a07022046b1e102b9fdd recipient=0xA1871534a951fA8E2Ee540f17" +
                "5DC7F154d77E59e activation=20945185";
            var lines = new[] { internalLine };
            var fingerprint = RotationTableDump.Fingerprint(lines);

            Assert.Empty(RotationTableDump.Verify(lines, fingerprint, allowInternal: true));

            // An internal artifact must not carry a mainnet value.
            var mainnetLine =
                "operator=0x8E1b572db70aB80bb02783A0D2c594A0edE6db28 old=03a0f95711564d10c60ba" +
                "1889d068c26cb8e5fcd5211d5aeb8810e133d629aa306 new=020742b8dcaf67ebd14ce65540c" +
                "9977d02fe7a93619d603256f60a88a891314f16 recipient=0x6A4Ce881CCBE8DC00d292fDfB" +
                "489fc5bFCc44Cb8 activation=20725287";
            Assert.Equal(
                2,
                RotationTableDump.Verify(new[] { internalLine, mainnetLine }, null, true).Count);
            var mainnetOperatorLine =
                "patch-operator chain=0x8E1b572db70aB80bb02783A0D2c594A0edE6db28 " +
                "old=0x3fe3106a3547488e157AED606587580e80375295 " +
                "new=0x49fb820e1babf27216e83dfc9ff476266dec77cb admin=0x4 " +
                "admin-valid-until=20000000 activation=20725287";
            Assert.Single(RotationTableDump.Verify(new[] { mainnetOperatorLine }, null, true));

            // And the mainnet judgment accepts the mainnet values.
            Assert.DoesNotContain(
                RotationTableDump.Verify(new[] { mainnetLine, mainnetOperatorLine }, null, false),
                problem => problem.Contains("mainnet", StringComparison.Ordinal));
            // Two internal values, and no patch-operator entry for the chain.
            Assert.Equal(3, RotationTableDump.Verify(lines, fingerprint, false).Count);
            Assert.Single(RotationTableDump.Verify(lines, new string('0', 64), true));
            Assert.Empty(RotationTableDump.Verify(Array.Empty<string>(), null, false));

            // Operator lines are judged too.
            var operatorLines = RotationTableDump.DescribeOperators(new[]
            {
                new PatchOperatorRotation.Entry(
                    new Libplanet.Crypto.PrivateKey().Address,
                    PatchTableSheet.Operator,
                    new Libplanet.Crypto.Address("0x39d493363CB6eD88f96235Feb699Edf76020F749"),
                    new Libplanet.Crypto.PrivateKey().Address,
                    20_000_000L,
                    1),
            });
            // An internal value, and a chain without a consensus key rotation.
            Assert.Equal(2, RotationTableDump.Verify(operatorLines, null, false).Count);

            // Exactly one patch-operator entry per chain of the consensus key table.
            var operatorAddress = "0x8E1b572db70aB80bb02783A0D2c594A0edE6db28";
            var consensusLine =
                $"operator={operatorAddress} old=03aa new=02bb recipient=0x1 activation=10";
            var patchLine =
                $"patch-operator chain={operatorAddress} old=0x2 new=0x3 admin=0x4 " +
                "admin-valid-until=20000000 activation=10";
            var otherPatchLine =
                "patch-operator chain=0x5 old=0x2 new=0x3 admin=0x4 " +
                "admin-valid-until=20000000 activation=10";
            Assert.Empty(RotationTableDump.Verify(new[] { consensusLine, patchLine }, null, false));
            Assert.Single(RotationTableDump.Verify(new[] { consensusLine }, null, false));
            Assert.Single(RotationTableDump.Verify(
                new[] { consensusLine, patchLine, patchLine }, null, false));
            Assert.Single(RotationTableDump.Verify(
                new[] { consensusLine, patchLine, otherPatchLine }, null, false));
            Assert.Empty(RotationTableDump.Verify(new[] { consensusLine }, null, true));

            // An older artifact without the operator table fails unless allowed.
            Assert.Single(RotationTableDump.Verify(Array.Empty<string>(), null, false, false));
            Assert.Empty(RotationTableDump.Verify(Array.Empty<string>(), null, true, false));
        }

        /// <summary>
        /// Dumps the table of the artifact named by the <c>LIB9C_ROTATION_TABLE_ARTIFACT</c>
        /// environment variable (a plugin zip, a directory or a <c>Lib9c.dll</c>) to the file
        /// named by <c>LIB9C_ROTATION_TABLE_OUT</c> (or <c>&lt;artifact&gt;.rotation-table.txt</c>).
        /// With <c>LIB9C_ROTATION_TABLE_VERIFY=1</c> it also judges the table
        /// (<see cref="RotationTableDump.Verify"/>, expected fingerprint in
        /// <c>LIB9C_ROTATION_TABLE_EXPECT</c>, internal values allowed with
        /// <c>LIB9C_ROTATION_TABLE_ALLOW_INTERNAL=1</c>) and fails if it does not pass.
        /// Does nothing without the artifact variable.  See
        /// <c>.Lib9c.Tests/Tools/dump-rotation-table.sh</c>.
        /// </summary>
        [Fact]
        public void DumpArtifactFromEnvironment()
        {
            var artifact = Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_ARTIFACT");
            if (string.IsNullOrEmpty(artifact))
            {
                return;
            }

            var lines = RotationTableDump.Dump(artifact, out var hasOperatorTable);
            var report = RotationTableDump.Report(artifact, lines, hasOperatorTable);
            var verify = Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_VERIFY") == "1";
            IReadOnlyList<string> problems = Array.Empty<string>();
            if (verify)
            {
                problems = RotationTableDump.Verify(
                    lines,
                    Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_EXPECT"),
                    Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_ALLOW_INTERNAL") == "1",
                    hasOperatorTable);
                report += problems.Count == 0
                    ? "verdict: PASS\n"
                    : "verdict: FAIL\n" + string.Concat(problems.Select(p => $"  - {p}\n"));
            }

            var output = Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_OUT");
            File.WriteAllText(
                string.IsNullOrEmpty(output) ? artifact + ".rotation-table.txt" : output,
                report);
            _output.WriteLine(report);
            Assert.Empty(problems);
        }

        private static List<string> HeightProblems(
            IEnumerable<(Libplanet.Crypto.Address Chain, long Height)> consensus,
            IEnumerable<(Libplanet.Crypto.Address Chain, long Height)> patch)
        {
            var problems = new List<string>();
            var consensusList = consensus.ToList();
            var patchList = patch.ToList();
            foreach (var (chain, height) in consensusList.Concat(patchList))
            {
                if (chain.Equals(OdinValidator) && height <= 20_700_000L)
                {
                    problems.Add($"Odin height {height} is not above 20,700,000");
                }

                if (chain.Equals(HeimdallValidator)
                    && (height <= 12_200_000L || height >= 20_000_000L))
                {
                    problems.Add(
                        $"Heimdall height {height} is not between 12,200,000 and 20,000,000");
                }
            }

            foreach (var (chain, height) in patchList)
            {
                if (!consensusList.Contains((chain, height)))
                {
                    problems.Add(
                        $"patch operator entry of {chain} at {height} has no consensus key "
                        + "rotation of the same chain at that height");
                }
            }

            return problems;
        }

        private static List<string> AllDefaultLines()
            => RotationTableDump.Describe(ConsensusKeyRotation.DefaultTable)
                .Concat(RotationTableDump.DescribeOperators(PatchOperatorRotation.DefaultTable))
                .ToList();
    }
}
