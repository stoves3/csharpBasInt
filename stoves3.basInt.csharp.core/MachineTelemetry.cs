using System;
using System.Collections.Generic;

namespace stoves3.basInt.csharp.core
{
    public enum ExecutionStatus
    {
        Ready,
        Running,
        Paused,
        WaitingForInput,
        Completed,
        Error
    }

    public class MemorySegmentInfo
    {
        public string Name { get; init; }
        public string AddressRange { get; init; }
        public int SizeBytes { get; init; }
        public int UsedBytes { get; init; }
        public string Category { get; init; } // System, Runtime, Code, Data, Free, Video, Rom
        public string Detail { get; init; }
    }

    public class VariableInspectItem
    {
        public string Name { get; init; }
        public string BasicType { get; init; }
        public string Scope { get; init; } // SHARED, MAIN, LOCAL
        public string ValueDisplay { get; init; }
        public int EstimatedBytes { get; init; }
        public string VirtualOffset { get; init; }
    }

    public class CallFrameInfo
    {
        public string ProcedureName { get; init; }
        public string Kind { get; init; } // MAIN, SUB, FUNCTION, GOSUB
        public int CurrentBasLine { get; init; }
        public int ReturnBasLine { get; init; }
    }

    public class TrackedImageInfo
    {
        public string Id { get; init; }
        public string Method { get; init; } // GET, BLOAD, BSAVE, PUT / DATA
        public string VariableName { get; init; }
        public string FileName { get; init; }
        public string MemoryAddress { get; init; }
        public string PhysicalAddressHex { get; init; }
        public int Segment { get; init; }
        public int Offset { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public string FormatLabel { get; init; }
        public int ByteLength { get; init; }
        public bool HasBsaveHeader { get; init; }
        public int SourceBasLine { get; init; }
        public long HitCount { get; init; }
        public long Version { get; init; }
        public string ThumbnailDataUrl { get; init; }
        public string DetailSummary { get; init; }
        public string SourceImageRef { get; init; }
        public string SourceRegion { get; init; }
    }

    /// <summary>
    /// Complete real-time "Behind the Scenes" snapshot of the simulated QBasic PC.
    /// </summary>
    public class MachineTelemetrySnapshot
    {
        public ExecutionStatus Status { get; init; }
        public string ErrorMessage { get; init; }
        public string ProgramName { get; init; }

        // Execution pointer
        public int CurrentBasLine { get; init; }
        public int CurrentCSharpLine { get; init; }
        public string CurrentStatementPreview { get; init; }
        public string ActiveProcedure { get; init; }
        public long InstructionsExecuted { get; init; }
        public double MeasuredStatementsPerSec { get; init; }
        public TimeSpan ElapsedRuntime { get; init; }

        // Memory space (Conventional 640 KB + Upper/Video 384 KB = 1024 KB real-mode map)
        public int TotalConventionalBytes { get; init; } = 655360;
        public int UsedConventionalBytes { get; init; }
        public int ProgramCodeBytes { get; init; }
        public int VariableDataBytes { get; init; }
        public int StackBytes { get; init; }
        public int FreeConventionalBytes => Math.Max(0, TotalConventionalBytes - UsedConventionalBytes);
        public List<MemorySegmentInfo> MemorySegments { get; init; } = new List<MemorySegmentInfo>();

        // Video memory, graphics mode specs & text areas
        public int ScreenMode { get; init; }
        public bool IsGraphicsMode { get; init; }
        public string ScreenModeLabel { get; init; }
        public int PixelWidth { get; init; }
        public int PixelHeight { get; init; }
        public string CharCellSize { get; init; }
        public int BitDepthBpp { get; init; }
        public int SimultaneousColors { get; init; }
        public int PaletteColors { get; init; }
        public int TotalVideoPages { get; init; }
        public int BytesPerVideoPage { get; init; }
        public string VideoMemoryLayout { get; init; }
        public string RequiredAdapter { get; init; }
        public bool IsAdapterCompatible { get; init; } = true;
        public int GraphicsPrimitivesCount { get; init; }

        public string VideoAdapterName { get; init; }
        public string VideoSegmentAddress { get; init; }
        public int VideoRamCapacityBytes { get; init; }
        public int VideoRamUsedBytes { get; init; }
        public int TextColumns { get; init; }
        public int TextRows { get; init; }
        public int CursorRow { get; init; }
        public int CursorCol { get; init; }
        public bool CursorVisible { get; init; }
        public int ActivePage { get; init; }
        public int VisualPage { get; init; }
        public long PageCopyCount { get; init; }
        public long PageSwitchCount { get; init; }
        public string LastPcopySummary { get; init; }
        public List<int> PopulatedVideoPages { get; init; } = new List<int>();
        public int ForegroundColor { get; init; }
        public int BackgroundColor { get; init; }
        public bool BlinkEnabled { get; init; }
        public int NonBlankCells { get; init; }
        public int BlinkingCells { get; init; }
        public int ViewPrintTop { get; init; }
        public int ViewPrintBottom { get; init; }

        // Live variables & call stack
        public List<VariableInspectItem> Variables { get; init; } = new List<VariableInspectItem>();
        public List<CallFrameInfo> CallStack { get; init; } = new List<CallFrameInfo>();

        // Loaded assets & disk I/O
        public char ActiveDrive { get; init; }
        public string ActiveDirectory { get; init; }
        public int LoadedFileCount { get; init; }
        public long LoadedFilesTotalBytes { get; init; }
        public List<OpenFileHandleInfo> OpenFileHandles { get; init; } = new List<OpenFileHandleInfo>();

        // Audio
        public SpeakerToneEvent LastSpeakerTone { get; init; }
    }
}
