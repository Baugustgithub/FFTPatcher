using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PatcherLib;
using PatcherLib.Datatypes;
using PatcherLib.Iso;
using PatcherLib.TextUtilities;
using PatcherLib.Utilities;
using Xunit;

namespace FFTPatcher.Core.Tests
{
    public class CoreFormatTests
    {
        [Fact]
        public void ThreeByteLiteral_RoundTripsHighByte()
        {
            GenericCharMap map = TextUtilities.PSPMap;
            byte[] encoded = map.StringToByteArray("{0xF01234}", 0xFE);

            Assert.Equal(new byte[] { 0xF0, 0x12, 0x34, 0xFE }, encoded);

            IList<string> decoded = TextUtilities.ProcessList(encoded, Terminators(), map);
            Assert.Equal(new[] { "{0xF01234}" }, decoded);
        }

        [Fact]
        public void TruncatedTwoByteSequence_DoesNotThrow()
        {
            IList<string> decoded = TextUtilities.ProcessList(new byte[] { 0xD0 }, Terminators(), TextUtilities.PSPMap);
            Assert.Single(decoded);
        }

        [Fact]
        public void EmptyTextBlock_DecodesToNoEntries()
        {
            IList<string> decoded = TextUtilities.ProcessList(new byte[0], Terminators(), TextUtilities.PSPMap);
            Assert.Empty(decoded);
        }

        [Fact]
        public void TruncatedCompressionPointer_DoesNotThrow()
        {
            byte[] truncated = new byte[] { 0xF0, 0x11 };
            IList<byte> decoded = TextUtilities.Decompress(truncated, truncated, 0);
            Assert.Equal(truncated, decoded);
        }

        [Fact]
        public void TextCompression_RoundTripsRepeatedSection()
        {
            GenericCharMap map = TextUtilities.PSPMap;
            var sections = new List<IList<string>>
            {
                new List<string> { new string('A', 48), "Hello" }
            };
            var allowed = new List<bool> { true };
            var dteAllowed = new List<bool> { false };

            TextUtilities.CompressionResult compressed = TextUtilities.Compress(
                sections, 0xFE, map, map, allowed, dteAllowed);

            Assert.NotEmpty(compressed.Bytes);
            Assert.True(compressed.Bytes.Count < map.StringsToByteArray(sections[0], 0xFE).Length);

            IList<byte> restored = TextUtilities.Decompress(compressed.Bytes, compressed.Bytes, 0);
            IList<string> text = TextUtilities.ProcessList(restored, Terminators(), map);
            Assert.Equal(sections[0], text);
        }

        [Fact]
        public void Gzip_RoundTripsBytes()
        {
            byte[] original = Encoding.ASCII.GetBytes("FFTPatcher gzip round trip");
            byte[] compressed = GZip.Compress(original).ToArray();
            byte[] restored = GZip.Decompress(compressed);
            Assert.Equal(original, restored);
        }

        [Fact]
        public void CreatePatchXml_WritesPspSectorAndLittleEndianWords()
        {
            var patch = new PatchedByteArray(
                PspIso.Sectors.PSP_GAME_SYSDIR_BOOT_BIN,
                0x20,
                new byte[] { 0x0A, 0x0B, 0x0C, 0x0D });

            string xml = Utilities.CreatePatchXML(
                new[] { patch }, Context.US_PSP, true, true, "unit", "desc");

            Assert.Contains("PSP_GAME_SYSDIR_BOOT_BIN", xml);
            Assert.Contains("offset=\"20\"", xml);
            Assert.Contains("0A0B0C0D", xml);
        }

        [Fact]
        public void FftPackCatalog_LoadsEmbeddedFileList()
        {
            Assert.Equal("SYSTEM.CNF", FFTPack.FFTPackFiles[3]);
            Assert.True(FFTPack.FFTPackFiles.Count > 100);
        }

        [Fact]
        public void Mode2Form1_PatchWritesUserDataAndLeavesTheSyncHeader()
        {
            const int sectorSize = 2352;
            const int dataStart = 0x18;
            byte[] image = new byte[sectorSize * 2];
            for (int i = 0; i < image.Length; i++)
                image[i] = 0x11;

            byte[] payload = new byte[] { 0x21, 0x43, 0x65, 0x87, 0xA9, 0xCB, 0xED, 0x0F };
            using (var stream = new MemoryStream(image, true))
            {
                IsoPatch.PatchFile(IsoPatch.IsoType.Mode2Form1, stream, false, dataStart, payload, true, 0);
            }

            var written = new byte[payload.Length];
            Array.Copy(image, dataStart, written, 0, payload.Length);
            Assert.Equal(payload, written);
            for (int i = 0; i < 0x12; i++)
                Assert.Equal(0x11, image[i]);
            // Mode 2 images with a clear form bit get that subheader flag set while patching.
            Assert.Equal(8, image[0x12]);
            Assert.Equal(8, image[0x16]);
        }

        [Fact]
        public void Mode2Form1_PatchCrossingSectors_ContinuesInTheNextUserArea()
        {
            const int sectorSize = 2352;
            const int dataStart = 0x18;
            const int dataSize = 2048;
            byte[] image = new byte[sectorSize * 2];
            byte[] payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
            long offset = dataStart + dataSize - 4;

            using (var stream = new MemoryStream(image, true))
            {
                IsoPatch.PatchFile(IsoPatch.IsoType.Mode2Form1, stream, false, offset, payload, true, 0);
            }

            var firstPart = new byte[4];
            var secondPart = new byte[6];
            Array.Copy(image, (int)offset, firstPart, 0, 4);
            int secondData = sectorSize + dataStart;
            Array.Copy(image, secondData, secondPart, 0, 6);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, firstPart);
            Assert.Equal(new byte[] { 5, 6, 7, 8, 9, 10 }, secondPart);
            Assert.Equal(0, image[sectorSize]);
            Assert.Equal(0, image[sectorSize + dataStart - 1]);
        }

        private static Set<byte> Terminators()
        {
            return new Set<byte>(new byte[] { 0xFE, 0xFF });
        }
    }
}
