using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issue20RegressionTests
    {
        [Fact]
        public async Task Issue20_BloadIntoUdtArray_UnpacksFieldsAndRoundTripsBsave()
        {
            const string source = @"
TYPE Hues
   Red AS INTEGER
   Green AS INTEGER
   Blue AS INTEGER
END TYPE
DIM SHARED pal(2) AS Hues
DEF SEG = VARSEG(pal(0))
BLOAD ""TEST.PAL"", 0
PRINT ""P1="" + LTRIM$(STR$(pal(1).Red)) + "","" + LTRIM$(STR$(pal(1).Green)) + "","" + LTRIM$(STR$(pal(1).Blue))
PRINT ""P2="" + LTRIM$(STR$(pal(2).Red)) + "","" + LTRIM$(STR$(pal(2).Green)) + "","" + LTRIM$(STR$(pal(2).Blue))
pal(1).Red = 63
BSAVE ""OUT.PAL"", 0, 18
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("UDT_BLOAD.BAS", source);

            // 7-byte BSAVE header + 3 entries * 6 bytes = 18 bytes
            var bsv = new byte[7 + 18];
            bsv[0] = 0xFD;
            bsv[5] = 18; bsv[6] = 0;
            // pal(0) = (0, 0, 0), pal(1) = (10, 20, 42), pal(2) = (63, 31, 7)
            BitConverter.GetBytes((short)10).CopyTo(bsv, 7 + 6);
            BitConverter.GetBytes((short)20).CopyTo(bsv, 7 + 8);
            BitConverter.GetBytes((short)42).CopyTo(bsv, 7 + 10);
            BitConverter.GetBytes((short)63).CopyTo(bsv, 7 + 12);
            BitConverter.GetBytes((short)31).CopyTo(bsv, 7 + 14);
            BitConverter.GetBytes((short)7).CopyTo(bsv, 7 + 16);
            session.FileSystem.WriteFile(@"C:\QBASIC\TEST.PAL", bsv, "Image");

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("P1=10,20,42", text);
            Assert.Contains("P2=63,31,7", text);

            Assert.True(session.FileSystem.TryGetFile(@"C:\QBASIC\OUT.PAL", out var saved));
            Assert.Equal(63, BitConverter.ToInt16(saved.Content, 7 + 6));
            Assert.Equal(20, BitConverter.ToInt16(saved.Content, 7 + 8));
            Assert.Equal(42, BitConverter.ToInt16(saved.Content, 7 + 10));
        }

        [Fact]
        public async Task Issue20_BloadIntoUdtArrayWithFixedString_UnpacksStringAndNumericFields()
        {
            const string source = @"
TYPE Rec
   Label AS STRING * 4
   Score AS INTEGER
END TYPE
DIM r(1) AS Rec
DEF SEG = VARSEG(r(0))
BLOAD ""REC.BIN"", 0
PRINT r(0).Label + "":"" + LTRIM$(STR$(r(0).Score))
PRINT r(1).Label + "":"" + LTRIM$(STR$(r(1).Score))
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("UDT_STR_BLOAD.BAS", source);

            var bsv = new byte[7 + 12];
            bsv[0] = 0xFD;
            bsv[5] = 12; bsv[6] = 0;
            System.Text.Encoding.ASCII.GetBytes("ABCD").CopyTo(bsv, 7);
            BitConverter.GetBytes((short)123).CopyTo(bsv, 7 + 4);
            System.Text.Encoding.ASCII.GetBytes("WXYZ").CopyTo(bsv, 7 + 6);
            BitConverter.GetBytes((short)456).CopyTo(bsv, 7 + 10);
            session.FileSystem.WriteFile(@"C:\QBASIC\REC.BIN", bsv, "Data");

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("ABCD:123", text);
            Assert.Contains("WXYZ:456", text);
        }
    }
}
