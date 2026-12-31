using System;
using System.Collections.Generic;
using System.Linq;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    public class QBasicHelpEntry
    {
        public string Term { get; init; }
        public string Category { get; init; }
        public string Syntax { get; init; }
        public string Summary { get; init; }
        public string DotNetMapping { get; init; }
        public string Example { get; init; }
        public string RuntimeHint { get; set; }
    }

    /// <summary>
    /// Built-in QBasic 1.1 / QuickBasic 4.5 interactive language reference and .NET interpreter guide.
    /// Powers token hover &amp; click inspection in the BAS code viewer.
    /// </summary>
    public static class QBasicHelpCatalog
    {
        private static readonly Dictionary<string, QBasicHelpEntry> Entries = new(StringComparer.OrdinalIgnoreCase)
        {
            ["DECLARE"] = new QBasicHelpEntry
            {
                Term = "DECLARE SUB / FUNCTION",
                Category = "Procedure Declaration",
                Syntax = "DECLARE SUB name [([parameterlist])]",
                Summary = "Forward-declares a SUB or FUNCTION procedure so QBasic can verify calls and allow calling procedures before their definition appears in the file.",
                DotNetMapping = "Parsed into the program symbol table so bare procedure calls (like MAINMENU) are distinguished from GOTO labels and lowered to private C# methods.",
                Example = "DECLARE SUB MAINMENU ()"
            },
            ["SUB"] = new QBasicHelpEntry
            {
                Term = "SUB ... END SUB",
                Category = "Structured Procedure",
                Syntax = "SUB name [(params)] ... END SUB",
                Summary = "Defines a reusable subroutine with its own local variable scope. Unlike GOSUB, variables inside a SUB are local unless explicitly linked with SHARED.",
                DotNetMapping = "Transpiled to a private C# void method (e.g., private void MAINMENU()) with isolated local variables.",
                Example = "SUB SCOREPRINT\n  SHARED S\n  LOCATE 23, 5: PRINT \"SCORE = \"; S\nEND SUB"
            },
            ["FUNCTION"] = new QBasicHelpEntry
            {
                Term = "FUNCTION ... END FUNCTION",
                Category = "Structured Procedure",
                Syntax = "FUNCTION name [(params)] ... name = value ... END FUNCTION",
                Summary = "Defines a procedure that returns a value by assigning to the function's own name before exiting.",
                DotNetMapping = "Transpiled to a value-returning C# method with an implicit return variable matching the QBasic function name.",
                Example = "FUNCTION DoubleIt(x)\n  DoubleIt = x * 2\nEND FUNCTION"
            },
            ["SHARED"] = new QBasicHelpEntry
            {
                Term = "SHARED",
                Category = "Variable Scoping",
                Syntax = "SHARED variable [, variable2 ...]",
                Summary = "Allows a SUB or FUNCTION to read and modify module-level variables from the main program instead of creating separate local variables.",
                DotNetMapping = "Binds identifiers inside the SUB to private class fields on the transpiled C# class.",
                Example = "SHARED GB, S"
            },
            ["CLS"] = new QBasicHelpEntry
            {
                Term = "CLS",
                Category = "Screen & Video",
                Syntax = "CLS [0 | 1 | 2]",
                Summary = "Clears the active video display page (fills all 80x25 cells with spaces in the current background color) and homes the cursor to row 1, column 1.",
                DotNetMapping = "Calls VirtualScreenBuffer.Cls() in the Web CRT viewer or Console.Clear() in the exported .NET Console app.",
                Example = "CLS"
            },
            ["SCREEN"] = new QBasicHelpEntry
            {
                Term = "SCREEN",
                Category = "Screen & Video",
                Syntax = "SCREEN [mode] [, colorswitch] [, activepage] [, visualpage]",
                Summary = "Sets the PC video adapter display mode and active/visual VRAM pages. SCREEN 0 is 80×25 text (4 pages); SCREEN 7 is 320×200 16-color EGA/VGA (8 pages × 32 KB); SCREEN 13 is 320×200 256-color VGA. Calling SCREEN with the SAME mode preserves all pages and only switches ActivePage (draw target) and VisualPage (CRT output).",
                DotNetMapping = "Reconfigures VirtualScreenBuffer dimensions, multi-page VRAM banks, palette, and Video RAM telemetry according to the selected monitor hardware.",
                Example = "SCREEN 7, 0, 2, 0  ' Draw on Page 2 while displaying Page 0"
            },
            ["COLOR"] = new QBasicHelpEntry
            {
                Term = "COLOR",
                Category = "Screen & Video",
                Syntax = "COLOR [foreground] [, background] [, border]",
                Summary = "Sets active text drawing colors in SCREEN 0. Colors 0-15 are standard IBM CGA/VGA colors; adding 16 (values 16-31) enables hardware text blinking (e.g. COLOR 20 = blinking red, COLOR 26 = blinking light green).",
                DotNetMapping = "Updates active foreground/background palette indices and blink attribute bit on VirtualScreenBuffer.",
                Example = "COLOR 26  ' Blinking Light Green (10 + 16)"
            },
            ["LOCATE"] = new QBasicHelpEntry
            {
                Term = "LOCATE",
                Category = "Screen & Video",
                Syntax = "LOCATE [row] [, col] [, cursor] [, start] [, stop]",
                Summary = "Moves the hardware text cursor to a 1-based row (1-25) and column (1-80) on the screen. Omitting either row or column preserves its current coordinate.",
                DotNetMapping = "Calls VirtualScreenBuffer.Locate(row, col) or Console.SetCursorPosition(col - 1, row - 1).",
                Example = "LOCATE 10, 20"
            },
            ["PRINT"] = new QBasicHelpEntry
            {
                Term = "PRINT",
                Category = "Screen & File Output",
                Syntax = "PRINT [#filenum,] [expr] [, | ;] ...",
                Summary = "Writes text or numbers to the screen (or a file #). Commas (,) advance to the next 14-column print zone; semicolons (;) concatenate directly and suppress the trailing newline; bare PRINT outputs a blank line.",
                DotNetMapping = "Maps to PRINT_VAL(), PRINT_ZONE() (14-col tab), and PRINT_LINE() on the QBasic .NET runtime.",
                Example = "PRINT , \"SCORE = \"; S"
            },
            ["INPUT"] = new QBasicHelpEntry
            {
                Term = "INPUT",
                Category = "Keyboard & File Input",
                Syntax = "INPUT [\"prompt\" ; | ,] var1 [, var2 ...]",
                Summary = "Pauses program execution, displays the optional prompt (adding '? ' when followed by ';'), and reads a line from the keyboard into one or more variables.",
                DotNetMapping = "Awaits IQBasicHost.ReadLineAsync() in Blazor (without blocking the browser) or Console.ReadLine() in Console apps.",
                Example = "INPUT \"WHAT IS YOUR NAME, BRAVE KNIGHT\"; N$"
            },
            ["INKEY$"] = new QBasicHelpEntry
            {
                Term = "INKEY$",
                Category = "Keyboard Input",
                Syntax = "k$ = INKEY$",
                Summary = "Non-blocking keyboard poll! Returns a 1-character string if a key is waiting in the BIOS keyboard buffer, or an empty string \"\" immediately if no key was pressed.",
                DotNetMapping = "Polls IQBasicHost.PollKey() (browser keyboard queue or Console.KeyAvailable) so menus & games stay responsive.",
                Example = "A$ = INKEY$"
            },
            ["SLEEP"] = new QBasicHelpEntry
            {
                Term = "SLEEP",
                Category = "Timing & Control",
                Syntax = "SLEEP [seconds]",
                Summary = "Suspends execution for the given number of seconds — OR wakes up immediately if the user presses any key. With no argument, waits indefinitely for a keypress.",
                DotNetMapping = "Async interruptible delay that honors Pause/Resume, breakpoints, and the CPU/Sleep timing toggle.",
                Example = "SLEEP 2"
            },
            ["PLAY"] = new QBasicHelpEntry
            {
                Term = "PLAY",
                Category = "PC Speaker Audio",
                Syntax = "PLAY commandstring$",
                Summary = "Plays music on the IBM PC internal speaker using QBasic Music Macro Language (MML): notes A-G, sharps #/+, flats -, octave O0-O6, length L1-L64, tempo T32-T255, and rests P1-P64.",
                DotNetMapping = "Parsed by MmlParser into frequency/duration events synthesized via Web Audio API square-wave oscillator in the Web viewer.",
                Example = "PLAY \"O2B-3B-16B-16P8\""
            },
            ["SOUND"] = new QBasicHelpEntry
            {
                Term = "SOUND",
                Category = "PC Speaker Audio",
                Syntax = "SOUND frequency, duration",
                Summary = "Generates a square-wave tone on the PC speaker at frequency (37-32767 Hz) for duration clock ticks (18.2 ticks = 1 second).",
                DotNetMapping = "Emits a SpeakerToneEvent to the Web Audio PC Speaker synthesizer.",
                Example = "SOUND 440, 9.1"
            },
            ["BEEP"] = new QBasicHelpEntry
            {
                Term = "BEEP",
                Category = "PC Speaker Audio",
                Syntax = "BEEP",
                Summary = "Sounds the classic 800 Hz IBM PC speaker beep for ~200ms.",
                DotNetMapping = "Emits an 800 Hz SpeakerToneEvent.",
                Example = "BEEP"
            },
            ["VAL"] = new QBasicHelpEntry
            {
                Term = "VAL",
                Category = "Conversion Function",
                Syntax = "VAL(stringexpression$)",
                Summary = "Converts the leading numeric characters of a string into a number. Returns 0 cleanly for empty or non-numeric strings (critical when combined with INKEY$).",
                DotNetMapping = "Handled by QBasicLibrary.Val() with safe non-throwing QBasic parsing.",
                Example = "A = VAL(A$)"
            },
            ["UCASE$"] = new QBasicHelpEntry
            {
                Term = "UCASE$",
                Category = "String Function",
                Syntax = "UCASE$(stringexpression$)",
                Summary = "Returns a copy of the string with all lowercase ASCII letters converted to uppercase.",
                DotNetMapping = "Maps to string.ToUpperInvariant() via UCASE_STR().",
                Example = "N$ = UCASE$(N$)"
            },
            ["LCASE$"] = new QBasicHelpEntry
            {
                Term = "LCASE$",
                Category = "String Function",
                Syntax = "LCASE$(stringexpression$)",
                Summary = "Returns a copy of the string with all uppercase ASCII letters converted to lowercase.",
                DotNetMapping = "Maps to string.ToLowerInvariant() via LCASE_STR().",
                Example = "s$ = LCASE$(s$)"
            },
            ["GOTO"] = new QBasicHelpEntry
            {
                Term = "GOTO",
                Category = "Control Flow",
                Syntax = "GOTO label | linenumber",
                Summary = "Unconditionally transfers execution to a named label (e.g. GAME:) or line number within the same module or SUB.",
                DotNetMapping = "Lowers directly to C# goto LBL_NAME; inside the transpiled method.",
                Example = "GOTO CHOICE1"
            },
            ["GOSUB"] = new QBasicHelpEntry
            {
                Term = "GOSUB ... RETURN",
                Category = "Control Flow",
                Syntax = "GOSUB label ... label: ... RETURN",
                Summary = "Legacy BASIC subroutine jump: pushes the current return location onto the call stack and jumps to label until RETURN pops back. Shares all local variables of its enclosing block.",
                DotNetMapping = "Transpiled cleanly into C# local functions (e.g. void GOSUB_LEFTPICTURE1()) so variable sharing is preserved!",
                Example = "GOSUB LEFTPICTURE1"
            },
            ["RETURN"] = new QBasicHelpEntry
            {
                Term = "RETURN",
                Category = "Control Flow",
                Syntax = "RETURN [label]",
                Summary = "Returns control from a GOSUB subroutine to the statement immediately following the GOSUB call.",
                DotNetMapping = "Maps to C# return; inside the generated local GOSUB function.",
                Example = "RETURN"
            },
            ["IF"] = new QBasicHelpEntry
            {
                Term = "IF ... THEN ... [ELSE]",
                Category = "Conditional Branching",
                Syntax = "IF condition THEN stmt1 [: stmt2] [ELSE stmt3]",
                Summary = "Evaluates a condition (0 = false, non-zero = true). In single-line QBasic IF statements, ALL colon-separated statements after THEN are executed only when the condition is true!",
                DotNetMapping = "Transpiled to C# if (...) { ... } else { ... } blocks.",
                Example = "IF A = 1 THEN WARNING: GOTO GAME"
            },
            ["THEN"] = new QBasicHelpEntry
            {
                Term = "THEN",
                Category = "Conditional Branching",
                Syntax = "IF condition THEN ...",
                Summary = "Introduces the true branch of an IF or ELSEIF statement.",
                DotNetMapping = "Maps to the opening block of a C# if statement.",
                Example = "IF SW <> 1 THEN PRINT \"Sword!\""
            },
            ["SELECT"] = new QBasicHelpEntry
            {
                Term = "SELECT CASE ... END SELECT",
                Category = "Conditional Branching",
                Syntax = "SELECT CASE expr\n  CASE val | IS op val | a TO b\n  CASE ELSE\nEND SELECT",
                Summary = "Multi-way conditional dispatch supporting exact matches, ranges (1 TO 5), relational comparisons (CASE IS = \"Y\"), and fallback CASE ELSE.",
                DotNetMapping = "Transpiled to a structured C# if / else if / else chain evaluating the test expression once.",
                Example = "SELECT CASE D\n  CASE 1: WIMPEND\n  CASE ELSE: GOTO CHOICE1\nEND SELECT"
            },
            ["CASE"] = new QBasicHelpEntry
            {
                Term = "CASE / CASE IS / CASE ELSE",
                Category = "Conditional Branching",
                Syntax = "CASE expr [, expr2] | CASE IS = expr | CASE ELSE",
                Summary = "Defines a branch inside a SELECT CASE block.",
                DotNetMapping = "Lowers to C# equality/range comparison against the cached SELECT test variable.",
                Example = "CASE IS = \"N\""
            },
            ["END"] = new QBasicHelpEntry
            {
                Term = "END",
                Category = "Control Flow & Program Exit",
                Syntax = "END | END SUB | END FUNCTION | END IF | END SELECT",
                Summary = "Standalone END immediately terminates the entire QBasic program (even when called inside a SUB!) and closes all files. Paired with SUB/IF/SELECT it closes that block.",
                DotNetMapping = "Standalone END raises QBasicProgramEndedException / FlowSignal.EndProgram to halt cleanly.",
                Example = "END"
            },
            ["FOR"] = new QBasicHelpEntry
            {
                Term = "FOR ... TO ... [STEP] ... NEXT",
                Category = "Loops",
                Syntax = "FOR counter = start TO end [STEP increment] ... NEXT",
                Summary = "Counted loop repeating while counter is within [start, end].",
                DotNetMapping = "Transpiled to a standard C# for loop.",
                Example = "FOR I = 1 TO 10: PRINT I: NEXT I"
            },
            ["DO"] = new QBasicHelpEntry
            {
                Term = "DO ... LOOP [WHILE | UNTIL]",
                Category = "Loops",
                Syntax = "DO [WHILE|UNTIL cond] ... LOOP [WHILE|UNTIL cond]",
                Summary = "General pre-test or post-test loop; can be exited early with EXIT DO.",
                DotNetMapping = "Transpiled to C# while / do-while loops.",
                Example = "DO: K$ = INKEY$: LOOP UNTIL K$ <> \"\""
            },
            ["DIM"] = new QBasicHelpEntry
            {
                Term = "DIM [SHARED]",
                Category = "Memory & Arrays",
                Syntax = "DIM [SHARED] name[(bounds)] [AS type]",
                Summary = "Declares variables or allocates arrays in DGROUP / heap memory. DIM SHARED makes variables visible across all SUBs and FUNCTIONs.",
                DotNetMapping = "Allocates typed variables or dictionary-backed multi-dimensional arrays in .NET.",
                Example = "DIM SHARED Inventory$(10)"
            },
            ["OPEN"] = new QBasicHelpEntry
            {
                Term = "OPEN",
                Category = "Disk & File I/O",
                Syntax = "OPEN filename$ FOR INPUT|OUTPUT|APPEND|BINARY AS #n",
                Summary = "Opens a file on the simulated DOS filesystem (e.g. C:\\DATA\\SCORES.DAT) and binds it to file handle #n.",
                DotNetMapping = "Wired to VirtualFileSystem in Web Studio (respecting configured drive letters) or System.IO.File in exported console apps.",
                Example = "OPEN \"C:\\SCORES.DAT\" FOR INPUT AS #1"
            },
            ["CLOSE"] = new QBasicHelpEntry
            {
                Term = "CLOSE",
                Category = "Disk & File I/O",
                Syntax = "CLOSE [#n [, #m ...]]",
                Summary = "Flushes buffers and closes one or more open file handles (or all open files if no handle is given).",
                DotNetMapping = "Flushes written bytes back to VirtualFileSystem and releases the handle.",
                Example = "CLOSE #1"
            },
            ["AND"] = new QBasicHelpEntry
            {
                Term = "AND",
                Category = "Logical / Bitwise Operator",
                Syntax = "expr1 AND expr2",
                Summary = "Logical/bitwise conjunction. Because QBasic represents True as -1 (all 1-bits) and False as 0, bitwise AND acts identically to boolean AND on comparisons.",
                DotNetMapping = "Transpiled to C# && in boolean conditions and bitwise & in numeric expressions.",
                Example = "IF E = 5 AND GB = 1 AND SW <> 1 THEN ROCKGOBOOM"
            },
            ["OR"] = new QBasicHelpEntry
            {
                Term = "OR",
                Category = "Logical / Bitwise Operator",
                Syntax = "expr1 OR expr2",
                Summary = "Logical/bitwise disjunction returning true (-1) if either operand is non-zero.",
                DotNetMapping = "Transpiled to C# || in boolean conditions.",
                Example = "IF A = 1 OR A = 2 THEN GOTO MENU"
            },
            ["<>"] = new QBasicHelpEntry
            {
                Term = "<> (Not Equal)",
                Category = "Comparison Operator",
                Syntax = "expr1 <> expr2",
                Summary = "Tests inequality between two numbers or strings, returning -1 (True) if different or 0 (False) if equal.",
                DotNetMapping = "Transpiled directly to C# !=.",
                Example = "IF SW <> 1 THEN PRINT \"Sword is still in stone\""
            },
            ["="] = new QBasicHelpEntry
            {
                Term = "= (Assign or Equal)",
                Category = "Operator",
                Syntax = "var = expr   OR   IF a = b THEN ...",
                Summary = "Dual-purpose in QBasic: performs variable assignment at statement level, and equality testing inside expressions/conditions.",
                DotNetMapping = "Parser disambiguates into C# = (assignment) vs == (equality comparison).",
                Example = "S = S + 10"
            },
            [","] = new QBasicHelpEntry
            {
                Term = ", (Comma / Print Zone)",
                Category = "Separator",
                Syntax = "PRINT , \"Indented text\"",
                Summary = "In PRINT statements, each comma advances the cursor to the next 14-column print zone (columns 1, 15, 29, 43, 57...). Elsewhere, separates arguments or variables.",
                DotNetMapping = "Calls VirtualScreenBuffer.PrintZoneAdvance() (PRINT_ZONE()).",
                Example = "PRINT , , \"WELCOME, SIR \"; N$"
            },
            [";"] = new QBasicHelpEntry
            {
                Term = "; (Semicolon)",
                Category = "Separator",
                Syntax = "PRINT \"SCORE = \"; S",
                Summary = "In PRINT, concatenates items immediately without moving to the next print zone, and when placed at the end suppresses the newline. In INPUT, appends '? ' to the prompt.",
                DotNetMapping = "Keeps cursor on the same line without advancing print zones.",
                Example = "PRINT \"SCORE = \"; S"
            },
            [":"] = new QBasicHelpEntry
            {
                Term = ": (Statement Separator / Label)",
                Category = "Syntax Punctuation",
                Syntax = "stmt1 : stmt2   OR   LABEL:",
                Summary = "Allows multiple QBasic statements on a single line (e.g., CLS : COLOR 11), or marks a jump target label at the start of a line (e.g., CHOICE1:).",
                DotNetMapping = "Splits statements into individual C# statements or C# goto labels.",
                Example = "PRINT \"WELCOME\": SLEEP 2: CLS"
            },
            ["LEFT$"] = new QBasicHelpEntry { Term = "LEFT$", Category = "String Function", Syntax = "LEFT$(s$, n)", Summary = "Returns the leftmost n characters of s$.", DotNetMapping = "Maps to s.Substring(0, n) via LEFT_STR().", Example = "LEFT$(\"KNIGHT\", 3) ' \"KNI\"" },
            ["RIGHT$"] = new QBasicHelpEntry { Term = "RIGHT$", Category = "String Function", Syntax = "RIGHT$(s$, n)", Summary = "Returns the rightmost n characters of s$.", DotNetMapping = "Maps to RIGHT_STR(s, n).", Example = "RIGHT$(\"KNIGHT\", 3) ' \"GHT\"" },
            ["MID$"] = new QBasicHelpEntry { Term = "MID$", Category = "String Function", Syntax = "MID$(s$, start [, length])", Summary = "Extracts a substring starting at 1-based position start.", DotNetMapping = "Maps to MID_STR(s, start, len).", Example = "MID$(\"QBASIC\", 2, 5) ' \"BASIC\"" },
            ["LEN"] = new QBasicHelpEntry { Term = "LEN", Category = "String Function", Syntax = "LEN(s$)", Summary = "Returns the character length of a string.", DotNetMapping = "Maps to s.Length.", Example = "LEN(N$)" },
            ["CHR$"] = new QBasicHelpEntry { Term = "CHR$", Category = "String / CP437 Function", Syntax = "CHR$(code)", Summary = "Returns the 1-character IBM CP437 glyph for ASCII code 0-255 (e.g. CHR$(219) = █).", DotNetMapping = "Uses Cp437.ByteToUnicode((byte)code).", Example = "PRINT CHR$(218); CHR$(196); CHR$(191)" },
            ["ASC"] = new QBasicHelpEntry { Term = "ASC", Category = "String / CP437 Function", Syntax = "ASC(s$)", Summary = "Returns the CP437 byte code (0-255) of the first character of s$.", DotNetMapping = "Uses Cp437.UnicodeToCp437Byte(s[0]).", Example = "ASC(\"A\") ' 65" },
            ["RND"] = new QBasicHelpEntry { Term = "RND", Category = "Math Function", Syntax = "RND[(n)]", Summary = "Returns a pseudo-random single-precision number in [0, 1).", DotNetMapping = "Maps to System.Random.NextDouble().", Example = "INT(RND * 6) + 1" },
            ["INT"] = new QBasicHelpEntry { Term = "INT", Category = "Math Function", Syntax = "INT(x)", Summary = "Returns the largest integer less than or equal to x (floor).", DotNetMapping = "Maps to Math.Floor(x).", Example = "INT(3.7) ' 3" },
            ["TIMER"] = new QBasicHelpEntry { Term = "TIMER", Category = "System Function", Syntax = "TIMER", Summary = "Returns the number of seconds elapsed since midnight.", DotNetMapping = "Maps to DateTime.Now.TimeOfDay.TotalSeconds.", Example = "RANDOMIZE TIMER" },
            ["TYPE"] = new QBasicHelpEntry { Term = "TYPE ... END TYPE", Category = "User-Defined Type", Syntax = "TYPE typename\n  field AS INTEGER | STRING | ...\nEND TYPE", Summary = "Defines a structured record type (like a C struct) whose fields are accessed with dot notation (e.g. queen.x, bees(i).xd).", DotNetMapping = "Transpiled into a C# class with typed fields and passed ByRef to SUB procedures.", Example = "TYPE bee\n  x AS INTEGER\n  y AS INTEGER\nEND TYPE" },
            ["DEFINT"] = new QBasicHelpEntry { Term = "DEFINT", Category = "Default Type Range", Syntax = "DEFINT letter1-letter2", Summary = "Sets all untyped variables starting with letters in the specified range (e.g. A-Z) to default to 16-bit INTEGER.", DotNetMapping = "Recorded in QBasicProgram.DefaultLetterTypes so untyped numeric variables coerce to integer.", Example = "DEFINT A-Z" },
            ["PSET"] = new QBasicHelpEntry { Term = "PSET", Category = "Pixel Graphics", Syntax = "PSET [STEP](x, y) [, color]", Summary = "Draws a single pixel at (x, y) on the active graphics screen (e.g. SCREEN 13 320x200 256-color framebuffer).", DotNetMapping = "Writes directly to VirtualScreenBuffer's indexed pixel framebuffer rendered on HTML5 Canvas.", Example = "PSET (b.x, b.y), 14" },
            ["LINE"] = new QBasicHelpEntry { Term = "LINE", Category = "Pixel Graphics", Syntax = "LINE [(x1, y1)]-(x2, y2) [, color [, B | BF]]", Summary = "Draws a line, unfilled box (B), or filled rectangle (BF) in the active graphics screen mode.", DotNetMapping = "Rasterized with Bresenham's algorithm or rectangle fill into VirtualScreenBuffer.", Example = "LINE (20, 40)-(300, 175), 9, B" },
            ["CIRCLE"] = new QBasicHelpEntry { Term = "CIRCLE", Category = "Pixel Graphics", Syntax = "CIRCLE (x, y), radius [, color]", Summary = "Draws a circle or ellipse centered at (x, y) with the specified pixel radius.", DotNetMapping = "Rasterized using midpoint circle algorithm onto VirtualScreenBuffer.", Example = "CIRCLE (160, 100), 40, 11" },
            ["PAINT"] = new QBasicHelpEntry { Term = "PAINT", Category = "Pixel Graphics", Syntax = "PAINT (x, y) [, fillColor [, borderColor]]", Summary = "Flood-fills an enclosed graphics region starting at pixel (x, y) until borderColor is reached.", DotNetMapping = "Executes a scanline flood-fill on VirtualScreenBuffer's pixel buffer.", Example = "PAINT (160, 100), 4, 15" },
            ["POINT"] = new QBasicHelpEntry { Term = "POINT", Category = "Pixel Graphics Function", Syntax = "c = POINT(x, y)", Summary = "Reads and returns the current palette color index (0-255) of pixel (x, y) from Video RAM.", DotNetMapping = "Calls VirtualScreenBuffer.GetPixelColor(x, y).", Example = "col = POINT(x, y)" },
            ["GET"] = new QBasicHelpEntry { Term = "GET (Graphics)", Category = "Sprite & Blitting", Syntax = "GET (x1, y1)-(x2, y2), array", Summary = "Captures a rectangular pixel region from Video RAM into an array in QBasic binary sprite format (4-byte width/height header + pixel bytes).", DotNetMapping = "Calls VirtualScreenBuffer.CaptureSpriteBytes() into the array's binary sprite buffer.", Example = "GET (33, 32)-(48, 47), PICTURE" },
            ["PUT"] = new QBasicHelpEntry { Term = "PUT (Graphics)", Category = "Sprite & Blitting", Syntax = "PUT (x, y), array [, PSET | PRESET | XOR | OR | AND]", Summary = "Blits a captured or BLOAD'ed sprite array onto the graphics screen at (x, y). Defaults to XOR mode if action is omitted.", DotNetMapping = "Calls VirtualScreenBuffer.BlitSpriteBytes() with PSET/XOR/OR/AND pixel blending.", Example = "PUT (X, Y), MANT, PSET" },
            ["BSAVE"] = new QBasicHelpEntry { Term = "BSAVE", Category = "Binary Memory / Sprite I/O", Syntax = "BSAVE filename$, offset, length", Summary = "Saves raw bytes from the active DEF SEG memory segment (e.g. a sprite array or VGA A000h screen) to disk with the 7-byte 0xFD DOS BSAVE header.", DotNetMapping = "Writes an authentic 0xFD-headed binary file directly into VirtualFileSystem.", Example = "DEF SEG = VARSEG(PICTURE(1)): BSAVE \"TILE.SQR\", VARPTR(PICTURE(1)), 260" },
            ["BLOAD"] = new QBasicHelpEntry { Term = "BLOAD", Category = "Binary Memory / Sprite I/O", Syntax = "BLOAD filename$ [, offset]", Summary = "Loads a BSAVE-format binary file (such as .SQR tiles or .PIC sprites) from disk into the active DEF SEG array or VGA video RAM.", DotNetMapping = "Reads from VirtualFileSystem, parses the 0xFD BSAVE header, and populates the target array or framebuffer.", Example = "DEF SEG = VARSEG(tile(1)): BLOAD \"GRASS.SQR\", VARPTR(tile(1))" },
            ["DEF"] = new QBasicHelpEntry { Term = "DEF SEG / DEF FN", Category = "Memory Segment & Inline Functions", Syntax = "DEF SEG [= segment]   OR   DEF FNname(params) = expr", Summary = "DEF SEG sets the 16-bit memory segment for BSAVE/BLOAD/PEEK/POKE. DEF FN defines a fast inline or multi-line user function (e.g. DEF Fnr (X) = INT(RND * X) + 1).", DotNetMapping = "DEF SEG maps virtual segment IDs; DEF FN compiles into a callable FUNCTION in QBasicProgram.Procedures.", Example = "DEF Fnr (X) = INT(RND * X) + 1" },
            ["PCOPY"] = new QBasicHelpEntry
            {
                Term = "PCOPY",
                Category = "Video Pages & Double Buffering",
                Syntax = "PCOPY sourcePage, destPage",
                Summary = "Copies an entire Video RAM page (pixels and text cells) from sourcePage to destPage. Games like BALLOONX.BAS draw each frame invisibly on an off-screen ActivePage (e.g. Page 2) while Page 0 is shown on the CRT, then call PCOPY 2, 0 for smooth, flicker-free double-buffered animation!",
                DotNetMapping = "Calls VirtualScreenBuffer.CopyPage(src, dst) across simulated per-page VRAM banks (e.g. 8 pages × 32 KB in SCREEN 7) and updates live page-swap stats in Video RAM & Text Area.",
                Example = "SCREEN 7, 0, 2, 0 : PCOPY 1, 2 : ... : PCOPY 2, 0"
            },
            ["DATA"] = new QBasicHelpEntry
            {
                Term = "DATA",
                Category = "Embedded Program Data",
                Syntax = "DATA value1 [, value2 ...]",
                Summary = "Embeds constant numeric, hexadecimal (&H....), or string values directly inside the .BAS source (commonly used to store inline sprite/image bytes, level maps, and messages).",
                DotNetMapping = "Parsed into QBasicProgram.DataItems (emitted as _dataTable in C#) and packed into authentic little-endian raw sprite bytes when numeric arrays are passed to PUT.",
                Example = "DATA &H0005, &H0007, &H8888, &H8888"
            },
            ["READ"] = new QBasicHelpEntry
            {
                Term = "READ",
                Category = "Embedded Program Data",
                Syntax = "READ variable1 [, variable2 ...]",
                Summary = "Reads the next value(s) sequentially from the program's DATA statements into variables or array elements, advancing the internal DATA pointer.",
                DotNetMapping = "Reads from QBasicProgram.DataItems / _dataTable (READ_NUM() / READ_STR()), honoring array element types even under DEFINT A-Z.",
                Example = "FOR I = 1 TO 16 : READ Torpm(I) : NEXT"
            },
            ["RESTORE"] = new QBasicHelpEntry
            {
                Term = "RESTORE",
                Category = "Embedded Program Data",
                Syntax = "RESTORE [label | linenumber]",
                Summary = "Resets the DATA read pointer back to the start of the program's DATA statements, or to a specific labeled DATA block.",
                DotNetMapping = "Resets QBasicInterpreter._dataPointer / RESTORE(label) using DataLabelOffsets.",
                Example = "RESTORE SpriteData"
            },
            ["OPTION"] = new QBasicHelpEntry
            {
                Term = "OPTION BASE",
                Category = "Memory & Arrays",
                Syntax = "OPTION BASE 0 | 1",
                Summary = "Sets the default lower bound (0 or 1) for array dimensions declared without an explicit TO range (e.g. DIM Title(548) allocates indices 1..548 under OPTION BASE 1, avoiding a stray 0th word in sprite headers).",
                DotNetMapping = "Recorded in QBasicProgram.OptionBase and applied automatically when allocating arrays and packing sprite buffers.",
                Example = "OPTION BASE 1"
            },
            ["INPUT$"] = new QBasicHelpEntry
            {
                Term = "INPUT$",
                Category = "Keyboard & File Input",
                Syntax = "s$ = INPUT$(n [, #filenum])",
                Summary = "Blocks and reads exactly n raw characters directly from the keyboard (without echoing or requiring Enter) or from an open file handle #filenum.",
                DotNetMapping = "Waits asynchronously on the Web CRT keyboard buffer (honoring Pause/Stop) or reads n bytes from QBasicFileManager.",
                Example = "A$ = INPUT$(1)"
            },
            ["VARSEG"] = new QBasicHelpEntry { Term = "VARSEG", Category = "Memory Function", Syntax = "seg = VARSEG(variable)", Summary = "Returns the memory segment address of a variable or array element, paired with DEF SEG for BSAVE/BLOAD.", DotNetMapping = "Returns the array's virtual segment handle inside QBasicInterpreter.", Example = "DEF SEG = VARSEG(PICTURE(1))" },
            ["VARPTR"] = new QBasicHelpEntry { Term = "VARPTR", Category = "Memory Function", Syntax = "off = VARPTR(variable)", Summary = "Returns the byte offset of a variable or array element within its memory segment.", DotNetMapping = "Returns the byte offset within the virtual array buffer.", Example = "BLOAD file$, VARPTR(tile(1))" },
            ["PEEK"] = new QBasicHelpEntry { Term = "PEEK", Category = "Memory Function", Syntax = "b = PEEK(offset)", Summary = "Reads a single byte from the active DEF SEG memory segment (20-bit real-mode address seg*16 + off, or an array's VARSEG buffer). Commonly used to inspect BIOS Data Area values like video mode (&H49), hard drives (&H75), timer ticks (&H6C), and keyboard flags (&H0417).", DotNetMapping = "Reads live PcMemoryMap real-mode RAM/BIOS/VRAM or array byte buffers inside QBasicInterpreter.", Example = "DEF SEG = &H40 : PRINT PEEK(&H49)" },
            ["POKE"] = new QBasicHelpEntry { Term = "POKE", Category = "Direct Memory Write", Syntax = "POKE offset, byteValue", Summary = "Writes a single byte (0–255) directly to offset in the active DEF SEG memory segment—used to toggle BIOS Caps Lock (&H0417), write directly to VGA/text VRAM (&HA000/&HB800), or manipulate sprite arrays via VARSEG/VARPTR.", DotNetMapping = "Writes to PcMemoryMap real-mode RAM/BIOS/VRAM or directly mutates the target array's raw byte buffer.", Example = "DEF SEG = 0 : POKE &H0417, PEEK(&H0417) OR &H40" },
            ["OUT"] = new QBasicHelpEntry { Term = "OUT", Category = "Hardware I/O Port", Syntax = "OUT port, byteValue", Summary = "Sends a byte directly to an x86 hardware I/O port—commonly used to program VGA DAC palette colors via ports &H3C8 (index) and &H3C9 (R, G, B 0–63).", DotNetMapping = "Handled by PcMemoryMap.HandleOutPort() to update the live VirtualScreenBuffer VGA palette.", Example = "OUT &H3C8, c : OUT &H3C9, r : OUT &H3C9, g : OUT &H3C9, b" },
            ["WAIT"] = new QBasicHelpEntry { Term = "WAIT", Category = "Hardware I/O Port", Syntax = "WAIT port, andMask [, xorMask]", Summary = "Pauses execution until an x86 hardware port matches the bitmask—classically WAIT &H3DA, 8 to synchronize graphics drawing with VGA vertical retrace (VSync).", DotNetMapping = "Acknowledged cleanly as a VSync synchronization point during frame rendering.", Example = "WAIT &H3DA, 8" },
            ["$INCLUDE"] = new QBasicHelpEntry { Term = "$INCLUDE", Category = "QuickBASIC Metacommand", Syntax = "'$INCLUDE: 'filename.bi'", Summary = "Includes a QuickBASIC header/include file (.BI) containing TYPE definitions, DECLARE SUB/FUNCTION prototypes, CONSTs, and COMMON SHARED variables.", DotNetMapping = "Resolved by QBasicModuleLinker from the VirtualFileSystem and linked into the AST.", Example = "'$INCLUDE: 'WETSPOT2.BI'" },
            ["$DYNAMIC"] = new QBasicHelpEntry { Term = "$DYNAMIC", Category = "QuickBASIC Metacommand", Syntax = "'$DYNAMIC", Summary = "Marks subsequent DIM arrays as dynamic (heap-allocated and resizable via REDIM/ERASE).", DotNetMapping = "Recorded in QBasicProgram.MetaCommands and sets DynamicArraysDefault.", Example = "'$DYNAMIC" },
            ["$STATIC"] = new QBasicHelpEntry { Term = "$STATIC", Category = "QuickBASIC Metacommand", Syntax = "'$STATIC", Summary = "Restores static array allocation mode for subsequent DIM declarations.", DotNetMapping = "Recorded in QBasicProgram.MetaCommands.", Example = "REM $STATIC" },
            ["BYVAL"] = new QBasicHelpEntry { Term = "BYVAL", Category = "Procedure / Machine Call", Syntax = "CALL ABSOLUTE(BYVAL arg, ..., offset)", Summary = "Passes an argument by value (16-bit integer word) rather than by near-pointer reference, used by CALL ABSOLUTE machine-code routines.", DotNetMapping = "Evaluated to a 16-bit word and pushed directly onto the X86Cpu stack.", Example = "CALL ABSOLUTE(BYVAL handle, SADD(AsmCode(6)))" },
            ["REDIM"] = new QBasicHelpEntry { Term = "REDIM", Category = "Memory & Arrays", Syntax = "REDIM [SHARED] array(bounds) [AS type]", Summary = "Dynamically allocates or resizes an array at runtime (often paired with ON ERROR GOTO to auto-size GET sprite buffers as in ANIMATE.BAS).", DotNetMapping = "Reallocates ArrayStorage bounds and binary sprite buffer inside QBasicInterpreter.", Example = "REDIM cir(sizer)" },
            ["HEX$"] = new QBasicHelpEntry { Term = "HEX$", Category = "Conversion Function", Syntax = "h$ = HEX$(number)", Summary = "Converts an integer into an uppercase hexadecimal string (useful for displaying segment:offset memory addresses and raw byte dumps).", DotNetMapping = "Maps to long.ToString(\"X\") via HEX_STR().", Example = "PRINT HEX$(segment); \":\"; HEX$(offset)" },
            ["RUN"] = new QBasicHelpEntry { Term = "RUN", Category = "Program Chaining", Syntax = "RUN [filename$]", Summary = "Clears variables and immediately loads and runs another .BAS program (used by multi-module suites like LAUNCHER.BAS -> PIXPAINT.BAS / RUNRPG.BAS).", DotNetMapping = "Resolves the target .BAS from VirtualFileSystem or ProgramCatalog and seamlessly chains execution.", Example = "RUN \"pixpaint.bas\"" },
            ["SHELL"] = new QBasicHelpEntry { Term = "SHELL", Category = "MS-DOS Command", Syntax = "SHELL [command$]", Summary = "Executes an MS-DOS command such as listing sprite files (DIR /B *.SQR > flist.tmp) or deleting temporary files (ERASE flist.tmp).", DotNetMapping = "Emulated safely in-memory against VirtualFileSystem (DIR /B >, ERASE/DEL, COPY).", Example = "SHELL \"dir/b *.sqr > flist.tmp\"" },
            ["ON"] = new QBasicHelpEntry { Term = "ON ERROR GOTO", Category = "Error Handling", Syntax = "ON ERROR GOTO label | 0", Summary = "Installs a runtime error trap label (or disables trapping with 0) so missing files or I/O errors can be handled cleanly with RESUME.", DotNetMapping = "Installs an error jump label on QBasicInterpreter supporting ERR, ERL, and RESUME.", Example = "ON ERROR GOTO errorhandler" },
            ["RESUME"] = new QBasicHelpEntry { Term = "RESUME", Category = "Error Handling", Syntax = "RESUME [NEXT | label]", Summary = "Exits an ON ERROR handler and resumes execution at the failing statement, the next statement (RESUME NEXT), or a specific label.", DotNetMapping = "Clears error handler state and restores instruction pointer.", Example = "RESUME NEXT" },
            ["INTERRUPT"] = new QBasicHelpEntry { Term = "CALL INTERRUPT (QB.BI)", Category = "QuickBASIC Assembly / BIOS", Syntax = "CALL INTERRUPT(intnum%, inreg AS RegType, outreg AS RegType)", Summary = "Invokes an x86 software interrupt (MS-DOS INT 21h, Mouse INT 33h, Video INT 10h, Keyboard INT 16h) passing general registers AX–DI and FLAGS without DS/ES.", DotNetMapping = "Dispatched by QBasicInterpreter.ExecuteQbBiCall() against VirtualMouseState, VirtualFileSystem, and PcMemoryMap.", Example = "CALL INTERRUPT(&H33, inReg, outReg)" },
            ["INTERRUPTX"] = new QBasicHelpEntry { Term = "CALL INTERRUPTX (QB.BI)", Category = "QuickBASIC Assembly / BIOS", Syntax = "CALL INTERRUPTX(intnum%, inreg AS RegTypeX, outreg AS RegTypeX)", Summary = "Invokes an x86 software interrupt loading all registers including DS and ES segment registers (use -1 for current DGROUP). Powers DOS directory/file search (INT 21h), custom ISR 9 installation, and Mouse Driver (INT 33h) in DEBUILD.BAS.", DotNetMapping = "Emulated live in QBasicInterpreter with DGROUP string bindings, DOS memory allocator (48h/49h), IVT vectors (25h/35h), FindFirst/FindNext (4Eh/4Fh), and INT 33h mouse state.", Example = "CALL INTERRUPTX(&H33, uRegsIn, uRegsOut)" },
            ["INT86OLD"] = new QBasicHelpEntry { Term = "CALL INT86OLD (QB.BI)", Category = "QuickBASIC Assembly / BIOS", Syntax = "CALL INT86OLD(intnum%, inarray%(), outarray%())", Summary = "Legacy QuickBASIC 3.0/4.0 software interrupt wrapper using 8-element INTEGER arrays [AX, BX, CX, DX, BP, SI, DI, FLAGS].", DotNetMapping = "Marshals integer array slots into QBasicInterpreter.DispatchSoftwareInterrupt().", Example = "CALL INT86OLD(&H33, inAry%(), outAry%())" },
            ["INT86XOLD"] = new QBasicHelpEntry { Term = "CALL INT86XOLD (QB.BI)", Category = "QuickBASIC Assembly / BIOS", Syntax = "CALL INT86XOLD(intnum%, inarray%(), outarray%())", Summary = "Legacy QuickBASIC 3.0/4.0 extended interrupt wrapper using 10-element INTEGER arrays including DS and ES.", DotNetMapping = "Marshals 10 integer array slots (AX..ES) into QBasicInterpreter.DispatchSoftwareInterrupt().", Example = "CALL INT86XOLD(&H21, inAry%(), outAry%())" },
            ["ABSOLUTE"] = new QBasicHelpEntry { Term = "CALL ABSOLUTE (QB.BI)", Category = "QuickBASIC Assembly / BIOS", Syntax = "CALL ABSOLUTE([arg1, ...], address%)", Summary = "Transfers execution to a machine-code routine previously POKEd at DEF SEG : address%.", DotNetMapping = "Recognized natively by QBasicParser/QBasicInterpreter from QB.BI declarations.", Example = "DEF SEG = seg% : CALL ABSOLUTE(0)" },
            ["REGTYPE"] = new QBasicHelpEntry { Term = "TYPE RegType (QB.BI)", Category = "QuickBASIC QB.BI Struct", Syntax = "DIM regs AS RegType ' AX, BX, CX, DX, BP, SI, DI, FLAGS", Summary = "Standard QuickBASIC QB.BI register structure for CALL INTERRUPT containing the eight 16-bit CPU registers.", DotNetMapping = "Auto-injected into QBasicProgram.UserTypes whenever '$INCLUDE: 'QB.BI' or RegType is used.", Example = "DIM inReg AS RegType, outReg AS RegType" },
            ["REGTYPEX"] = new QBasicHelpEntry { Term = "TYPE RegTypeX (QB.BI)", Category = "QuickBASIC QB.BI Struct", Syntax = "DIM regs AS RegTypeX ' AX..FLAGS, DS, ES", Summary = "Extended QuickBASIC QB.BI register structure for CALL INTERRUPTX adding DS and ES segment registers.", DotNetMapping = "Auto-injected into QBasicProgram.UserTypes whenever '$INCLUDE: 'QB.BI' or RegTypeX is used.", Example = "DIM uRegsIn AS RegTypeX, uRegsOut AS RegTypeX" },
            ["SETMEM"] = new QBasicHelpEntry { Term = "SETMEM", Category = "Memory Function", Syntax = "newSize& = SETMEM(bytesDelta&)", Summary = "Shrinks (negative value) or reclaims (positive value) QuickBASIC's far heap so MS-DOS INT 21h AH=48h can allocate real-mode memory for POKEd assembly routines (e.g. ISR 9 in DEBUILD.BAS).", DotNetMapping = "Adjusts simulated far-heap size in QBasicInterpreter and returns the updated byte count.", Example = "lDummy = SETMEM(-256)" },
            ["SADD"] = new QBasicHelpEntry { Term = "SADD", Category = "Memory Function", Syntax = "offset% = SADD(stringVar$)", Summary = "Returns the offset address inside DGROUP of a variable-length string's character data (paired with DS = -1 for MS-DOS INT 21h string pointers).", DotNetMapping = "Binds the string variable to a DGROUP offset in PcMemoryMap for interrupt reads/writes.", Example = "uRegsIn.DX = SADD(sMaskZ)" },
            ["INP"] = new QBasicHelpEntry { Term = "INP", Category = "Hardware I/O Port", Syntax = "byteVal% = INP(port%)", Summary = "Reads a byte directly from an x86 hardware I/O port—such as 8253 PIT channel 0 (&H40) for high-resolution timing in DEBUILD.BAS GetPIT&, keyboard port &H60, or VGA status &H3DA.", DotNetMapping = "Handled live by PcMemoryMap.HandleInPort().", Example = "OUT &H43, &H4 : lo% = INP(&H40) : hi% = &HFF - INP(&H40)" },
            ["CVI"] = new QBasicHelpEntry { Term = "CVI / CVL / CVS / CVD", Category = "Binary Conversion", Syntax = "n = CVL(fourByteStr$)", Summary = "Reinterprets raw little-endian binary bytes stored inside a string as an INTEGER (CVI, 2B), LONG (CVL, 4B), SINGLE (CVS, 4B), or DOUBLE (CVD, 8B).", DotNetMapping = "Decoded with BitConverter over CP437 raw bytes in QBasicLibrary.", Example = "lSize = CVL(MID$(sObject, 13, 4))" },
            ["CVL"] = new QBasicHelpEntry { Term = "CVL", Category = "Binary Conversion", Syntax = "n& = CVL(fourByteStr$)", Summary = "Converts a 4-byte little-endian binary string (such as the file-size field from a DOS DTA FindFirst record) into a 32-bit LONG integer.", DotNetMapping = "Maps to BitConverter.ToInt32 over raw CP437 bytes.", Example = "lSize = CVL(MID$(sObject, 13, 4))" },
            ["MKI$"] = new QBasicHelpEntry { Term = "MKI$ / MKL$ / MKS$ / MKD$", Category = "Binary Conversion", Syntax = "s$ = MKI$(intVal%)", Summary = "Encodes a numeric value into its raw little-endian binary byte string (2, 4, or 8 bytes) for RANDOM/BINARY file records.", DotNetMapping = "Encoded via BitConverter.GetBytes to CP437 string bytes.", Example = "rec$ = MKI$(score%) + MKL$(size&)" },
            ["MKL$"] = new QBasicHelpEntry { Term = "MKL$", Category = "Binary Conversion", Syntax = "s$ = MKL$(longVal&)", Summary = "Encodes a 32-bit LONG integer into a 4-byte raw binary string.", DotNetMapping = "Encoded via BitConverter.GetBytes((int)val).", Example = "sz$ = MKL$(fileSize&)" },
            ["SEEK"] = new QBasicHelpEntry { Term = "SEEK", Category = "Binary File I/O", Syntax = "SEEK #filenum, position&", Summary = "Moves the read/write pointer of an open BINARY or RANDOM file to a 1-based byte/record position.", DotNetMapping = "Maps to QBasicFileManager.Seek() on the virtual disk MemoryStream.", Example = "SEEK #iHandle, 4" },
            ["STATIC"] = new QBasicHelpEntry { Term = "STATIC", Category = "Scope & Lifetime", Syntax = "STATIC var1 [AS type], ...   OR   FUNCTION Foo STATIC", Summary = "Preserves local variable values between calls to a SUB or FUNCTION instead of resetting them on each invocation (essential for GetKey% ISR segments and GetFile$ DTA state).", DotNetMapping = "Persisted across invocations in QBasicInterpreter._staticLocals / _staticUdts.", Example = "STATIC iOldISRSeg AS INTEGER, iNewISRSeg AS INTEGER" }
        };

        /// <summary>
        /// Resolves contextual QBasic documentation and .NET interpretation info for ANY token
        /// hovered or clicked in the BAS source code viewer — including BIOS/MS-DOS memory addresses,
        /// variables, labels, SUB calls, string/CP437 literals, numbers, and keywords.
        /// </summary>
        public static QBasicHelpEntry DescribeToken(
            QBasicToken token,
            QBasicProgram program,
            MachineTelemetrySnapshot telemetry = null,
            PcMemoryMap memory = null,
            IQBasicHost host = null)
        {
            if (token == null) return null;

            // Direct catalog match (keywords, built-ins, operators, punctuation)
            if (Entries.TryGetValue(token.UpperText, out var direct))
            {
                return new QBasicHelpEntry
                {
                    Term = direct.Term,
                    Category = direct.Category,
                    Syntax = direct.Syntax,
                    Summary = direct.Summary,
                    DotNetMapping = direct.DotNetMapping,
                    Example = direct.Example
                };
            }

            // String literal
            if (token.Kind == QBasicTokenKind.StringLiteral)
            {
                bool hasBoxArt = false;
                foreach (char ch in token.Text)
                {
                    if (ch >= 128) { hasBoxArt = true; break; }
                }
                return new QBasicHelpEntry
                {
                    Term = "String Literal",
                    Category = hasBoxArt ? "CP437 Box-Drawing / Text Data" : "String Data",
                    Syntax = token.Text.Length > 48 ? token.Text.Substring(0, 45) + "...\"" : token.Text,
                    Summary = hasBoxArt
                        ? "Contains IBM PC Code Page 437 extended characters (box-drawing lines, shading blocks, arrows) rendered natively by DOS VGA ROM fonts."
                        : "Fixed text string literal stored in the program's constant pool.",
                    DotNetMapping = "Decoded via Cp437.ToDisplayUnicode() and emitted as a C# string literal.",
                    Example = "PRINT \"HELLO, KNIGHT!\"",
                    RuntimeHint = "Click this string literal to edit its text inline, then click Re-Transpile when ready."
                };
            }

            // Numeric literal — check if it represents a BIOS / MS-DOS / VGA memory address or I/O port!
            if (token.Kind == QBasicTokenKind.Number)
            {
                if (TryParseIntToken(token.Text, out int numVal))
                {
                    var memHelp = TryDescribeMemoryAddress(token, numVal, program, memory, host);
                    if (memHelp != null) return memHelp;
                }

                return new QBasicHelpEntry
                {
                    Term = $"Numeric Constant ({token.Text})",
                    Category = "Numeric Data",
                    Syntax = token.Text,
                    Summary = "Numeric literal value. In QBasic, numbers can also carry type suffixes: % (Integer), & (Long), ! (Single), # (Double), or &H / &O prefixes for hex/octal.",
                    DotNetMapping = "Evaluated as a .NET double / int numeric constant.",
                    Example = "COLOR 14  ' Yellow (palette index 14)"
                };
            }

            // Comment
            if (token.Kind == QBasicTokenKind.Comment)
            {
                return new QBasicHelpEntry
                {
                    Term = "Comment (' or REM)",
                    Category = "Documentation",
                    Syntax = "' comment text   OR   REM comment text",
                    Summary = "Ignored at runtime by QBasic. Used to annotate program logic.",
                    DotNetMapping = "Preserved as a C# // comment or skipped during tokenization.",
                    Example = "' Initialize score"
                };
            }

            TokenRole role = program != null && token.Kind == QBasicTokenKind.Identifier
                ? ClassifyTokenRole(token, program)
                : TokenRole.Unspecified;

            // Program Label (prioritized when token is a label definition or GOTO/GOSUB/RESTORE/RESUME/RETURN target)
            if (program != null && role == TokenRole.Label)
            {
                var labelHelp = TryDescribeLabel(token, program, telemetry);
                if (labelHelp != null) return labelHelp;
            }

            // Procedure call / declaration / definition
            if (program != null && role != TokenRole.Label && TryFindProcedure(program, token.UpperText, out var proc))
            {
                bool isDeclLine = IsDeclareLine(program, token.Line);
                bool isDefLine = token.Line > 0 && (token.Line == proc.StartLine || isDeclLine);
                var refs = program.GetProcedureReferences(proc.Name);
                string refNote = FormatUsageNote(refs, "Called", alwaysShowSingle: isDefLine);
                string runtimeHint = isDefLine
                    ? FormatUsageHint(refs, "Called", "Not called anywhere")
                    : $"Jump to line {proc.StartLine}";

                return new QBasicHelpEntry
                {
                    Term = $"{(proc.IsFunction ? "FUNCTION" : "SUB")} {proc.Name}",
                    Category = "Program Procedure",
                    Syntax = $"{(proc.IsFunction ? "FUNCTION" : "SUB")} {proc.Name}({string.Join(", ", proc.Parameters)})",
                    Summary = $"User-defined QBasic {(proc.IsFunction ? "FUNCTION" : "SUB")} declared at lines {proc.StartLine}-{proc.EndLine} in {program.Name}.{refNote}",
                    DotNetMapping = $"Transpiled into private {(proc.IsFunction ? "double/string" : "void")} {proc.Name}() in C#.",
                    Example = $"CALL {proc.Name}",
                    RuntimeHint = runtimeHint
                };
            }

            // Program Label fallback (e.g. ENDMENU:, GOTO ENDMENU, GOSUB target, RESTORE label)
            if (program != null && token.Kind == QBasicTokenKind.Identifier && role != TokenRole.Procedure)
            {
                var labelHelp = TryDescribeLabel(token, program, telemetry);
                if (labelHelp != null) return labelHelp;
            }

            // Variable or Label identifier
            if (token.Kind == QBasicTokenKind.Identifier)
            {
                var qType = QBasicValue.InferTypeFromName(token.UpperText);
                string suffixInfo = token.UpperText[^1] switch
                {
                    '$' => "The '$' sigil marks this as a variable-length STRING variable.",
                    '%' => "The '%' sigil marks this as a 16-bit INTEGER variable (-32,768 to 32,767).",
                    '&' => "The '&' sigil marks this as a 32-bit LONG integer variable.",
                    '#' => "The '#' sigil marks this as a 64-bit DOUBLE precision float.",
                    '!' => "The '!' sigil marks this as a 32-bit SINGLE precision float.",
                    _ => "No type suffix: defaults to SINGLE numeric in QBasic (unless DEFINT/DEFSTR is active), or may be a GOTO/GOSUB label."
                };

                string liveVal = null;
                if (telemetry != null)
                {
                    foreach (var v in telemetry.Variables)
                    {
                        if (v.Name.Equals(token.UpperText, StringComparison.OrdinalIgnoreCase))
                        {
                            liveVal = $"Live Value: {v.ValueDisplay} ({v.Scope}, {v.VirtualOffset})";
                            break;
                        }
                    }
                }

                return new QBasicHelpEntry
                {
                    Term = $"Identifier: {token.Text}",
                    Category = $"Variable ({QBasicValue.TypeDisplayName(qType)}) / Label",
                    Syntax = token.Text,
                    Summary = suffixInfo,
                    DotNetMapping = qType == QBasicDataType.String
                        ? $"Maps to C# string variable (e.g. {token.Text.TrimEnd('$')}_str)."
                        : $"Maps to C# numeric field/local (double {token.Text}) or C# goto label LBL_{token.Text}.",
                    Example = qType == QBasicDataType.String ? $"{token.Text} = \"ARTHUR\"" : $"{token.Text} = 1",
                    RuntimeHint = liveVal
                };
            }

            return new QBasicHelpEntry
            {
                Term = token.Text,
                Category = token.Kind.ToString(),
                Syntax = token.Text,
                Summary = "QBasic syntax token.",
                DotNetMapping = "Parsed into the QBasic AST and lowered to C#.",
                Example = ""
            };
        }

        private static bool TryParseIntToken(string raw, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim().TrimEnd('%', '&', '!', '#');
            if (s.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
            {
                return int.TryParse(s.Substring(2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value);
            }
            if (s.StartsWith("&O", StringComparison.OrdinalIgnoreCase))
            {
                try { value = Convert.ToInt32(s.Substring(2), 8); return true; } catch { return false; }
            }
            return int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        private static QBasicHelpEntry TryDescribeMemoryAddress(
            QBasicToken token,
            int numVal,
            QBasicProgram program,
            PcMemoryMap memory,
            IQBasicHost host)
        {
            bool isHex = token.Text.StartsWith("&H", StringComparison.OrdinalIgnoreCase);
            string lineText = (program?.SourceLines != null && token.Line >= 1 && token.Line <= program.SourceLines.Length)
                ? program.SourceLines[token.Line - 1]
                : string.Empty;
            string upperLine = lineText.ToUpperInvariant();

            bool isMemoryContext = isHex
                || upperLine.Contains("DEF SEG")
                || upperLine.Contains("PEEK")
                || upperLine.Contains("POKE")
                || upperLine.Contains("OUT ")
                || upperLine.Contains("WAIT ")
                || upperLine.Contains("SEGMENT")
                || upperLine.Contains("OFFSET");

            if (!isMemoryContext) return null;

            // Special case: &H40 on DEF SEG = &H40 or segment = &H40 => BIOS Data Area segment!
            if (numVal == 0x0040 && (upperLine.Contains("DEF SEG") || upperLine.Contains("SEGMENT")))
            {
                return new QBasicHelpEntry
                {
                    Term = "Segment 0040h — BIOS Data Area (BDA)",
                    Category = "BIOS Memory Segment",
                    Syntax = $"{token.Text} (Physical 0x00400–0x004FF)",
                    Summary = "Standard IBM PC BIOS Data Area segment (identical to 0000:0400h). Holds live hardware & system state: video mode (&H49), timer ticks (&H6C), hard drive count (&H75), keyboard flags (&H17), and VGA Save Table pointer (&HA8).",
                    DotNetMapping = "Mapped by PcMemoryMap to live virtual BIOS Data Area registers.",
                    Example = "DEF SEG = &H40 : PRINT PEEK(&H49), PEEK(&H75)",
                    RuntimeHint = "See the BIOS & MS-DOS Memory Address Dictionary in Memory & Variables for live values."
                };
            }

            // Scan preceding lines (up to 40 lines back) for active DEF SEG = <segment>
            int? activeSeg = InferActiveSegmentBeforeLine(program, token.Line);

            // Only treat small non-hex integers as addresses if we're actually inside PEEK/POKE/OUT/WAIT/DEF SEG
            if (!isHex && !(upperLine.Contains("PEEK") || upperLine.Contains("POKE") || upperLine.Contains("DEF SEG") || upperLine.Contains("OUT ") || upperLine.Contains("WAIT ")))
                return null;

            var entry = PcMemoryMap.LookupKnownAddress(numVal, activeSeg);
            if (entry == null)
            {
                // Still give helpful hex / real-mode address info for other hex literals in memory statements
                if (isHex && (upperLine.Contains("PEEK") || upperLine.Contains("POKE") || upperLine.Contains("DEF SEG")))
                {
                    int seg = activeSeg ?? 0x5000;
                    int phys = PcMemoryMap.ToPhysicalAddress(seg, numVal);
                    byte? liveByte = memory?.ReadByte(seg, numVal, host);
                    return new QBasicHelpEntry
                    {
                        Term = $"Memory Address {token.Text} (Seg {seg:X4}h)",
                        Category = "Real-Mode Memory Address",
                        Syntax = $"{seg:X4}:{numVal & 0xFFFF:X4} (Physical 0x{phys:X5}, Decimal {numVal})",
                        Summary = $"Hexadecimal memory offset/value {token.Text} evaluated in 20-bit real-mode addressing (segment * 16 + offset).",
                        DotNetMapping = "Resolved by PcMemoryMap.ReadByte / WriteByte (or VARSEG array buffer).",
                        Example = $"DEF SEG = &H{seg:X} : PRINT PEEK({token.Text})",
                        RuntimeHint = liveByte.HasValue ? $"Live Byte at {seg:X4}:{numVal & 0xFFFF:X4} = 0x{liveByte.Value:X2} ({liveByte.Value})" : null
                    };
                }
                return null;
            }

            string runtimeHint = null;
            if (memory != null)
            {
                var snap = memory.CaptureSingleSnapshot(entry, host);
                if (snap != null)
                {
                    runtimeHint = $"Live Runtime Value: {snap.LiveHex} — {snap.LiveDecoded}";
                }
            }

            return new QBasicHelpEntry
            {
                Term = $"{entry.SegmentOffset} — {entry.Name}",
                Category = entry.Category,
                Syntax = entry.IsIoPort
                    ? $"{token.Text} (x86 I/O Port 0x{entry.Offset:X3})"
                    : $"{token.Text} ({entry.SegmentOffset}, Physical 0x{entry.PhysicalAddress:X5})",
                Summary = entry.Summary,
                DotNetMapping = "Simulated live in PcMemoryMap for QBasic DEF SEG / PEEK / POKE / OUT operations.",
                Example = entry.QBasicExample,
                RuntimeHint = runtimeHint
            };
        }

        private static int? InferActiveSegmentBeforeLine(QBasicProgram program, int lineNumber)
        {
            if (program?.SourceLines == null || lineNumber <= 0) return null;
            int start = Math.Min(lineNumber, program.SourceLines.Length);
            int minLine = Math.Max(1, start - 40);
            for (int l = start; l >= minLine; l--)
            {
                string text = program.SourceLines[l - 1];
                int idx = text.IndexOf("DEF SEG", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    string after = text.Substring(idx + 7).Trim();
                    int eq = after.IndexOf('=');
                    if (eq < 0) return 0x5000; // bare DEF SEG resets to DGROUP
                    string rhs = after.Substring(eq + 1).Trim();
                    int sep = rhs.IndexOfAny(new[] { ':', '\'', ' ', '\t' });
                    if (sep > 0) rhs = rhs.Substring(0, sep);
                    if (TryParseIntToken(rhs, out int segVal)) return segVal;
                    return null;
                }
                // Also detect `segment = &H40` style variable assignment (e.g. T2.BAS)
                int segEq = text.IndexOf("segment", StringComparison.OrdinalIgnoreCase);
                if (segEq >= 0 && text.IndexOf('=', segEq) > segEq)
                {
                    string rhs = text.Substring(text.IndexOf('=', segEq) + 1).Trim();
                    int sep = rhs.IndexOfAny(new[] { ':', '\'', ' ', '\t' });
                    if (sep > 0) rhs = rhs.Substring(0, sep);
                    if (TryParseIntToken(rhs, out int segVal)) return segVal;
                }
            }
            return null;
        }

        private static bool TryFindProcedure(QBasicProgram program, string tokenUpper, out BasProcedure proc)
        {
            proc = null;
            if (program == null || string.IsNullOrWhiteSpace(tokenUpper)) return false;
            if (program.Procedures.TryGetValue(tokenUpper, out proc)) return true;

            string bare = tokenUpper.TrimEnd('$', '%', '&', '!', '#');
            foreach (var kv in program.Procedures)
            {
                if (kv.Key.TrimEnd('$', '%', '&', '!', '#').Equals(bare, StringComparison.OrdinalIgnoreCase))
                {
                    proc = kv.Value;
                    return true;
                }
            }
            return false;
        }

        private static bool IsDeclareLine(QBasicProgram program, int lineNo)
        {
            if (program?.SourceLines == null || lineNo < 1 || lineNo > program.SourceLines.Length) return false;
            string lineText = (program.SourceLines[lineNo - 1] ?? string.Empty).TrimStart();
            return lineText.StartsWith("DECLARE ", StringComparison.OrdinalIgnoreCase)
                || lineText.StartsWith("DECLARE\t", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatUsageNote(List<int> refs, string verb, bool alwaysShowSingle)
        {
            if (refs == null || refs.Count == 0)
                return $" {verb} 0 times.";
            if (refs.Count == 1)
                return alwaysShowSingle ? $" {verb} 1 time: line {refs[0]}." : string.Empty;

            var shownLines = refs.Take(5).Select(l => $"line {l}").ToList();
            string extra = refs.Count > 5 ? $" (+{refs.Count - 5} more)" : string.Empty;
            return $" {verb} {refs.Count} times: {string.Join(", ", shownLines)}{extra}.";
        }

        private static string FormatUsageHint(List<int> refs, string verb, string emptyText)
        {
            if (refs == null || refs.Count == 0) return emptyText;
            if (refs.Count == 1) return $"{verb} at line {refs[0]}";
            var shown = refs.Take(5).Select(l => $"line {l}").ToList();
            string extra = refs.Count > 5 ? $" (+{refs.Count - 5} more)" : string.Empty;
            return $"{verb} at: {string.Join(", ", shown)}{extra}";
        }

        private enum TokenRole
        {
            Unspecified,
            Label,
            Procedure
        }

        private static TokenRole ClassifyTokenRole(QBasicToken token, QBasicProgram program)
        {
            if (token == null || program?.SourceLines == null || token.Line < 1 || token.Line > program.SourceLines.Length)
                return TokenRole.Unspecified;

            string lineText = program.SourceLines[token.Line - 1] ?? string.Empty;
            var lineTokens = QBasicLexer.TokenizeLine(lineText, token.Line)
                .Where(t => t.Kind != QBasicTokenKind.Comment && t.Kind != QBasicTokenKind.NewLine && t.Kind != QBasicTokenKind.EndOfFile)
                .ToList();

            int idx = -1;
            for (int i = 0; i < lineTokens.Count; i++)
            {
                if (lineTokens[i].Column == token.Column &&
                    lineTokens[i].UpperText.Equals(token.UpperText, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0) return TokenRole.Unspecified;

            // Label definition at start of line (e.g. BRIDGE:)
            if (idx == 0 && idx + 1 < lineTokens.Count && lineTokens[idx + 1].Kind == QBasicTokenKind.Colon &&
                program.LabelLines.TryGetValue(token.UpperText, out var defLines) && defLines.Contains(token.Line))
            {
                return TokenRole.Label;
            }

            if (idx > 0)
            {
                var prev = lineTokens[idx - 1];
                if (prev.Kind == QBasicTokenKind.Keyword)
                {
                    if (prev.UpperText is "GOTO" or "GOSUB" or "RESTORE" or "RESUME" or "RETURN")
                        return TokenRole.Label;
                    if (prev.UpperText is "CALL" or "DECLARE" or "SUB" or "FUNCTION" or "EXIT")
                        return TokenRole.Procedure;
                }

                // Target inside comma-separated ON ... GOTO / ON ... GOSUB list
                int j = idx - 1;
                while (j >= 1 && lineTokens[j].Kind == QBasicTokenKind.Comma)
                {
                    j -= 2;
                }
                if (j >= 0 && lineTokens[j].Kind == QBasicTokenKind.Keyword &&
                    lineTokens[j].UpperText is "GOTO" or "GOSUB")
                {
                    return TokenRole.Label;
                }
            }

            return TokenRole.Unspecified;
        }

        private static QBasicHelpEntry TryDescribeLabel(
            QBasicToken token,
            QBasicProgram program,
            MachineTelemetrySnapshot telemetry)
        {
            int labelLine = program.FindLabelLine(token.UpperText, token.Line, out string scopeDesc);
            if (labelLine <= 0) return null;

            bool isDefLine = token.Line > 0 && token.Line == labelLine;
            var refs = program.GetLabelReferences(token.UpperText, labelLine);
            string refNote = FormatUsageNote(refs, "Referenced", alwaysShowSingle: isDefLine);

            string liveVarHint = null;
            if (telemetry != null)
            {
                foreach (var v in telemetry.Variables)
                {
                    if (v.Name.Equals(token.UpperText, StringComparison.OrdinalIgnoreCase))
                    {
                        liveVarHint = $"Live Value: {v.ValueDisplay} ({v.Scope}, {v.VirtualOffset})";
                        break;
                    }
                }
            }

            string runtimeHint = liveVarHint ?? (isDefLine
                ? FormatUsageHint(refs, "Used", "Not referenced anywhere")
                : $"Jump to line {labelLine}");

            return new QBasicHelpEntry
            {
                Term = $"Label: {token.Text}",
                Category = "Program Label (GOTO / GOSUB / RESTORE Target)",
                Syntax = $"{token.Text}:",
                Summary = $"Label '{token.Text}' defined at line {labelLine} ({scopeDesc}) in {program.Name}.{refNote}",
                DotNetMapping = $"Maps to C# label LBL_{token.UpperText}: (goto target).",
                Example = $"GOTO {token.Text}",
                RuntimeHint = runtimeHint
            };
        }
    }
}
