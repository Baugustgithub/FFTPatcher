using System;
using System.Collections.Generic;
using FFTPatcher.TextEditor;
using PatcherLib;
using PatcherLib.Datatypes;
using PatcherLib.TextUtilities;
using PatcherLib.Utilities;
using Xunit;

namespace FFTPatcher.Core.Tests
{
    public class PspTextTests
    {
        [Fact]
        public void SectionedFile_RoundTripsTwoEntries()
        {
            GenericCharMap map = TextUtilities.PSPMap;
            byte[] first = map.StringToByteArray("A", 0xFE);
            byte[] second = map.StringToByteArray("B", 0xFE);
            byte[] file = BuildSectionedFile(first, second);

            SectionedFile loaded = Load(map, file, 1, 1);
            Assert.Equal(new[] { "A" }, loaded.Sections[0]);
            Assert.Equal(new[] { "B" }, loaded.Sections[1]);

            byte[] saved = loaded.ToCDByteArray();
            SectionedFile again = Load(map, saved, 1, 1);
            Assert.Equal(loaded.Sections[0], again.Sections[0]);
            Assert.Equal(loaded.Sections[1], again.Sections[1]);
        }

        [Fact]
        public void SectionedFile_EqualPointers_LoadAsEmptySections()
        {
            GenericCharMap map = TextUtilities.PSPMap;
            byte[] first = map.StringToByteArray("A", 0xFE);
            byte[] third = map.StringToByteArray("C", 0xFE);
            byte[] file = BuildSectionedFile(first, new byte[0], third);

            SectionedFile loaded = Load(map, file, 1, 1, 1);
            Assert.Equal("A", loaded.Sections[0][0]);
            Assert.Equal(string.Empty, loaded.Sections[1][0]);
            Assert.Equal("C", loaded.Sections[2][0]);
        }

        [Fact]
        public void PspDteGroups_UsePspWidths()
        {
            FFTFont withPspWidths = new FFTFont(PSPResources.Binaries.Font, PSPResources.Binaries.FontWidths);
            FFTFont withPsxWidths = new FFTFont(PSPResources.Binaries.Font, PSXResources.Binaries.FontWidths);

            Set<string> expected = TextUtilities.GetGroups(
                TextUtilities.PSPMap, PSPResources.CharacterSet, Widths(withPspWidths));
            Set<string> wrongWidths = TextUtilities.GetGroups(
                TextUtilities.PSPMap, PSPResources.CharacterSet, Widths(withPsxWidths));
            Set<string> actual = DTE.GetDteGroups(Context.US_PSP);

            Assert.NotEqual(Names(wrongWidths), Names(expected));
            Assert.Equal(Names(expected), Names(actual));
        }

        [Fact]
        public void PspDteAnalyzer_ReadsSlotsPastTheOldLoopBound()
        {
            FFTFont font = PSPResources.PSPFont;
            Glyph first = WidestMappedGlyph(font, 8);
            Glyph second = null;
            foreach (Glyph glyph in font.Glyphs)
            {
                if (glyph.Width > 0 &&
                    glyph.Width <= (10 - first.Width) &&
                    !object.ReferenceEquals(glyph, first) &&
                    TextUtilities.PSPMap.ContainsKey(glyph.Index))
                {
                    second = glyph;
                    break;
                }
            }
            if (second == null)
                throw new InvalidOperationException("No second glyph fits beside the first.");
            int totalWidth = first.Width + second.Width;

            byte[] fontBytes = font.ToByteArray();
            byte[] widthBytes = font.ToWidthsByteArray();
            byte[] composite = CompositeGlyph(first, second);
            const int pastOldBound = 0x80;
            const int insideOldBound = 0x56;
            WriteGlyph(fontBytes, widthBytes, pastOldBound, composite, (byte)totalWidth);
            WriteGlyph(fontBytes, widthBytes, insideOldBound, composite, (byte)totalWidth);

            GenericCharMap map = DTE.DTEAnalyzer.PSP.GetCharMap(fontBytes, widthBytes, null);
            string pair = TextUtilities.PSPMap[first.Index] + TextUtilities.PSPMap[second.Index];

            Assert.True(map.ContainsKey(insideOldBound), "control slot 0x56 was not recognized");
            Assert.True(map.ContainsKey(pastOldBound), "DTE slot 0x80 was not scanned");
            Assert.Equal(pair, map[insideOldBound]);
            Assert.Equal(pair, map[pastOldBound]);
        }

