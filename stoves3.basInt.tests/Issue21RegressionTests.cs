using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issue21RegressionTests
    {
        [Fact]
        public async Task Issue21_PokeIsSignificantlyFasterThanPsetOn386_AndWritesPixelsCorrectly()
        {
            // 10 rows x 320 cols = 3,200 pixels (~1.0s PSET vs ~0.35s POKE on 386DX @ 33 MHz)
            const string psetSource = @"
DEFINT A-Z
SCREEN 13
FOR y = 0 TO 9
  FOR x = 0 TO 319
    PSET (x, y), 9
  NEXT x
NEXT y
END
";
            const string pokeSource = @"
DEFINT A-Z
SCREEN 13
FOR y = 0 TO 9
  DEF SEG = (&HA000 + 20 * y)
  FOR x = 0 TO 319
    POKE x, 9
  NEXT x
NEXT y
END
";
            using var psetSession = new WebQBasicSession(new ExportArchiveStore());
            psetSession.Config.CpuProfileId = CpuProfileId.Intel386Dx33;
            psetSession.LoadProgram("PSET_BENCH.BAS", psetSource);
            var swPset = Stopwatch.StartNew();
            await psetSession.Interpreter.RunAsync(CancellationToken.None);
            swPset.Stop();

            using var pokeSession = new WebQBasicSession(new ExportArchiveStore());
            pokeSession.Config.CpuProfileId = CpuProfileId.Intel386Dx33;
            pokeSession.LoadProgram("POKE_BENCH.BAS", pokeSource);
            var swPoke = Stopwatch.StartNew();
            await pokeSession.Interpreter.RunAsync(CancellationToken.None);
            swPoke.Stop();

            Assert.True(string.IsNullOrEmpty(psetSession.Interpreter.ErrorMessage), psetSession.Interpreter.ErrorMessage);
            Assert.True(string.IsNullOrEmpty(pokeSession.Interpreter.ErrorMessage), pokeSession.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, psetSession.Interpreter.Status);
            Assert.Equal(ExecutionStatus.Completed, pokeSession.Interpreter.Status);

            // Both methods wrote exact same 3,200 pixels of color 9
            byte[] psetPixels = psetSession.Screen.SnapshotIndexedPixels();
            byte[] pokePixels = pokeSession.Screen.SnapshotIndexedPixels();
            int matched = 0;
            for (int i = 0; i < 3200; i++)
            {
                Assert.Equal(9, psetPixels[i]);
                Assert.Equal(9, pokePixels[i]);
                matched++;
            }
            Assert.Equal(3200, matched);

            // POKE should be meaningfully faster than PSET on 386DX @ 33 MHz (~2.8x target; assert >= 1.8x for CI safety)
            Assert.True(swPset.Elapsed.TotalMilliseconds >= swPoke.Elapsed.TotalMilliseconds * 1.8,
                $"Expected PSET ({swPset.Elapsed.TotalMilliseconds:F0}ms) to be at least 1.8x slower than POKE ({swPoke.Elapsed.TotalMilliseconds:F0}ms) on 386DX @ 33 MHz.");

            // Exact OPS counts remain unskewed by pacing weights
            long psetOps = psetSession.GetTelemetry().InstructionsExecuted;
            long pokeOps = pokeSession.GetTelemetry().InstructionsExecuted;
            Assert.True(pokeOps > psetOps, $"Expected POKE loop OPS ({pokeOps}) > PSET loop OPS ({psetOps}) due to 10 DEF SEG statements.");
        }

        [Fact]
        public void Issue21_WriteVideoMemoryByte_UpdatesSinglePixelWithoutAllocation()
        {
            var screen = new VirtualScreenBuffer();
            screen.SetScreenMode(13, forceReset: true);
            screen.WriteVideoMemoryByte(320 * 5 + 10, 42);
            screen.WriteVideoMemoryByte(-1, 99);
            screen.WriteVideoMemoryByte(64000, 99);

            byte[] pixels = screen.SnapshotIndexedPixels();
            Assert.Equal(42, pixels[320 * 5 + 10]);
            Assert.Equal(0, pixels[0]);
        }
    }
}
