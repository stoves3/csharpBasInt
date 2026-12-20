using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.sourceSample
{
    public class SampleBasProgram
    {
        public string FileName { get; init; }
        public string Title { get; init; }
        public string Description { get; init; }
        public string SourceCode { get; init; }
    }

    /// <summary>
    /// Loads the embedded CRAZYKNT.BAS text adventure (default starter program)
    /// plus compact educational QBasic demo programs for testing sound, loops, and virtual disk I/O.
    /// </summary>
    public static class SamplePrograms
    {
        public static string LoadCrazyKnightSource()
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("stoves3.basInt.sourceSample.CRAZYKNT.BAS");
            if (stream != null)
            {
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                return Cp437.DecodeBasBytes(ms.ToArray());
            }

            // Fallback to file on disk next to assembly
            string diskPath = Path.Combine(AppContext.BaseDirectory, "CRAZYKNT.BAS");
            if (File.Exists(diskPath))
            {
                return Cp437.DecodeBasBytes(File.ReadAllBytes(diskPath));
            }

            throw new FileNotFoundException("Embedded resource CRAZYKNT.BAS could not be located.");
        }

        public static List<SampleBasProgram> GetBuiltInSamples()
        {
            return new List<SampleBasProgram>
            {
                new SampleBasProgram
                {
                    FileName = "CRAZYKNT.BAS",
                    Title = "A Crazy Knight (1995 Text Adventure)",
                    Description = "Original 965-line QBasic adventure game by Stephen McKisic featuring CP437 box-drawing scenes, blinking titles, SUB/GOSUB architecture, and PC speaker victory music.",
                    SourceCode = LoadCrazyKnightSource()
                },
                new SampleBasProgram
                {
                    FileName = "SPEAKER.BAS",
                    Title = "PC Speaker & Color Demo",
                    Description = "Demonstrates QBasic COLOR 0-31 (including hardware blinking), 14-column PRINT zones, FOR loops, and MML PLAY music synthesis.",
                    SourceCode =
@"CLS
SCREEN 0, 0
COLOR 14
LOCATE 2, 18
PRINT ""PC SPEAKER & CGA/VGA COLOR TEST""
LOCATE 3, 18
PRINT ""================================""
LOCATE 5, 4
FOR C = 1 TO 15
    COLOR C
    PRINT ""COLOR""; C;
    IF C = 5 OR C = 10 THEN PRINT
NEXT C
COLOR 28
LOCATE 10, 20
PRINT ""BLINKING RED ALERT (COLOR 28)!""
COLOR 11
LOCATE 13, 15
PRINT ""Playing classic fanfare on PC Speaker...""
PLAY ""T140 O3 L8 C E G > C4 < G > C2""
COLOR 10
LOCATE 16, 15
PRINT ""Done! Press any key to exit.""
SLEEP
END
"
                },
                new SampleBasProgram
                {
                    FileName = "DISKTEST.BAS",
                    Title = "Virtual DOS Disk I/O Demo",
                    Description = "Demonstrates OPEN, PRINT #, INPUT #, EOF(), and virtual drive letters (C: / D:) inside the simulated DOS filesystem.",
                    SourceCode =
@"CLS
COLOR 11
PRINT ""=== VIRTUAL DOS FILESYSTEM DEMO ===""
PRINT
PRINT ""Writing knight log to C:\QBASIC\QUEST.DAT ...""
OPEN ""C:\QBASIC\QUEST.DAT"" FOR OUTPUT AS #1
PRINT #1, ""SIR ARTHUR""
PRINT #1, ""SCORE: 210""
PRINT #1, ""STATUS: PRINCESS SAVED""
CLOSE #1
COLOR 10
PRINT ""File saved! Reading it back from C:\QBASIC\QUEST.DAT:""
PRINT
COLOR 15
OPEN ""C:\QBASIC\QUEST.DAT"" FOR INPUT AS #1
DO WHILE NOT EOF(1)
    LINE INPUT #1, L$
    PRINT ""  > ""; L$
LOOP
CLOSE #1
PRINT
COLOR 14
PRINT ""Check the Disk Drives tab in PC Internals to inspect QUEST.DAT!""
END
"
                }
            };
        }
    }
}
