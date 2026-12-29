using System;
using System.IO;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class SessionResetRegressionTests
    {
        private const string VoxelMenuProgram = @"
1 SCREEN 13: CLS : CLEAR
5 GOTO 1000
1000 PL = 0
1001 FOR I = 100 TO 160: PALETTE I, 65536 * PL: PL = PL + 1: NEXT I
1020 LOCATE 1, 1
1030 PRINT ""Example of Voxel type terrain generation""
1035 PRINT ""written in QuickBasic version 4.5.""
1040 PRINT """": PRINT ""    Select color choice:""
1050 PRINT ""1 - DESERT""
1055 PRINT ""2 - ICE""
1070 PRINT ""3 - EXIT""
1080 R = 100 * RND: KY$ = INKEY$: IF KY$ = ""1"" THEN END
1084 IF KY$ = ""3"" THEN END
1085 GOTO 1080
";

        [Fact]
        public async Task VirtualScreenBuffer_ResetVersion_IncrementsAcrossCoalescedModeSwitches()
        {
            var screen = new VirtualScreenBuffer();
            var cfg = new SystemConfig();

            screen.SetScreenMode(13, forceReset: true);
            var s1 = screen.SnapshotGraphicsFrame(cfg, includePixels: true, includePalette: true);
            Assert.True(s1.IsGraphicsMode);
            Assert.Equal(13, s1.ScreenMode);
            Assert.Equal(320, s1.Width);
            Assert.Equal(200, s1.Height);
            Assert.Equal(320 * 200, s1.Pixels.Length);
            Assert.Equal(768, s1.PaletteRgb.Length);

            // Simulate rapid Reset (mode 0) followed immediately by Run (mode 13) before UI observes mode 0.
            screen.SetScreenMode(0, forceReset: true);
            screen.SetScreenMode(13, forceReset: false);
            var s2 = screen.SnapshotGraphicsFrame(cfg, includePixels: false, includePalette: false);

            Assert.True(s2.IsGraphicsMode);
            Assert.Equal(13, s2.ScreenMode);
            Assert.True(s2.ResetVersion > s1.ResetVersion, "ResetVersion must increase across a 13->0->13 reset cycle.");
            Assert.Empty(s2.Pixels);
            Assert.Empty(s2.PaletteRgb);
            await Task.CompletedTask;
        }

        [Fact]
        public async Task WebQBasicSession_RapidResetAndRerunAsync_AlwaysShowsMenuWithoutBlankScreen()
        {
            var store = new ExportArchiveStore();
            using var session = new WebQBasicSession(store);
            session.LoadProgram("VOXEL.BAS", VoxelMenuProgram);
            var entry = session.ActiveCatalogEntry;
            Assert.NotNull(entry);

            // Reproduce Issue #9: repeatedly run, immediately reset, and re-run.
            for (int cycle = 0; cycle < 15; cycle++)
            {
                await session.StartRunAsync();
                await Task.Delay(cycle % 3 == 0 ? 1 : 5);
                await session.ActivateCatalogEntryAsync(entry, mountToDrive: false);
            }

            await session.StartRunAsync();

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                string text = session.Screen.SnapshotPlainText();
                if (session.Screen.ScreenModeNumber == 13 &&
                    text.Contains("Example of Voxel", StringComparison.OrdinalIgnoreCase) &&
                    text.Contains("3 - EXIT", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                await Task.Delay(15);
            }

            Assert.Equal(13, session.Screen.ScreenModeNumber);
            Assert.Equal(ExecutionStatus.Running, session.Interpreter.Status);
            string finalText = session.Screen.SnapshotPlainText();
            Assert.Contains("Example of Voxel", finalText);
            Assert.Contains("1 - DESERT", finalText);
            Assert.Contains("3 - EXIT", finalText);

            var frame = session.Screen.SnapshotGraphicsFrame(session.Config, includePixels: true, includePalette: true);
            Assert.Contains(frame.Pixels, px => px != 0);

            await session.StopExecutionAsync();
        }

        [Fact]
        public async Task WebQBasicSession_RapidSyncResetAndRerun_DoesNotLeaveBlankOrRunStaleInterpreter()
        {
            var store = new ExportArchiveStore();
            using var session = new WebQBasicSession(store);
            session.LoadProgram("VOXEL.BAS", VoxelMenuProgram);
            var entry = session.ActiveCatalogEntry;
            Assert.NotNull(entry);

            for (int cycle = 0; cycle < 15; cycle++)
            {
                session.StartRun();
                session.ActivateCatalogEntry(entry, mountToDrive: false);
            }

            session.StartRun();

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                string text = session.Screen.SnapshotPlainText();
                if (session.Screen.ScreenModeNumber == 13 &&
                    text.Contains("Example of Voxel", StringComparison.OrdinalIgnoreCase) &&
                    text.Contains("3 - EXIT", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                await Task.Delay(15);
            }

            // Ensure menu stays intact (not wiped by a delayed stale task).
            await Task.Delay(150);

            Assert.Equal(13, session.Screen.ScreenModeNumber);
            Assert.Equal(ExecutionStatus.Running, session.Interpreter.Status);
            string finalText = session.Screen.SnapshotPlainText();
            Assert.Contains("Example of Voxel", finalText);
            Assert.Contains("3 - EXIT", finalText);
            Assert.True(session.Screen.SnapshotGraphicsFrame(session.Config, includePixels: true, includePalette: false).Pixels.Length == 320 * 200);

            await session.StopExecutionAsync();
        }
    }
}
