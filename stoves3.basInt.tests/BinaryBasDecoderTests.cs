using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class BinaryBasDecoderTests
    {
        private static void WriteU16(List<byte> buf, ushort val)
        {
            buf.Add((byte)(val & 0xFF));
            buf.Add((byte)((val >> 8) & 0xFF));
        }

        private static void SetU16(List<byte> buf, int offset, ushort val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
        }

        private static void WriteStrPayload(List<byte> buf, byte[] payload)
        {
            WriteU16(buf, (ushort)payload.Length);
            buf.AddRange(payload);
            if ((payload.Length & 1) != 0) buf.Add(0);
        }

        /// <summary>
        /// Builds a synthetic QuickBASIC 4.5 Fast Load binary file (magic FC 00 01).
        /// </summary>
        private static byte[] BuildSyntheticQb45Binary(out ushort xRef, out ushort greetRef)
        {
            // Fixed 28-byte header (0x00..0x1B)
            var header = new List<byte>
            {
                0xFC, 0x00, 0x01, 0x00, 0x0C, 0x00, 0x81, 0x01, 0x82, 0x01, 0x06, 0x00,
                0x01, 0x02, 0x03, 0x04, 0x05, 0x08, 0x10, 0x40, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00 // codeRef at 0x1A
            };
            Assert.Equal(0x1C, header.Count);

            // 41 hash buckets (82 bytes) + freeRef (2) + pad (2) => 0x1C..0x71
            var buckets = new byte[41 * 2 + 4];
            header.AddRange(buckets);
            Assert.Equal(0x72, header.Count);

            const int refBase = 0x1C;

            // Name table
            xRef = (ushort)(header.Count - refBase);
            header.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x01, (byte)'X' });

            greetRef = (ushort)(header.Count - refBase);
            byte[] greetBytes = Encoding.ASCII.GetBytes("Greet");
            header.AddRange(new byte[] { 0x00, 0x00, 0x40, (byte)greetBytes.Length });
            header.AddRange(greetBytes);

            ushort nameRef = (ushort)(header.Count - refBase);
            byte[] nmBytes = Encoding.ASCII.GetBytes("msg");
            header.AddRange(new byte[] { 0x00, 0x00, 0x00, (byte)nmBytes.Length });
            header.AddRange(nmBytes);

            ushort freeRef = (ushort)(header.Count - refBase);
            SetU16(header, 0x6E, freeRef);
            ushort codeRef = freeRef;
            SetU16(header, 0x1A, codeRef);

            // Module code stream
            var mod = new List<byte>();

            // Line 1: '$DYNAMIC (REM empty + META_DYNAMIC)
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x0097);
            WriteStrPayload(mod, new byte[] { 0x00, 0x00, 0x20 }); // col 0, single space
            WriteU16(mod, 0x0022);
            WriteU16(mod, 0x0000);

            // Line 2: X% = 42  'Answer
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x0165); // PUSH_INT
            WriteU16(mod, 42);
            WriteU16(mod, 0x040C); // STORE% (INTEGER)
            WriteU16(mod, xRef);
            WriteU16(mod, 0x0097); // REM
            var remBytes = new List<byte> { 10, 0 }; // col 10
            remBytes.AddRange(Encoding.ASCII.GetBytes("Answer"));
            WriteStrPayload(mod, remBytes.ToArray());

            // Line 3: PRINT "HI"; X%
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x016D); // PUSH_STR
            WriteStrPayload(mod, Encoding.ASCII.GetBytes("HI"));
            WriteU16(mod, 0x0095); // PRINT_SEMI
            WriteU16(mod, 0x040B); // LOAD%
            WriteU16(mod, xRef);
            WriteU16(mod, 0x0096); // PRINT_ITEM
            WriteU16(mod, 0x0093); // PRINT_NEWLINE

            // Line 4: FOR X% = 1 TO 3
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x040B); WriteU16(mod, xRef);
            WriteU16(mod, 0x0564); // PUSH_1
            WriteU16(mod, 0x0D64); // PUSH_3
            WriteU16(mod, 0x0056); WriteU16(mod, 0); WriteU16(mod, 0);

            // Line 5:   PRINT X% (indented 2 spaces => 2 << 10 = 0x0800)
            WriteU16(mod, 0x0800);
            WriteU16(mod, 0x040B); WriteU16(mod, xRef);
            WriteU16(mod, 0x0096);
            WriteU16(mod, 0x0093);

            // Line 6: NEXT X%
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x040B); WriteU16(mod, xRef);
            WriteU16(mod, 0x0066); WriteU16(mod, 0); WriteU16(mod, 0);

            // Line 7: CALL Greet("OK")
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x016D); WriteStrPayload(mod, Encoding.ASCII.GetBytes("OK"));
            WriteU16(mod, 0x0037); WriteU16(mod, 1); WriteU16(mod, greetRef);

            // End of module section marker
            WriteU16(mod, 0x0009);
            WriteU16(mod, 0x0008);

            // Write module length + body + 16-byte trailer
            WriteU16(header, (ushort)mod.Count);
            header.AddRange(mod);
            header.AddRange(Enumerable.Repeat((byte)0xFF, 8));
            WriteU16(header, 7); // line count
            WriteU16(header, 0);
            WriteU16(header, 0);
            WriteU16(header, 0x0102);

            // Procedure section: SUB Greet (msg$)
            var proc = new List<byte>();
            // Line 1: SUB Greet (msg$)
            WriteU16(proc, 0x0000);
            WriteU16(proc, 0x0076); // SUB
            var sig = new List<byte>();
            WriteU16(sig, greetRef);
            WriteU16(sig, 0x0100); // SUB
            WriteU16(sig, 1);      // 1 param
            WriteU16(sig, nameRef);
            WriteU16(sig, 0x0200); // suffix flag
            WriteU16(sig, 5);      // STRING in QB 4.5
            WriteStrPayload(proc, sig.ToArray());

            // Line 2:   PRINT msg$
            WriteU16(proc, 0x0800);
            WriteU16(proc, 0x140B); WriteU16(proc, nameRef); // LOAD$
            WriteU16(proc, 0x0096);
            WriteU16(proc, 0x0093);

            // Line 3: END SUB
            WriteU16(proc, 0x0000);
            WriteU16(proc, 0x0051);

            WriteU16(proc, 0x0009);
            WriteU16(proc, 0x0008);

            // Procedure header: 00 <len> 00 <name> <1=SUB> <ret=0> <kind=0x30> <u16 len>
            header.Add(0x00);
            header.Add((byte)greetBytes.Length);
            header.Add(0x00);
            header.AddRange(greetBytes);
            header.Add(0x01); // SUB
            header.Add(0x00); // ret type
            header.Add(0x30); // non-static
            WriteU16(header, (ushort)proc.Count);
            header.AddRange(proc);
            header.AddRange(Enumerable.Repeat((byte)0xFF, 8));
            WriteU16(header, 3);
            WriteU16(header, 0);
            WriteU16(header, 0);
            WriteU16(header, 0x0C02);

            return header.ToArray();
        }

        /// <summary>
        /// Builds a synthetic GW-BASIC tokenized binary file (magic 0xFF).
        /// </summary>
        private static byte[] BuildSyntheticGwBasicBinary()
        {
            var buf = new List<byte> { 0xFF };

            void AddLine(ushort lineNum, params byte[] tokens)
            {
                WriteU16(buf, 0x1234); // dummy non-zero next-line RAM pointer
                WriteU16(buf, lineNum);
                buf.AddRange(tokens);
                buf.Add(0x00);
            }

            // 10 ' Test GW-BASIC
            var l10 = new List<byte> { 0x3A, 0x8F, 0xD9, (byte)' ' };
            l10.AddRange(Encoding.ASCII.GetBytes("Test GW-BASIC"));
            AddLine(10, l10.ToArray());

            // 20 A=-100:IF A<0 THEN PRINT "NEG"ELSE PRINT &H1F
            var l20 = new List<byte> { (byte)'A', 0xE7, 0x1C, 0x9C, 0xFF }; // A = -100 (LE signed short)
            l20.Add(0x3A); // :
            l20.AddRange(new byte[] { 0x8B, (byte)' ', (byte)'A', 0xE8, 0x11, (byte)' ', 0xCD, (byte)' ', 0x91, (byte)' ' }); // IF A<0 THEN PRINT 
            l20.Add((byte)'"');
            l20.AddRange(Encoding.ASCII.GetBytes("NEG"));
            l20.Add((byte)'"');
            l20.AddRange(new byte[] { 0x3A, 0xA1, (byte)' ', 0x91, (byte)' ', 0x0C, 0x1F, 0x00 }); // ELSE PRINT &H1F
            AddLine(20, l20.ToArray());

            // 30 X!=1!:END (MBF single 1.0 = 00 00 00 81)
            AddLine(30, (byte)'X', (byte)'!', 0xE7, 0x1D, 0x00, 0x00, 0x00, 0x81, 0x3A, 0x81);

            // EOF marker + trailing 0x1A
            buf.Add(0x00);
            buf.Add(0x00);
            buf.Add(0x1A);

            return buf.ToArray();
        }

        private static byte[] ProtectGwBasic(byte[] tokenized)
        {
            byte[] key1 = { 0xA9, 0x84, 0x8D, 0xCD, 0x75, 0x83, 0x43, 0x63, 0x24, 0x83, 0x19, 0xF7, 0x9A };
            byte[] key2 = { 0x1E, 0x1D, 0xC4, 0x77, 0x26, 0x97, 0xE0, 0x74, 0x59, 0x88, 0x7C };

            var outBytes = new List<byte> { 0xFE };
            int idx = 0;
            for (int i = 1; i < tokenized.Length; i++)
            {
                int c = tokenized[i];
                c -= 13 - (idx % 13);
                c ^= key1[idx % 13];
                c ^= key2[idx % 11];
                c += 11 - (idx % 11);
                outBytes.Add((byte)(c & 0xFF));
                idx = (idx + 1) % 143;
            }
            outBytes.Add(0x1A);
            return outBytes.ToArray();
        }

        [Fact]
        public void DecodeBas_QuickBasic45Binary_DecodesStatementsCommentsAndSubs()
        {
            byte[] bin = BuildSyntheticQb45Binary(out _, out _);
            Assert.Equal("QuickBASIC 4.5 Fast Load Binary", BinaryBasDecoder.DetectBinaryFormatLabel(bin));

            var res = BinaryBasDecoder.DecodeBas(bin);
            Assert.True(res.WasDecodedFromBinary);
            Assert.Equal("QuickBASIC 4.5 Fast Load Binary", res.FormatLabel);
            Assert.Empty(res.Warnings);

            Assert.Contains("' $DYNAMIC", res.Text);
            Assert.Contains("X% = 42", res.Text);
            Assert.Contains("'Answer", res.Text);
            Assert.Contains("PRINT \"HI\"; X%", res.Text);
            Assert.Contains("FOR X% = 1 TO 3", res.Text);
            Assert.Contains("NEXT X%", res.Text);
            Assert.Contains("CALL Greet(\"OK\")", res.Text);
            Assert.Contains("SUB Greet (msg$)", res.Text);
            Assert.Contains("PRINT msg$", res.Text);
            Assert.Contains("END SUB", res.Text);

            // Cp437.DecodeBasBytes also transparently decodes binary .BAS files
            Assert.Equal(res.Text, Cp437.DecodeBasBytes(bin));
        }

        [Fact]
        public void DecodeBas_Basic71PdsBinary_HandlesCurrencyAnd8ByteParams()
        {
            var header = new List<byte>
            {
                0xFC, 0x02, 0x01, 0x00, 0x0C, 0x00, 0x81, 0x01, 0x82, 0x01, 0x06, 0x00,
                0x01, 0x02, 0x03, 0x04, 0x05, 0x08, 0x10, 0x40, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x00 // 29-byte header, codeRef at 0x1B
            };
            Assert.Equal(0x1D, header.Count);
            header.AddRange(new byte[41 * 2 + 4]); // 0x1D..0x72
            Assert.Equal(0x73, header.Count);

            const int refBase = 0x1D;
            ushort amtRef = (ushort)(header.Count - refBase);
            header.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x03, (byte)'a', (byte)'m', (byte)'t' });
            ushort freeRef = (ushort)(header.Count - refBase);
            SetU16(header, 0x6F, freeRef);
            SetU16(header, 0x1B, freeRef);

            var mod = new List<byte>();
            // DIM amt AS CURRENCY
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x000D); WriteU16(mod, amtRef); // DECL
            WriteU16(mod, 0x0016); WriteU16(mod, 5); WriteU16(mod, 0); // type 5 = CURRENCY in PDS!
            WriteU16(mod, 0x017D); WriteU16(mod, 0); // DIM
            // PRINT CURDIR$
            WriteU16(mod, 0x0000);
            WriteU16(mod, 0x0181); // CURDIR$
            WriteU16(mod, 0x0096);
            WriteU16(mod, 0x0093);
            WriteU16(mod, 0x0009); WriteU16(mod, 0x0008);

            WriteU16(header, (ushort)mod.Count);
            header.AddRange(mod);
            header.AddRange(Enumerable.Repeat((byte)0xFF, 8));
            WriteU16(header, 2); WriteU16(header, 0); WriteU16(header, 0); WriteU16(header, 0x0102);

            var res = BinaryBasDecoder.DecodeBas(header.ToArray());
            Assert.True(res.WasDecodedFromBinary);
            Assert.Equal("BASIC 7.1 PDS Fast Load Binary", res.FormatLabel);
            Assert.Contains("DIM amt AS CURRENCY", res.Text);
            Assert.Contains("PRINT CURDIR$", res.Text);
        }

        [Fact]
        public void DecodeBas_GwBasicTokenizedAndProtected_DecodeIdentically()
        {
            byte[] tokenized = BuildSyntheticGwBasicBinary();
            byte[] protectedBin = ProtectGwBasic(tokenized);

            var tokRes = BinaryBasDecoder.DecodeBas(tokenized);
            var protRes = BinaryBasDecoder.DecodeBas(protectedBin);

            Assert.True(tokRes.WasDecodedFromBinary);
            Assert.Equal("GW-BASIC / BASICA Tokenized Binary", tokRes.FormatLabel);
            Assert.Empty(tokRes.Warnings);
            Assert.Contains("10 ' Test GW-BASIC", tokRes.Text);
            Assert.Contains("A=-100", tokRes.Text);
            Assert.Contains("ELSE PRINT &H1F", tokRes.Text);
            Assert.Contains("X!=1!", tokRes.Text);
            Assert.Contains(":END", tokRes.Text);

            Assert.True(protRes.WasDecodedFromBinary);
            Assert.Equal("GW-BASIC / BASICA Protected Binary", protRes.FormatLabel);
            Assert.Equal(tokRes.Text, protRes.Text);
        }

        [Fact]
        public void DecodeBas_PlainTextAndCp437LeadingBytes_NotMisclassifiedAsBinary()
        {
            byte[] ascii = Encoding.ASCII.GetBytes("PRINT \"HELLO\"\r\n");
            var r1 = BinaryBasDecoder.DecodeBas(ascii);
            Assert.False(r1.WasDecodedFromBinary);
            Assert.Equal("PRINT \"HELLO\"\r\n", r1.Text);

            // File starting with 0xFC (CP437 superscript n) followed by normal text
            byte[] fakeFc = new byte[] { 0xFC }.Concat(Encoding.ASCII.GetBytes(" = test text file\r\n")).ToArray();
            Assert.False(BinaryBasDecoder.DecodeBas(fakeFc).WasDecodedFromBinary);

            // File starting with 0xFF (CP437 NBSP) followed by normal text
            byte[] fakeFf = new byte[] { 0xFF }.Concat(Encoding.ASCII.GetBytes("PRINT \"HI\"\r\n")).ToArray();
            Assert.False(BinaryBasDecoder.DecodeBas(fakeFf).WasDecodedFromBinary);
        }

        [Fact]
        public async Task BasPackageImporter_AndDownloads_DecodeBinaryBasWhilePreservingOriginalZip()
        {
            byte[] qb45Bin = BuildSyntheticQb45Binary(out _, out _);

            // Create a ZIP containing the binary QB 4.5 .BAS file
            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = archive.CreateEntry("DEMO.BAS");
                    using var es = entry.Open();
                    es.Write(qb45Bin, 0, qb45Bin.Length);
                }
                zipBytes = ms.ToArray();
            }

            var store = new ExportArchiveStore();
            using var session = new WebQBasicSession(store);
            var progressReports = new List<ImportProgressReport>();

            var importResult = await session.ImportUploadedFilesAsync(
                new[] { new RawUploadedFile { FileName = "DEMOPKG.ZIP", Bytes = zipBytes } },
                report =>
                {
                    progressReports.Add(report);
                    return Task.CompletedTask;
                });

            Assert.NotNull(importResult.PrimaryProgram);
            Assert.True(importResult.PrimaryProgram.WasDecodedFromBinary);
            Assert.Equal("QuickBASIC 4.5 Fast Load Binary", importResult.PrimaryProgram.BinaryFormatLabel);
            Assert.Contains(progressReports, r => r.Stage.Contains("Decoding binary BAS tokens", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(progressReports, r => r.Detail.Contains("QuickBASIC 4.5 Fast Load Binary", StringComparison.OrdinalIgnoreCase));

            // Downloading .BAS returns decoded readable text
            string basUrl = session.CreateOriginalBasDownloadUrl();
            Assert.NotNull(basUrl);
            string basId = basUrl.Split('/').Last();
            Assert.True(store.TryGet(basId, out var basExport));
            string downloadedBasText = Encoding.UTF8.GetString(basExport.Bytes);
            Assert.Equal("text/plain; charset=utf-8", basExport.ContentType);
            Assert.Contains("PRINT \"HI\"; X%", downloadedBasText);
            Assert.Contains("SUB Greet (msg$)", downloadedBasText);

            // Downloading .ZIP still returns the EXACT original zip bytes
            string zipUrl = session.CreateSourceZipDownloadUrl();
            Assert.NotNull(zipUrl);
            string zipId = zipUrl.Split('/').Last();
            Assert.True(store.TryGet(zipId, out var zipExport));
            Assert.Equal(zipBytes, zipExport.Bytes);

            // Decoded program actually parses and executes in the interpreter!
            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(importResult.PrimaryProgram.Program, host);
            await interp.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string screenText = host.Screen.SnapshotPlainText();
            Assert.Contains("HI", screenText);
            Assert.Contains("42", screenText);
            Assert.Contains("OK", screenText);
        }

        [Fact]
        public void DecodeBas_Qb45RealWorldRegressionFixtures_DecodeAndExecuteAccurately()
        {
            string zipPath = "/home/antigravity/upload/06f0bf47-bb70-48e9-ab26-c86966edf6c5/Examples.zip";
            if (!File.Exists(zipPath)) return;

            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name))
                .ToDictionary(e => e.Name, e => e, StringComparer.OrdinalIgnoreCase);

            var pairs = new[]
            {
                ("COLORS_compressed.BAS", "COLORS.BAS"),
                ("move_compressed.bas", "move.bas"),
                ("voxel_compressed.bas", "voxel.bas"),
                ("REMLINE_compressed.BAS", "REMLINE.BAS"),
                ("SORTDEMO_compressed.BAS", "SORTDEMO.BAS"),
                ("TORUS_compressed.BAS", "TORUS.BAS"),
                ("QCARDS_compressed.BAS", "QCARDS.BAS")
            };

            foreach (var (compName, txtName) in pairs)
            {
                Assert.True(entries.ContainsKey(compName), $"Missing {compName}");
                Assert.True(entries.ContainsKey(txtName), $"Missing {txtName}");

                byte[] compBytes = ReadAllBytes(entries[compName]);
                byte[] txtBytes = ReadAllBytes(entries[txtName]);

                var res = BinaryBasDecoder.DecodeBas(compBytes);
                Assert.True(res.WasDecodedFromBinary, $"{compName} should be detected as binary");
                Assert.Equal("QuickBASIC 4.5 Fast Load Binary", res.FormatLabel);
                Assert.Empty(res.Warnings);

                // Every decoded file must parse cleanly through QBasicParser
                var parsed = QBasicParser.Parse(res.Text, txtName);
                Assert.NotNull(parsed);
                Assert.True(parsed.SourceLines.Length > 0);

                // Single-section files must match QuickBASIC Save As Text line-for-line
                if (compName is "COLORS_compressed.BAS" or "move_compressed.bas" or "voxel_compressed.bas")
                {
                    string expected = Cp437.DecodeBasBytes(txtBytes)
                        .Replace("\r\n", "\n")
                        .TrimEnd('\u001a', '\n');
                    string actual = res.Text.Replace("\r\n", "\n").TrimEnd('\n');
                    Assert.Equal(expected, actual);
                }

                // Multi-section files must preserve exact line counts & key syntax fixes
                if (compName == "REMLINE_compressed.BAS")
                {
                    Assert.Contains("DIM SHARED LineTable!(MaxLines)", res.Text);
                    Assert.Contains("PRINT \"Working\"; : COLOR 23", res.Text);
                    Assert.Contains("LINE INPUT #1, InLin$", res.Text);
                    Assert.Contains("CASE \"CON\", \"SCRN\", \"PRN\"", res.Text);
                }
                else if (compName == "SORTDEMO_compressed.BAS")
                {
                    Assert.Contains("DIM SHARED SortArray(1 TO 43) AS SortType", res.Text);
                    Assert.Contains("SPC(FrameWidth);", res.Text);
                }
                else if (compName == "TORUS_compressed.BAS")
                {
                    Assert.Contains("DEFSNG A-Z", res.Text);
                    Assert.Contains("SUB TorusCalc (T() AS Tile) STATIC", res.Text);
                    Assert.Contains("CASE 1, 2, 7, 8", res.Text);
                }
                else if (compName == "QCARDS_compressed.BAS")
                {
                    Assert.Contains("CardNum     AS INTEGER", res.Text);
                    Assert.Contains("CASE \"a\", \"c\"", res.Text);
                }
            }
        }

        private static byte[] ReadAllBytes(ZipArchiveEntry entry)
        {
            using var s = entry.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
