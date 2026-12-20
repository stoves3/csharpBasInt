# csharpBasInt — QBasic / QuickBasic to .NET 8 Studio

`csharpBasInt` is a `.NET 8.0` QBasic / QuickBasic interpreter, C# transpiler, and interactive retro-computing studio. It parses `.BAS` programs into a typed AST, runs them interactively in either a **Blazor Web Studio** or a **Console Runner**, and transpiles them into standalone downloadable `.NET 8.0` Console applications.

## Solution Projects

- **`stoves3.basInt.csharp.core`** — Core hardware & emulation models: IBM PC CP437 glyph table & decoder, `VirtualScreenBuffer` (80×25 text/color/blink cell grid + VRAM tracking), `SystemConfig` (historical CPU speed presets & VGA/EGA/CGA/Hercules/MDA monitors), `MmlParser` / `PcSpeakerState`, `VirtualFileSystem` (configurable DOS drive letters), and `MachineTelemetrySnapshot`.
- **`stoves3.basInt.csharp.basFuncs`** — QBasic standard library runtime (`QBasicValue`, `QBasicLibrary`, `QBasicFileManager`, plus legacy `SharedFunctions`).
- **`stoves3.basInt.csharp.conversion`** — Full QBasic lexer, recursive-descent parser, AST, pausable/steppable async interpreter, bidirectional line-mapped C# transpiler (`QBasicToCSharpTranspiler`), standalone `.NET 8.0` Console App `.zip` exporter (`ConsoleAppExporter`), and QBasic 1.1 / 4.5 interactive help catalog (`QBasicHelpCatalog`).
- **`stoves3.basInt.web`** — Primary **Blazor Web Studio** client:
  - Dedicated CRT viewer with CP437 box-drawing art, 16-color/monochrome monitor modes, blinking text (`COLOR 16–31`), Web Audio API PC Speaker synthesis, and direct keyboard / `INPUT` handling.
  - Runtime hardware configuration (8088 4.77 MHz → 386DX 33 MHz → Pentium 133 MHz → Turbo; VGA/EGA/CGA/Hercules Green/MDA Amber; real-time vs accelerated `SLEEP`).
  - Interactive **Before (.BAS) ↔ After (.NET C#) ↔ Split View** code studio with hover/click QBasic help docs, clickable line breakpoints, and live execution line highlighting when paused or stepping.
  - **Behind-the-Scenes PC Internals** panel showing the 1 MB real-mode memory map, live DGROUP variables, call stack, Video RAM / cursor telemetry, configurable virtual DOS disk drives (`A:`, `C:`, `D:`, ...) with multi-file `.BAS` + dependency upload, and PC speaker event log.
  - One-click **Download .NET Console App (.zip)** export.
- **`stoves3.basInt.csharp.UI`** & **`stoves3.basInt.csharp.RunApp`** — Cross-platform `.NET 8.0` Console client & CLI exporter.
- **`stoves3.basInt.sourceSample`** — Houses the original 1995 `CRAZYKNT.BAS` (*A Crazy Knight*) text adventure (loaded by default) plus compact PC speaker and virtual disk I/O demos.
- **`stoves3.basInt.tests`** — Automated xUnit test suite including a full scripted 210-point winning playthrough of `CRAZYKNT.BAS` and compilation verification of exported `.NET 8` console apps.

## Quick Start

### Run the Blazor Web Studio (Recommended)
```bash
dotnet run --project stoves3.basInt.web
```

### Run the Console Client
```bash
# Run CRAZYKNT.BAS in your terminal
dotnet run --project stoves3.basInt.csharp.RunApp

# Run any custom .BAS file
dotnet run --project stoves3.basInt.csharp.RunApp -- path/to/program.bas

# Export a standalone transpiled .NET 8 Console project from CLI
dotnet run --project stoves3.basInt.csharp.RunApp -- path/to/program.bas --export ./out-console-app
```

### Run Automated Tests
```bash
dotnet test BasicInterpreter.sln
```
