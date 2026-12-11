# FFTPatcher on modern .NET

The WinForms tools still target .NET Framework 3.5. This folder is the cross-platform core: the same source, compiled as SDK-style `net8.0` libraries, with the UI and P/Invoke screens left behind.

```bash
dotnet test modern/FFTPatcher.Modern.sln
```

That command builds and runs the xUnit suite on Linux, macOS, and Windows. .NET SDK 8 is required. .NET 9 was not installed in the environment this port was verified on, so the projects target `net8.0` only.

## What builds

| Project | Assembly | Role |
| --- | --- | --- |
| `modern/PatcherLib` | PatcherLib | ISO patching, FFTPack catalog, gzip/tar, character maps, text compression |
| `modern/PatcherLib.Resources` | PatcherLib.Resources | PSP/PSX default data, packed at build time from `PatcherLib.Resources/Resources` |
| `modern/ASMEncoding` | ASMEncoding | PSX/PSP MIPS assembler and disassembler |
| `modern/FFTactext.Core` | FFTactext | Text files, section tables, DTE. No forms. |
| `modern/FFTorgASM.Core` | FFTorgASM | XML patch read/apply. File-import dialogs stay on the .NET Framework build. |
| `modern/FFTPatcher.Core.Tests` | — | 17 tests covering the formats below |

The legacy `.csproj` files are unchanged in shape and still list the WinForms apps. Shared edits are guarded with `#if NET` where the runtime APIs differ (`AppContext`, `OperatingSystem`, `System.Tuple` versus the in-tree Lokad tuples).

## Formats covered by tests

- `.fftpatch` itself is a zip of named binary sections written by `FFTPatch.SaveZippedPatch`. That object graph is still tied to the game-data editors and is not in this solution. `Utilities.CreatePatchXML` (the patch XML those editors also emit) is tested.
- PSX Mode 2 Form 1 images: 2352-byte sectors, user data at `0x18`, 2048-byte data area, including a write that crosses into the next sector.
- FFT text: character-map round trip, three-byte literals, compression round trip, sectioned files with a `0x80`-byte little-endian pointer table.
- FFTorgASM XML (`<Patches>` / `<Location>`) and a `nop` encode from `ASMEncodingData`.
- PSP default font and width tables loaded from the resource tree (the `Resources.tar.gz` the old pre-build step produced is gitignored, so the net8.0 project builds an equivalent ustar archive).

## PSP / WotL text bugs fixed

These are the defects behind [Glain/FFTPatcher#3](https://github.com/Glain/FFTPatcher/issues/3) that can be shown with synthetic bytes. Each has a regression test.

1. **Three-byte literals dropped the high nibble.** `IntToOneOrTwoOrThreeBytes` masked with `0xFF000`, so `{0xF01234}` was stored as `01 12 34`. Compression and character codes in the `0xF0`–`0xF3` range round-trip again.
2. **A truncated two-byte lead crashed the decoder.** `0xD0`–`0xDA` / `0xE2` and the other two-byte leads read `bytes[pos + 1]` with no length check. A short or cut-off string threw. The three-byte path already fell back to a single byte; the two-byte path does too.
3. **An empty text block threw.** `ProcessList` indexed the last byte of an empty section. Zero-length sections now decode as no entries.
4. **A short compression pointer threw.** `Decompress` always read three bytes for `0xF0`–`0xF3`. A truncated block is now copied as literal bytes.
5. **Equal section pointers aborted OPEN.LZW loads.** `SectionedFile` computed `next - 1` even when the next pointer was equal to or behind the current one, then `SubArray` threw. PSP `OPEN.LZW` (and several other files) declare many empty placeholder sections. Those sections load as blank entries.
6. **PSP DTE pair selection used PSX glyph widths.** `GetPspDteGroups` built the PSP font with `PSXResources.Binaries.FontWidths`. The two width tables differ, so WotL DTE chose pairs that do not fit the PSP font and then reported `DTE for BOOT.BIN N failed`. It now uses `PSPResources.Binaries.FontWidths`.
7. **PSP DTE import ignored most of the slot range.** The scan ran while `i < (MaxDteByte - MinDteByte + 1)` (`i < 0x7A`) instead of `i <= 0xCF`. Custom DTE glyphs from `0x7A` through `0xCF` were never read back off an ISO.

Left alone on purpose: the DTE byte stack is one shared font table, not a per-file budget. `{Close}` (`0xFF`) is decoded rather than stripped, which is what makes that sentinel round-trip. Reproducing the full WotL ISO crash still needs a disc image.

## UI migration, in the order that keeps the suite useful

1. **A command-line patcher on this solution.** FFTorgASM's `PatchXmlReader` and `PatchHelper` already turn XML into byte writes. A small `net8.0` console project can apply an XML pack to a PSX Mode 2 ISO or a PSP image without any window. That is the first tool that is usable on Linux and macOS.
2. **Avalonia for FFTorgASM, then FFTactext.** Those two UIs are lists, checkboxes, and text grids over the libraries that now build. FFTPatcher's ability/item/job editors are a later page-by-page move: keep each `Datatypes` class, replace the `Editors/*` `UserControl`. ShishiSpriteEditor and EntryEdit stay last; both are drawing surfaces plus Windows file dialogs.
3. **Replace `System.Drawing`.** Glyph editing, the debug font sheet, and `ICON0` decoding use GDI+. `System.Drawing.Common` does not run on Linux. Skia (or Avalonia's renderer) can draw the 10×14 4-color glyphs. The font constructor already skips the GDI debug dump off Windows.
4. **Replace Windows-only shell calls.** `MyMessageBox` and `ProgressBarWithText` P/Invoke `user32`. The main apps use the Windows API Code Pack folder picker (`Microsoft.WindowsAPICodePack`). Avalonia's storage provider covers that. `FileAsmPatch.ValidatePatch` still opens a WinForms dialog on .NET Framework; the net8.0 build only checks that a filename is set.
5. **Keep native pieces explicit.** `fftpspext.c` and the checked-in `gzip.exe` / `tar.exe` are Windows build tools. The net8.0 resource project uses the system `tar` at build time. PSP ISO decryption in `PspIso` should be tested against a real image before calling it done; it was not exercised here.
6. **Retire the vendored SharpZipLib 0.85 binary** after the gzip/tar tests are the contract. The current reference keeps the archive code the .NET Framework apps already ship.

`dotnet test modern/FFTPatcher.Modern.sln` is the gate for every step above. The .NET Framework solution remains the way to build the WinForms executables until those screens move.
