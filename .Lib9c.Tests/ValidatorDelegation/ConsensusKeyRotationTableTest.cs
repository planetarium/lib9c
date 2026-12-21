#nullable enable
namespace Lib9c.Tests.ValidatorDelegation
{
    using System;
    using System.IO;
    using System.Linq;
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
        /// <remarks>The mainnet values are not decided yet, so the table is empty.</remarks>
        private static readonly string[] PinnedTable =
        {
        };

        /// <summary>
        /// The values of the internal network's rotation (rehearsal on 2026-12-21): the new
        /// consensus public keys and the reward recipients of OdinInternal and
        /// HeimdallInternal.  A mainnet artifact with any of them would rotate the mainnet
        /// validators to keys that only the internal network uses.
        /// </summary>
        private static readonly string[] InternalNetworkValues =
        {
            "023eb4780cdccf384b0cb9058a565ee6145ef0373a80e9a07022046b1e102b9fdd",
            "02d326843ce8b0ae87e4cdc1f31cfb9361f33c763ae1e9e6c30bb27e57e6970c97",
            "0xA1871534a951fA8E2Ee540f175DC7F154d77E59e",
            "0x39d493363CB6eD88f96235Feb699Edf76020F749",
        };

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
        public void DefaultTable_HasNoInternalNetworkValue()
        {
            var lines = RotationTableDump.Describe(ConsensusKeyRotation.DefaultTable);
            foreach (var value in InternalNetworkValues)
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

            var dumped = RotationTableDump.Dump(lib9c);

            Assert.Equal(RotationTableDump.Describe(ConsensusKeyRotation.DefaultTable), dumped);
            _output.WriteLine(RotationTableDump.Report(lib9c, dumped));
        }

        /// <summary>
        /// Dumps the table of the artifact named by the <c>LIB9C_ROTATION_TABLE_ARTIFACT</c>
        /// environment variable (a plugin zip, a directory or a <c>Lib9c.dll</c>) to the file
        /// named by <c>LIB9C_ROTATION_TABLE_OUT</c> (or <c>&lt;artifact&gt;.rotation-table.txt</c>).
        /// Does nothing without the variable.  See <c>.Lib9c.Tests/Tools/dump-rotation-table.sh</c>.
        /// </summary>
        [Fact]
        public void DumpArtifactFromEnvironment()
        {
            var artifact = Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_ARTIFACT");
            if (string.IsNullOrEmpty(artifact))
            {
                return;
            }

            var report = RotationTableDump.Report(artifact, RotationTableDump.Dump(artifact));
            var output = Environment.GetEnvironmentVariable("LIB9C_ROTATION_TABLE_OUT");
            File.WriteAllText(
                string.IsNullOrEmpty(output) ? artifact + ".rotation-table.txt" : output,
                report);
            _output.WriteLine(report);
        }
    }
}
