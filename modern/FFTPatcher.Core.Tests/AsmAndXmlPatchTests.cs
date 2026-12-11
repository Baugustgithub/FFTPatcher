using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ASMEncoding;
using FFTorgASM;
using PatcherLib.Datatypes;
using PatcherLib.Iso;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace FFTPatcher.Core.Tests
{
    public class AsmAndXmlPatchTests
    {
        [Fact]
        public void Nop_EncodesToFourZeroBytes()
        {
            using (WorkingDirectoryAtTestOutput())
            {
                var encoder = new ASMEncodingUtility(ASMEncodingMode.PSP);
                ASMEncoderResult encoded = encoder.EncodeASM("nop", 0x08800000, true);
                Assert.True(string.IsNullOrEmpty(encoded.ErrorText), encoded.ErrorText);
                Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x00 }, encoded.EncodedBytes);
            }
        }

        [Fact]
        public void XmlLocation_ReadsBytePatch()
        {
            const string xml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Patches>" +
                "  <Patch name=\"Byte write\">" +
                "    <Description>unit</Description>" +
                "    <Location file=\"PSP_GAME_SYSDIR_BOOT_BIN\" offset=\"20\">" +
                "      0A0B0C0D" +
                "    </Location>" +
                "  </Patch>" +
                "</Patches>";

            using (WorkingDirectoryAtTestOutput())
            {
                var encoder = new ASMEncodingUtility(ASMEncodingMode.PSP);
                IList<AsmPatch> patches;
                TryGetPatchesResult result = PatchXmlReader.TryGetPatches(xml, "unit.xml", encoder, out patches);

                Assert.True(result.IsSuccess, result.ErrorText);
                Assert.Single(patches);
                Assert.Equal("Byte write", patches[0].Name);
                PatchedByteArray bytes = patches[0][0];
                Assert.Equal((int)PspIso.Sectors.PSP_GAME_SYSDIR_BOOT_BIN, bytes.Sector);
                Assert.Equal(0x20, bytes.Offset);
                Assert.Equal(new byte[] { 0x0A, 0x0B, 0x0C, 0x0D }, bytes.GetBytes());
            }
        }

        [Fact]
        public void ExampleXml_SlowdownFix_IsThreeBootBinBytes()
        {
            string path = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "..",
                "FFTorgASM", "XmlPatches", "PSP", "Example.xml"));
            string xml = File.ReadAllText(path);

            using (WorkingDirectoryAtTestOutput())
            {
                var encoder = new ASMEncodingUtility(ASMEncodingMode.PSP);
                IList<AsmPatch> patches;
                TryGetPatchesResult result = PatchXmlReader.TryGetPatches(xml, path, encoder, out patches);

                Assert.True(result.IsSuccess, result.ErrorText);
                AsmPatch slowdown = patches.Single(p => p.Name == "Slowdown fix");
                Assert.Equal(3, slowdown.Count);
                Assert.All(slowdown, patch =>
                {
                    Assert.Equal((int)PspIso.Sectors.PSP_GAME_SYSDIR_BOOT_BIN, patch.Sector);
                    Assert.Single(patch.GetBytes());
                });
                Assert.Equal(0x02, slowdown[0].GetBytes()[0]);
                Assert.Equal(0x03, slowdown[1].GetBytes()[0]);
                Assert.Equal(0x02, slowdown[2].GetBytes()[0]);
            }
        }

        private static IDisposable WorkingDirectoryAtTestOutput()
        {
            return new DirectoryScope(AppContext.BaseDirectory);
        }

        private sealed class DirectoryScope : IDisposable
        {
            private readonly string previous;

            public DirectoryScope(string directory)
            {
                previous = Directory.GetCurrentDirectory();
                Directory.SetCurrentDirectory(directory);
            }

            public void Dispose()
            {
                Directory.SetCurrentDirectory(previous);
            }
        }
    }
}
