using System;
using System.IO;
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
    /// <summary>
    /// Regression tests for Issue #25: extensionless BLOAD calls resolving to 0xFD BSAVE .BAS files
    /// (matching MS-DOS / QBasic behavior when both PRINCES and PRINCES.BAS exist in MS.zip),
    /// and BasPackageImporter keeping BSAVE .BAS binaries mounted as assets without listing them as programs.
    /// </summary>
    public class Issue25RegressionTests
    {
        private static byte[] MakeBsaveSprite(int width, int height, byte fillColorByte)
        {
            int bytesPerPlane = (width + 7) / 8;
            int payloadLen = 4 + bytesPerPlane * 4 * height;
            byte[] full = new byte[7 + payloadLen];
            full[0] = 0xFD;
            full[1] = 0x00; full[2] = 0x50; // seg 0x5000
            full[3] = 0x00; full[4] = 0x00; // off 0
            full[5] = (byte)(payloadLen & 0xFF);
            full[6] = (byte)((payloadLen >> 8) & 0xFF);

            // EGA SCREEN 7 sprite header: width in pixels (LE16), height in pixels (LE16)
            full[7] = (byte)(width & 0xFF);
            full[8] = (byte)((width >> 8) & 0xFF);
            full[9] = (byte)(height & 0xFF);
            full[10] = (byte)((height >> 8) & 0xFF);
            for (int i = 11; i < full.Length; i++) full[i] = fillColorByte;
            return full;
        }

        [Fact]
        public async Task Bload_WithoutExtension_PrefersBsaveBasFile_OverAsciiSizeFile()
        {
            const string source = @"
SCREEN 7
CLS
OPEN ""C:PRINCES"" FOR INPUT AS #1
INPUT #1, AAA
CLOSE #1
DIM PRINCES(1 TO AAA)
DEF SEG = VARSEG(PRINCES(1))
BLOAD ""C:PRINCES"", VARPTR(PRINCES(1))
DEF SEG
PUT (20, 20), PRINCES, PSET
END
";
            byte[] spriteBytes = MakeBsaveSprite(8, 8, 0xFF);
            int arrayInts = (spriteBytes.Length - 7 + 3) / 4;

            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.FileSystem.WriteFile(@"C:\QBASIC\PRINCES", Encoding.ASCII.GetBytes($"{arrayInts}\r\n"));
            session.FileSystem.WriteFile(@"C:\QBASIC\PRINCES.BAS", spriteBytes);
            session.LoadProgram("ENDING_TEST.BAS", source);

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var images = session.Interpreter.CaptureTrackedImages();
            var bload = Assert.Single(images, img => img.Method == "BLOAD");
            Assert.EndsWith("PRINCES.BAS", bload.FileName, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(8, bload.Width);
            Assert.Equal(8, bload.Height);
            Assert.Equal(spriteBytes.Length, bload.ByteLength);

            // Pixel at (20, 20) must be drawn (non-zero color 15 because all 4 planes = 0xFF)
            Assert.Equal(15, session.Screen.GetPixelColor(20, 20));
        }

        [Fact]
        public async Task Bload_WithoutExtension_StillLoadsExtensionlessBsaveFile_WhenNoBasSiblingExists()
        {
            const string source = @"
SCREEN 7
CLS
DIM SPR(1 TO 20)
DEF SEG = VARSEG(SPR(1))
BLOAD ""C:SPRITE"", VARPTR(SPR(1))
DEF SEG
PUT (10, 10), SPR, PSET
END
";
            byte[] spriteBytes = MakeBsaveSprite(8, 8, 0xFF);

            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.FileSystem.WriteFile(@"C:\QBASIC\SPRITE", spriteBytes);
            session.LoadProgram("EXTLESS_TEST.BAS", source);

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(15, session.Screen.GetPixelColor(10, 10));
        }

        [Fact]
        public async Task BasPackageImporter_SkipsBsaveBasBinaries_AsPrograms_ButMountsThemInVfs()
        {
            byte[] spriteBytes = MakeBsaveSprite(12, 12, 0xAA);
            byte[] realBasBytes = Encoding.ASCII.GetBytes("PRINT \"HELLO\"\r\nEND\r\n");
            var vfs = new VirtualFileSystem();

            var result = await BasPackageImporter.ImportAsync(
                new[]
                {
                    new RawUploadedFile { FileName = "ENDING.BAS", Bytes = realBasBytes },
                    new RawUploadedFile { FileName = "MARIO.BAS", Bytes = spriteBytes },
                    new RawUploadedFile { FileName = "MARIO", Bytes = Encoding.ASCII.GetBytes("20\r\n") }
                },
                vfs);

            var prog = Assert.Single(result.ImportedPrograms);
            Assert.Equal("ENDING.BAS", prog.FileName);
            Assert.True(vfs.TryGetFile("MARIO.BAS", out var marioBin));
            Assert.Equal(spriteBytes, marioBin.Content);
            Assert.True(vfs.TryGetFile("MARIO", out var marioSize));
            Assert.Equal(4, marioSize.Content.Length);
        }
    }
}