        private static SectionedFile Load(GenericCharMap map, byte[] file, params int[] lengths)
        {
            int count = lengths.Length;
            var names = new string[count];
            var entryNames = new List<IList<string>>();
            var hidden = new bool[count];
            var dte = new bool[count];
            var compression = new bool[count];
            for (int i = 0; i < count; i++)
            {
                names[i] = "section " + i;
                entryNames.Add(new string[lengths[i]]);
                dte[i] = true;
            }

            var layout = new FFTTextFactory.FileInfo
            {
                Context = Context.US_PSP,
                DisplayName = "SYNTH.LZW",
                FileType = FileType.SectionedFile,
                SectionLengths = lengths,
                SectionNames = names,
                EntryNames = entryNames,
                AllowedTerminators = new Set<byte>(new byte[] { 0xFE, 0xFF }),
                Hidden = hidden,
                DteAllowed = dte,
                CompressionAllowed = compression,
                DisallowedEntries = new List<IList<int>>(),
                StaticEntries = new List<IDictionary<int, string>>(),
                Size = file.Length
            };

            return new SectionedFile(map, layout, file, string.Empty, new string[count]);
        }

        private static byte[] BuildSectionedFile(params byte[][] sections)
        {
            var payload = new List<byte>();
            var pointers = new uint[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                pointers[i] = (uint)payload.Count;
                payload.AddRange(sections[i]);
            }

            byte[] file = new byte[0x80 + payload.Count];
            for (int i = 0; i < pointers.Length; i++)
            {
                byte[] encoded = pointers[i].ToBytes();
                Array.Copy(encoded, 0, file, i * 4, 4);
            }
            payload.CopyTo(file, 0x80);
            return file;
        }

        private static List<int> Widths(FFTFont font)
        {
            var widths = new List<int>();
            foreach (Glyph glyph in font.Glyphs)
                widths.Add(glyph.Width);
            return widths;
        }

        private static List<string> Names(Set<string> groups)
        {
            var names = new List<string>();
            foreach (string group in groups)
                names.Add(group);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        private static Glyph WidestMappedGlyph(FFTFont font, int maxWidth)
        {
            Glyph best = null;
            foreach (Glyph glyph in font.Glyphs)
            {
                if (glyph.Width <= 0 || glyph.Width > maxWidth)
                    continue;
                if (!TextUtilities.PSPMap.ContainsKey(glyph.Index))
                    continue;
                if (best == null || glyph.Width > best.Width)
                    best = glyph;
            }
            if (best == null)
                throw new InvalidOperationException("No mapped glyph fits the requested width.");
            return best;
        }

        private static void WriteGlyph(byte[] fontBytes, byte[] widthBytes, int index, byte[] glyph, byte width)
        {
            Array.Copy(glyph, 0, fontBytes, index * 35, 35);
            widthBytes[index] = width;
        }

        private static byte[] CompositeGlyph(Glyph first, Glyph second)
        {
            var pixels = new FontColor[14 * 10];
            for (int y = 0; y < 14; y++)
            {
                for (int x = 0; x < first.Width; x++)
                    pixels[y * 10 + x] = first.Pixels[y * 10 + x];
                for (int x = 0; x < second.Width; x++)
                    pixels[y * 10 + first.Width + x] = second.Pixels[y * 10 + x];
            }

            byte[] bytes = new byte[35];
            for (int i = 0; i < 35; i++)
            {
                int index = i * 4;
                bytes[i] = (byte)(
                    (((int)pixels[index]) << 6) |
                    (((int)pixels[index + 1]) << 4) |
                    (((int)pixels[index + 2]) << 2) |
                    ((int)pixels[index + 3]));
            }
            return bytes;
        }
    }
}
