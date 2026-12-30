using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issues18To19RegressionTests
    {
        [Fact]
        public async Task Issue18_BloadWithoutDefSegOrOffset_RestoresHeaderSegmentAndOffsetToTextVram()
        {
            const string source = @"
SCREEN 0
CLS
LOCATE 1, 1: PRINT ""OLD INSTRUCTIONS TEXT""
BLOAD ""MENU.BSV""
LOCATE 12, 30: PRINT ""Play Lander""
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("BLOAD_TEXT.BAS", source);

            // Authentic BSAVE header pointing to B800:0000 with 4000 bytes (80x25 text page filled with spaces)
            var bsv = new byte[7 + 4000];
            bsv[0] = 0xFD;
            bsv[1] = 0x00; bsv[2] = 0xB8; // B800h
            bsv[3] = 0x00; bsv[4] = 0x00; // 0000h
            bsv[5] = 0xA0; bsv[6] = 0x0F; // 4000 bytes
            for (int i = 0; i < 2000; i++)
            {
                bsv[7 + i * 2] = (byte)' ';
                bsv[7 + i * 2 + 1] = 0x07;
            }
            // Write "HDR" at row 1, col 1
            bsv[7] = (byte)'H'; bsv[9] = (byte)'D'; bsv[11] = (byte)'R';
            session.FileSystem.WriteFile(@"C:\QBASIC\MENU.BSV", bsv, "Image");

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            Assert.DoesNotContain("OLD INSTRUCTIONS TEXT", text);
            Assert.Contains("HDR", text);
            Assert.Contains("Play Lander", text);
        }

        [Fact]
        public async Task Issue19_DataWithUnquotedHexBytesAndMultiWordText_ReadsAllItemsProperly()
        {
            const string source = @"
DEFINT A-Z
mouse$ = SPACE$(57)
RESTORE mouse
FOR i% = 1 TO 57
  READ a$
  MID$(mouse$, i%, 1) = CHR$(VAL(""&H"" + a$))
NEXT i%

RESTORE mixed
READ n1, n2, phrase$, hexTok$
PRINT ""B0="" + LTRIM$(STR$(ASC(MID$(mouse$, 1, 1)))) + "" B3="" + LTRIM$(STR$(ASC(MID$(mouse$, 4, 1)))) + "" B56="" + LTRIM$(STR$(ASC(MID$(mouse$, 57, 1))))
PRINT ""MIX="" + LTRIM$(STR$(n1)) + "","" + LTRIM$(STR$(n2)) + "","" + phrase$ + "","" + hexTok$
END

mixed:
DATA 10, -25, Hello world, 8B

mouse:
DATA 55,89,E5,8B,5E,0C,8B,07,50,8B,5E,0A,8B,07,50,8B
DATA 5E,08,8B,0F,8B,5E,06,8B,17,5B,58,1E,07,CD,33,53
DATA 8B,5E,0C,89,07,58,8B,5E,0A,89,07,8B,5E,08,89,0F
DATA 8B,5E,06,89,17,5D,CA,08,00
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("DATA_HEX.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            // 0x55=85, 0x8B=139, 0x00=0
            Assert.Contains("B0=85 B3=139 B56=0", text);
            Assert.Contains("MIX=10,-25,Hello world,8B", text);
        }
    }
}
