using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    internal enum FlowSignalKind
    {
        None,
        Goto,
        GosubReturn,
        ResumeNext,
        ResumeRetry,
        ExitFor,
        ExitDo,
        ExitSub,
        ExitFunction,
        RunProgram,
        EndProgram
    }

    internal struct FlowSignal
    {
        public FlowSignalKind Kind { get; init; }
        public string TargetLabel { get; init; }

        public static FlowSignal None => new FlowSignal { Kind = FlowSignalKind.None };
        public static FlowSignal Goto(string label) => new FlowSignal { Kind = FlowSignalKind.Goto, TargetLabel = label };
        public static FlowSignal Return(string label = null) => new FlowSignal { Kind = FlowSignalKind.GosubReturn, TargetLabel = label };
        public static FlowSignal ResumeNext => new FlowSignal { Kind = FlowSignalKind.ResumeNext };
        public static FlowSignal ResumeRetry => new FlowSignal { Kind = FlowSignalKind.ResumeRetry };
        public static FlowSignal RunProgram(string target) => new FlowSignal { Kind = FlowSignalKind.RunProgram, TargetLabel = target };
        public static FlowSignal EndProgram => new FlowSignal { Kind = FlowSignalKind.EndProgram };
        public static FlowSignal Exit(string target) => new FlowSignal
        {
            Kind = target.ToUpperInvariant() switch
            {
                "FOR" => FlowSignalKind.ExitFor,
                "DO" => FlowSignalKind.ExitDo,
                "FUNCTION" => FlowSignalKind.ExitFunction,
                _ => FlowSignalKind.ExitSub
            }
        };
    }

    /// <summary>
    /// Interactive, asynchronous, pausable &amp; single-steppable QBasic execution engine.
    /// Supports UDTs (TYPE...END TYPE), ByRef SUB parameters, VGA pixel graphics (PSET/LINE/CIRCLE/PAINT/POINT),
    /// authentic binary GET/PUT sprites &amp; BSAVE/BLOAD files, DEF SEG/VARSEG/VARPTR/PEEK,
    /// ON ERROR GOTO/RESUME, Virtual DOS SHELL commands, and multi-program RUN/CHAIN execution.
    /// </summary>
    public partial class QBasicInterpreter
    {
        private class UdtInstance
        {
            public string TypeName { get; init; }
            public Dictionary<string, QBasicValue> Fields { get; } = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        }

        private class ArrayStorage
        {
            public string Name { get; init; }
            public int SegmentId { get; init; }
            public int[] LowerBounds { get; init; }
            public int[] UpperBounds { get; init; }
            public QBasicDataType ElementType { get; init; }
            public string UdtTypeName { get; init; }
            public int FixedStringLength { get; init; }
            public Dictionary<string, QBasicValue> Cells { get; } = new Dictionary<string, QBasicValue>();
            public Dictionary<string, UdtInstance> UdtCells { get; } = new Dictionary<string, UdtInstance>();
            public byte[] BinaryBuffer { get; set; }
            public bool BinaryBufferDirty { get; set; } = true;
            public bool CellsDirty { get; set; }

            public int ElementByteSize => ElementType switch
            {
                QBasicDataType.Integer => 2,
                QBasicDataType.Long => 4,
                QBasicDataType.Single => 4,
                QBasicDataType.Double => 8,
                _ => 2
            };

            public int DeclaredByteCapacity
            {
                get
                {
                    if (LowerBounds == null || UpperBounds == null || LowerBounds.Length == 0) return 0;
                    int count = Math.Max(1, UpperBounds[0] - LowerBounds[0] + 1);
                    return count * ElementByteSize;
                }
            }

            public int GetByteOffsetForIndex(int index)
            {
                int lb = (LowerBounds != null && LowerBounds.Length > 0) ? LowerBounds[0] : 0;
                return Math.Max(0, index - lb) * ElementByteSize;
            }

            /// <summary>
            /// Returns raw little-endian sprite/image bytes for PUT, PEEK, and BSAVE.
            /// Uses BinaryBuffer directly if populated by GET/BLOAD/POKE and unmodified;
            /// otherwise packs numeric array elements (e.g. loaded via DATA/READ) into authentic
            /// QBasic memory layout (2 B/INTEGER, 4 B/LONG or SINGLE, 8 B/DOUBLE).
            /// </summary>
            public byte[] GetOrPackSpriteBytes()
            {
                if (BinaryBuffer != null && !BinaryBufferDirty && BinaryBuffer.Length > 0)
                    return BinaryBuffer;

                if (Cells.Count == 0 || LowerBounds == null || UpperBounds == null || LowerBounds.Length == 0)
                {
                    if (BinaryBuffer == null && DeclaredByteCapacity > 0)
                    {
                        BinaryBuffer = new byte[DeclaredByteCapacity];
                        BinaryBufferDirty = false;
                    }
                    return BinaryBuffer;
                }

                int lb = LowerBounds[0];
                int ub = UpperBounds[0];
                int count = Math.Max(0, ub - lb + 1);
                if (count == 0) return BinaryBuffer;

                int elemSize = ElementByteSize;
                byte[] packed = new byte[Math.Max(count * elemSize, BinaryBuffer?.Length ?? 0)];
                if (BinaryBuffer != null && BinaryBuffer.Length > 0)
                {
                    System.Buffer.BlockCopy(BinaryBuffer, 0, packed, 0, Math.Min(BinaryBuffer.Length, packed.Length));
                }

                for (int i = 0; i < count; i++)
                {
                    int idx = lb + i;
                    string key = (uint)idx < (uint)SmallIndexKeys.Length ? SmallIndexKeys[idx] : idx.ToString();
                    if (!Cells.TryGetValue(key, out var v)) continue;
                    double num = v.AsDouble();
                    int off = i * elemSize;
                    switch (ElementType)
                    {
                        case QBasicDataType.Integer:
                        {
                            ushort bits = unchecked((ushort)(long)Math.Round(num));
                            packed[off] = (byte)(bits & 0xFF);
                            packed[off + 1] = (byte)((bits >> 8) & 0xFF);
                            break;
                        }
                        case QBasicDataType.Long:
                        {
                            uint bits = unchecked((uint)(long)Math.Round(num));
                            packed[off] = (byte)(bits & 0xFF);
                            packed[off + 1] = (byte)((bits >> 8) & 0xFF);
                            packed[off + 2] = (byte)((bits >> 16) & 0xFF);
                            packed[off + 3] = (byte)((bits >> 24) & 0xFF);
                            break;
                        }
                        case QBasicDataType.Single:
                        {
                            var bytes = BitConverter.GetBytes((float)num);
                            System.Buffer.BlockCopy(bytes, 0, packed, off, 4);
                            break;
                        }
                        case QBasicDataType.Double:
                        {
                            var bytes = BitConverter.GetBytes(num);
                            System.Buffer.BlockCopy(bytes, 0, packed, off, 8);
                            break;
                        }
                        default:
                        {
                            ushort bits = unchecked((ushort)(long)Math.Round(num));
                            packed[off] = (byte)(bits & 0xFF);
                            packed[off + 1] = (byte)((bits >> 8) & 0xFF);
                            break;
                        }
                    }
                }

                BinaryBuffer = packed;
                BinaryBufferDirty = false;
                CellsDirty = false;
                return packed;
            }

            public void WriteSpriteAtIndex(int? startIndex, byte[] spriteBytes)
            {
                if (spriteBytes == null || spriteBytes.Length == 0) return;
                int byteOff = startIndex.HasValue ? GetByteOffsetForIndex(startIndex.Value) : 0;
                WriteRawBlock(byteOff, spriteBytes, spriteBytes.Length);
            }

            public byte[] ReadSpriteAtIndex(int? startIndex)
            {
                byte[] buf = GetOrPackSpriteBytes();
                if (buf == null || buf.Length < 4) return null;
                if (!startIndex.HasValue) return buf;

                int byteOff = GetByteOffsetForIndex(startIndex.Value);
                if (byteOff <= 0) return buf;
                if (byteOff + 4 > buf.Length) return null;

                byte[] slice = new byte[buf.Length - byteOff];
                System.Buffer.BlockCopy(buf, byteOff, slice, 0, slice.Length);
                return slice;
            }

            public byte ReadRawByte(int byteOffset)
            {
                var buf = (BinaryBuffer != null && !BinaryBufferDirty) ? BinaryBuffer : GetOrPackSpriteBytes();
                if (buf == null || (uint)byteOffset >= (uint)buf.Length) return 0;
                return buf[byteOffset];
            }

            public void ReadRawBlock(int byteOffset, byte[] dst, int length)
            {
                if (dst == null || length <= 0) return;
                var buf = (BinaryBuffer != null && !BinaryBufferDirty) ? BinaryBuffer : GetOrPackSpriteBytes();
                if (buf == null || byteOffset >= buf.Length || byteOffset < 0)
                {
                    Array.Clear(dst, 0, length);
                    return;
                }
                int avail = Math.Min(length, buf.Length - byteOffset);
                System.Buffer.BlockCopy(buf, byteOffset, dst, 0, avail);
                if (avail < length) Array.Clear(dst, avail, length - avail);
            }

            public void WriteRawByte(int byteOffset, byte value)
            {
                if (byteOffset < 0) return;
                var buf = (BinaryBuffer != null && !BinaryBufferDirty) ? BinaryBuffer : GetOrPackSpriteBytes();
                if (buf == null || byteOffset >= buf.Length)
                {
                    int newLen = Math.Max(DeclaredByteCapacity, byteOffset + 16);
                    byte[] grown = new byte[newLen];
                    if (buf != null) System.Buffer.BlockCopy(buf, 0, grown, 0, buf.Length);
                    BinaryBuffer = grown;
                    buf = grown;
                }
                buf[byteOffset] = value;
                BinaryBufferDirty = false;
                CellsDirty = true;
            }

            public void WriteRawBlock(int byteOffset, byte[] src, int length)
            {
                if (src == null || length <= 0 || byteOffset < 0) return;
                var buf = (BinaryBuffer != null && !BinaryBufferDirty) ? BinaryBuffer : GetOrPackSpriteBytes();
                int needed = byteOffset + length;
                if (buf == null || buf.Length < needed)
                {
                    int newLen = Math.Max(DeclaredByteCapacity, needed);
                    byte[] grown = new byte[newLen];
                    if (buf != null) System.Buffer.BlockCopy(buf, 0, grown, 0, buf.Length);
                    BinaryBuffer = grown;
                    buf = grown;
                }
                System.Buffer.BlockCopy(src, 0, buf, byteOffset, Math.Min(length, src.Length));
                BinaryBufferDirty = false;
                CellsDirty = true;
            }

            public bool TryReadNumericFromBuffer(int index, out QBasicValue value)
            {
                value = default;
                if (BinaryBuffer == null || BinaryBufferDirty || LowerBounds == null || LowerBounds.Length != 1)
                    return false;
                if (ElementType is not (QBasicDataType.Integer or QBasicDataType.Long or QBasicDataType.Single or QBasicDataType.Double))
                    return false;
                int off = (index - LowerBounds[0]) * ElementByteSize;
                if (off < 0 || off + ElementByteSize > BinaryBuffer.Length) return false;
                double val = ElementType switch
                {
                    QBasicDataType.Integer => BitConverter.ToInt16(BinaryBuffer, off),
                    QBasicDataType.Long => BitConverter.ToInt32(BinaryBuffer, off),
                    QBasicDataType.Single => BitConverter.ToSingle(BinaryBuffer, off),
                    QBasicDataType.Double => BitConverter.ToDouble(BinaryBuffer, off),
                    _ => 0
                };
                value = QBasicValue.FromNumber(val, ElementType);
                return true;
            }

            public void SyncBufferToCellsIfDirty()
            {
                if (!CellsDirty || BinaryBuffer == null) return;
                SyncRangeToCells(0, BinaryBuffer.Length);
                CellsDirty = false;
            }

            private void SyncRangeToCells(int byteOff, int byteLen)
            {
                if (BinaryBuffer == null || LowerBounds == null || LowerBounds.Length == 0) return;
                int elemSize = ElementByteSize;
                int lb = LowerBounds[0];
                int firstElem = byteOff / elemSize;
                int lastElem = (byteOff + Math.Max(0, byteLen - 1)) / elemSize;
                for (int e = firstElem; e <= lastElem; e++)
                {
                    int off = e * elemSize;
                    if (off + elemSize > BinaryBuffer.Length) break;
                    double val = ElementType switch
                    {
                        QBasicDataType.Integer => BitConverter.ToInt16(BinaryBuffer, off),
                        QBasicDataType.Long => BitConverter.ToInt32(BinaryBuffer, off),
                        QBasicDataType.Single => BitConverter.ToSingle(BinaryBuffer, off),
                        QBasicDataType.Double => BitConverter.ToDouble(BinaryBuffer, off),
                        _ => BitConverter.ToInt16(BinaryBuffer, off)
                    };
                    Cells[(lb + e).ToString()] = QBasicValue.FromNumber(val, ElementType);
                }
            }
        }

        private class ExecutionFrame
        {
            public string ProcedureName { get; init; }
            public string Kind { get; init; }
            public int CurrentBasLine { get; set; }
            public int ReturnBasLine { get; init; }
            public bool IsStaticProcedure { get; init; }
            public Dictionary<string, QBasicValue> Locals { get; } = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, QBasicDataType> LocalVarTypes { get; } = new Dictionary<string, QBasicDataType>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, int> LocalFixedStringLens { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> StaticVarKeys { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, UdtInstance> LocalUdts { get; } = new Dictionary<string, UdtInstance>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> SharedBindings { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> LocalNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool IsMain { get; init; }
            public List<BasStatement> ProcedureStatements { get; set; }
            public Dictionary<string, int> ProcedureLabelIndex { get; set; }
            public IReadOnlyDictionary<char, QBasicDataType> DefaultLetterTypes { get; init; }
        }

        private class DgroupStringBinding
        {
            public int Offset { get; init; }
            public string VarName { get; init; }
            public ExecutionFrame Frame { get; set; }
            public int FixedLength { get; set; }
            public bool IsGlobal { get; init; }
        }

        private QBasicProgram _program;
        private readonly IQBasicHost _host;
        private readonly PcMemoryMap _memory;
        private readonly VirtualMouseState _mouse;
        private readonly QBasicLibrary _lib = new QBasicLibrary();
        private readonly QBasicFileManager _fileManager;
        private readonly VirtualDosShell _dosShell = new VirtualDosShell();
        private IReadOnlyDictionary<int, List<int>> _basToCSharpLineMap;

        private readonly Dictionary<string, QBasicValue> _globalVars = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, QBasicDataType> _globalVarTypes = new Dictionary<string, QBasicDataType>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _globalFixedStringLens = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, QBasicValue>> _staticLocals = new Dictionary<string, Dictionary<string, QBasicValue>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, UdtInstance>> _staticUdts = new Dictionary<string, Dictionary<string, UdtInstance>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UdtInstance> _globalUdts = new Dictionary<string, UdtInstance>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _dimSharedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, QBasicValue> _constants = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ArrayStorage> _arrays = new Dictionary<string, ArrayStorage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, string> _segmentToArray = new Dictionary<int, string>();
        private readonly Dictionary<int, DgroupStringBinding> _dgroupBindings = new Dictionary<int, DgroupStringBinding>();
        private readonly Dictionary<string, int> _varToDgroupOffset = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Stack<ExecutionFrame> _callStack = new Stack<ExecutionFrame>();
        private readonly HashSet<int> _breakpoints = new HashSet<int>();
        private readonly object _stateLock = new object();

        private int _nextSegmentId = 0x6000;
        private int _nextDgroupOffset = 0x2000;
        private int _currentDefSeg = 0x5000;
        private bool _hasExplicitDefSeg;
        private int _drawScale = 4;
        private double _drawAngleDeg;
        private int _drawColor = -1;
        private long _dosFarHeapBytes = 327680;
        private int _dosDtaSeg = 0x5000;
        private int _dosDtaOff = 0x0080;
        private List<VirtualFileSystem.DosFindEntry> _dosFindResults = new List<VirtualFileSystem.DosFindEntry>();
        private int _dosFindIndex;
        private string _errorHandlerLabel;
        private int _lastErrorCode;
        private int _lastErrorLine;
        private bool _inErrorHandler;

        private static readonly Dictionary<string, int> EmptyLabels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] SmallIndexKeys = Enumerable.Range(0, 4096).Select(i => i.ToString()).ToArray();
        private readonly ConditionalWeakTable<List<BasStatement>, Dictionary<string, int>> _labelIndexCache = new ConditionalWeakTable<List<BasStatement>, Dictionary<string, int>>();
        private readonly Dictionary<string, string> _canonicalKeyCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, BasProcedure> _strippedProcedures = new Dictionary<string, BasProcedure>(StringComparer.OrdinalIgnoreCase);
        private volatile bool _hasBreakpoints;
        private const int BaseStatementCost = 100;
        private double _lastPaceSps = -1;
        private double _paceOriginMs;
        private long _paceOriginInst;
        private long _cpuCostUnits;
        private long _paceOriginCost;
        private double _lastYieldMs;
        private double _lastVSyncTickMs;

        private sealed class TrackedImageEntry
        {
            public string Id { get; init; }
            public string Method { get; set; }
            public string VariableName { get; set; }
            public string FileName { get; set; }
            public int Segment { get; set; }
            public int Offset { get; set; }
            public int ByteLength { get; set; }
            public bool HasBsaveHeader { get; set; }
            public int SourceBasLine { get; set; }
            public long HitCount { get; set; }
            public long Version { get; set; }
            public byte[] RawBytes { get; set; }
            public int ScreenModeAtCapture { get; set; }
            public int BitDepthAtCapture { get; set; }
            public bool FourPlaneAtCapture { get; set; }
            public int EmsHandle { get; set; } = -1;
            public int EmsStartPage { get; set; } = -1;
            public string ArrayRefName { get; set; }
            public string SourceImageRef { get; set; }
            public string SourceRegion { get; set; }
            public int SliceX { get; set; }
            public int SliceY { get; set; }
            public long LastEncodeTickMs { get; set; }
            public long CachedVersion { get; set; } = -1;
            public long CachedPaletteVersion { get; set; } = -1;
            public int CachedWidth { get; set; }
            public int CachedHeight { get; set; }
            public string CachedFormatLabel { get; set; }
            public string CachedDataUrl { get; set; }
        }

        private const int MaxTrackedNonSliceImages = 1024;
        private const int MaxTrackedSliceImages = 256;
        private const long MaxTrackedRawBytes = 32L * 1024 * 1024;
        private readonly Dictionary<string, TrackedImageEntry> _trackedImages = new Dictionary<string, TrackedImageEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(int Handle, int Page), string> _emsPageSourceLabels = new Dictionary<(int Handle, int Page), string>();
        private readonly Dictionary<(int Seg, int Off), string> _memRangeSources = new Dictionary<(int Seg, int Off), string>();
        private readonly Dictionary<int, int> _moduleDataPointers = new Dictionary<int, int>();
        private readonly Dictionary<int, string> _onKeyHandlers = new Dictionary<int, string>();
        private readonly Dictionary<int, int> _onKeyState = new Dictionary<int, int>(); // 0=OFF, 1=ON, 2=STOP
        private readonly Dictionary<int, (int ShiftMask, int ScanCode)> _userKeyDefs = new Dictionary<int, (int, int)>();
        private readonly Queue<int> _pendingKeyTraps = new Queue<int>();
        private readonly HashSet<int> _activeKeyHandlers = new HashSet<int>();
        private readonly Queue<string> _deferredKeys = new Queue<string>();
        private int GetModuleDataPtr(int line)
        {
            int m = _program.ModuleIndexForLine(line);
            if (_moduleDataPointers.TryGetValue(m, out int p)) return p;
            return _program.ModuleDataStart.TryGetValue(m, out int st) ? st : 0;
        }
        private void SetModuleDataPtr(int line, int v) => _moduleDataPointers[_program.ModuleIndexForLine(line)] = v;
        private long _instructionsExecuted;
        private readonly Stopwatch _stopwatch = new Stopwatch();
        private int _currentBasLine;
        private string _currentStatementPreview = string.Empty;
        private ExecutionStatus _status = ExecutionStatus.Ready;
        private string _errorMessage;

        private volatile bool _pauseRequested;
        private volatile bool _stepOneRequested;
        private TaskCompletionSource<bool> _resumeTcs;
        private CancellationToken _activeCt = CancellationToken.None;
        private long _pollEmptyCounter;

        public ExecutionStatus Status => _status;
        public int CurrentBasLine => _currentBasLine;
        public int CurrentCSharpLine => MapBasToCSharpLine(_currentBasLine);
        public string ErrorMessage => _errorMessage;
        public QBasicProgram ActiveProgram => _program;
        public PcMemoryMap Memory => _memory;
        public VirtualMouseState Mouse => _mouse;
        public IReadOnlyCollection<int> Breakpoints { get { lock (_stateLock) return _breakpoints.ToList(); } }

        public event Action StateChanged;

        public QBasicInterpreter(
            QBasicProgram program,
            IQBasicHost host,
            IReadOnlyDictionary<int, List<int>> basToCSharpLineMap = null)
        {
            _program = program ?? throw new ArgumentNullException(nameof(program));
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _memory = host.Memory ?? new PcMemoryMap();
            _memory.Audio.ResolveSourceLabel = ResolvePhysicalAudioSource;
            _mouse = host.Mouse ?? new VirtualMouseState();
            _fileManager = new QBasicFileManager(host.FileSystem);
            _basToCSharpLineMap = basToCSharpLineMap;
            RebuildProcedureLookup();
        }

        private void RebuildProcedureLookup()
        {
            _strippedProcedures.Clear();
            foreach (var kv in _program.Procedures)
            {
                _strippedProcedures[kv.Key] = kv.Value;
                string stripped = StripTypeSuffix(kv.Key);
                if (!_strippedProcedures.ContainsKey(stripped))
                    _strippedProcedures[stripped] = kv.Value;
            }
        }

        public void ToggleBreakpoint(int basLine)
        {
            lock (_stateLock)
            {
                if (!_breakpoints.Add(basLine)) _breakpoints.Remove(basLine);
                _hasBreakpoints = _breakpoints.Count > 0;
            }
            StateChanged?.Invoke();
        }

        public void ClearBreakpoints()
        {
            lock (_stateLock) { _breakpoints.Clear(); _hasBreakpoints = false; }
            StateChanged?.Invoke();
        }

        public void Pause()
        {
            lock (_stateLock)
            {
                if (_status == ExecutionStatus.Running || _status == ExecutionStatus.WaitingForInput)
                {
                    _pauseRequested = true;
                    _stepOneRequested = false;
                }
            }
            StateChanged?.Invoke();
        }

        public void Resume()
        {
            TaskCompletionSource<bool> tcs = null;
            lock (_stateLock)
            {
                _pauseRequested = false;
                _stepOneRequested = false;
                tcs = _resumeTcs;
                _resumeTcs = null;
                if (_status == ExecutionStatus.Paused) _status = ExecutionStatus.Running;
            }
            tcs?.TrySetResult(true);
            StateChanged?.Invoke();
        }

        public void StepOver()
        {
            TaskCompletionSource<bool> tcs = null;
            lock (_stateLock)
            {
                _pauseRequested = true;
                _stepOneRequested = false;
                tcs = _resumeTcs;
                _resumeTcs = null;
                if (_status == ExecutionStatus.Paused) _status = ExecutionStatus.Running;
            }
            tcs?.TrySetResult(true);
            StateChanged?.Invoke();
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            _stopwatch.Restart();
            _activeCt = cancellationToken;

            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ResetRuntimeState();
                    _status = ExecutionStatus.Running;
                    StateChanged?.Invoke();

                    var mainFrame = new ExecutionFrame
                    {
                        ProcedureName = "MAIN",
                        Kind = "MAIN",
                        IsMain = true,
                        CurrentBasLine = _program.MainStatements.FirstOrDefault()?.SourceLine ?? 1
                    };

                    lock (_stateLock) _callStack.Push(mainFrame);

                    var sig = await ExecuteStatementListAsync(_program.MainStatements, mainFrame, cancellationToken);

                    if (sig.Kind == FlowSignalKind.RunProgram)
                    {
                        _fileManager.Close();
                        if (TryLoadChainedProgram(sig.TargetLabel))
                        {
                            continue;
                        }
                        _status = ExecutionStatus.Completed;
                        break;
                    }

                    if (sig.Kind == FlowSignalKind.EndProgram || sig.Kind == FlowSignalKind.None)
                    {
                        _status = ExecutionStatus.Completed;
                    }
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                _status = ExecutionStatus.Ready;
            }
            catch (Exception ex)
            {
                _errorMessage = $"Runtime error at line {_currentBasLine}: {ex.Message}";
                _status = ExecutionStatus.Error;
                _host.LogEvent(_errorMessage);
            }
            finally
            {
                _activeCt = CancellationToken.None;
                _fileManager.Close();
                _stopwatch.Stop();
                StateChanged?.Invoke();
            }
        }

        private bool TryLoadChainedProgram(string rawTarget)
        {
            if (string.IsNullOrWhiteSpace(rawTarget)) return true; // RUN with no arg restarts current program

            string target = rawTarget.Trim();
            string targetWithExt = target.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase) ? target : target + ".BAS";

            string resolvedName = null;
            string sourceText = null;

            if (_host.TryResolveBasProgram(target, out resolvedName, out sourceText) ||
                _host.TryResolveBasProgram(targetWithExt, out resolvedName, out sourceText))
            {
                // Found via host catalog
            }
            else if (_host.FileSystem.TryGetFile(targetWithExt, out var vfsEntry) ||
                     _host.FileSystem.TryGetFile(target, out vfsEntry))
            {
                resolvedName = vfsEntry.FileName;
                sourceText = Cp437.DecodeBasBytes(vfsEntry.Content);
            }

            if (sourceText == null)
            {
                _host.LogEvent($"RUN target '{targetWithExt}' not found in virtual disk or program catalog.");
                _host.Screen.WriteText($"[RUN] Program '{targetWithExt}' not found on disk. Upload it to Virtual DOS to chain.", true);
                return false;
            }

            _program = QBasicParser.Parse(sourceText, resolvedName, new VfsBasSourceResolver(_host.FileSystem));
            _canonicalKeyCache.Clear();
            RebuildProcedureLookup();
            var transpiled = QBasicToCSharpTranspiler.Transpile(_program);
            _basToCSharpLineMap = transpiled.BasToCSharpLineMap;
            _host.LogEvent($"Chained execution via RUN -> {resolvedName} ({_program.SourceLines.Length} lines).");
            _host.OnProgramChained(resolvedName, sourceText);
            return true;
        }

        private void ResetRuntimeState()
        {
            lock (_stateLock)
            {
                _globalVars.Clear();
                _globalVarTypes.Clear();
                _globalFixedStringLens.Clear();
                _staticLocals.Clear();
                _staticUdts.Clear();
                _globalUdts.Clear();
                _dimSharedNames.Clear();
                _constants.Clear();
                _arrays.Clear();
                _segmentToArray.Clear();
                _dgroupBindings.Clear();
                _varToDgroupOffset.Clear();
                _callStack.Clear();
                _nextSegmentId = 0x6000;
                _nextDgroupOffset = 0x2000;
                _currentDefSeg = 0x5000;
                _hasExplicitDefSeg = false;
                _drawScale = 4;
                _drawAngleDeg = 0;
                _drawColor = -1;
                _dosFarHeapBytes = 327680;
                _dosDtaSeg = 0x5000;
                _dosDtaOff = 0x0080;
                _dosFindResults.Clear();
                _dosFindIndex = 0;
                _errorHandlerLabel = null;
                _lastErrorCode = 0;
                _lastErrorLine = 0;
                _inErrorHandler = false;
                _moduleDataPointers.Clear();
                _onKeyHandlers.Clear();
                _onKeyState.Clear();
                _userKeyDefs.Clear();
                _pendingKeyTraps.Clear();
                _activeKeyHandlers.Clear();
                _deferredKeys.Clear();
                ResetMachineState();
                _dosShell.Reset();
                _instructionsExecuted = 0;
                _currentBasLine = 0;
                _currentStatementPreview = string.Empty;
                _errorMessage = null;
                _pauseRequested = false;
                _stepOneRequested = false;
                _resumeTcs = null;
                _lastPaceSps = -1;
                _paceOriginMs = 0;
                _paceOriginInst = 0;
                _cpuCostUnits = 0;
                _paceOriginCost = 0;
                _lastYieldMs = 0;
                _lastVSyncTickMs = 0;
                _trackedImages.Clear();
                _emsPageSourceLabels.Clear();
                _memRangeSources.Clear();
                _pollEmptyCounter = 0;
            }
            _memory.Reset();
            _mouse.Reset();
            _host.Speaker.Reset();
            _host.Screen.SetScreenMode(0, forceReset: true);
        }

        private Dictionary<string, int> GetLabelIndex(List<BasStatement> statements)
        {
            if (_labelIndexCache.TryGetValue(statements, out var cached)) return cached;
            Dictionary<string, int> dict = null;
            for (int i = 0; i < statements.Count; i++)
            {
                if (statements[i] is LabelStmt lbl)
                {
                    dict ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    dict[lbl.LabelName] = i;
                }
            }
            dict ??= EmptyLabels;
            _labelIndexCache.AddOrUpdate(statements, dict);
            return dict;
        }

        private const int MaxCallDepth = 2000;

        private sealed class BlockActivation
        {
            public List<BasStatement> Statements;
            public Dictionary<string, int> LabelIndex;
            public ExecutionFrame Frame;
            public int Ip;
            public int ErrorResumeIp = -1;
            public bool IsSubCall;
            public bool IsGosub;
            public ExecutionFrame TelemetryFrame;
            public ExecutionFrame CallerFrame;
            public List<(string ParamName, AssignTarget CallerTarget)> ByRefBackups;
        }

        private async ValueTask<FlowSignal> ExecuteStatementListAsync(List<BasStatement> statements, ExecutionFrame frame, CancellationToken ct, int startIp = 0)
        {
            var rootLabelIndex = GetLabelIndex(statements);
            if (frame.ProcedureStatements == null)
            {
                frame.ProcedureStatements = statements;
                frame.ProcedureLabelIndex = rootLabelIndex;
            }

            var blockStack = new Stack<BlockActivation>();
            blockStack.Push(new BlockActivation
            {
                Statements = statements,
                LabelIndex = rootLabelIndex,
                Frame = frame,
                Ip = startIp
            });

            void UnwindSubOrGosub(BlockActivation act, bool copyByRef)
            {
                if (act.IsSubCall)
                {
                    if (copyByRef)
                        FinishSubCall(act.Frame, act.CallerFrame, act.ByRefBackups);
                    else
                    {
                        SaveStaticFrameLocals(act.Frame);
                        lock (_stateLock)
                        {
                            while (_callStack.Count > 0 && _callStack.Peek() != act.Frame)
                                _callStack.Pop();
                            if (_callStack.Count > 0) _callStack.Pop();
                        }
                    }
                }
                else if (act.IsGosub && act.TelemetryFrame != null)
                {
                    lock (_stateLock)
                    {
                        if (_callStack.Count > 0 && _callStack.Peek() == act.TelemetryFrame)
                            _callStack.Pop();
                    }
                }
            }

            try
            {
                while (blockStack.Count > 0)
                {
                    var top = blockStack.Peek();
                    var curFrame = top.Frame;
                    if (top.Ip >= top.Statements.Count)
                    {
                        blockStack.Pop();
                        UnwindSubOrGosub(top, copyByRef: true);
                        if (blockStack.Count > 0)
                        {
                            blockStack.Peek().Ip++;
                        }
                        continue;
                    }

                    ct.ThrowIfCancellationRequested();
                    var stmt = top.Statements[top.Ip];

                    if (stmt is LabelStmt)
                    {
                        top.Ip++;
                        continue;
                    }

                    await BeforeStatementAsync(stmt, curFrame, ct);
                    if (_onKeyHandlers.Count > 0)
                    {
                        var trapSig = await PumpKeyTrapsAsync(curFrame, stmt.SourceLine, ct);
                        if (trapSig.Kind == FlowSignalKind.EndProgram || trapSig.Kind == FlowSignalKind.RunProgram)
                        {
                            while (blockStack.Count > 0)
                                UnwindSubOrGosub(blockStack.Pop(), copyByRef: false);
                            return trapSig;
                        }
                    }

                    // Trampoline IF / CALL / GOSUB directly onto the heap block stack (zero C# stack growth)
                    if (stmt is IfStmt ifStmt)
                    {
                        bool matched = false;
                        foreach (var br in ifStmt.Branches)
                        {
                            if (br.Condition == null || EvalExpr(br.Condition, curFrame).IsTruthy())
                            {
                                matched = true;
                                blockStack.Push(new BlockActivation
                                {
                                    Statements = br.Statements,
                                    LabelIndex = GetLabelIndex(br.Statements),
                                    Frame = curFrame,
                                    Ip = 0
                                });
                                break;
                            }
                        }
                        if (!matched) top.Ip++;
                        continue;
                    }

                    if (stmt is CallStmt callStmt && !IsQbBiRoutine(callStmt.ProcedureName))
                    {
                        if (!TryResolveProcedure(callStmt.ProcedureName, out var subProc))
                            throw new InvalidOperationException($"Undefined SUB or FUNCTION: {callStmt.ProcedureName}");

                        var subFrame = PrepareSubCall(subProc, callStmt.Arguments, curFrame, stmt.SourceLine, out var byRefBackups);
                        var subLabels = GetLabelIndex(subProc.Body);
                        subFrame.ProcedureStatements = subProc.Body;
                        subFrame.ProcedureLabelIndex = subLabels;
                        lock (_stateLock) _callStack.Push(subFrame);
                        blockStack.Push(new BlockActivation
                        {
                            Statements = subProc.Body,
                            LabelIndex = subLabels,
                            Frame = subFrame,
                            Ip = 0,
                            IsSubCall = true,
                            CallerFrame = curFrame,
                            ByRefBackups = byRefBackups
                        });
                        continue;
                    }

                    if (stmt is GosubStmt gsStmt &&
                        curFrame.ProcedureLabelIndex != null &&
                        curFrame.ProcedureLabelIndex.TryGetValue(gsStmt.TargetLabel, out int gsIdx))
                    {
                        if (_callStack.Count >= MaxCallDepth)
                            throw new InvalidOperationException("Out of stack space");

                        var gsFrame = new ExecutionFrame
                        {
                            ProcedureName = gsStmt.TargetLabel,
                            Kind = "GOSUB",
                            CurrentBasLine = stmt.SourceLine,
                            ReturnBasLine = stmt.SourceLine,
                            ProcedureStatements = curFrame.ProcedureStatements,
                            ProcedureLabelIndex = curFrame.ProcedureLabelIndex
                        };
                        lock (_stateLock) _callStack.Push(gsFrame);
                        blockStack.Push(new BlockActivation
                        {
                            Statements = curFrame.ProcedureStatements,
                            LabelIndex = curFrame.ProcedureLabelIndex,
                            Frame = curFrame,
                            Ip = gsIdx,
                            IsGosub = true,
                            TelemetryFrame = gsFrame
                        });
                        continue;
                    }

                    FlowSignal sig;
                    try
                    {
                        sig = await ExecuteStatementAsync(stmt, curFrame, ct);
                    }
                    catch (Exception ex) when (!string.IsNullOrEmpty(_errorHandlerLabel) && _errorHandlerLabel != "0" && ex is not OperationCanceledException)
                    {
                        int newCode = ex is FileNotFoundException ? 53 : 5;
                        bool isNew = _lastErrorLine != stmt.SourceLine || _lastErrorCode != newCode;
                        _lastErrorCode = newCode;
                        _lastErrorLine = stmt.SourceLine;
                        if (isNew)
                        {
                            _host.LogEvent($"ERROR (code {_lastErrorCode}, handled by ON ERROR at line {stmt.SourceLine}): {ex.Message}");
                        }

                        if (_errorHandlerLabel == "__RESUME_NEXT__")
                        {
                            top.Ip++;
                            continue;
                        }

                        if (!_inErrorHandler && top.LabelIndex.TryGetValue(_errorHandlerLabel, out int errIp))
                        {
                            _inErrorHandler = true;
                            top.ErrorResumeIp = top.Ip;
                            top.Ip = errIp;
                            continue;
                        }
                        throw;
                    }

                    switch (sig.Kind)
                    {
                        case FlowSignalKind.None:
                            top.Ip++;
                            break;

                        case FlowSignalKind.Goto:
                            if (top.LabelIndex.TryGetValue(sig.TargetLabel, out int targetIdx))
                            {
                                top.Ip = targetIdx;
                            }
                            else
                            {
                                // Unwind nested IF/block activations within the same procedure until target label is found
                                bool jumped = false;
                                while (blockStack.Count > 1 && !blockStack.Peek().IsSubCall && !blockStack.Peek().IsGosub)
                                {
                                    blockStack.Pop();
                                    var parent = blockStack.Peek();
                                    if (parent.LabelIndex.TryGetValue(sig.TargetLabel, out int parentTargetIdx))
                                    {
                                        parent.Ip = parentTargetIdx;
                                        jumped = true;
                                        break;
                                    }
                                    if (parent.IsSubCall || parent.IsGosub) break;
                                }
                                if (!jumped)
                                {
                                    while (blockStack.Count > 0)
                                        UnwindSubOrGosub(blockStack.Pop(), copyByRef: false);
                                    return sig;
                                }
                            }
                            break;

                        case FlowSignalKind.ResumeNext:
                            _inErrorHandler = false;
                            if (top.ErrorResumeIp >= 0)
                            {
                                top.Ip = top.ErrorResumeIp + 1;
                                top.ErrorResumeIp = -1;
                            }
                            else
                            {
                                top.Ip++;
                            }
                            break;

                        case FlowSignalKind.ResumeRetry:
                            _inErrorHandler = false;
                            if (top.ErrorResumeIp >= 0)
                            {
                                top.Ip = top.ErrorResumeIp;
                                top.ErrorResumeIp = -1;
                            }
                            else
                            {
                                top.Ip++;
                            }
                            break;

                        case FlowSignalKind.ExitSub:
                            if (blockStack.Count == 1) return sig;
                            while (blockStack.Count > 1)
                            {
                                var popped = blockStack.Pop();
                                if (popped.IsSubCall)
                                {
                                    UnwindSubOrGosub(popped, copyByRef: true);
                                    if (blockStack.Count > 0) blockStack.Peek().Ip++;
                                    break;
                                }
                                UnwindSubOrGosub(popped, copyByRef: false);
                            }
                            break;

                        case FlowSignalKind.GosubReturn:
                            if (blockStack.Count == 1) return sig;
                            while (blockStack.Count > 1)
                            {
                                var popped = blockStack.Pop();
                                if (popped.IsSubCall)
                                {
                                    UnwindSubOrGosub(popped, copyByRef: true);
                                    if (blockStack.Count > 0) blockStack.Peek().Ip++;
                                    break;
                                }
                                if (popped.IsGosub)
                                {
                                    UnwindSubOrGosub(popped, copyByRef: false);
                                    if (blockStack.Count > 0)
                                    {
                                        if (!string.IsNullOrEmpty(sig.TargetLabel) && blockStack.Peek().LabelIndex.TryGetValue(sig.TargetLabel, out int retIdx))
                                            blockStack.Peek().Ip = retIdx;
                                        else
                                            blockStack.Peek().Ip++;
                                    }
                                    break;
                                }
                                UnwindSubOrGosub(popped, copyByRef: false);
                            }
                            break;

                        case FlowSignalKind.ExitFor:
                        case FlowSignalKind.ExitDo:
                        case FlowSignalKind.ExitFunction:
                            if (blockStack.Count == 1) return sig;
                            // Exit out of nested IF blocks inside the loop/function
                            while (blockStack.Count > 0 && !blockStack.Peek().IsSubCall && !blockStack.Peek().IsGosub)
                            {
                                blockStack.Pop();
                                if (blockStack.Count == 0) return sig;
                            }
                            return sig;

                        case FlowSignalKind.EndProgram:
                        case FlowSignalKind.RunProgram:
                            while (blockStack.Count > 0)
                                UnwindSubOrGosub(blockStack.Pop(), copyByRef: false);
                            return sig;
                    }
                }
            }
            catch
            {
                while (blockStack.Count > 0)
                    UnwindSubOrGosub(blockStack.Pop(), copyByRef: false);
                throw;
            }

            return FlowSignal.None;
        }

        private int GetStatementCpuCost(BasStatement stmt)
        {
            // Direct memory byte writes (e.g., POKE into A000h VRAM) bypass coordinate mapping,
            // clipping, and graphics cursor tracking, so they run ~2.8x faster than PSET on real CPUs.
            if (stmt is PokeStmt) return 35;
            if (stmt is GraphicsStmt gfx && (gfx.Command == "PSET" || gfx.Command == "PRESET"))
                return _host.Screen.HasLogicalWindow ? 125 : BaseStatementCost;
            return BaseStatementCost;
        }

        private ValueTask BeforeStatementAsync(BasStatement stmt, ExecutionFrame frame, CancellationToken ct)
        {
            _currentBasLine = stmt.SourceLine;
            _currentStatementPreview = stmt.SourcePreview;
            frame.CurrentBasLine = stmt.SourceLine;
            if (_memory.HasRawIsr9) PumpIrq();
            long inst = ++_instructionsExecuted;
            _cpuCostUnits += GetStatementCpuCost(stmt);

            if (_pauseRequested || _stepOneRequested || _hasBreakpoints)
            {
                return BeforeStatementDebugAsync(stmt, ct);
            }

            return CheckCpuPacing(inst, ct);
        }

        private ValueTask CheckCpuPacing(long inst, CancellationToken ct)
        {
            double targetSps = _host.Config.EffectiveStatementsPerSecond;
            if (targetSps > 0)
            {
                long cost = _cpuCostUnits;
                if (targetSps != _lastPaceSps)
                {
                    _lastPaceSps = targetSps;
                    _paceOriginMs = _stopwatch.Elapsed.TotalMilliseconds;
                    _paceOriginInst = inst;
                    _paceOriginCost = cost;
                }
                long deltaInst = inst - _paceOriginInst;
                int checkEvery = targetSps >= 40000 ? 256 : (targetSps >= 10000 ? 64 : (targetSps >= 2000 ? 16 : 1));
                if (deltaInst > 0 && (deltaInst % checkEvery) == 0)
                {
                    long deltaCost = cost - _paceOriginCost;
                    double expectedMs = deltaCost * (1000.0 / (targetSps * BaseStatementCost));
                    double actualMs = _stopwatch.Elapsed.TotalMilliseconds - _paceOriginMs;
                    double aheadMs = expectedMs - actualMs;
                    if (aheadMs >= 8.0)
                    {
                        int delayMs = Math.Min(30, (int)aheadMs);
                        return DelayAndContinueAsync(delayMs, ct);
                    }
                    if (aheadMs < -50.0)
                    {
                        _paceOriginMs = _stopwatch.Elapsed.TotalMilliseconds;
                        _paceOriginInst = inst;
                        _paceOriginCost = cost;
                    }
                }
            }
            else
            {
                _lastPaceSps = 0;
                if ((inst & 8191) == 0)
                {
                    double nowMs = _stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs - _lastYieldMs >= 12.0)
                    {
                        _lastYieldMs = nowMs;
                        return YieldCpuAsync();
                    }
                }
            }
            return ValueTask.CompletedTask;
        }

        private async ValueTask DelayAndContinueAsync(int delayMs, CancellationToken ct)
        {
            await Task.Delay(delayMs, ct);
        }

        private static async ValueTask YieldCpuAsync()
        {
            await Task.Yield();
        }

        private async ValueTask BeforeStatementDebugAsync(BasStatement stmt, CancellationToken ct)
        {
            bool shouldPause = false;
            lock (_stateLock)
            {
                if (_pauseRequested && !_stepOneRequested)
                {
                    shouldPause = true;
                }
                else if (_breakpoints.Contains(stmt.SourceLine) && !_stepOneRequested)
                {
                    shouldPause = true;
                    _pauseRequested = true;
                }
            }

            if (shouldPause)
            {
                await WaitWhilePausedAsync(ct);
                _lastPaceSps = -1;
            }
            else if (_stepOneRequested)
            {
                lock (_stateLock)
                {
                    _stepOneRequested = false;
                    _pauseRequested = true;
                }
                StateChanged?.Invoke();
            }

            await CheckCpuPacing(_instructionsExecuted, ct);
        }

        private async ValueTask<FlowSignal> PumpKeyTrapsAsync(ExecutionFrame frame, int currentLine, CancellationToken ct)
        {
            while (_host.HasPendingKey())
            {
                string key = _host.PollKey();
                if (string.IsNullOrEmpty(key)) break;
                int matched = MatchKeyTrap(key);
                if (matched > 0 && _onKeyHandlers.TryGetValue(matched, out string lbl) && !string.IsNullOrEmpty(lbl) && lbl != "0")
                {
                    int state = _onKeyState.TryGetValue(matched, out int s) ? s : 0;
                    if (state == 1 || state == 2)
                    {
                        _pendingKeyTraps.Enqueue(matched);
                        continue;
                    }
                }
                _deferredKeys.Enqueue(key);
            }

            if (_pendingKeyTraps.Count == 0 || frame.ProcedureLabelIndex == null || frame.ProcedureStatements == null)
                return FlowSignal.None;

            int count = _pendingKeyTraps.Count;
            for (int i = 0; i < count; i++)
            {
                if (!_pendingKeyTraps.TryDequeue(out int k)) break;
                if (!_onKeyHandlers.TryGetValue(k, out string target) || string.IsNullOrEmpty(target) || target == "0")
                    continue;
                int state = _onKeyState.TryGetValue(k, out int st) ? st : 0;
                if (state == 2 || _activeKeyHandlers.Contains(k))
                {
                    _pendingKeyTraps.Enqueue(k);
                    continue;
                }
                if (state != 1) continue;
                if (!frame.ProcedureLabelIndex.TryGetValue(target, out int gsIdx)) continue;

                _activeKeyHandlers.Add(k);
                var gsFrame = new ExecutionFrame
                {
                    ProcedureName = target,
                    Kind = "GOSUB",
                    CurrentBasLine = currentLine,
                    ReturnBasLine = currentLine
                };
                lock (_stateLock) _callStack.Push(gsFrame);
                try
                {
                    var gsSig = await ExecuteStatementListAsync(frame.ProcedureStatements, frame, ct, startIp: gsIdx);
                    if (gsSig.Kind == FlowSignalKind.EndProgram || gsSig.Kind == FlowSignalKind.RunProgram)
                        return gsSig;
                }
                finally
                {
                    _activeKeyHandlers.Remove(k);
                    lock (_stateLock)
                    {
                        if (_callStack.Count > 0 && _callStack.Peek() == gsFrame)
                            _callStack.Pop();
                    }
                }
            }
            return FlowSignal.None;
        }

        private int MatchKeyTrap(string key)
        {
            if (key.Length == 2 && key[0] == '\0')
            {
                int ext = key[1];
                int arrowTrap = ext switch
                {
                    72 => 11, // Up
                    75 => 12, // Left
                    77 => 13, // Right
                    80 => 14, // Down
                    _ => 0
                };
                if (arrowTrap > 0) return arrowTrap;
                foreach (var kv in _userKeyDefs)
                {
                    if (kv.Value.ScanCode == ext) return kv.Key;
                }
                return 0;
            }

            if (key.Length == 1 && TryGetKeyScanCode(key[0], out int scan))
            {
                foreach (var kv in _userKeyDefs)
                {
                    if (kv.Value.ScanCode == scan) return kv.Key;
                }
            }
            return 0;
        }

        private static bool TryGetKeyScanCode(char ch, out int scanCode)
        {
            scanCode = char.ToUpperInvariant(ch) switch
            {
                '\x1B' => 0x01, // ESC
                '1' => 0x02, '2' => 0x03, '3' => 0x04, '4' => 0x05, '5' => 0x06,
                '6' => 0x07, '7' => 0x08, '8' => 0x09, '9' => 0x0A, '0' => 0x0B,
                '\b' => 0x0E, '\t' => 0x0F,
                'Q' => 0x10, 'W' => 0x11, 'E' => 0x12, 'R' => 0x13, 'T' => 0x14,
                'Y' => 0x15, 'U' => 0x16, 'I' => 0x17, 'O' => 0x18, 'P' => 0x19,
                '\r' => 0x1C,
                'A' => 0x1E, 'S' => 0x1F, 'D' => 0x20, 'F' => 0x21, 'G' => 0x22,
                'H' => 0x23, 'J' => 0x24, 'K' => 0x25, 'L' => 0x26,
                'Z' => 0x2C, 'X' => 0x2D, 'C' => 0x2E, 'V' => 0x2F, 'B' => 0x30,
                'N' => 0x31, 'M' => 0x32,
                ' ' => 0x39,
                _ => 0
            };
            return scanCode != 0;
        }

        private async Task WaitWhilePausedAsync(CancellationToken ct)
        {
            TaskCompletionSource<bool> tcs;
            lock (_stateLock)
            {
                _status = ExecutionStatus.Paused;
                _resumeTcs ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                tcs = _resumeTcs;
            }
            StateChanged?.Invoke();

            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                await tcs.Task;
            }
        }

        private async ValueTask<FlowSignal> ExecuteStatementAsync(BasStatement stmt, ExecutionFrame frame, CancellationToken ct)
        {
            switch (stmt)
            {
                case NoOpStmt:
                case DataStmt:
                    return FlowSignal.None;

                case SharedStmt shared:
                    foreach (var v in shared.VariableNames)
                        frame.SharedBindings.Add(CanonicalVarKey(v));
                    return FlowSignal.None;

                case DimStmt dim:
                    foreach (var decl in dim.Declarations)
                    {
                        bool isUdt = !string.IsNullOrEmpty(decl.ExplicitType) && _program.UserTypes.ContainsKey(decl.ExplicitType);
                        string canonName = CanonicalVarKey(decl.Name);
                        bool isGlobalScope = dim.IsShared || frame.IsMain;
                        bool isStaticVar = !isGlobalScope && (dim.IsStatic || frame.IsStaticProcedure);

                        if (dim.IsShared)
                        {
                            _dimSharedNames.Add(canonName);
                            frame.SharedBindings.Add(canonName);
                        }
                        else if (!frame.IsMain)
                        {
                            frame.LocalNames.Add(canonName);
                        }

                        if (decl.Dimensions.Count > 0)
                        {
                            var lowers = new int[decl.Dimensions.Count];
                            var uppers = new int[decl.Dimensions.Count];
                            for (int i = 0; i < decl.Dimensions.Count; i++)
                            {
                                lowers[i] = i < decl.LowerBounds.Count ? EvalExpr(decl.LowerBounds[i], frame).AsInt() : _program.OptionBase;
                                uppers[i] = Math.Max(lowers[i], EvalExpr(decl.Dimensions[i], frame).AsInt());
                            }
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name, isGlobalScope ? null : frame);
                            AllocateArray(decl.Name, lowers, uppers, type, isUdt ? decl.ExplicitType : null, decl.FixedStringLength);
                        }
                        else if (isUdt)
                        {
                            lock (_stateLock)
                            {
                                if (isGlobalScope)
                                {
                                    _globalUdts[canonName] = CreateUdtInstance(decl.ExplicitType);
                                }
                                else if (isStaticVar)
                                {
                                    if (!_staticUdts.TryGetValue(frame.ProcedureName, out var procUdts))
                                    {
                                        procUdts = new Dictionary<string, UdtInstance>(StringComparer.OrdinalIgnoreCase);
                                        _staticUdts[frame.ProcedureName] = procUdts;
                                    }
                                    if (!procUdts.TryGetValue(canonName, out var existingUdt))
                                    {
                                        existingUdt = CreateUdtInstance(decl.ExplicitType);
                                        procUdts[canonName] = existingUdt;
                                    }
                                    frame.LocalUdts[canonName] = existingUdt;
                                }
                                else
                                {
                                    frame.LocalUdts[canonName] = CreateUdtInstance(decl.ExplicitType);
                                }
                            }
                        }
                        else
                        {
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name, isGlobalScope ? null : frame);
                            lock (_stateLock)
                            {
                                if (isGlobalScope)
                                {
                                    if (!string.IsNullOrEmpty(decl.ExplicitType))
                                    {
                                        _globalVarTypes[canonName] = type;
                                        _canonicalKeyCache.Clear();
                                    }
                                    if (decl.FixedStringLength > 0)
                                        _globalFixedStringLens[canonName] = decl.FixedStringLength;
                                }
                                else
                                {
                                    if (!string.IsNullOrEmpty(decl.ExplicitType))
                                        frame.LocalVarTypes[canonName] = type;
                                    if (decl.FixedStringLength > 0)
                                        frame.LocalFixedStringLens[canonName] = decl.FixedStringLength;
                                }
                            }

                            if (isStaticVar)
                            {
                                frame.StaticVarKeys.Add(canonName);
                                bool restored = false;
                                lock (_stateLock)
                                {
                                    if (_staticLocals.TryGetValue(frame.ProcedureName, out var procStatics) &&
                                        procStatics.TryGetValue(canonName, out var savedVal))
                                    {
                                        frame.Locals[canonName] = savedVal;
                                        restored = true;
                                    }
                                }
                                if (restored) continue;
                            }

                            var def = type == QBasicDataType.String
                                ? QBasicValue.FromString(decl.FixedStringLength > 0 ? new string(' ', decl.FixedStringLength) : "")
                                : QBasicValue.FromNumber(0, type);
                            SetVariable(decl.Name, def, frame, forceGlobal: dim.IsShared);
                        }
                    }
                    return FlowSignal.None;

                case EraseStmt erase:
                    lock (_stateLock)
                    {
                        foreach (var name in erase.ArrayNames)
                        {
                            if (_arrays.TryGetValue(name, out var arr))
                            {
                                arr.Cells.Clear();
                                arr.UdtCells.Clear();
                                arr.BinaryBuffer = null;
                                arr.BinaryBufferDirty = true;
                            }
                        }
                    }
                    return FlowSignal.None;

                case ConstStmt c:
                    if (c.Definitions.Count > 0)
                    {
                        foreach (var (cName, cVal) in c.Definitions)
                            _constants[cName] = EvalExpr(cVal, frame);
                    }
                    else
                    {
                        _constants[c.Name] = EvalExpr(c.Value, frame);
                    }
                    return FlowSignal.None;

                case AssignStmt assign:
                {
                    if ((_globalUdts.Count > 0 || frame.LocalUdts.Count > 0 || _arrays.Count > 0) &&
                        TryExecuteUdtAssignment(assign, frame))
                        return FlowSignal.None;

                    var val = EvalExpr(assign.Value, frame);
                    if (string.IsNullOrEmpty(assign.MemberField))
                    {
                        if (assign.ArrayIndices == null || assign.ArrayIndices.Count == 0)
                        {
                            SetVariable(assign.VariableName, val, frame);
                            return FlowSignal.None;
                        }
                        if (assign.ArrayIndices.Count == 1)
                        {
                            int idx0 = EvalExpr(assign.ArrayIndices[0], frame).AsInt();
                            SetArrayElement1D(assign.VariableName, idx0, val);
                            return FlowSignal.None;
                        }
                    }
                    AssignToTarget(new AssignTarget
                    {
                        VariableName = assign.VariableName,
                        ArrayIndices = assign.ArrayIndices,
                        MemberField = assign.MemberField
                    }, val, frame);
                    return FlowSignal.None;
                }

                case MidAssignStmt midAssign:
                {
                    string existing = ReadTargetValue(midAssign.Target, frame).AsString();
                    int start = Math.Max(1, EvalExpr(midAssign.StartExpr, frame).AsInt()) - 1;
                    string repl = EvalExpr(midAssign.ValueExpr, frame).AsString();
                    int maxLen = midAssign.LengthExpr != null
                        ? Math.Max(0, EvalExpr(midAssign.LengthExpr, frame).AsInt())
                        : repl.Length;

                    if (start < existing.Length && maxLen > 0 && repl.Length > 0)
                    {
                        int count = Math.Min(Math.Min(maxLen, repl.Length), existing.Length - start);
                        var chars = existing.ToCharArray();
                        for (int i = 0; i < count; i++) chars[start + i] = repl[i];
                        AssignToTarget(midAssign.Target, QBasicValue.FromString(new string(chars)), frame);
                    }
                    return FlowSignal.None;
                }

                case ClsStmt cls:
                {
                    _pollEmptyCounter = 0;
                    int mode = cls.Mode != null ? EvalExpr(cls.Mode, frame).AsInt() : 0;
                    _host.Screen.Cls(mode);
                    return FlowSignal.None;
                }

                case ScreenStmt scr:
                {
                    int mode = scr.Mode != null ? EvalExpr(scr.Mode, frame).AsInt() : _host.Screen.ScreenModeNumber;
                    int cs = scr.ColorSwitch != null ? EvalExpr(scr.ColorSwitch, frame).AsInt() : 0;
                    int ap = scr.ActivePage != null ? EvalExpr(scr.ActivePage, frame).AsInt() : _host.Screen.ActivePage;
                    int vp = scr.VisualPage != null ? EvalExpr(scr.VisualPage, frame).AsInt() : _host.Screen.VisualPage;
                    _host.Screen.SetScreenMode(mode, cs, ap, vp);
                    _drawScale = 4;
                    _drawAngleDeg = 0;
                    _drawColor = -1;
                    return FlowSignal.None;
                }

                case PcopyStmt pcopy:
                {
                    int src = pcopy.SourcePage != null ? EvalExpr(pcopy.SourcePage, frame).AsInt() : 0;
                    int dst = pcopy.DestPage != null ? EvalExpr(pcopy.DestPage, frame).AsInt() : 0;
                    _host.Screen.CopyPage(src, dst);
                    return FlowSignal.None;
                }

                case ColorStmt col:
                {
                    int? fg = col.Foreground != null ? EvalExpr(col.Foreground, frame).AsInt() : null;
                    int? bg = col.Background != null ? EvalExpr(col.Background, frame).AsInt() : null;
                    _host.Screen.SetColor(fg, bg);
                    return FlowSignal.None;
                }

                case LocateStmt loc:
                {
                    int? r = loc.Row != null ? (int)Math.Round(EvalExpr(loc.Row, frame).AsDouble(), MidpointRounding.ToEven) : null;
                    int? c = loc.Column != null ? (int)Math.Round(EvalExpr(loc.Column, frame).AsDouble(), MidpointRounding.ToEven) : null;
                    bool? cur = loc.Cursor != null ? EvalExpr(loc.Cursor, frame).AsInt() != 0 : null;
                    _host.Screen.Locate(r, c, cur);
                    return FlowSignal.None;
                }

                case WidthStmt w:
                {
                    int cols = w.Columns != null ? EvalExpr(w.Columns, frame).AsInt() : 80;
                    int rows = w.Rows != null ? EvalExpr(w.Rows, frame).AsInt() : 0;
                    _host.Screen.SetWidth(cols, rows);
                    return FlowSignal.None;
                }

                case ViewPrintStmt vp:
                {
                    int top = vp.TopRow != null ? EvalExpr(vp.TopRow, frame).AsInt() : 1;
                    int bot = vp.BottomRow != null ? EvalExpr(vp.BottomRow, frame).AsInt() : _host.Screen.Rows;
                    _host.Screen.SetViewPrint(top, bot);
                    return FlowSignal.None;
                }

                case ViewGraphicsStmt vg:
                {
                    if (vg.IsReset)
                    {
                        _host.Screen.ResetGraphicsViewport();
                    }
                    else
                    {
                        int x1 = EvalExpr(vg.X1, frame).AsInt();
                        int y1 = EvalExpr(vg.Y1, frame).AsInt();
                        int x2 = EvalExpr(vg.X2, frame).AsInt();
                        int y2 = EvalExpr(vg.Y2, frame).AsInt();
                        int? fill = vg.FillColor != null ? EvalExpr(vg.FillColor, frame).AsInt() : null;
                        int? border = vg.BorderColor != null ? EvalExpr(vg.BorderColor, frame).AsInt() : null;
                        _host.Screen.SetGraphicsViewport(x1, y1, x2, y2, vg.IsScreenCoords, fill, border);
                    }
                    return FlowSignal.None;
                }

                case WindowStmt win:
                {
                    if (win.IsReset)
                    {
                        _host.Screen.ResetLogicalWindow();
                    }
                    else
                    {
                        double x1 = EvalExpr(win.X1, frame).AsDouble();
                        double y1 = EvalExpr(win.Y1, frame).AsDouble();
                        double x2 = EvalExpr(win.X2, frame).AsDouble();
                        double y2 = EvalExpr(win.Y2, frame).AsDouble();
                        _host.Screen.SetLogicalWindow(x1, y1, x2, y2, win.IsScreenCoords);
                    }
                    return FlowSignal.None;
                }

                case PrintStmt print:
                    ExecutePrint(print, frame);
                    return FlowSignal.None;

                case InputStmt input:
                    await ExecuteInputAsync(input, frame, ct);
                    return FlowSignal.None;

                case SleepStmt sleep:
                    await ExecuteSleepAsync(sleep, frame, ct);
                    return FlowSignal.None;

                case PlayStmt play:
                    await ExecutePlayAsync(play, frame, ct);
                    return FlowSignal.None;

                case SoundStmt sound:
                {
                    _pollEmptyCounter = 0;
                    double freq = EvalExpr(sound.Frequency, frame).AsDouble();
                    double ticks = EvalExpr(sound.DurationTicks, frame).AsDouble();
                    int ms = Math.Max(15, (int)Math.Round(ticks * 1000.0 / 18.2));
                    var tone = new SpeakerToneEvent
                    {
                        FrequencyHz = freq,
                        DurationMs = ms,
                        IsPause = freq < 37,
                        NoteLabel = $"SOUND {freq:F0}Hz"
                    };
                    _host.Speaker.RecordTone(tone);
                    await _host.PlaySpeakerToneAsync(tone, ct);
                    return FlowSignal.None;
                }

                case BeepStmt:
                {
                    var tone = new SpeakerToneEvent { FrequencyHz = 800, DurationMs = 200, NoteLabel = "BEEP" };
                    _host.Speaker.RecordTone(tone);
                    await _host.PlaySpeakerToneAsync(tone, ct);
                    return FlowSignal.None;
                }

                case GotoStmt g:
                    return FlowSignal.Goto(g.TargetLabel);

                case GosubStmt gs:
                    if (frame.ProcedureLabelIndex != null && frame.ProcedureLabelIndex.TryGetValue(gs.TargetLabel, out int gsIdx))
                    {
                        var gsFrame = new ExecutionFrame
                        {
                            ProcedureName = gs.TargetLabel,
                            Kind = "GOSUB",
                            CurrentBasLine = stmt.SourceLine,
                            ReturnBasLine = stmt.SourceLine
                        };
                        lock (_stateLock) _callStack.Push(gsFrame);
                        try
                        {
                            var gsSig = await ExecuteStatementListAsync(frame.ProcedureStatements, frame, ct, startIp: gsIdx);
                            if (gsSig.Kind == FlowSignalKind.GosubReturn)
                            {
                                return string.IsNullOrEmpty(gsSig.TargetLabel)
                                    ? FlowSignal.None
                                    : FlowSignal.Goto(gsSig.TargetLabel);
                            }
                            return gsSig;
                        }
                        finally
                        {
                            lock (_stateLock)
                            {
                                if (_callStack.Count > 0 && _callStack.Peek() == gsFrame)
                                    _callStack.Pop();
                            }
                        }
                    }
                    if (TryResolveProcedure(gs.TargetLabel, out _))
                    {
                        return await InvokeProcedureAsync(gs.TargetLabel, Array.Empty<BasExpr>(), frame, stmt.SourceLine, ct);
                    }
                    throw new InvalidOperationException($"GOSUB target label not found: {gs.TargetLabel}");

                case ReturnStmt ret:
                    return FlowSignal.Return(ret.TargetLabel);

                case CallStmt call:
                {
                    var sig = await InvokeProcedureAsync(call.ProcedureName, call.Arguments, frame, stmt.SourceLine, ct);
                    return (sig.Kind == FlowSignalKind.EndProgram || sig.Kind == FlowSignalKind.RunProgram) ? sig : FlowSignal.None;
                }

                case IfStmt ifStmt:
                    foreach (var br in ifStmt.Branches)
                    {
                        if (br.Condition == null || EvalExpr(br.Condition, frame).IsTruthy())
                        {
                            return await ExecuteStatementListAsync(br.Statements, frame, ct);
                        }
                    }
                    return FlowSignal.None;

                case SelectCaseStmt sel:
                    return await ExecuteSelectCaseAsync(sel, frame, ct);

                case ForStmt forStmt:
                {
                    double start = EvalExpr(forStmt.StartExpr, frame).AsDouble();
                    double end = EvalExpr(forStmt.EndExpr, frame).AsDouble();
                    double step = forStmt.StepExpr != null ? EvalExpr(forStmt.StepExpr, frame).AsDouble() : 1.0;
                    var varType = _program.ResolveDefaultType(forStmt.LoopVar, frame?.DefaultLetterTypes);
                    SetVariable(forStmt.LoopVar, QBasicValue.FromNumber(start, varType), frame);

                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        double cur = GetVariable(forStmt.LoopVar, frame).AsDouble();
                        if ((step >= 0 && cur > end + 1e-9) || (step < 0 && cur < end - 1e-9))
                            break;

                        if (forStmt.Body.Count == 0)
                        {
                            await BeforeStatementAsync(forStmt, frame, ct);
                            if (_onKeyHandlers.Count > 0)
                            {
                                var trapSig = await PumpKeyTrapsAsync(frame, forStmt.SourceLine, ct);
                                if (trapSig.Kind == FlowSignalKind.EndProgram || trapSig.Kind == FlowSignalKind.RunProgram)
                                    return trapSig;
                            }
                        }
                        else
                        {
                            var sig = await ExecuteStatementListAsync(forStmt.Body, frame, ct);
                            if (sig.Kind == FlowSignalKind.ExitFor) break;
                            if (sig.Kind != FlowSignalKind.None) return sig;
                        }

                        double updated = GetVariable(forStmt.LoopVar, frame).AsDouble() + step;
                        SetVariable(forStmt.LoopVar, QBasicValue.FromNumber(updated, varType), frame);
                    }
                    return FlowSignal.None;
                }

                case WhileStmt whileStmt:
                    while (EvalExpr(whileStmt.Condition, frame).IsTruthy())
                    {
                        ct.ThrowIfCancellationRequested();
                        if (whileStmt.Body.Count == 0)
                        {
                            await BeforeStatementAsync(whileStmt, frame, ct);
                            if (_onKeyHandlers.Count > 0)
                            {
                                var trapSig = await PumpKeyTrapsAsync(frame, whileStmt.SourceLine, ct);
                                if (trapSig.Kind == FlowSignalKind.EndProgram || trapSig.Kind == FlowSignalKind.RunProgram)
                                    return trapSig;
                            }
                        }
                        else
                        {
                            var sig = await ExecuteStatementListAsync(whileStmt.Body, frame, ct);
                            if (sig.Kind != FlowSignalKind.None) return sig;
                        }
                    }
                    return FlowSignal.None;

                case DoLoopStmt doStmt:
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (doStmt.PreCondition != null)
                        {
                            bool cond = EvalExpr(doStmt.PreCondition, frame).IsTruthy();
                            if (doStmt.PreIsUntil ? cond : !cond) break;
                        }

                        if (doStmt.Body.Count == 0)
                        {
                            await BeforeStatementAsync(doStmt, frame, ct);
                            if (_onKeyHandlers.Count > 0)
                            {
                                var trapSig = await PumpKeyTrapsAsync(frame, doStmt.SourceLine, ct);
                                if (trapSig.Kind == FlowSignalKind.EndProgram || trapSig.Kind == FlowSignalKind.RunProgram)
                                    return trapSig;
                            }
                        }
                        else
                        {
                            var sig = await ExecuteStatementListAsync(doStmt.Body, frame, ct);
                            if (sig.Kind == FlowSignalKind.ExitDo) break;
                            if (sig.Kind != FlowSignalKind.None) return sig;
                        }

                        if (doStmt.PostCondition != null)
                        {
                            bool cond = EvalExpr(doStmt.PostCondition, frame).IsTruthy();
                            if (doStmt.PostIsUntil ? cond : !cond) break;
                        }
                    }
                    return FlowSignal.None;

                case ExitStmt exitStmt:
                    return FlowSignal.Exit(exitStmt.TargetKind);

                case EndProgramStmt:
                    return FlowSignal.EndProgram;

                case RunProgramStmt runStmt:
                {
                    string target = runStmt.TargetProgram != null ? EvalExpr(runStmt.TargetProgram, frame).AsString() : string.Empty;
                    return FlowSignal.RunProgram(target);
                }

                case ShellStmt shellStmt:
                {
                    string cmd = shellStmt.CommandExpr != null ? EvalExpr(shellStmt.CommandExpr, frame).AsString() : string.Empty;
                    ExecuteVirtualDosShell(cmd);
                    return FlowSignal.None;
                }

                case OnErrorStmt onErr:
                    _errorHandlerLabel = onErr.TargetLabel;
                    _inErrorHandler = false;
                    return FlowSignal.None;

                case KeyStmt keyStmt:
                {
                    switch (keyStmt.Action)
                    {
                        case "OFF":
                        case "ON":
                        case "LIST":
                            return FlowSignal.None;
                        case "TRAP_ON":
                        {
                            int k = EvalExpr(keyStmt.KeyNumber, frame).AsInt();
                            _onKeyState[k] = 1;
                            return FlowSignal.None;
                        }
                        case "TRAP_OFF":
                        {
                            int k = EvalExpr(keyStmt.KeyNumber, frame).AsInt();
                            _onKeyState[k] = 0;
                            return FlowSignal.None;
                        }
                        case "TRAP_STOP":
                        {
                            int k = EvalExpr(keyStmt.KeyNumber, frame).AsInt();
                            _onKeyState[k] = 2;
                            return FlowSignal.None;
                        }
                        case "DEFINE":
                        {
                            int k = EvalExpr(keyStmt.KeyNumber, frame).AsInt();
                            if (k >= 15 && k <= 25 && keyStmt.ValueExpr != null)
                            {
                                string spec = EvalExpr(keyStmt.ValueExpr, frame).AsString();
                                if (spec.Length >= 2)
                                    _userKeyDefs[k] = (spec[0], spec[1]);
                                else if (spec.Length == 1)
                                    _userKeyDefs[k] = (0, spec[0]);
                            }
                            return FlowSignal.None;
                        }
                    }
                    return FlowSignal.None;
                }

                case OnKeyStmt onKey:
                {
                    int k = EvalExpr(onKey.KeyNumber, frame).AsInt();
                    if (string.IsNullOrEmpty(onKey.TargetLabel) || onKey.TargetLabel == "0")
                        _onKeyHandlers.Remove(k);
                    else
                        _onKeyHandlers[k] = onKey.TargetLabel;
                    return FlowSignal.None;
                }

                case OnBranchStmt onBranch:
                {
                    int idx = (int)Math.Round(EvalExpr(onBranch.IndexExpr, frame).AsDouble(), MidpointRounding.ToEven);
                    if (idx < 1 || idx > onBranch.Targets.Count)
                        return FlowSignal.None;
                    string target = onBranch.Targets[idx - 1];
                    if (!onBranch.IsGosub)
                        return FlowSignal.Goto(target);

                    if (frame.ProcedureLabelIndex != null && frame.ProcedureLabelIndex.TryGetValue(target, out int brIdx))
                    {
                        var gsFrame = new ExecutionFrame
                        {
                            ProcedureName = target,
                            Kind = "GOSUB",
                            CurrentBasLine = stmt.SourceLine,
                            ReturnBasLine = stmt.SourceLine
                        };
                        lock (_stateLock) _callStack.Push(gsFrame);
                        try
                        {
                            var gsSig = await ExecuteStatementListAsync(frame.ProcedureStatements, frame, ct, startIp: brIdx);
                            if (gsSig.Kind == FlowSignalKind.GosubReturn)
                            {
                                return string.IsNullOrEmpty(gsSig.TargetLabel)
                                    ? FlowSignal.None
                                    : FlowSignal.Goto(gsSig.TargetLabel);
                            }
                            return gsSig;
                        }
                        finally
                        {
                            lock (_stateLock)
                            {
                                if (_callStack.Count > 0 && _callStack.Peek() == gsFrame)
                                    _callStack.Pop();
                            }
                        }
                    }
                    throw new InvalidOperationException($"ON...GOSUB target label not found: {target}");
                }

                case ResumeStmt res:
                    if (res.IsNext) return FlowSignal.ResumeNext;
                    if (!string.IsNullOrEmpty(res.TargetLabel))
                    {
                        _inErrorHandler = false;
                        return FlowSignal.Goto(res.TargetLabel);
                    }
                    return FlowSignal.ResumeRetry;

                case RandomizeStmt rand:
                    _lib.Randomize(rand.Seed != null ? EvalExpr(rand.Seed, frame).AsDouble() : null);
                    return FlowSignal.None;

                case SwapStmt swap:
                {
                    var leftT = swap.Left ?? new AssignTarget { VariableName = swap.VarA };
                    var rightT = swap.Right ?? new AssignTarget { VariableName = swap.VarB };
                    if (TryGetTargetUdt(leftT, frame, out var leftUdt) && TryGetTargetUdt(rightT, frame, out var rightUdt))
                    {
                        if (!ReferenceEquals(leftUdt, rightUdt))
                        {
                            var tmp = new Dictionary<string, QBasicValue>(leftUdt.Fields, StringComparer.OrdinalIgnoreCase);
                            leftUdt.Fields.Clear();
                            foreach (var kv in rightUdt.Fields) leftUdt.Fields[kv.Key] = kv.Value;
                            rightUdt.Fields.Clear();
                            foreach (var kv in tmp) rightUdt.Fields[kv.Key] = kv.Value;
                            lock (_stateLock)
                            {
                                if (leftT.ArrayIndices?.Count > 0 && _arrays.TryGetValue(leftT.VariableName, out var lArr)) lArr.BinaryBufferDirty = true;
                                if (rightT.ArrayIndices?.Count > 0 && _arrays.TryGetValue(rightT.VariableName, out var rArr)) rArr.BinaryBufferDirty = true;
                            }
                        }
                        return FlowSignal.None;
                    }
                    var a = ReadTargetValue(leftT, frame);
                    var b = ReadTargetValue(rightT, frame);
                    AssignToTarget(leftT, b, frame);
                    AssignToTarget(rightT, a, frame);
                    return FlowSignal.None;
                }

                case ReadStmt read:
                {
                    var targets = read.Targets.Count > 0
                        ? read.Targets
                        : read.TargetVariables.Select(v => new AssignTarget { VariableName = v }).ToList();
                    foreach (var t in targets)
                    {
                        int dp = GetModuleDataPtr(read.SourceLine);
                        if (dp >= _program.DataItems.Count)
                            throw new InvalidOperationException("Out of DATA");
                        object item = _program.DataItems[dp];
                        SetModuleDataPtr(read.SourceLine, dp + 1);
                        var targetType = ResolveTargetType(t, frame);
                        QBasicValue val = item is double d
                            ? (targetType == QBasicDataType.String
                                ? QBasicValue.FromString(QBasicValue.FromNumber(d).FormatForInspector())
                                : QBasicValue.FromNumber(d, targetType))
                            : QBasicValue.FromString(item?.ToString() ?? string.Empty).CoerceTo(targetType);
                        AssignToTarget(t, val, frame);
                    }
                    return FlowSignal.None;
                }

                case RestoreStmt rest:
                    if (!string.IsNullOrEmpty(rest.TargetLabel) && _program.DataLabelOffsets.TryGetValue(rest.TargetLabel, out int off))
                        SetModuleDataPtr(rest.SourceLine, off);
                    else
                        SetModuleDataPtr(rest.SourceLine, _program.ModuleDataStart.TryGetValue(_program.ModuleIndexForLine(rest.SourceLine), out int ms) ? ms : 0);
                    return FlowSignal.None;

                case OpenStmt open:
                {
                    string fileName = EvalExpr(open.FileName, frame).AsString();
                    int handle = EvalExpr(open.Handle, frame).AsInt();
                    _fileManager.Open(fileName, open.Mode, handle);
                    return FlowSignal.None;
                }

                case CloseStmt close:
                    if (close.Handles.Count == 0) _fileManager.Close();
                    else foreach (var h in close.Handles) _fileManager.Close(EvalExpr(h, frame).AsInt());
                    return FlowSignal.None;

                case WriteFileStmt wf:
                {
                    var vals = wf.Values.Select(v => EvalExpr(v, frame)).ToList();
                    if (wf.FileHandle != null)
                        _fileManager.WriteCsv(EvalExpr(wf.FileHandle, frame).AsInt(), vals);
                    else
                        _host.Screen.WriteText(string.Join(",", vals.Select(v => v.FormatForInspector())), appendNewLine: true);
                    return FlowSignal.None;
                }

                case KillStmt kill:
                    _host.FileSystem.DeleteFile(EvalExpr(kill.FileName, frame).AsString());
                    return FlowSignal.None;

                case ChDirStmt chdir:
                {
                    string path = EvalExpr(chdir.Path, frame).AsString();
                    var (drv, dir) = _host.FileSystem.ResolveDirectoryPath(path);
                    if (_host.FileSystem.DirectoryExists($"{drv}:{dir}"))
                        _host.FileSystem.SetWorkingLocation(drv, dir);
                    else
                        _host.LogEvent($"Virtual DOS CHDIR: invalid directory '{path}'.");
                    return FlowSignal.None;
                }

                case MkDirStmt mk:
                {
                    string path = EvalExpr(mk.Path, frame).AsString();
                    string created = _host.FileSystem.CreateDirectory(path);
                    _host.LogEvent($"Virtual DOS MKDIR: {created}");
                    return FlowSignal.None;
                }

                case FilesListStmt:
                {
                    var files = _host.FileSystem.GetFilesOnDrive(_host.FileSystem.CurrentDrive);
                    _host.Screen.WriteText($"{_host.FileSystem.CurrentDrive}:{_host.FileSystem.CurrentDirectory}", true);
                    foreach (var f in files)
                        _host.Screen.WriteText($"  {f.FileName,-16} {f.Content.Length,8:N0} bytes", true);
                    return FlowSignal.None;
                }

                case SeekStmt seekStmt:
                {
                    int handle = EvalExpr(seekStmt.FileHandle, frame).AsInt();
                    long pos = EvalExpr(seekStmt.PositionExpr, frame).AsLong();
                    _fileManager.Seek(handle, pos);
                    return FlowSignal.None;
                }

                case GetFileStmt getFile:
                {
                    ExecuteBinaryGet(getFile, frame);
                    return FlowSignal.None;
                }

                case PutFileStmt putFile:
                {
                    ExecuteBinaryPut(putFile, frame);
                    return FlowSignal.None;
                }

                case GraphicsStmt gfx:
                    ExecuteGraphics(gfx, frame);
                    return FlowSignal.None;

                case DrawStmt drawStmt:
                    ExecuteDraw(EvalExpr(drawStmt.CommandExpr, frame).AsString(), frame, 0);
                    return FlowSignal.None;

                case GetGraphicsStmt getGfx:
                {
                    int x1, y1, x2, y2;
                    if (_host.Screen.HasLogicalWindow)
                    {
                        _host.Screen.GetLastLogicalPoint(out double lx, out double ly);
                        double wx1 = EvalExpr(getGfx.X1, frame).AsDouble() + (getGfx.Step1 ? lx : 0.0);
                        double wy1 = EvalExpr(getGfx.Y1, frame).AsDouble() + (getGfx.Step1 ? ly : 0.0);
                        double wx2 = EvalExpr(getGfx.X2, frame).AsDouble() + (getGfx.Step2 ? wx1 : 0.0);
                        double wy2 = EvalExpr(getGfx.Y2, frame).AsDouble() + (getGfx.Step2 ? wy1 : 0.0);
                        (x1, y1) = _host.Screen.MapLogicalPoint(wx1, wy1);
                        (x2, y2) = _host.Screen.MapLogicalPoint(wx2, wy2);
                    }
                    else
                    {
                        x1 = EvalExpr(getGfx.X1, frame).AsInt();
                        y1 = EvalExpr(getGfx.Y1, frame).AsInt();
                        if (getGfx.Step1)
                        {
                            x1 += _host.Screen.LastGfxX;
                            y1 += _host.Screen.LastGfxY;
                        }
                        x2 = EvalExpr(getGfx.X2, frame).AsInt();
                        y2 = EvalExpr(getGfx.Y2, frame).AsInt();
                        if (getGfx.Step2)
                        {
                            x2 += x1;
                            y2 += y1;
                        }
                    }
                    byte[] sprite = _host.Screen.CaptureSpriteBytes(x1, y1, x2, y2);
                    var arr = GetOrCreateArray(getGfx.ArrayName);
                    int? startIdx = getGfx.IndexExpr != null ? EvalExpr(getGfx.IndexExpr, frame).AsInt() : null;

                    // Authentic QBasic check: if ON ERROR is installed and the array is too small for GET (e.g. ANIMATE.BAS REDIM loop), raise error 5
                    if (startIdx == null && !string.IsNullOrEmpty(_errorHandlerLabel) && _errorHandlerLabel != "0" &&
                        arr.DeclaredByteCapacity > 0 && arr.DeclaredByteCapacity < sprite.Length)
                    {
                        throw new InvalidOperationException($"Illegal function call: array '{arr.Name}' ({arr.DeclaredByteCapacity} B) is too small for GET sprite ({sprite.Length} B).");
                    }

                    arr.WriteSpriteAtIndex(startIdx, sprite);
                    RecordTrackedImage(
                        id: $"GET:{arr.Name}:{(startIdx.HasValue ? startIdx.Value.ToString() : "0")}",
                        method: "GET",
                        variableName: startIdx.HasValue ? $"{arr.Name}({startIdx.Value})" : arr.Name,
                        fileName: null,
                        segment: arr.SegmentId,
                        offset: startIdx.HasValue ? Math.Max(0, (startIdx.Value - (arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : _program.OptionBase)) * arr.ElementByteSize) : 0,
                        rawBytes: sprite,
                        hasBsaveHeader: false,
                        basLine: getGfx.SourceLine);
                    return FlowSignal.None;
                }

                case PutGraphicsStmt putGfx:
                {
                    _pollEmptyCounter = 0;
                    int x, y;
                    if (_host.Screen.HasLogicalWindow)
                    {
                        _host.Screen.GetLastLogicalPoint(out double lx, out double ly);
                        double wx = EvalExpr(putGfx.X, frame).AsDouble() + (putGfx.Step1 ? lx : 0.0);
                        double wy = EvalExpr(putGfx.Y, frame).AsDouble() + (putGfx.Step1 ? ly : 0.0);
                        (x, y) = _host.Screen.MapLogicalPoint(wx, wy);
                        _host.Screen.SetLastLogicalPoint(wx, wy);
                    }
                    else
                    {
                        x = EvalExpr(putGfx.X, frame).AsInt();
                        y = EvalExpr(putGfx.Y, frame).AsInt();
                        if (putGfx.Step1)
                        {
                            x += _host.Screen.LastGfxX;
                            y += _host.Screen.LastGfxY;
                        }
                    }
                    var arr = GetOrCreateArray(putGfx.ArrayName);
                    int? startIdx = putGfx.IndexExpr != null ? EvalExpr(putGfx.IndexExpr, frame).AsInt() : null;
                    var action = (putGfx.Action ?? "XOR").ToUpperInvariant() switch
                    {
                        "PSET" => PutAction.Pset,
                        "PRESET" => PutAction.Preset,
                        "AND" => PutAction.And,
                        "OR" => PutAction.Or,
                        _ => PutAction.Xor
                    };
                    byte[] spriteBytes = arr.ReadSpriteAtIndex(startIdx);
                    if (spriteBytes != null && spriteBytes.Length >= 4)
                    {
                        _host.Screen.BlitSpriteBytes(x, y, spriteBytes, action);
                        string idxSuffix = startIdx.HasValue ? startIdx.Value.ToString() : "0";
                        string getKey = $"GET:{arr.Name}:{idxSuffix}";
                        lock (_stateLock)
                        {
                            if (!_trackedImages.ContainsKey(getKey))
                            {
                                RecordTrackedImageUnsafe(
                                    id: $"PUT:{arr.Name}:{idxSuffix}",
                                    method: "PUT / DATA",
                                    variableName: startIdx.HasValue ? $"{arr.Name}({startIdx.Value})" : arr.Name,
                                    fileName: null,
                                    segment: arr.SegmentId,
                                    offset: startIdx.HasValue ? Math.Max(0, (startIdx.Value - (arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : _program.OptionBase)) * arr.ElementByteSize) : 0,
                                    rawBytes: spriteBytes,
                                    hasBsaveHeader: false,
                                    basLine: putGfx.SourceLine);
                            }
                            else
                            {
                                _trackedImages[getKey].HitCount++;
                            }
                        }
                    }
                    return FlowSignal.None;
                }

                case DefSegStmt defSeg:
                    _hasExplicitDefSeg = defSeg.SegmentExpr != null;
                    _currentDefSeg = defSeg.SegmentExpr != null ? EvalExpr(defSeg.SegmentExpr, frame).AsInt() : 0x5000;
                    return FlowSignal.None;

                case BsaveStmt bsave:
                {
                    string fileName = EvalExpr(bsave.FileName, frame).AsString();
                    int offset = EvalExpr(bsave.OffsetExpr, frame).AsInt();
                    int length = Math.Max(0, EvalExpr(bsave.LengthExpr, frame).AsInt());
                    ExecuteBsave(fileName, offset, length);
                    return FlowSignal.None;
                }

                case BloadStmt bload:
                {
                    string fileName = EvalExpr(bload.FileName, frame).AsString();
                    int? offset = bload.OffsetExpr != null ? EvalExpr(bload.OffsetExpr, frame).AsInt() : null;
                    ExecuteBload(fileName, offset);
                    return FlowSignal.None;
                }

                case PokeStmt poke:
                {
                    int addr = EvalExpr(poke.AddressExpr, frame).AsInt();
                    byte val = (byte)(EvalExpr(poke.ValueExpr, frame).AsInt() & 0xFF);
                    if (_segmentToArray.TryGetValue(_currentDefSeg, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
                    {
                        arr.WriteRawByte(addr, val);
                    }
                    else
                    {
                        _memory.WriteByte(_currentDefSeg, addr, val, _host);
                    }
                    return FlowSignal.None;
                }

                case OutStmt outStmt:
                {
                    int port = EvalExpr(outStmt.PortExpr, frame).AsInt();
                    byte val = (byte)(EvalExpr(outStmt.ValueExpr, frame).AsInt() & 0xFF);
                    _memory.HandleOutPort(port, val, _host.Screen);
                    return FlowSignal.None;
                }

                case WaitStmt waitStmt:
                {
                    int port = EvalExpr(waitStmt.PortExpr, frame).AsInt();
                    int andMask = EvalExpr(waitStmt.AndMaskExpr, frame).AsInt() & 0xFF;
                    int xorMask = waitStmt.XorMaskExpr != null ? (EvalExpr(waitStmt.XorMaskExpr, frame).AsInt() & 0xFF) : 0;
                    if (port == 0x3DA && (andMask & 0x08) != 0)
                    {
                        // WAIT &H3DA, 8, 8 waits for active display (VSync off) -> passes immediately.
                        // WAIT &H3DA, 8 waits for vertical retrace start (~70 Hz VGA Mode 13h / ~14.3 ms frame pacing).
                        if ((xorMask & 0x08) == 0)
                        {
                            double nowMs = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
                            double targetIntervalMs = _host.Screen.ScreenModeNumber == 13 ? (1000.0 / 70.0) : (1000.0 / 60.0);
                            double elapsedMs = nowMs - _lastVSyncTickMs;
                            if (_lastVSyncTickMs > 0 && elapsedMs < targetIntervalMs)
                            {
                                int delayMs = (int)(targetIntervalMs - elapsedMs);
                                if (delayMs >= 1)
                                {
                                    await Task.Delay(delayMs, ct);
                                }
                                _lastVSyncTickMs += targetIntervalMs;
                                if (Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency - _lastVSyncTickMs > targetIntervalMs * 2)
                                    _lastVSyncTickMs = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
                            }
                            else
                            {
                                _lastVSyncTickMs = nowMs;
                            }
                        }
                    }
                    else
                    {
                        for (int attempt = 0; attempt < 64; attempt++)
                        {
                            byte status = _memory.HandleInPort(port, _host);
                            if (((status ^ xorMask) & andMask) != 0) break;
                        }
                    }
                    return FlowSignal.None;
                }

                case PaletteStmt pal:
                {
                    if (pal.AttributeExpr != null && pal.ColorExpr != null)
                    {
                        int attr = EvalExpr(pal.AttributeExpr, frame).AsInt();
                        int colorVal = EvalExpr(pal.ColorExpr, frame).AsInt();
                        _host.Screen.SetQBasicPaletteEntry(attr, colorVal);
                    }
                    else if (pal.AttributeExpr == null && pal.ColorExpr == null)
                    {
                        _host.Screen.ResetDefaultPalette();
                    }
                    return FlowSignal.None;
                }

                default:
                    return FlowSignal.None;
            }
        }

        private async ValueTask<FlowSignal> ExecuteSelectCaseAsync(SelectCaseStmt sel, ExecutionFrame frame, CancellationToken ct)
        {
            var testVal = EvalExpr(sel.TestExpression, frame);
            int targetClauseIdx = -1;
            int targetStmtIdx = 0;

            for (int i = 0; i < sel.Cases.Count; i++)
            {
                if (sel.Cases[i].IsElse || MatchesCaseClause(testVal, sel.Cases[i], frame))
                {
                    targetClauseIdx = i;
                    break;
                }
            }

            while (targetClauseIdx >= 0 && targetClauseIdx < sel.Cases.Count)
            {
                var sig = await ExecuteStatementListAsync(sel.Cases[targetClauseIdx].Statements, frame, ct, startIp: targetStmtIdx);
                if (sig.Kind == FlowSignalKind.Goto)
                {
                    // Check if target label lives inside another CASE branch of this same SELECT CASE (e.g., PER_#1.BAS GOTO 8!)
                    bool foundInSibling = false;
                    for (int ci = 0; ci < sel.Cases.Count; ci++)
                    {
                        var stmts = sel.Cases[ci].Statements;
                        for (int si = 0; si < stmts.Count; si++)
                        {
                            if (stmts[si] is LabelStmt lbl && lbl.LabelName.Equals(sig.TargetLabel, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClauseIdx = ci;
                                targetStmtIdx = si;
                                foundInSibling = true;
                                break;
                            }
                        }
                        if (foundInSibling) break;
                    }
                    if (foundInSibling) continue;
                }
                return sig;
            }

            return FlowSignal.None;
        }

        private void ExecuteGraphics(GraphicsStmt gfx, ExecutionFrame frame)
        {
            _pollEmptyCounter = 0;
            bool useWindow = _host.Screen.HasLogicalWindow;
            double wx1 = 0, wy1 = 0;
            int x1, y1;

            if (useWindow)
            {
                _host.Screen.GetLastLogicalPoint(out double lx, out double ly);
                if (gfx.X1 != null)
                {
                    wx1 = EvalExpr(gfx.X1, frame).AsDouble() + (gfx.Step1 ? lx : 0.0);
                    wy1 = EvalExpr(gfx.Y1, frame).AsDouble() + (gfx.Step1 ? ly : 0.0);
                }
                else
                {
                    wx1 = lx;
                    wy1 = ly;
                }
                (x1, y1) = _host.Screen.MapLogicalPoint(wx1, wy1);
            }
            else
            {
                x1 = gfx.X1 != null ? EvalExpr(gfx.X1, frame).AsInt() : _host.Screen.LastGfxX;
                y1 = gfx.Y1 != null ? EvalExpr(gfx.Y1, frame).AsInt() : _host.Screen.LastGfxY;
                if (gfx.Step1 && gfx.X1 != null)
                {
                    x1 += _host.Screen.LastGfxX;
                    y1 += _host.Screen.LastGfxY;
                }
            }

            int color = gfx.ColorExpr != null
                ? EvalExpr(gfx.ColorExpr, frame).AsInt()
                : (gfx.Command == "PRESET" ? _host.Screen.CurrentBackground : _host.Screen.CurrentForeground);

            switch (gfx.Command)
            {
                case "PSET":
                case "PRESET":
                    _host.Screen.DrawPset(x1, y1, color);
                    if (useWindow) _host.Screen.SetLastLogicalPoint(wx1, wy1);
                    break;

                case "LINE":
                {
                    int x2, y2;
                    double wx2 = wx1, wy2 = wy1;
                    if (useWindow)
                    {
                        if (gfx.X2 != null)
                        {
                            wx2 = EvalExpr(gfx.X2, frame).AsDouble() + (gfx.Step2 ? wx1 : 0.0);
                            wy2 = EvalExpr(gfx.Y2, frame).AsDouble() + (gfx.Step2 ? wy1 : 0.0);
                        }
                        (x2, y2) = _host.Screen.MapLogicalPoint(wx2, wy2);
                    }
                    else
                    {
                        x2 = gfx.X2 != null ? EvalExpr(gfx.X2, frame).AsInt() : x1;
                        y2 = gfx.Y2 != null ? EvalExpr(gfx.Y2, frame).AsInt() : y1;
                        if (gfx.Step2)
                        {
                            x2 += x1;
                            y2 += y1;
                        }
                    }
                    bool isBox = gfx.BoxFlag == "B" || gfx.BoxFlag == "BF";
                    bool filled = gfx.BoxFlag == "BF";
                    _host.Screen.DrawLine(x1, y1, x2, y2, color, isBox, filled);
                    if (useWindow) _host.Screen.SetLastLogicalPoint(wx2, wy2);
                    break;
                }

                case "CIRCLE":
                {
                    double radius = gfx.Radius != null ? EvalExpr(gfx.Radius, frame).AsDouble() : 1.0;
                    double? startAng = gfx.StartAngleExpr != null ? EvalExpr(gfx.StartAngleExpr, frame).AsDouble() : null;
                    double? endAng = gfx.EndAngleExpr != null ? EvalExpr(gfx.EndAngleExpr, frame).AsDouble() : null;
                    double? aspect = gfx.AspectExpr != null ? EvalExpr(gfx.AspectExpr, frame).AsDouble() : null;
                    if (useWindow)
                    {
                        _host.Screen.MapLogicalCircleRadii(radius, aspect, out double rxPx, out double ryPx);
                        _host.Screen.DrawCirclePixels(x1, y1, rxPx, ryPx, color, startAng, endAng);
                        _host.Screen.SetLastLogicalPoint(wx1, wy1);
                    }
                    else
                    {
                        _host.Screen.DrawCircle(x1, y1, radius, color, startAng, endAng, aspect);
                    }
                    break;
                }

                case "PAINT":
                {
                    int? border = gfx.BorderColorExpr != null ? EvalExpr(gfx.BorderColorExpr, frame).AsInt() : null;
                    _host.Screen.DrawPaint(x1, y1, color, border);
                    if (useWindow) _host.Screen.SetLastLogicalPoint(wx1, wy1);
                    break;
                }
            }
        }

        private void ExecuteDraw(string macro, ExecutionFrame frame, int depth)
        {
            if (string.IsNullOrEmpty(macro) || depth >= 16) return;
            _pollEmptyCounter = 0;

            double curX = _host.Screen.LastGfxX;
            double curY = _host.Screen.LastGfxY;
            int i = 0;
            bool blind = false;
            bool returnToStart = false;

            while (i < macro.Length)
            {
                char ch = macro[i];
                if (ch == ' ' || ch == '\t' || ch == ';')
                {
                    i++;
                    continue;
                }

                char cmd = char.ToUpperInvariant(ch);
                i++;

                switch (cmd)
                {
                    case 'B':
                        blind = true;
                        continue;

                    case 'N':
                        returnToStart = true;
                        continue;

                    case 'C':
                    {
                        int col = ReadDrawInt(macro, ref i, frame, out bool hasVal);
                        if (hasVal) _drawColor = col;
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'A':
                    {
                        int a = ReadDrawInt(macro, ref i, frame, out bool hasVal);
                        if (hasVal)
                        {
                            int quad = ((a % 4) + 4) % 4;
                            _drawAngleDeg = quad * 90.0;
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'S':
                    {
                        int s = ReadDrawInt(macro, ref i, frame, out bool hasVal);
                        if (hasVal && s > 0) _drawScale = s;
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'T':
                    {
                        if (i < macro.Length && char.ToUpperInvariant(macro[i]) == 'A')
                        {
                            i++;
                            int ta = ReadDrawInt(macro, ref i, frame, out bool hasVal);
                            if (hasVal) _drawAngleDeg = ta;
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'P':
                    {
                        int fill = ReadDrawInt(macro, ref i, frame, out bool hasFill);
                        int? border = null;
                        SkipDrawSpaces(macro, ref i);
                        if (i < macro.Length && macro[i] == ',')
                        {
                            i++;
                            int bVal = ReadDrawInt(macro, ref i, frame, out bool hasBorder);
                            if (hasBorder) border = bVal;
                        }
                        if (hasFill)
                        {
                            _host.Screen.DrawPaint((int)Math.Round(curX), (int)Math.Round(curY), fill, border);
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'X':
                    {
                        string subMacro = null;
                        if (i + 3 <= macro.Length)
                        {
                            byte[] desc = QBasicLibrary.StringToFixedBytes(macro.Substring(i, 3), 3);
                            byte tag = desc[0];
                            int off = desc[1] | (desc[2] << 8);
                            if (tag == 0x03)
                            {
                                i += 3;
                                if (i < macro.Length && macro[i] == ';') i++;
                                subMacro = ResolveDgroupStringByOffset(off);
                            }
                        }
                        if (!string.IsNullOrEmpty(subMacro))
                        {
                            ExecuteDraw(subMacro, frame, depth + 1);
                            curX = _host.Screen.LastGfxX;
                            curY = _host.Screen.LastGfxY;
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'M':
                    {
                        SkipDrawSpaces(macro, ref i);
                        bool relX = i < macro.Length && (macro[i] == '+' || macro[i] == '-');
                        int xVal = ReadDrawInt(macro, ref i, frame, out bool hasX);
                        SkipDrawSpaces(macro, ref i);
                        bool relY = false;
                        int yVal = 0;
                        bool hasY = false;
                        if (i < macro.Length && macro[i] == ',')
                        {
                            i++;
                            SkipDrawSpaces(macro, ref i);
                            relY = i < macro.Length && (macro[i] == '+' || macro[i] == '-');
                            yVal = ReadDrawInt(macro, ref i, frame, out hasY);
                        }

                        if (hasX && hasY)
                        {
                            int startX = (int)Math.Round(curX);
                            int startY = (int)Math.Round(curY);
                            double scale = _drawScale / 4.0;
                            double nextX = relX ? curX + xVal * scale : xVal;
                            double nextY = relY ? curY + yVal * scale : yVal;
                            if (relX && relY && _drawAngleDeg != 0)
                            {
                                var (rx, ry) = RotateDrawDelta(xVal, yVal, _drawAngleDeg, _host.Screen.PixelWidth, _host.Screen.PixelHeight);
                                nextX = curX + rx * scale;
                                nextY = curY + ry * scale;
                            }
                            ApplyDrawMove(startX, startY, (int)Math.Round(nextX), (int)Math.Round(nextY), blind, returnToStart);
                            if (!returnToStart)
                            {
                                curX = nextX;
                                curY = nextY;
                            }
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }

                    case 'U':
                    case 'D':
                    case 'L':
                    case 'R':
                    case 'E':
                    case 'F':
                    case 'G':
                    case 'H':
                    {
                        int dist = ReadDrawInt(macro, ref i, frame, out bool hasVal);
                        if (!hasVal) dist = 1;

                        int dx = 0, dy = 0;
                        switch (cmd)
                        {
                            case 'U': dy = -dist; break;
                            case 'D': dy = dist; break;
                            case 'L': dx = -dist; break;
                            case 'R': dx = dist; break;
                            case 'E': dx = dist; dy = -dist; break;
                            case 'F': dx = dist; dy = dist; break;
                            case 'G': dx = -dist; dy = dist; break;
                            case 'H': dx = -dist; dy = -dist; break;
                        }

                        int startX = (int)Math.Round(curX);
                        int startY = (int)Math.Round(curY);
                        double scale = _drawScale / 4.0;
                        var (rdx, rdy) = RotateDrawDelta(dx, dy, _drawAngleDeg, _host.Screen.PixelWidth, _host.Screen.PixelHeight);
                        double nextX = curX + rdx * scale;
                        double nextY = curY + rdy * scale;
                        ApplyDrawMove(startX, startY, (int)Math.Round(nextX), (int)Math.Round(nextY), blind, returnToStart);
                        if (!returnToStart)
                        {
                            curX = nextX;
                            curY = nextY;
                        }
                        blind = false;
                        returnToStart = false;
                        break;
                    }
                }
            }
        }

        private void ApplyDrawMove(int startX, int startY, int targetX, int targetY, bool blind, bool returnToStart)
        {
            if (blind)
            {
                if (!returnToStart)
                    _host.Screen.SetLastGfxCursor(targetX, targetY);
                return;
            }
            int col = _drawColor >= 0
                ? _drawColor
                : (_host.Screen.LastGfxColor >= 0 ? _host.Screen.LastGfxColor : _host.Screen.CurrentForeground);
            _host.Screen.DrawLine(startX, startY, targetX, targetY, col, isBox: false, filled: false);
            if (returnToStart)
                _host.Screen.SetLastGfxCursor(startX, startY);
        }

        private static (double Dx, double Dy) RotateDrawDelta(double dx, double dy, double angleDegCcw, int pixelWidth, int pixelHeight)
        {
            double norm = ((angleDegCcw % 360.0) + 360.0) % 360.0;
            if (Math.Abs(norm) < 1e-9) return (dx, dy);
            if (Math.Abs(norm - 180.0) < 1e-9) return (-dx, -dy);

            // QBasic rotates DRAW vectors in physical 4:3 CRT space so shapes don't squash on non-square
            // pixel modes (e.g. SCREEN 1/7/13 320x200 => physYScale = 1.2, SCREEN 12 640x480 => 1.0).
            double physYScale = (pixelWidth > 0 && pixelHeight > 0)
                ? (3.0 * pixelWidth) / (4.0 * pixelHeight)
                : 1.0;

            if (Math.Abs(norm - 90.0) < 1e-9) return (dy * physYScale, -dx / physYScale);
            if (Math.Abs(norm - 270.0) < 1e-9) return (-dy * physYScale, dx / physYScale);

            double rad = norm * Math.PI / 180.0;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            double px = dx;
            double py = dy * physYScale;
            double rpx = px * cos + py * sin;
            double rpy = -px * sin + py * cos;
            return (rpx, rpy / physYScale);
        }

        private string ResolveDgroupStringByOffset(int offset)
        {
            int key = offset & 0xFFFF;
            DgroupStringBinding binding;
            lock (_stateLock)
            {
                _dgroupBindings.TryGetValue(key, out binding);
            }
            if (binding != null && !string.IsNullOrEmpty(binding.VarName))
            {
                return GetVariable(binding.VarName, binding.Frame).AsString();
            }
            return ReadAsciiZFromMemory(0x5000, key, 8192);
        }

        private static void SkipDrawSpaces(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) i++;
        }

        private int ReadDrawInt(string s, ref int i, ExecutionFrame frame, out bool hasValue)
        {
            SkipDrawSpaces(s, ref i);
            hasValue = false;
            if (i >= s.Length) return 0;

            // Optional QBasic variable indirection: e.g. U=dist;
            if (s[i] == '=')
            {
                i++;
                int start = i;
                while (i < s.Length && s[i] != ';' && s[i] != ' ' && s[i] != ',') i++;
                string varName = s.Substring(start, i - start).Trim();
                if (i < s.Length && s[i] == ';') i++;
                if (varName.Length > 0)
                {
                    hasValue = true;
                    return GetVariable(varName, frame).AsInt();
                }
                return 0;
            }

            int sign = 1;
            if (s[i] == '+' || s[i] == '-')
            {
                sign = s[i] == '-' ? -1 : 1;
                i++;
            }

            int numStart = i;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            if (i == numStart) return 0;
            hasValue = true;
            return int.TryParse(s.Substring(numStart, i - numStart), out int val) ? val * sign : 0;
        }

        private void ExecuteBsave(string fileName, int offset, int length)
        {
            byte[] payload;
            if (_currentDefSeg == 0xA000)
            {
                payload = _host.Screen.ReadVideoMemory(offset, length);
            }
            else if (_segmentToArray.TryGetValue(_currentDefSeg, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
            {
                byte[] src = (!string.IsNullOrEmpty(arr.UdtTypeName)
                    ? PackUdtCellsToBuffer(arr)
                    : arr.GetOrPackSpriteBytes()) ?? Array.Empty<byte>();
                payload = new byte[length];
                int copyLen = Math.Min(length, Math.Max(0, src.Length - Math.Max(0, offset)));
                if (copyLen > 0) Array.Copy(src, Math.Max(0, offset), payload, 0, copyLen);
            }
            else
            {
                payload = new byte[length];
            }

            // Authentic 7-byte MS-DOS QBasic BSAVE header: 0xFD, seg (LE), off (LE), len (LE)
            byte[] full = new byte[7 + payload.Length];
            full[0] = 0xFD;
            full[1] = (byte)(_currentDefSeg & 0xFF);
            full[2] = (byte)((_currentDefSeg >> 8) & 0xFF);
            full[3] = (byte)(offset & 0xFF);
            full[4] = (byte)((offset >> 8) & 0xFF);
            full[5] = (byte)(payload.Length & 0xFF);
            full[6] = (byte)((payload.Length >> 8) & 0xFF);
            Array.Copy(payload, 0, full, 7, payload.Length);

            _host.FileSystem.WriteFile(fileName, full, "Image");
            _host.LogEvent($"BSAVE saved {fileName} ({full.Length:N0} bytes, seg {_currentDefSeg:X4}h).");
            string bsaveVar = _currentDefSeg == 0xA000
                ? "(VGA VRAM)"
                : (_segmentToArray.TryGetValue(_currentDefSeg, out var bsArr) ? bsArr : null);
            RecordTrackedImage(
                id: $"BSAVE:{fileName.ToUpperInvariant()}",
                method: "BSAVE",
                variableName: bsaveVar,
                fileName: fileName,
                segment: _currentDefSeg,
                offset: Math.Max(0, offset),
                rawBytes: full,
                hasBsaveHeader: true,
                basLine: _currentBasLine);
        }

        private void ExecuteBload(string fileName, int? explicitOffset)
        {
            bool hasErrorHandler = !string.IsNullOrEmpty(_errorHandlerLabel) && _errorHandlerLabel != "0";
            if (!_host.FileSystem.TryGetFile(fileName, out var entry))
            {
                if (!hasErrorHandler && _host.FileSystem.TryFindFileByName(fileName, out var fallbackEntry))
                {
                    entry = fallbackEntry;
                    _host.LogEvent($"BLOAD fallback: '{fileName}' not found; loaded '{fallbackEntry.FullDosPath}' instead.");
                }
                else
                {
                    if (hasErrorHandler)
                    {
                        throw new FileNotFoundException($"BSAVE/BLOAD file not found: {fileName}");
                    }
                    string bareName = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
                    _host.LogEvent($"BLOAD notice: '{fileName}' not found on virtual disk (upload/mount '{bareName}' to {_host.FileSystem.CurrentDrive}:{_host.FileSystem.CurrentDirectory}; using blank buffer).");
                    return;
                }
            }

            byte[] raw = entry.Content ?? Array.Empty<byte>();
            byte[] payload;
            bool hasHeader = false;
            int headerSeg = 0;
            int headerOff = 0;
            if (raw.Length >= 7 && raw[0] == 0xFD)
            {
                hasHeader = true;
                headerSeg = raw[1] | (raw[2] << 8);
                headerOff = raw[3] | (raw[4] << 8);
                int declaredLen = raw[5] | (raw[6] << 8);
                int avail = raw.Length - 7;
                int len = declaredLen > 0 && declaredLen <= avail ? declaredLen : avail;
                payload = new byte[len];
                Array.Copy(raw, 7, payload, 0, len);
            }
            else
            {
                payload = raw;
            }

            int targetSeg = (!_hasExplicitDefSeg && !explicitOffset.HasValue && hasHeader && headerSeg != 0)
                ? headerSeg
                : _currentDefSeg;
            int offset = explicitOffset ?? (hasHeader ? headerOff : 0);

            int phys = PcMemoryMap.ToPhysicalAddress(targetSeg, offset);
            string bloadVar = null;
            int emsHandle = -1;
            int emsStartPage = -1;
            if (targetSeg == 0xA000)
            {
                _host.Screen.WriteVideoMemory(offset, payload);
                bloadVar = "(VGA VRAM)";
            }
            else if ((targetSeg == 0xB800 || targetSeg == 0xB000) && !_host.Screen.IsGraphicsMode)
            {
                _host.Screen.WriteTextMemoryBlock(Math.Max(0, offset), payload);
                bloadVar = "(Text VRAM)";
            }
            else if (VirtualEms.IsFrameAddress(phys))
            {
                _memory.Ems.WriteBlock(phys, payload, 0, payload.Length);
                (emsHandle, emsStartPage) = _memory.Ems.GetMappedPage(Math.Max(0, offset >> 14));
                if (emsHandle >= 0 && emsStartPage >= 0)
                {
                    int endPage = emsStartPage + Math.Max(0, (payload.Length - 1) / VirtualEms.PageSize);
                    bloadVar = endPage > emsStartPage
                        ? $"EMS H{emsHandle} Pg {emsStartPage}-{endPage}"
                        : $"EMS H{emsHandle} Pg {emsStartPage}";
                }
                else
                {
                    bloadVar = "(EMS Page Frame)";
                }
            }
            else if (_segmentToArray.TryGetValue(targetSeg, out var arrName))
            {
                var arr = GetOrCreateArray(arrName);
                arr.WriteRawBlock(Math.Max(0, offset), payload, payload.Length);
                bloadVar = arrName;
            }
            else
            {
                for (int i = 0; i < payload.Length; i++)
                    _memory.WriteByte(targetSeg, (offset + i) & 0xFFFF, payload[i], _host);
            }

            string trackId = (emsHandle >= 0 && emsStartPage >= 0)
                ? $"EMS:H{emsHandle}:P{emsStartPage}"
                : $"BLOAD:{fileName.ToUpperInvariant()}:{targetSeg:X4}:{Math.Max(0, offset):X4}";
            RecordTrackedImage(
                id: trackId,
                method: "BLOAD",
                variableName: bloadVar,
                fileName: fileName,
                segment: targetSeg,
                offset: Math.Max(0, offset),
                rawBytes: hasHeader ? raw : payload,
                hasBsaveHeader: hasHeader,
                basLine: _currentBasLine,
                emsHandle: emsHandle,
                emsStartPage: emsStartPage);
        }

        /// <summary>
        /// Emulates MS-DOS 5.0 SHELL commands (CD, ECHO, ERASE/DEL, MD/MKDIR, COPY, DIR flags, &gt;/&gt;&gt;/&gt;NUL redirection,
        /// wildcard matching, and simulated QBASIC/QB /RUN invocations) safely in-memory against VirtualFileSystem.
        /// </summary>
        private void ExecuteVirtualDosShell(string command)
        {
            _dosShell.Execute(command, _host.FileSystem, _host.Screen, msg => _host.LogEvent(msg));
        }

        private void ExecutePrint(PrintStmt print, ExecutionFrame frame)
        {
            if (print.UsingFormat != null)
            {
                string fmt = EvalExpr(print.UsingFormat, frame).AsString();
                var vals = new List<QBasicValue>(print.Items.Count);
                foreach (var item in print.Items)
                {
                    if (item.Expression != null)
                        vals.Add(EvalExpr(item.Expression, frame));
                }
                string formatted = FormatPrintUsing(fmt, vals);
                if (print.FileHandle != null)
                {
                    int handle = EvalExpr(print.FileHandle, frame).AsInt();
                    _fileManager.PrintText(handle, formatted, !print.SuppressNewLine);
                }
                else
                {
                    _host.Screen.WriteText(formatted, appendNewLine: !print.SuppressNewLine);
                }
                return;
            }

            if (print.FileHandle != null)
            {
                int handle = EvalExpr(print.FileHandle, frame).AsInt();
                var sb = new StringBuilder();
                foreach (var item in print.Items)
                {
                    if (item.Expression != null)
                    {
                        if (item.IsSpcCall) sb.Append(new string(' ', Math.Clamp(EvalExpr(item.Expression, frame).AsInt(), 0, 255)));
                        else sb.Append(EvalExpr(item.Expression, frame).FormatForPrint());
                    }
                    if (item.Separator == ",") sb.Append('\t');
                }
                _fileManager.PrintText(handle, sb.ToString(), !print.SuppressNewLine);
                return;
            }

            if (print.Items.Count == 0)
            {
                _host.Screen.WriteText(string.Empty, appendNewLine: true);
                return;
            }

            foreach (var item in print.Items)
            {
                if (item.Expression != null)
                {
                    if (item.IsTabCall)
                    {
                        _host.Screen.PrintTab(EvalExpr(item.Expression, frame).AsInt());
                    }
                    else if (item.IsSpcCall)
                    {
                        int n = Math.Clamp(EvalExpr(item.Expression, frame).AsInt(), 0, 255);
                        _host.Screen.WriteText(new string(' ', n), appendNewLine: false);
                    }
                    else
                    {
                        var val = EvalExpr(item.Expression, frame);
                        _host.Screen.WriteText(val.FormatForPrint(), appendNewLine: false);
                    }
                }

                if (item.Separator == ",")
                {
                    _host.Screen.PrintZoneAdvance();
                }
            }

            if (!print.SuppressNewLine)
            {
                _host.Screen.WriteText(string.Empty, appendNewLine: true);
            }
        }

        private static string FormatPrintUsing(string fmt, List<QBasicValue> values)
        {
            if (string.IsNullOrEmpty(fmt)) return string.Empty;
            var sb = new StringBuilder();
            int valIdx = 0;
            int safety = Math.Max(1, values.Count + 4);
            while (safety-- > 0)
            {
                int i = 0;
                bool consumed = false;
                while (i < fmt.Length)
                {
                    char c = fmt[i];
                    if (c == '_' && i + 1 < fmt.Length)
                    {
                        sb.Append(fmt[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (c == '&' && valIdx < values.Count)
                    {
                        sb.Append(values[valIdx++].AsString());
                        consumed = true;
                        i++;
                        continue;
                    }
                    if (c == '!' && valIdx < values.Count)
                    {
                        string s = values[valIdx++].AsString();
                        sb.Append(s.Length > 0 ? s[0] : ' ');
                        consumed = true;
                        i++;
                        continue;
                    }
                    if (c == '\\' && valIdx < values.Count)
                    {
                        int close = fmt.IndexOf('\\', i + 1);
                        if (close > i)
                        {
                            int width = close - i + 1;
                            string s = values[valIdx++].AsString();
                            sb.Append(s.Length >= width ? s.Substring(0, width) : s.PadRight(width, ' '));
                            consumed = true;
                            i = close + 1;
                            continue;
                        }
                    }
                    if ((c == '#' || (c == '.' && i + 1 < fmt.Length && fmt[i + 1] == '#')) && valIdx < values.Count)
                    {
                        int intDigits = 0;
                        while (i < fmt.Length && (fmt[i] == '#' || fmt[i] == ','))
                        {
                            intDigits++;
                            i++;
                        }
                        int decDigits = 0;
                        bool hasDot = false;
                        if (i < fmt.Length && fmt[i] == '.')
                        {
                            hasDot = true;
                            i++;
                            while (i < fmt.Length && fmt[i] == '#')
                            {
                                decDigits++;
                                i++;
                            }
                        }
                        double num = values[valIdx++].AsDouble();
                        string numStr = hasDot
                            ? num.ToString("F" + decDigits, System.Globalization.CultureInfo.InvariantCulture)
                            : Math.Round(num, MidpointRounding.ToEven).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                        int totalWidth = intDigits + (hasDot ? 1 + decDigits : 0);
                        sb.Append(numStr.Length >= totalWidth ? numStr : numStr.PadLeft(totalWidth, ' '));
                        consumed = true;
                        continue;
                    }
                    sb.Append(c);
                    i++;
                }
                if (!consumed || valIdx >= values.Count) break;
            }
            return sb.ToString();
        }

        private async Task ExecuteInputAsync(InputStmt input, ExecutionFrame frame, CancellationToken ct)
        {
            var targets = input.Targets.Count > 0
                ? input.Targets
                : input.TargetVariables.Select(v => new AssignTarget { VariableName = v }).ToList();

            if (input.FileHandle != null)
            {
                int handle = EvalExpr(input.FileHandle, frame).AsInt();
                foreach (var t in targets)
                {
                    string raw = input.IsLineInput ? _fileManager.ReadLine(handle) : _fileManager.ReadField(handle);
                    var dt = ResolveTargetType(t, frame);
                    var val = dt == QBasicDataType.String
                        ? QBasicValue.FromString(raw)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(raw), dt);
                    AssignToTarget(t, val, frame);
                }
                return;
            }

            string prompt = input.Prompt ?? string.Empty;
            if (input.ShowQuestionMark) prompt += "? ";
            if (!string.IsNullOrEmpty(prompt))
            {
                _host.Screen.WriteText(prompt, appendNewLine: false);
            }

            _status = ExecutionStatus.WaitingForInput;
            StateChanged?.Invoke();

            string line = await _host.ReadLineAsync(ct);
            if (_memory.IsCapsLockOn && !string.IsNullOrEmpty(line))
            {
                line = line.ToUpperInvariant();
            }

            if (_pauseRequested)
            {
                await WaitWhilePausedAsync(ct);
            }
            _status = ExecutionStatus.Running;
            StateChanged?.Invoke();

            if (input.IsLineInput || targets.Count <= 1)
            {
                if (targets.Count >= 1)
                {
                    var t = targets[0];
                    var dt = ResolveTargetType(t, frame);
                    AssignToTarget(t, dt == QBasicDataType.String
                        ? QBasicValue.FromString(line)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(line), dt), frame);
                }
            }
            else
            {
                string[] parts = (line ?? string.Empty).Split(',');
                for (int i = 0; i < targets.Count; i++)
                {
                    var t = targets[i];
                    string part = i < parts.Length ? parts[i].Trim() : string.Empty;
                    var dt = ResolveTargetType(t, frame);
                    AssignToTarget(t, dt == QBasicDataType.String
                        ? QBasicValue.FromString(part)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(part), dt), frame);
                }
            }
        }

        private async Task ExecuteSleepAsync(SleepStmt sleep, ExecutionFrame frame, CancellationToken ct)
        {
            int seconds = sleep.Seconds != null ? Math.Max(0, EvalExpr(sleep.Seconds, frame).AsInt()) : 0;

            if (seconds == 0 && sleep.Seconds == null)
            {
                _status = ExecutionStatus.WaitingForInput;
                StateChanged?.Invoke();
                while (!_host.HasPendingKey())
                {
                    ct.ThrowIfCancellationRequested();
                    if (_pauseRequested) await WaitWhilePausedAsync(ct);
                    await Task.Delay(25, ct);
                }
                _host.PollKey();
                _status = ExecutionStatus.Running;
                _lastPaceSps = -1;
                StateChanged?.Invoke();
                return;
            }

            int totalMs = _host.Config.ScaleSleepMilliseconds(seconds * 1000);
            int remaining = totalMs;
            while (remaining > 0)
            {
                ct.ThrowIfCancellationRequested();
                if (_pauseRequested) await WaitWhilePausedAsync(ct);
                if (_host.HasPendingKey())
                {
                    _host.PollKey();
                    break;
                }
                int chunk = Math.Min(40, remaining);
                await Task.Delay(chunk, ct);
                remaining -= chunk;
            }
            _lastPaceSps = -1;
        }

        private async Task ExecutePlayAsync(PlayStmt play, ExecutionFrame frame, CancellationToken ct)
        {
            string mml = EvalExpr(play.MusicString, frame).AsString();
            int oct = _host.Speaker.Octave;
            int len = _host.Speaker.DefaultLength;
            int tempo = _host.Speaker.Tempo;
            double art = _host.Speaker.Articulation;

            var events = MmlParser.Parse(mml, ref oct, ref len, ref tempo, ref art);
            _host.Speaker.Octave = oct;
            _host.Speaker.DefaultLength = len;
            _host.Speaker.Tempo = tempo;
            _host.Speaker.Articulation = art;

            foreach (var tone in events)
            {
                ct.ThrowIfCancellationRequested();
                if (_pauseRequested) await WaitWhilePausedAsync(ct);
                _host.Speaker.RecordTone(tone);

                int scaledDur = _host.Config.AuthenticSleepTiming ? tone.DurationMs : Math.Min(35, tone.DurationMs);
                int scaledGap = _host.Config.AuthenticSleepTiming ? tone.GapMs : Math.Min(10, tone.GapMs);
                var scaledTone = new SpeakerToneEvent
                {
                    FrequencyHz = tone.FrequencyHz,
                    DurationMs = scaledDur,
                    GapMs = scaledGap,
                    IsPause = tone.IsPause,
                    NoteLabel = tone.NoteLabel
                };

                await _host.PlaySpeakerToneAsync(scaledTone, ct);
            }
            _lastPaceSps = -1;
        }

        private bool TryResolveProcedure(string procName, out BasProcedure proc)
        {
            if (string.IsNullOrWhiteSpace(procName))
            {
                proc = null;
                return false;
            }
            if (_strippedProcedures.TryGetValue(procName, out proc))
                return true;

            string stripped = StripTypeSuffix(procName);
            if (!stripped.Equals(procName, StringComparison.Ordinal) &&
                _strippedProcedures.TryGetValue(stripped, out proc) &&
                IsSuffixCompatible(procName, proc.Name))
                return true;

            proc = null;
            return false;
        }

        private bool IsSuffixCompatible(string requestedName, string resolvedProcName)
        {
            if (string.IsNullOrEmpty(requestedName) || string.IsNullOrEmpty(resolvedProcName)) return false;
            char reqLast = requestedName[^1];
            bool reqHasSuffix = reqLast is '$' or '%' or '&' or '!' or '#';
            if (!reqHasSuffix) return true;
            var reqType = QBasicValue.InferTypeFromName(requestedName);
            var procType = _program.ResolveDefaultType(resolvedProcName);
            return (reqType == QBasicDataType.String) == (procType == QBasicDataType.String);
        }

        private static bool IsQbBiRoutine(string procName)
        {
            return procName.Equals("INTERRUPT", StringComparison.OrdinalIgnoreCase)
                || procName.Equals("INTERRUPTX", StringComparison.OrdinalIgnoreCase)
                || procName.Equals("INT86OLD", StringComparison.OrdinalIgnoreCase)
                || procName.Equals("INT86XOLD", StringComparison.OrdinalIgnoreCase)
                || procName.Equals("ABSOLUTE", StringComparison.OrdinalIgnoreCase);
        }

        private void SaveStaticFrameLocals(ExecutionFrame subFrame)
        {
            if (subFrame == null || subFrame.IsMain || string.IsNullOrEmpty(subFrame.ProcedureName)) return;
            lock (_stateLock)
            {
                if (subFrame.IsStaticProcedure)
                {
                    if (!_staticLocals.TryGetValue(subFrame.ProcedureName, out var dict))
                    {
                        dict = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
                        _staticLocals[subFrame.ProcedureName] = dict;
                    }
                    foreach (var kv in subFrame.Locals)
                    {
                        dict[kv.Key] = kv.Value;
                    }
                }
                else if (subFrame.StaticVarKeys.Count > 0)
                {
                    if (!_staticLocals.TryGetValue(subFrame.ProcedureName, out var dict))
                    {
                        dict = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
                        _staticLocals[subFrame.ProcedureName] = dict;
                    }
                    foreach (var key in subFrame.StaticVarKeys)
                    {
                        if (subFrame.Locals.TryGetValue(key, out var v))
                            dict[key] = v;
                    }
                }
            }
        }

        private void LoadStaticFrameLocals(ExecutionFrame subFrame)
        {
            if (subFrame == null || subFrame.IsMain || !subFrame.IsStaticProcedure || string.IsNullOrEmpty(subFrame.ProcedureName))
                return;
            lock (_stateLock)
            {
                if (_staticLocals.TryGetValue(subFrame.ProcedureName, out var dict))
                {
                    foreach (var kv in dict)
                    {
                        subFrame.Locals[kv.Key] = kv.Value;
                    }
                }
            }
        }

        private void PopulateFrameParameterTypes(BasProcedure proc, ExecutionFrame subFrame)
        {
            foreach (var kv in proc.ParameterTypes)
            {
                if (!string.IsNullOrEmpty(kv.Value) &&
                    !kv.Value.Equals("ANY", StringComparison.OrdinalIgnoreCase) &&
                    !_program.UserTypes.ContainsKey(kv.Value))
                {
                    subFrame.LocalVarTypes[CanonicalVarKey(kv.Key)] = ParseExplicitType(kv.Value, kv.Key, subFrame);
                }
            }
        }

        /// <summary>
        /// Invokes a SUB (or built-in QB.BI routine like INTERRUPT/INTERRUPTX/INT86OLD/INT86XOLD/ABSOLUTE)
        /// with authentic QBasic ByRef parameter passing (including UDT variables and array-of-UDT elements).
        /// </summary>
        private ExecutionFrame PrepareSubCall(
            BasProcedure proc,
            IReadOnlyList<BasExpr> argExprs,
            ExecutionFrame callerFrame,
            int callLine,
            out List<(string ParamName, AssignTarget CallerTarget)> scalarByRefBackups)
        {
            if (_callStack.Count >= MaxCallDepth)
                throw new InvalidOperationException("Out of stack space");

            var subFrame = new ExecutionFrame
            {
                ProcedureName = proc.Name,
                Kind = proc.IsFunction ? "FUNCTION" : "SUB",
                CurrentBasLine = proc.StartLine,
                ReturnBasLine = callLine,
                IsStaticProcedure = proc.IsStatic,
                IsMain = false,
                DefaultLetterTypes = proc.DefaultLetterTypes
            };
            PopulateFrameParameterTypes(proc, subFrame);
            LoadStaticFrameLocals(subFrame);

            scalarByRefBackups = new List<(string ParamName, AssignTarget CallerTarget)>();

            for (int i = 0; i < proc.Parameters.Count; i++)
            {
                string rawParamName = proc.Parameters[i];
                string paramName = CanonicalVarKey(rawParamName);
                subFrame.LocalNames.Add(paramName);
                if (i < argExprs.Count)
                {
                    var argExpr = argExprs[i];

                    // Case 1: UDT scalar passed ByRef (e.g. movequeen queen, MouseDraw uCursor)
                    if (argExpr is VariableExpr varArg && TryGetUdtVariable(varArg.Name, callerFrame, out var udtRef))
                    {
                        subFrame.LocalUdts[paramName] = udtRef;
                        continue;
                    }

                    // Case 2: Array-of-UDT element passed ByRef (e.g. movebee bees(i), queen)
                    if (argExpr is CallOrArrayExpr arrArg && TryGetUdtArrayElement(arrArg.Name, arrArg.Arguments.Select(a => EvalExpr(a, callerFrame).AsInt()).ToArray(), out var elemUdt))
                    {
                        subFrame.LocalUdts[paramName] = elemUdt;
                        continue;
                    }

                    // Case 3: Scalar value (with ByRef copy-back if plain variable)
                    var val = EvalExpr(argExpr, callerFrame);
                    if (subFrame.LocalVarTypes.TryGetValue(paramName, out var pDt))
                        val = val.CoerceTo(pDt);
                    subFrame.Locals[paramName] = val;
                    if (argExpr is VariableExpr scalarVar && !_constants.ContainsKey(scalarVar.Name))
                    {
                        scalarByRefBackups.Add((paramName, new AssignTarget { VariableName = scalarVar.Name }));
                    }
                }
                else
                {
                    var defType = subFrame.LocalVarTypes.TryGetValue(paramName, out var pDt)
                        ? pDt
                        : _program.ResolveDefaultType(rawParamName, proc.DefaultLetterTypes);
                    subFrame.Locals[paramName] = defType == QBasicDataType.String
                        ? QBasicValue.FromString("")
                        : QBasicValue.FromNumber(0, defType);
                }
            }
            return subFrame;
        }

        private void FinishSubCall(
            ExecutionFrame subFrame,
            ExecutionFrame callerFrame,
            List<(string ParamName, AssignTarget CallerTarget)> scalarByRefBackups)
        {
            if (scalarByRefBackups != null)
            {
                foreach (var (paramName, callerTarget) in scalarByRefBackups)
                {
                    if (subFrame.Locals.TryGetValue(paramName, out var updatedVal))
                    {
                        AssignToTarget(callerTarget, updatedVal, callerFrame);
                    }
                }
            }
            SaveStaticFrameLocals(subFrame);
            lock (_stateLock)
            {
                while (_callStack.Count > 0 && _callStack.Peek() != subFrame)
                    _callStack.Pop();
                if (_callStack.Count > 0) _callStack.Pop();
            }
        }

        private async ValueTask<FlowSignal> InvokeProcedureAsync(string procName, IReadOnlyList<BasExpr> argExprs, ExecutionFrame callerFrame, int callLine, CancellationToken ct)
        {
            if (IsQbBiRoutine(procName))
            {
                ExecuteQbBiCall(procName, argExprs, callerFrame);
                return FlowSignal.None;
            }

            if (!TryResolveProcedure(procName, out var proc))
            {
                throw new InvalidOperationException($"Undefined SUB or FUNCTION: {procName}");
            }

            var subFrame = PrepareSubCall(proc, argExprs, callerFrame, callLine, out var scalarByRefBackups);
            lock (_stateLock) _callStack.Push(subFrame);
            bool completed = false;
            try
            {
                var sig = await ExecuteStatementListAsync(proc.Body, subFrame, ct);
                completed = true;
                FinishSubCall(subFrame, callerFrame, scalarByRefBackups);
                return sig;
            }
            finally
            {
                if (!completed)
                {
                    SaveStaticFrameLocals(subFrame);
                    lock (_stateLock)
                    {
                        while (_callStack.Count > 0 && _callStack.Peek() != subFrame)
                            _callStack.Pop();
                        if (_callStack.Count > 0) _callStack.Pop();
                    }
                }
            }
        }

        private QBasicValue InvokeFunctionSync(BasProcedure fn, IReadOnlyList<BasExpr> argExprs, ExecutionFrame callerFrame)
        {
            if (_callStack.Count >= MaxCallDepth)
                throw new InvalidOperationException("Out of stack space");
            var fnFrame = new ExecutionFrame
            {
                ProcedureName = fn.Name,
                Kind = "FUNCTION",
                CurrentBasLine = fn.StartLine,
                IsStaticProcedure = fn.IsStatic,
                IsMain = false,
                DefaultLetterTypes = fn.DefaultLetterTypes
            };
            PopulateFrameParameterTypes(fn, fnFrame);
            LoadStaticFrameLocals(fnFrame);

            var scalarByRefBackups = new List<(string ParamName, AssignTarget CallerTarget)>();
            for (int i = 0; i < fn.Parameters.Count; i++)
            {
                string rawParam = fn.Parameters[i];
                string paramKey = CanonicalVarKey(rawParam);
                fnFrame.LocalNames.Add(paramKey);
                if (i < argExprs.Count)
                {
                    var argExpr = argExprs[i];
                    if (argExpr is VariableExpr varArg && TryGetUdtVariable(varArg.Name, callerFrame, out var udtRef))
                    {
                        fnFrame.LocalUdts[paramKey] = udtRef;
                        continue;
                    }
                    var val = EvalExpr(argExpr, callerFrame);
                    if (fnFrame.LocalVarTypes.TryGetValue(paramKey, out var pDt))
                        val = val.CoerceTo(pDt);
                    fnFrame.Locals[paramKey] = val;
                    if (argExpr is VariableExpr scalarVar && !_constants.ContainsKey(scalarVar.Name))
                    {
                        scalarByRefBackups.Add((paramKey, new AssignTarget { VariableName = scalarVar.Name }));
                    }
                }
                else
                {
                    var defType = fnFrame.LocalVarTypes.TryGetValue(paramKey, out var pDt)
                        ? pDt
                        : _program.ResolveDefaultType(rawParam, fn.DefaultLetterTypes);
                    fnFrame.Locals[paramKey] = defType == QBasicDataType.String
                        ? QBasicValue.FromString("")
                        : QBasicValue.FromNumber(0, defType);
                }
            }

            string fnRetKey = CanonicalVarKey(fn.Name);
            fnFrame.LocalNames.Add(fnRetKey);
            fnFrame.Locals[fnRetKey] = QBasicValue.DefaultForVariableName(fn.Name);

            lock (_stateLock) _callStack.Push(fnFrame);
            try
            {
                ExecuteStatementListAsync(fn.Body, fnFrame, _activeCt).GetAwaiter().GetResult();
                foreach (var (paramName, callerTarget) in scalarByRefBackups)
                {
                    if (fnFrame.Locals.TryGetValue(paramName, out var updatedVal))
                        AssignToTarget(callerTarget, updatedVal, callerFrame);
                }
                return fnFrame.Locals[fnRetKey];
            }
            finally
            {
                SaveStaticFrameLocals(fnFrame);
                lock (_stateLock)
                {
                    while (_callStack.Count > 0 && _callStack.Peek() != fnFrame)
                        _callStack.Pop();
                    if (_callStack.Count > 0) _callStack.Pop();
                }
            }
        }

        private bool MatchesCaseClause(QBasicValue testVal, CaseClause clause, ExecutionFrame frame)
        {
            foreach (var m in clause.Matches)
            {
                var v1 = EvalExpr(m.Value, frame);
                if (m.RangeEnd != null)
                {
                    var v2 = EvalExpr(m.RangeEnd, frame);
                    if (CompareValues(testVal, v1) >= 0 && CompareValues(testVal, v2) <= 0)
                        return true;
                }
                else
                {
                    int cmp = CompareValues(testVal, v1);
                    bool matched = (m.ComparisonOp ?? "=") switch
                    {
                        "=" => cmp == 0,
                        "<>" => cmp != 0,
                        "<" => cmp < 0,
                        "<=" => cmp <= 0,
                        ">" => cmp > 0,
                        ">=" => cmp >= 0,
                        _ => cmp == 0
                    };
                    if (matched) return true;
                }
            }
            return false;
        }

        private QBasicValue EvalExpr(BasExpr expr, ExecutionFrame frame)
        {
            switch (expr)
            {
                case NumberLiteralExpr n:
                    return QBasicValue.FromNumber(n.Value, QBasicDataType.Double);

                case StringLiteralExpr s:
                    return QBasicValue.FromString(s.Value);

                case VariableExpr v:
                    if (_constants.TryGetValue(v.Name, out var cv)) return cv;
                    if (v.Name.Equals("ERR", StringComparison.OrdinalIgnoreCase)) return QBasicValue.FromInt(_lastErrorCode);
                    if (v.Name.Equals("ERL", StringComparison.OrdinalIgnoreCase)) return QBasicValue.FromInt(_lastErrorLine);

                    // Zero-argument user-defined FUNCTION invoked without parentheses (e.g. MouseInit%, GetCurrentPath$, GetPIT&)
                    if (!string.Equals(StripTypeSuffix(v.Name), StripTypeSuffix(frame.ProcedureName ?? ""), StringComparison.OrdinalIgnoreCase) &&
                        TryResolveProcedure(v.Name, out var zeroFn) && zeroFn.IsFunction && zeroFn.Parameters.Count == 0)
                    {
                        return InvokeFunctionSync(zeroFn, Array.Empty<BasExpr>(), frame);
                    }

                    return GetVariable(v.Name, frame);

                case MemberAccessExpr ma:
                {
                    if (ma.Target is CallOrArrayExpr arrCall)
                    {
                        int[] indices = arrCall.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray();
                        if (TryGetUdtArrayElement(arrCall.Name, indices, out var udt))
                        {
                            return GetUdtField(udt, ma.FieldName);
                        }
                    }
                    else if (ma.Target is VariableExpr vExpr && TryGetUdtVariable(vExpr.Name, frame, out var udt))
                    {
                        return GetUdtField(udt, ma.FieldName);
                    }
                    return QBasicValue.FromInt(0);
                }

                case ByValExpr bv:
                    return EvalExpr(bv.Inner, frame);

                case UnaryExpr u:
                {
                    var operand = EvalExpr(u.Operand, frame);
                    return u.Operator switch
                    {
                        "-" => QBasicValue.FromNumber(-operand.AsDouble()),
                        "+" => QBasicValue.FromNumber(operand.AsDouble()),
                        "NOT" => QBasicValue.FromInt(~operand.AsInt()),
                        _ => operand
                    };
                }

                case BinaryExpr b:
                {
                    var left = EvalExpr(b.Left, frame);
                    var right = EvalExpr(b.Right, frame);
                    return EvalBinary(b.Operator, left, right);
                }

                case CallOrArrayExpr call:
                {
                    string upper = call.Name.ToUpperInvariant();

                    // VARSEG(arr(i)) / VARSEG(strVar), VARPTR(arr(i)) / VARPTR(strVar), SADD(strVar), SSEG(strVar)
                    if (upper == "VARSEG" || upper == "SSEG")
                    {
                        if (call.Arguments.Count >= 1)
                        {
                            if (call.Arguments[0] is CallOrArrayExpr arrCallArg)
                            {
                                var arr = GetOrCreateArray(arrCallArg.Name);
                                if (arr.ElementType == QBasicDataType.String)
                                {
                                    int[] indices = arrCallArg.Arguments.Count >= 1
                                        ? arrCallArg.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray()
                                        : new[] { arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0 };
                                    BindStringArrayElementToDgroup(arrCallArg.Name, indices);
                                    return QBasicValue.FromInt(0x5000);
                                }
                                return QBasicValue.FromInt(arr.SegmentId);
                            }
                            if (call.Arguments[0] is VariableExpr varArg)
                            {
                                if (_arrays.TryGetValue(varArg.Name, out var arr))
                                    return QBasicValue.FromInt(arr.SegmentId);
                                BindStringToDgroup(varArg.Name, frame);
                                return QBasicValue.FromInt(0x5000);
                            }
                        }
                        return QBasicValue.FromInt(0x5000);
                    }
                    if (upper == "VARPTR" || upper == "SADD")
                    {
                        if (call.Arguments.Count >= 1)
                        {
                            if (call.Arguments[0] is CallOrArrayExpr arrRef)
                            {
                                var arr = GetOrCreateArray(arrRef.Name);
                                if (arr.ElementType == QBasicDataType.String)
                                {
                                    int[] indices = arrRef.Arguments.Count >= 1
                                        ? arrRef.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray()
                                        : new[] { arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0 };
                                    int off = BindStringArrayElementToDgroup(arrRef.Name, indices);
                                    return QBasicValue.FromInt(off);
                                }
                                int idx = arrRef.Arguments.Count >= 1 ? EvalExpr(arrRef.Arguments[0], frame).AsInt() : (arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0);
                                return QBasicValue.FromInt(arr.GetByteOffsetForIndex(idx));
                            }
                            if (call.Arguments[0] is VariableExpr varRef)
                            {
                                if (_arrays.TryGetValue(varRef.Name, out var arr))
                                    return QBasicValue.FromInt(0);
                                int dgroupOff = BindStringToDgroup(varRef.Name, frame);
                                return QBasicValue.FromInt(dgroupOff);
                            }
                        }
                        return QBasicValue.FromInt(0);
                    }
                    if (upper == "VARPTR$")
                    {
                        if (call.Arguments.Count >= 1)
                        {
                            byte tag = 0x03;
                            int off = 0;
                            if (call.Arguments[0] is CallOrArrayExpr arrRef)
                            {
                                var arr = GetOrCreateArray(arrRef.Name);
                                if (arr.ElementType == QBasicDataType.String)
                                {
                                    int[] indices = arrRef.Arguments.Count >= 1
                                        ? arrRef.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray()
                                        : new[] { arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0 };
                                    off = BindStringArrayElementToDgroup(arrRef.Name, indices);
                                    tag = 0x03;
                                }
                                else
                                {
                                    int idx = arrRef.Arguments.Count >= 1 ? EvalExpr(arrRef.Arguments[0], frame).AsInt() : (arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0);
                                    off = arr.GetByteOffsetForIndex(idx);
                                    tag = arr.ElementType switch
                                    {
                                        QBasicDataType.Integer => (byte)0x02,
                                        QBasicDataType.Double => (byte)0x08,
                                        _ => (byte)0x04
                                    };
                                }
                            }
                            else if (call.Arguments[0] is VariableExpr varRef)
                            {
                                var dt = ResolveScalarVarType(varRef.Name, frame, out _);
                                tag = dt switch
                                {
                                    QBasicDataType.String => (byte)0x03,
                                    QBasicDataType.Integer => (byte)0x02,
                                    QBasicDataType.Double => (byte)0x08,
                                    _ => (byte)0x04
                                };
                                off = BindStringToDgroup(varRef.Name, frame);
                            }
                            byte[] desc = { tag, (byte)(off & 0xFF), (byte)((off >> 8) & 0xFF) };
                            return QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(desc));
                        }
                        return QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(new byte[] { 0x03, 0x00, 0x00 }));
                    }
                    if (upper == "SETMEM")
                    {
                        long delta = call.Arguments.Count >= 1 ? EvalExpr(call.Arguments[0], frame).AsLong() : 0;
                        _dosFarHeapBytes = Math.Clamp(_dosFarHeapBytes + delta, 0, 524288);
                        return QBasicValue.FromNumber(_dosFarHeapBytes, QBasicDataType.Long);
                    }
                    if (upper == "PEEK")
                    {
                        int addr = call.Arguments.Count >= 1 ? EvalExpr(call.Arguments[0], frame).AsInt() : 0;
                        if (_segmentToArray.TryGetValue(_currentDefSeg, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
                        {
                            if (!string.IsNullOrEmpty(arr.UdtTypeName) && arr.BinaryBufferDirty)
                                PackUdtCellsToBuffer(arr);
                            return QBasicValue.FromInt(arr.ReadRawByte(addr));
                        }
                        return QBasicValue.FromInt(_memory.ReadByte(_currentDefSeg, addr, _host));
                    }
                    if (upper == "ERR") return QBasicValue.FromInt(_lastErrorCode);
                    if (upper == "ERL") return QBasicValue.FromInt(_lastErrorLine);

                    // User-defined FUNCTION or DEF FN (case-insensitive & suffix-resilient) takes priority over array auto-creation
                    if (TryResolveProcedure(call.Name, out var fn) && fn.IsFunction)
                    {
                        return InvokeFunctionSync(fn, call.Arguments, frame);
                    }

                    if (call.Arguments.Count == 1 && _arrays.TryGetValue(upper, out var fastArr) && string.IsNullOrEmpty(fastArr.UdtTypeName))
                    {
                        return GetArrayElement1D(upper, EvalExpr(call.Arguments[0], frame).AsInt());
                    }

                    List<QBasicValue> argVals;
                    if (call.Arguments.Count == 0)
                    {
                        argVals = new List<QBasicValue>(0);
                    }
                    else
                    {
                        argVals = new List<QBasicValue>(call.Arguments.Count);
                        for (int ai = 0; ai < call.Arguments.Count; ai++)
                            argVals.Add(EvalExpr(call.Arguments[ai], frame));
                    }

                    if (upper == "UBOUND" && call.Arguments.Count >= 1 && call.Arguments[0] is VariableExpr arrVar)
                    {
                        int dim = call.Arguments.Count >= 2 ? Math.Max(1, EvalExpr(call.Arguments[1], frame).AsInt()) - 1 : 0;
                        if (_arrays.TryGetValue(arrVar.Name, out var st) && dim < st.UpperBounds.Length)
                            return QBasicValue.FromInt(st.UpperBounds[dim]);
                        return QBasicValue.FromInt(0);
                    }
                    if (upper == "LBOUND" && call.Arguments.Count >= 1 && call.Arguments[0] is VariableExpr lArrVar)
                    {
                        int dim = call.Arguments.Count >= 2 ? Math.Max(1, EvalExpr(call.Arguments[1], frame).AsInt()) - 1 : 0;
                        if (_arrays.TryGetValue(lArrVar.Name, out var st) && dim < st.LowerBounds.Length)
                            return QBasicValue.FromInt(st.LowerBounds[dim]);
                        return QBasicValue.FromInt(0);
                    }

                    // Blocking keyboard INPUT$(n) when called without a file handle (e.g. A$ = INPUT$(1))
                    if (upper == "INPUT$" && argVals.Count == 1)
                    {
                        int count = Math.Clamp(argVals[0].AsInt(), 0, 1024);
                        if (count == 0) return QBasicValue.FromString(string.Empty);

                        var sb = new StringBuilder(count);
                        _status = ExecutionStatus.WaitingForInput;
                        StateChanged?.Invoke();
                        try
                        {
                            while (sb.Length < count)
                            {
                                _activeCt.ThrowIfCancellationRequested();
                                if (_pauseRequested)
                                {
                                    WaitWhilePausedAsync(_activeCt).GetAwaiter().GetResult();
                                    _status = ExecutionStatus.WaitingForInput;
                                    StateChanged?.Invoke();
                                }
                                if (_host.HasPendingKey())
                                {
                                    string key = _host.PollKey();
                                    if (!string.IsNullOrEmpty(key))
                                    {
                                        int take = Math.Min(key.Length, count - sb.Length);
                                        sb.Append(key, 0, take);
                                    }
                                }
                                else
                                {
                                    Thread.Sleep(20);
                                }
                            }
                        }
                        finally
                        {
                            if (_status == ExecutionStatus.WaitingForInput)
                            {
                                _status = ExecutionStatus.Running;
                                StateChanged?.Invoke();
                            }
                        }
                        return QBasicValue.FromString(sb.ToString());
                    }

                    if (_arrays.ContainsKey(upper))
                    {
                        return GetArrayElement(upper, argVals.Select(a => a.AsInt()).ToArray());
                    }

                    if (QBasicLibrary.IsBuiltInFunction(upper))
                    {
                        var result = (upper == "INKEY$" && _deferredKeys.Count > 0)
                            ? QBasicValue.FromString(_deferredKeys.Dequeue())
                            : _lib.InvokeFunction(upper, argVals, _host, _fileManager);
                        if (upper == "INKEY$")
                        {
                            if (string.IsNullOrEmpty(result.AsString()))
                            {
                                _pollEmptyCounter++;
                                if (_pollEmptyCounter >= 32 && (_pollEmptyCounter & 31) == 0)
                                {
                                    Thread.Sleep(2);
                                    _lastPaceSps = -1;
                                }
                            }
                            else
                            {
                                _pollEmptyCounter = 0;
                            }
                        }
                        return result;
                    }

                    if (argVals.Count > 0)
                    {
                        return GetArrayElement(upper, argVals.Select(a => a.AsInt()).ToArray());
                    }

                    return GetVariable(upper, frame);
                }

                default:
                    return QBasicValue.FromInt(0);
            }
        }

        private static string ExtractArrayNameFromExpr(BasExpr expr) => expr switch
        {
            CallOrArrayExpr c => c.Name,
            VariableExpr v => v.Name,
            _ => null
        };

        private QBasicValue EvalBinary(string op, QBasicValue left, QBasicValue right)
        {
            switch (op)
            {
                case "+":
                    if (left.IsString || right.IsString)
                        return QBasicValue.FromString(left.AsString() + right.AsString());
                    return QBasicValue.FromNumber(left.AsDouble() + right.AsDouble());
                case "-":
                    return QBasicValue.FromNumber(left.AsDouble() - right.AsDouble());
                case "*":
                    return QBasicValue.FromNumber(left.AsDouble() * right.AsDouble());
                case "/":
                    return QBasicValue.FromNumber(Math.Abs(right.AsDouble()) < 1e-15 ? 0 : left.AsDouble() / right.AsDouble());
                case "\\":
                {
                    int denom = right.AsInt();
                    return QBasicValue.FromInt(denom == 0 ? 0 : left.AsInt() / denom);
                }
                case "MOD":
                {
                    int denom = right.AsInt();
                    return QBasicValue.FromInt(denom == 0 ? 0 : left.AsInt() % denom);
                }
                case "^":
                    return QBasicValue.FromNumber(Math.Pow(left.AsDouble(), right.AsDouble()));
                case "=":
                    return QBasicValue.FromInt(CompareValues(left, right) == 0 ? -1 : 0);
                case "<>":
                    return QBasicValue.FromInt(CompareValues(left, right) != 0 ? -1 : 0);
                case "<":
                    return QBasicValue.FromInt(CompareValues(left, right) < 0 ? -1 : 0);
                case "<=":
                    return QBasicValue.FromInt(CompareValues(left, right) <= 0 ? -1 : 0);
                case ">":
                    return QBasicValue.FromInt(CompareValues(left, right) > 0 ? -1 : 0);
                case ">=":
                    return QBasicValue.FromInt(CompareValues(left, right) >= 0 ? -1 : 0);
                case "AND":
                    return QBasicValue.FromInt(left.AsInt() & right.AsInt());
                case "OR":
                    return QBasicValue.FromInt(left.AsInt() | right.AsInt());
                case "XOR":
                    return QBasicValue.FromInt(left.AsInt() ^ right.AsInt());
                default:
                    return QBasicValue.FromInt(0);
            }
        }

        private static int CompareValues(QBasicValue a, QBasicValue b)
        {
            if (a.IsString || b.IsString)
                return string.Compare(a.AsString(), b.AsString(), StringComparison.Ordinal);
            double diff = a.AsDouble() - b.AsDouble();
            if (Math.Abs(diff) < 1e-9) return 0;
            return diff < 0 ? -1 : 1;
        }

        #region Variables, UDTs & Arrays

        private UdtInstance CreateUdtInstance(string typeName)
        {
            var inst = new UdtInstance { TypeName = typeName };
            if (_program.UserTypes.TryGetValue(typeName, out var def))
            {
                foreach (var f in def.Fields)
                {
                    var dt = ParseExplicitType(f.TypeName, f.Name);
                    inst.Fields[f.Name] = dt == QBasicDataType.String
                        ? QBasicValue.FromString(f.FixedStringLength > 0 ? new string(' ', f.FixedStringLength) : "")
                        : QBasicValue.FromNumber(0, dt);
                }
            }
            return inst;
        }

        private string CanonicalVarKey(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return rawName;
            if (_canonicalKeyCache.TryGetValue(rawName, out string cached)) return cached;

            char last = rawName[rawName.Length - 1];
            bool hasSuffix = last is '$' or '%' or '&' or '!' or '#';
            string baseName = hasSuffix ? rawName.Substring(0, rawName.Length - 1) : rawName;
            string computed;
            if (string.IsNullOrEmpty(baseName))
            {
                computed = rawName.ToUpperInvariant();
            }
            else
            {
                var resolvedType = _program.ResolveDefaultType(rawName);
                var defaultType = _program.ResolveDefaultType(baseName);
                string baseUpper = baseName.ToUpperInvariant();
                QBasicDataType explicitBaseType = default;
                bool hasExplicitBase = hasSuffix && _globalVarTypes.TryGetValue(baseUpper, out explicitBaseType);
                bool explicitBaseMatches = hasExplicitBase && explicitBaseType == resolvedType;
                bool explicitBaseConflicts = hasExplicitBase && explicitBaseType != resolvedType;
                if (explicitBaseMatches || (resolvedType == defaultType && !explicitBaseConflicts))
                {
                    computed = baseUpper;
                }
                else
                {
                    string suffix = resolvedType switch
                    {
                        QBasicDataType.String => "$",
                        QBasicDataType.Integer => "%",
                        QBasicDataType.Long => "&",
                        QBasicDataType.Single => "!",
                        QBasicDataType.Double => "#",
                        _ => ""
                    };
                    computed = baseUpper + suffix;
                }
            }
            _canonicalKeyCache[rawName] = computed;
            return computed;
        }

        private static string StripTypeSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            char last = name[name.Length - 1];
            return last is '$' or '%' or '&' or '!' or '#' ? name.Substring(0, name.Length - 1) : name;
        }

        private bool TryGetUdtVariable(string name, ExecutionFrame frame, out UdtInstance udt)
        {
            string key = CanonicalVarKey(name);
            lock (_stateLock)
            {
                if (frame.LocalUdts.TryGetValue(key, out udt) || frame.LocalUdts.TryGetValue(name, out udt)) return true;
                if ((frame.IsMain || frame.SharedBindings.Contains(key) || _dimSharedNames.Contains(key)) &&
                    (_globalUdts.TryGetValue(key, out udt) || _globalUdts.TryGetValue(name, out udt)))
                    return true;
                if (_globalUdts.TryGetValue(key, out udt) || _globalUdts.TryGetValue(name, out udt)) return true;
            }
            udt = null;
            return false;
        }

        private int GetUdtFieldByteSize(UserTypeField field, HashSet<string> visited = null)
        {
            if (field == null) return 0;
            string t = (field.TypeName ?? string.Empty).ToUpperInvariant();
            return t switch
            {
                "INTEGER" => 2,
                "LONG" => 4,
                "SINGLE" => 4,
                "DOUBLE" => 8,
                "STRING" => Math.Max(0, field.FixedStringLength),
                _ => ComputeUdtByteSize(t, visited)
            };
        }

        private int ComputeUdtByteSize(string udtTypeName, HashSet<string> visited = null)
        {
            if (string.IsNullOrEmpty(udtTypeName) || !_program.UserTypes.TryGetValue(udtTypeName, out var typeDef))
                return 0;
            visited ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!visited.Add(udtTypeName)) return 0;
            int total = 0;
            foreach (var f in typeDef.Fields)
                total += GetUdtFieldByteSize(f, visited);
            visited.Remove(udtTypeName);
            return total;
        }

        private void SyncUdtBufferToCells(ArrayStorage arr)
        {
            if (arr == null || !arr.CellsDirty || arr.BinaryBuffer == null || string.IsNullOrEmpty(arr.UdtTypeName))
                return;
            if (!_program.UserTypes.TryGetValue(arr.UdtTypeName, out var typeDef) ||
                arr.LowerBounds == null || arr.UpperBounds == null || arr.LowerBounds.Length == 0)
            {
                arr.CellsDirty = false;
                return;
            }

            int elemSize = ComputeUdtByteSize(arr.UdtTypeName);
            if (elemSize <= 0)
            {
                arr.CellsDirty = false;
                return;
            }

            int dims = arr.LowerBounds.Length;
            int[] sizes = new int[dims];
            int maxElems = 1;
            for (int d = 0; d < dims; d++)
            {
                sizes[d] = Math.Max(1, arr.UpperBounds[d] - arr.LowerBounds[d] + 1);
                maxElems *= sizes[d];
            }

            byte[] buf = arr.BinaryBuffer;
            int availElems = Math.Min(maxElems, buf.Length / elemSize);
            for (int e = 0; e < availElems; e++)
            {
                string key;
                if (dims == 1)
                {
                    key = IndexKey(arr.LowerBounds[0] + e);
                }
                else
                {
                    int rem = e;
                    int[] idx = new int[dims];
                    for (int d = 0; d < dims; d++)
                    {
                        idx[d] = arr.LowerBounds[d] + (rem % sizes[d]);
                        rem /= sizes[d];
                    }
                    key = string.Join(",", idx);
                }

                if (!arr.UdtCells.TryGetValue(key, out var udt))
                {
                    udt = CreateUdtInstance(arr.UdtTypeName);
                    arr.UdtCells[key] = udt;
                }

                int off = e * elemSize;
                foreach (var field in typeDef.Fields)
                {
                    int fSize = GetUdtFieldByteSize(field);
                    if (off + fSize > buf.Length) break;
                    string t = (field.TypeName ?? string.Empty).ToUpperInvariant();
                    switch (t)
                    {
                        case "INTEGER":
                            udt.Fields[field.Name] = QBasicValue.FromInt(BitConverter.ToInt16(buf, off));
                            break;
                        case "LONG":
                            udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToInt32(buf, off), QBasicDataType.Long);
                            break;
                        case "SINGLE":
                            udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToSingle(buf, off), QBasicDataType.Single);
                            break;
                        case "DOUBLE":
                            udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToDouble(buf, off), QBasicDataType.Double);
                            break;
                        case "STRING":
                        {
                            var slice = new byte[fSize];
                            System.Buffer.BlockCopy(buf, off, slice, 0, fSize);
                            udt.Fields[field.Name] = QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(slice));
                            break;
                        }
                    }
                    off += fSize;
                }
            }

            arr.CellsDirty = false;
        }

        private byte[] PackUdtCellsToBuffer(ArrayStorage arr)
        {
            if (arr == null || string.IsNullOrEmpty(arr.UdtTypeName)) return arr?.BinaryBuffer;
            if (arr.BinaryBuffer != null && !arr.BinaryBufferDirty && arr.BinaryBuffer.Length > 0)
                return arr.BinaryBuffer;
            if (!_program.UserTypes.TryGetValue(arr.UdtTypeName, out var typeDef) ||
                arr.LowerBounds == null || arr.UpperBounds == null || arr.LowerBounds.Length == 0)
                return arr.BinaryBuffer;

            int elemSize = ComputeUdtByteSize(arr.UdtTypeName);
            if (elemSize <= 0) return arr.BinaryBuffer;

            int dims = arr.LowerBounds.Length;
            int[] sizes = new int[dims];
            int totalElems = 1;
            for (int d = 0; d < dims; d++)
            {
                sizes[d] = Math.Max(1, arr.UpperBounds[d] - arr.LowerBounds[d] + 1);
                totalElems *= sizes[d];
            }

            byte[] packed = new byte[Math.Max(totalElems * elemSize, arr.BinaryBuffer?.Length ?? 0)];
            if (arr.BinaryBuffer != null && arr.BinaryBuffer.Length > 0)
                System.Buffer.BlockCopy(arr.BinaryBuffer, 0, packed, 0, Math.Min(arr.BinaryBuffer.Length, packed.Length));

            foreach (var kv in arr.UdtCells)
            {
                int linear = 0;
                int stride = 1;
                if (dims == 1)
                {
                    if (!int.TryParse(kv.Key, out int idx)) continue;
                    linear = idx - arr.LowerBounds[0];
                }
                else
                {
                    var parts = kv.Key.Split(',');
                    if (parts.Length != dims) continue;
                    bool ok = true;
                    for (int d = 0; d < dims; d++)
                    {
                        if (!int.TryParse(parts[d], out int idx)) { ok = false; break; }
                        int rel = idx - arr.LowerBounds[d];
                        if (rel < 0 || rel >= sizes[d]) { ok = false; break; }
                        linear += rel * stride;
                        stride *= sizes[d];
                    }
                    if (!ok) continue;
                }
                if (linear < 0 || linear >= totalElems) continue;

                int off = linear * elemSize;
                var udt = kv.Value;
                foreach (var field in typeDef.Fields)
                {
                    int fSize = GetUdtFieldByteSize(field);
                    if (off + fSize > packed.Length) break;
                    var fVal = GetUdtField(udt, field.Name);
                    string t = (field.TypeName ?? string.Empty).ToUpperInvariant();
                    switch (t)
                    {
                        case "INTEGER":
                        {
                            var b = BitConverter.GetBytes(unchecked((short)fVal.AsInt()));
                            System.Buffer.BlockCopy(b, 0, packed, off, 2);
                            break;
                        }
                        case "LONG":
                        {
                            var b = BitConverter.GetBytes(unchecked((int)fVal.AsLong()));
                            System.Buffer.BlockCopy(b, 0, packed, off, 4);
                            break;
                        }
                        case "SINGLE":
                        {
                            var b = BitConverter.GetBytes((float)fVal.AsDouble());
                            System.Buffer.BlockCopy(b, 0, packed, off, 4);
                            break;
                        }
                        case "DOUBLE":
                        {
                            var b = BitConverter.GetBytes(fVal.AsDouble());
                            System.Buffer.BlockCopy(b, 0, packed, off, 8);
                            break;
                        }
                        case "STRING":
                        {
                            var b = QBasicLibrary.StringToFixedBytes(fVal.AsString(), fSize);
                            System.Buffer.BlockCopy(b, 0, packed, off, fSize);
                            break;
                        }
                    }
                    off += fSize;
                }
            }

            arr.BinaryBuffer = packed;
            arr.BinaryBufferDirty = false;
            arr.CellsDirty = false;
            return packed;
        }

        private bool TryGetUdtArrayElement(string arrayName, int[] indices, out UdtInstance udt)
        {
            lock (_stateLock)
            {
                if (_arrays.TryGetValue(arrayName, out var arr) && !string.IsNullOrEmpty(arr.UdtTypeName))
                {
                    if (arr.CellsDirty) SyncUdtBufferToCells(arr);
                    string key = string.Join(",", indices);
                    if (!arr.UdtCells.TryGetValue(key, out udt))
                    {
                        udt = CreateUdtInstance(arr.UdtTypeName);
                        arr.UdtCells[key] = udt;
                    }
                    return true;
                }
            }
            udt = null;
            return false;
        }

        private QBasicValue GetUdtField(UdtInstance udt, string fieldName)
        {
            if (udt.Fields.TryGetValue(fieldName, out var val)) return val;
            string stripped = StripTypeSuffix(fieldName);
            if (!stripped.Equals(fieldName, StringComparison.OrdinalIgnoreCase) && udt.Fields.TryGetValue(stripped, out val))
                return val;
            var dt = _program.ResolveDefaultType(fieldName);
            return dt == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, dt);
        }

        private void SetUdtField(UdtInstance udt, string fieldName, QBasicValue val)
        {
            string targetField = fieldName;
            QBasicDataType dt;
            if (udt.Fields.TryGetValue(fieldName, out var existing))
            {
                dt = existing.DataType;
            }
            else
            {
                string stripped = StripTypeSuffix(fieldName);
                if (!stripped.Equals(fieldName, StringComparison.OrdinalIgnoreCase) && udt.Fields.TryGetValue(stripped, out existing))
                {
                    targetField = stripped;
                    dt = existing.DataType;
                }
                else
                {
                    dt = _program.ResolveDefaultType(fieldName);
                }
            }
            var coerced = val.CoerceTo(dt);
            if (dt == QBasicDataType.String && !string.IsNullOrEmpty(udt.TypeName) &&
                _program.UserTypes.TryGetValue(udt.TypeName, out var typeDef))
            {
                var fieldDef = typeDef.Fields.FirstOrDefault(f => f.Name.Equals(targetField, StringComparison.OrdinalIgnoreCase));
                if (fieldDef != null && fieldDef.FixedStringLength > 0)
                {
                    string raw = coerced.AsString();
                    if (raw.Length > fieldDef.FixedStringLength) raw = raw.Substring(0, fieldDef.FixedStringLength);
                    else if (raw.Length < fieldDef.FixedStringLength) raw = raw.PadRight(fieldDef.FixedStringLength, ' ');
                    coerced = QBasicValue.FromString(raw);
                }
            }
            udt.Fields[targetField] = coerced;
        }

        private bool IsGlobalScope(ExecutionFrame frame, string key) =>
            frame == null || frame.IsMain ||
            (!frame.LocalNames.Contains(key) && (frame.SharedBindings.Contains(key) || _dimSharedNames.Contains(key)));

        private QBasicDataType ResolveScalarVarType(string name, ExecutionFrame frame, out int fixedStringLen)
        {
            string key = CanonicalVarKey(name);
            fixedStringLen = 0;
            lock (_stateLock)
            {
                bool isGlobal = IsGlobalScope(frame, key);
                if (!isGlobal && frame != null)
                {
                    frame.LocalFixedStringLens.TryGetValue(key, out fixedStringLen);
                    if (frame.LocalVarTypes.TryGetValue(key, out var lt)) return lt;
                    return _program.ResolveDefaultType(name, frame.DefaultLetterTypes);
                }
                _globalFixedStringLens.TryGetValue(key, out fixedStringLen);
                if (_globalVarTypes.TryGetValue(key, out var gt)) return gt;
            }
            return _program.ResolveDefaultType(name);
        }

        private QBasicDataType ResolveTargetType(AssignTarget target, ExecutionFrame frame)
        {
            if (!string.IsNullOrEmpty(target.MemberField))
            {
                if (target.ArrayIndices != null && target.ArrayIndices.Count > 0 &&
                    _arrays.TryGetValue(target.VariableName, out var udtArr) &&
                    !string.IsNullOrEmpty(udtArr.UdtTypeName) &&
                    _program.UserTypes.TryGetValue(udtArr.UdtTypeName, out var udef))
                {
                    var f = udef.Fields.FirstOrDefault(x => x.Name.Equals(target.MemberField, StringComparison.OrdinalIgnoreCase));
                    if (f != null) return ParseExplicitType(f.TypeName, f.Name);
                }
                return _program.ResolveDefaultType(target.MemberField);
            }

            if (target.ArrayIndices != null && target.ArrayIndices.Count > 0 && _arrays.TryGetValue(target.VariableName, out var arr))
                return arr.ElementType;

            int dotIdx = target.VariableName.IndexOf('.');
            if (dotIdx > 0)
            {
                string root = target.VariableName.Substring(0, dotIdx);
                string field = target.VariableName.Substring(dotIdx + 1);
                if (TryGetUdtVariable(root, frame, out var udt))
                {
                    if (udt.Fields.TryGetValue(field, out var existing)) return existing.DataType;
                    string stripped = StripTypeSuffix(field);
                    if (udt.Fields.TryGetValue(stripped, out existing)) return existing.DataType;
                }
                return _program.ResolveDefaultType(field);
            }

            return ResolveScalarVarType(target.VariableName, frame, out _);
        }

        private bool TryGetTargetUdt(AssignTarget target, ExecutionFrame frame, out UdtInstance udt)
        {
            if (target != null && string.IsNullOrEmpty(target.MemberField))
            {
                if (target.ArrayIndices != null && target.ArrayIndices.Count > 0)
                {
                    var idx = target.ArrayIndices.Select(e => EvalExpr(e, frame).AsInt()).ToArray();
                    return TryGetUdtArrayElement(target.VariableName, idx, out udt);
                }
                return TryGetUdtVariable(target.VariableName, frame, out udt);
            }
            udt = null;
            return false;
        }

        private QBasicValue ReadTargetValue(AssignTarget target, ExecutionFrame frame)
        {
            if (target.ArrayIndices != null && target.ArrayIndices.Count > 0)
            {
                var idx = target.ArrayIndices.Select(e => EvalExpr(e, frame).AsInt()).ToArray();
                if (!string.IsNullOrEmpty(target.MemberField))
                {
                    if (TryGetUdtArrayElement(target.VariableName, idx, out var udt))
                        return GetUdtField(udt, target.MemberField);
                    return QBasicValue.FromInt(0);
                }
                return GetArrayElement(target.VariableName, idx);
            }
            return GetVariable(target.VariableName, frame);
        }

        private void AssignToTarget(AssignTarget target, QBasicValue val, ExecutionFrame frame)
        {
            if (target.ArrayIndices != null && target.ArrayIndices.Count > 0)
            {
                var idx = target.ArrayIndices.Select(e => EvalExpr(e, frame).AsInt()).ToArray();
                if (!string.IsNullOrEmpty(target.MemberField))
                {
                    if (TryGetUdtArrayElement(target.VariableName, idx, out var udt))
                    {
                        SetUdtField(udt, target.MemberField, val);
                        lock (_stateLock)
                        {
                            if (_arrays.TryGetValue(target.VariableName, out var udtArr))
                                udtArr.BinaryBufferDirty = true;
                        }
                    }
                    return;
                }
                SetArrayElement(target.VariableName, idx, val);
                return;
            }
            SetVariable(target.VariableName, val, frame);
        }

        private QBasicValue GetVariable(string name, ExecutionFrame frame)
        {
            int dotIdx = name.IndexOf('.');
            if (dotIdx > 0)
            {
                string root = name.Substring(0, dotIdx);
                string field = name.Substring(dotIdx + 1);
                if (TryGetUdtVariable(root, frame, out var udt))
                {
                    return GetUdtField(udt, field);
                }
            }

            string key = CanonicalVarKey(name);
            lock (_stateLock)
            {
                bool isGlobal = IsGlobalScope(frame, key);
                if (isGlobal)
                {
                    if (_globalVars.TryGetValue(key, out var g)) return g;
                    _globalFixedStringLens.TryGetValue(key, out int gFixed);
                    var gType = _globalVarTypes.TryGetValue(key, out var gt) ? gt : _program.ResolveDefaultType(name);
                    var def = gType == QBasicDataType.String
                        ? QBasicValue.FromString(gFixed > 0 ? new string(' ', gFixed) : "")
                        : QBasicValue.FromNumber(0, gType);
                    _globalVars[key] = def;
                    return def;
                }
                if (frame.Locals.TryGetValue(key, out var l)) return l;
                frame.LocalFixedStringLens.TryGetValue(key, out int lFixed);
                var lType = frame.LocalVarTypes.TryGetValue(key, out var lt) ? lt : _program.ResolveDefaultType(name, frame.DefaultLetterTypes);
                var localDef = lType == QBasicDataType.String
                    ? QBasicValue.FromString(lFixed > 0 ? new string(' ', lFixed) : "")
                    : QBasicValue.FromNumber(0, lType);
                frame.Locals[key] = localDef;
                return localDef;
            }
        }

        private void SetVariable(string name, QBasicValue value, ExecutionFrame frame, bool forceGlobal = false)
        {
            int dotIdx = name.IndexOf('.');
            if (dotIdx > 0)
            {
                string root = name.Substring(0, dotIdx);
                string field = name.Substring(dotIdx + 1);
                if (TryGetUdtVariable(root, frame, out var udt))
                {
                    SetUdtField(udt, field, value);
                    return;
                }
            }

            string key = CanonicalVarKey(name);
            lock (_stateLock)
            {
                bool isGlobal = forceGlobal || IsGlobalScope(frame, key);
                int fixedLen = 0;
                QBasicDataType targetType;
                if (!isGlobal && frame != null)
                {
                    frame.LocalFixedStringLens.TryGetValue(key, out fixedLen);
                    if (!frame.LocalVarTypes.TryGetValue(key, out targetType))
                    {
                        targetType = _program.ResolveDefaultType(name, frame.DefaultLetterTypes);
                    }
                }
                else
                {
                    _globalFixedStringLens.TryGetValue(key, out fixedLen);
                    targetType = _globalVarTypes.TryGetValue(key, out var gt) ? gt : _program.ResolveDefaultType(name);
                }

                var coerced = value.CoerceTo(targetType);
                if (targetType == QBasicDataType.String && fixedLen > 0)
                {
                    string raw = coerced.AsString();
                    if (raw.Length > fixedLen) raw = raw.Substring(0, fixedLen);
                    else if (raw.Length < fixedLen) raw = raw.PadRight(fixedLen, ' ');
                    coerced = QBasicValue.FromString(raw);
                }

                if (isGlobal)
                    _globalVars[key] = coerced;
                else
                    frame.Locals[key] = coerced;
            }
        }

        #region QB.BI Assembly / Interrupts, DGROUP String Binding, UDT Copy, and Binary File I/O

        private bool TryExecuteUdtAssignment(AssignStmt assign, ExecutionFrame frame)
        {
            if (!string.IsNullOrEmpty(assign.MemberField)) return false;

            UdtInstance sourceUdt = null;
            if (assign.Value is VariableExpr srcVar && TryGetUdtVariable(srcVar.Name, frame, out var udtVar))
            {
                sourceUdt = udtVar;
            }
            else if (assign.Value is CallOrArrayExpr srcArr &&
                     _arrays.TryGetValue(srcArr.Name, out var srcArrDef) && !string.IsNullOrEmpty(srcArrDef.UdtTypeName) &&
                     TryGetUdtArrayElement(srcArr.Name, srcArr.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray(), out var udtElem))
            {
                sourceUdt = udtElem;
            }
            if (sourceUdt == null) return false;

            UdtInstance destUdt = null;
            if (assign.ArrayIndices != null && assign.ArrayIndices.Count > 0)
            {
                var idx = assign.ArrayIndices.Select(a => EvalExpr(a, frame).AsInt()).ToArray();
                TryGetUdtArrayElement(assign.VariableName, idx, out destUdt);
            }
            else
            {
                if (!TryGetUdtVariable(assign.VariableName, frame, out destUdt))
                {
                    destUdt = CreateUdtInstance(sourceUdt.TypeName);
                    string key = CanonicalVarKey(assign.VariableName);
                    lock (_stateLock)
                    {
                        if (frame.IsMain || frame.SharedBindings.Contains(key) || _dimSharedNames.Contains(key))
                            _globalUdts[key] = destUdt;
                        else
                            frame.LocalUdts[key] = destUdt;
                    }
                }
            }
            if (destUdt == null) return false;

            foreach (var kv in sourceUdt.Fields)
                destUdt.Fields[kv.Key] = kv.Value;
            return true;
        }

        private void ExecuteBinaryGet(GetFileStmt stmt, ExecutionFrame frame)
        {
            int handle = EvalExpr(stmt.FileHandle, frame).AsInt();
            long? recPos = stmt.RecordPosition != null ? EvalExpr(stmt.RecordPosition, frame).AsLong() : null;
            if (stmt.Target == null) return;

            if (string.IsNullOrEmpty(stmt.Target.MemberField))
            {
                UdtInstance udt = null;
                if (stmt.Target.ArrayIndices != null && stmt.Target.ArrayIndices.Count > 0)
                {
                    int[] idxs = stmt.Target.ArrayIndices.Select(a => EvalExpr(a, frame).AsInt()).ToArray();
                    TryGetUdtArrayElement(stmt.Target.VariableName, idxs, out udt);
                }
                else
                {
                    TryGetUdtVariable(stmt.Target.VariableName, frame, out udt);
                }

                if (udt != null && _program.UserTypes.TryGetValue(udt.TypeName, out var typeDef))
                {
                    bool first = true;
                    foreach (var field in typeDef.Fields)
                    {
                        long? pos = first ? recPos : null;
                        first = false;
                        var fType = ParseExplicitType(field.TypeName, field.Name);
                        switch (fType)
                        {
                            case QBasicDataType.Integer:
                                udt.Fields[field.Name] = QBasicValue.FromInt(BitConverter.ToInt16(_fileManager.ReadBinaryBytes(handle, 2, pos), 0));
                                break;
                            case QBasicDataType.Long:
                                udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToInt32(_fileManager.ReadBinaryBytes(handle, 4, pos), 0), QBasicDataType.Long);
                                break;
                            case QBasicDataType.Single:
                                udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToSingle(_fileManager.ReadBinaryBytes(handle, 4, pos), 0), QBasicDataType.Single);
                                break;
                            case QBasicDataType.Double:
                                udt.Fields[field.Name] = QBasicValue.FromNumber(BitConverter.ToDouble(_fileManager.ReadBinaryBytes(handle, 8, pos), 0), QBasicDataType.Double);
                                break;
                            case QBasicDataType.String:
                            {
                                int sLen = field.FixedStringLength > 0 ? field.FixedStringLength : (udt.Fields.TryGetValue(field.Name, out var curF) ? curF.AsString().Length : 0);
                                udt.Fields[field.Name] = QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(_fileManager.ReadBinaryBytes(handle, sLen, pos)));
                                break;
                            }
                        }
                    }
                    return;
                }
            }

            var dt = ResolveTargetType(stmt.Target, frame);
            switch (dt)
            {
                case QBasicDataType.Integer:
                {
                    byte[] b = _fileManager.ReadBinaryBytes(handle, 2, recPos);
                    AssignToTarget(stmt.Target, QBasicValue.FromInt(BitConverter.ToInt16(b, 0)), frame);
                    break;
                }
                case QBasicDataType.Long:
                {
                    byte[] b = _fileManager.ReadBinaryBytes(handle, 4, recPos);
                    AssignToTarget(stmt.Target, QBasicValue.FromNumber(BitConverter.ToInt32(b, 0), QBasicDataType.Long), frame);
                    break;
                }
                case QBasicDataType.Single:
                {
                    byte[] b = _fileManager.ReadBinaryBytes(handle, 4, recPos);
                    AssignToTarget(stmt.Target, QBasicValue.FromNumber(BitConverter.ToSingle(b, 0), QBasicDataType.Single), frame);
                    break;
                }
                case QBasicDataType.Double:
                {
                    byte[] b = _fileManager.ReadBinaryBytes(handle, 8, recPos);
                    AssignToTarget(stmt.Target, QBasicValue.FromNumber(BitConverter.ToDouble(b, 0), QBasicDataType.Double), frame);
                    break;
                }
                case QBasicDataType.String:
                {
                    string cur = ReadTargetValue(stmt.Target, frame).AsString();
                    int len = cur.Length;
                    byte[] b = _fileManager.ReadBinaryBytes(handle, len, recPos);
                    AssignToTarget(stmt.Target, QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(b)), frame);
                    break;
                }
            }
        }

        private void ExecuteBinaryPut(PutFileStmt stmt, ExecutionFrame frame)
        {
            int handle = EvalExpr(stmt.FileHandle, frame).AsInt();
            long? recPos = stmt.RecordPosition != null ? EvalExpr(stmt.RecordPosition, frame).AsLong() : null;
            if (stmt.Target == null) return;

            var dt = ResolveTargetType(stmt.Target, frame);
            var val = ReadTargetValue(stmt.Target, frame);
            byte[] bytes = dt switch
            {
                QBasicDataType.Integer => BitConverter.GetBytes((short)val.AsInt()),
                QBasicDataType.Long => BitConverter.GetBytes((int)val.AsLong()),
                QBasicDataType.Single => BitConverter.GetBytes((float)val.AsDouble()),
                QBasicDataType.Double => BitConverter.GetBytes(val.AsDouble()),
                QBasicDataType.String => QBasicLibrary.StringToFixedBytes(val.AsString(), val.AsString().Length),
                _ => BitConverter.GetBytes((short)val.AsInt())
            };
            _fileManager.WriteBinaryBytes(handle, bytes, recPos);
        }

        private int BindStringToDgroup(string varName, ExecutionFrame frame)
        {
            string key = CanonicalVarKey(varName);
            bool isGlobal = IsGlobalScope(frame, key);
            string bindingKey = isGlobal ? "G:" + key : $"L:{frame.ProcedureName}:{key}";

            ResolveScalarVarType(varName, frame, out int fixedLen);
            string currentVal = GetVariable(varName, frame).AsString();
            int byteLen = Math.Max(fixedLen, currentVal.Length);

            int offset;
            lock (_stateLock)
            {
                if (!_varToDgroupOffset.TryGetValue(bindingKey, out offset))
                {
                    offset = _nextDgroupOffset;
                    _nextDgroupOffset += Math.Max(64, ((byteLen + 16) / 16) * 16);
                    _varToDgroupOffset[bindingKey] = offset;
                }
                _dgroupBindings[offset] = new DgroupStringBinding
                {
                    Offset = offset,
                    VarName = varName,
                    Frame = frame,
                    FixedLength = fixedLen,
                    IsGlobal = isGlobal
                };
            }

            byte[] raw = QBasicLibrary.StringToFixedBytes(currentVal, byteLen);
            for (int i = 0; i < raw.Length; i++)
                _memory.WriteByte(0x5000, offset + i, raw[i], _host);
            if (fixedLen == 0)
                _memory.WriteByte(0x5000, offset + raw.Length, 0, _host);

            return offset;
        }

        private void SyncDgroupBindingFromMemory(int seg, int offset, int writtenLen)
        {
            if ((seg & 0xFFFF) != 0x5000) return;
            DgroupStringBinding binding;
            lock (_stateLock)
            {
                if (!_dgroupBindings.TryGetValue(offset & 0xFFFF, out binding)) return;
            }
            int len = binding.FixedLength > 0 ? binding.FixedLength : Math.Max(1, writtenLen);
            byte[] buf = new byte[len];
            for (int i = 0; i < len; i++)
                buf[i] = _memory.ReadByte(0x5000, offset + i, _host);
            SetVariable(binding.VarName, QBasicValue.FromString(QBasicLibrary.BytesToQBasicString(buf)), binding.Frame, forceGlobal: binding.IsGlobal);
        }

        private string ReadAsciiZFromMemory(int seg, int offset, int maxLen = 256)
        {
            var bytes = new List<byte>();
            for (int i = 0; i < maxLen; i++)
            {
                byte b = _memory.ReadByte(seg, offset + i, _host);
                if (b == 0) break;
                bytes.Add(b);
            }
            return QBasicLibrary.BytesToQBasicString(bytes.ToArray());
        }

        private void ExecuteQbBiCall(string procName, IReadOnlyList<BasExpr> args, ExecutionFrame callerFrame)
        {
            string upper = procName.ToUpperInvariant();

            if (upper == "ABSOLUTE")
            {
                ExecuteCallAbsolute(args, callerFrame);
                return;
            }

            if (args.Count < 3) return;
            int intNum = EvalExpr(args[0], callerFrame).AsInt() & 0xFF;

            if (upper == "INTERRUPT" || upper == "INTERRUPTX")
            {
                bool extended = upper == "INTERRUPTX";
                UdtInstance inUdt = ResolveUdtArg(args[1], callerFrame);
                UdtInstance outUdt = ResolveUdtArg(args[2], callerFrame);
                if (inUdt == null || outUdt == null) return;

                int ax = GetUdtField(inUdt, "AX").AsInt() & 0xFFFF;
                int bx = GetUdtField(inUdt, "BX").AsInt() & 0xFFFF;
                int cx = GetUdtField(inUdt, "CX").AsInt() & 0xFFFF;
                int dx = GetUdtField(inUdt, "DX").AsInt() & 0xFFFF;
                int bp = GetUdtField(inUdt, "BP").AsInt() & 0xFFFF;
                int si = GetUdtField(inUdt, "SI").AsInt() & 0xFFFF;
                int di = GetUdtField(inUdt, "DI").AsInt() & 0xFFFF;
                int flags = GetUdtField(inUdt, "FLAGS").AsInt() & 0xFFFF;
                int ds = extended ? GetUdtField(inUdt, "DS").AsInt() : -1;
                int es = extended ? GetUdtField(inUdt, "ES").AsInt() : -1;

                DispatchSoftwareInterrupt(intNum, ref ax, ref bx, ref cx, ref dx, ref bp, ref si, ref di, ref flags, ref ds, ref es);

                SetUdtField(outUdt, "AX", QBasicValue.FromInt(unchecked((short)ax)));
                SetUdtField(outUdt, "BX", QBasicValue.FromInt(unchecked((short)bx)));
                SetUdtField(outUdt, "CX", QBasicValue.FromInt(unchecked((short)cx)));
                SetUdtField(outUdt, "DX", QBasicValue.FromInt(unchecked((short)dx)));
                SetUdtField(outUdt, "BP", QBasicValue.FromInt(unchecked((short)bp)));
                SetUdtField(outUdt, "SI", QBasicValue.FromInt(unchecked((short)si)));
                SetUdtField(outUdt, "DI", QBasicValue.FromInt(unchecked((short)di)));
                SetUdtField(outUdt, "FLAGS", QBasicValue.FromInt(unchecked((short)flags)));
                if (extended)
                {
                    SetUdtField(outUdt, "DS", QBasicValue.FromInt(unchecked((short)ds)));
                    SetUdtField(outUdt, "ES", QBasicValue.FromInt(unchecked((short)es)));
                }
                return;
            }

            if (upper == "INT86OLD" || upper == "INT86XOLD")
            {
                bool extended = upper == "INT86XOLD";
                string inArrName = ExtractArrayNameFromExpr(args[1]);
                string outArrName = ExtractArrayNameFromExpr(args[2]);
                if (string.IsNullOrEmpty(inArrName) || string.IsNullOrEmpty(outArrName)) return;

                var inArr = GetOrCreateArray(inArrName);
                var outArr = GetOrCreateArray(outArrName);
                int inBase = inArr.LowerBounds.Length > 0 ? inArr.LowerBounds[0] : 0;
                int outBase = outArr.LowerBounds.Length > 0 ? outArr.LowerBounds[0] : 0;

                int ReadSlot(ArrayStorage a, int b, int idx) =>
                    a.Cells.TryGetValue((b + idx).ToString(), out var v) ? v.AsInt() : 0;

                int ax = ReadSlot(inArr, inBase, 0) & 0xFFFF;
                int bx = ReadSlot(inArr, inBase, 1) & 0xFFFF;
                int cx = ReadSlot(inArr, inBase, 2) & 0xFFFF;
                int dx = ReadSlot(inArr, inBase, 3) & 0xFFFF;
                int bp = ReadSlot(inArr, inBase, 4) & 0xFFFF;
                int si = ReadSlot(inArr, inBase, 5) & 0xFFFF;
                int di = ReadSlot(inArr, inBase, 6) & 0xFFFF;
                int flags = ReadSlot(inArr, inBase, 7) & 0xFFFF;
                int ds = extended ? ReadSlot(inArr, inBase, 8) : -1;
                int es = extended ? ReadSlot(inArr, inBase, 9) : -1;

                DispatchSoftwareInterrupt(intNum, ref ax, ref bx, ref cx, ref dx, ref bp, ref si, ref di, ref flags, ref ds, ref es);

                SetArrayElement(outArrName, new[] { outBase + 0 }, QBasicValue.FromInt(unchecked((short)ax)));
                SetArrayElement(outArrName, new[] { outBase + 1 }, QBasicValue.FromInt(unchecked((short)bx)));
                SetArrayElement(outArrName, new[] { outBase + 2 }, QBasicValue.FromInt(unchecked((short)cx)));
                SetArrayElement(outArrName, new[] { outBase + 3 }, QBasicValue.FromInt(unchecked((short)dx)));
                SetArrayElement(outArrName, new[] { outBase + 4 }, QBasicValue.FromInt(unchecked((short)bp)));
                SetArrayElement(outArrName, new[] { outBase + 5 }, QBasicValue.FromInt(unchecked((short)si)));
                SetArrayElement(outArrName, new[] { outBase + 6 }, QBasicValue.FromInt(unchecked((short)di)));
                SetArrayElement(outArrName, new[] { outBase + 7 }, QBasicValue.FromInt(unchecked((short)flags)));
                if (extended)
                {
                    SetArrayElement(outArrName, new[] { outBase + 8 }, QBasicValue.FromInt(unchecked((short)ds)));
                    SetArrayElement(outArrName, new[] { outBase + 9 }, QBasicValue.FromInt(unchecked((short)es)));
                }
            }
        }

        private UdtInstance ResolveUdtArg(BasExpr expr, ExecutionFrame frame)
        {
            if (expr is VariableExpr ve && TryGetUdtVariable(ve.Name, frame, out var udt))
                return udt;
            if (expr is CallOrArrayExpr ae && TryGetUdtArrayElement(ae.Name, ae.Arguments.Select(a => EvalExpr(a, frame).AsInt()).ToArray(), out var elem))
                return elem;
            return null;
        }

        private void DispatchSoftwareInterrupt(
            int intNum,
            ref int ax, ref int bx, ref int cx, ref int dx,
            ref int bp, ref int si, ref int di, ref int flags,
            ref int ds, ref int es)
        {
            int effectiveDs = (ds == -1 || (ds & 0xFFFF) == 0xFFFF) ? 0x5000 : (ds & 0xFFFF);
            int effectiveEs = (es == -1 || (es & 0xFFFF) == 0xFFFF) ? 0x5000 : (es & 0xFFFF);

            switch (intNum)
            {
                case 0x21: // MS-DOS System Services
                    ExecuteInt21h(ref ax, ref bx, ref cx, ref dx, ref si, ref flags, effectiveDs, effectiveEs, ref es);
                    break;

                case 0x33: // Microsoft Mouse Driver
                    ExecuteInt33h(ref ax, ref bx, ref cx, ref dx);
                    break;

                case 0x10: // IBM PC Video BIOS
                {
                    int ah = (ax >> 8) & 0xFF;
                    if (ah == 0x00)
                    {
                        int biosMode = ax & 0xFF;
                        int qbMode = biosMode switch { 0x13 => 13, 0x12 => 12, 0x11 => 11, 0x10 => 9, 0x0E => 8, 0x0D => 7, 0x06 => 2, 0x04 => 1, _ => 0 };
                        _host.Screen.SetScreenMode(qbMode);
                    }
                    else if (ah == 0x0F)
                    {
                        ax = ((_host.Screen.Columns & 0xFF) << 8) | PcMemoryMap.MapQBasicScreenToBiosMode(_host.Screen.ScreenModeNumber);
                        bx = (_host.Screen.VisualPage & 0xFF) << 8;
                    }
                    break;
                }

                case 0x16: // IBM PC Keyboard BIOS
                {
                    int ah = (ax >> 8) & 0xFF;
                    if (ah == 0x01)
                    {
                        if (_host.HasPendingKey()) flags &= ~0x0040; // Clear ZF (key available)
                        else flags |= 0x0040; // Set ZF (no key)
                    }
                    else if (ah == 0x02)
                    {
                        ax = (ax & 0xFF00) | _memory.ReadByte(0x0040, 0x0017, _host);
                    }
                    break;
                }

                case 0x67: // LIM EMS 4.0
                    _memory.Ems.Int67(ref ax, ref bx, ref dx);
                    break;

                case 0x80: // SBMIDI Resident MIDI Driver
                {
                    int fn = bx & 0xFFFF;
                    if (fn == 4)
                    {
                        _memory.Audio.MidiStop();
                        _memory.Audio.MidiSetSong(dx, ax);
                    }
                    else if (fn == 5)
                    {
                        string midiSrc = ResolveSegmentOffsetSource(_memory.Audio.MidiSongSegment, _memory.Audio.MidiSongOffset);
                        _memory.Audio.MidiPlay(MemRead8, midiSrc);
                    }
                    break;
                }
            }
        }

        private void ExecuteInt21h(
            ref int ax, ref int bx, ref int cx, ref int dx, ref int si, ref int flags,
            int effectiveDs, int effectiveEs, ref int outEs)
        {
            int ah = (ax >> 8) & 0xFF;
            int al = ax & 0xFF;

            if (TryExecuteInt21hFileIo(ah, al, ref ax, ref bx, ref cx, ref dx, ref flags, effectiveDs))
                return;

            switch (ah)
            {
                case 0x19: // Get Current Default Drive (AL = 0=A:, 1=B:, 2=C:, ...)
                    ax = (ax & 0xFF00) | Math.Clamp(_host.FileSystem.CurrentDrive - 'A', 0, 25);
                    flags &= ~1;
                    break;

                case 0x1A: // Set Disk Transfer Area (DTA) address to DS:DX
                    _dosDtaSeg = effectiveDs;
                    _dosDtaOff = dx & 0xFFFF;
                    flags &= ~1;
                    break;

                case 0x25: // Set Interrupt Vector (AL = intNum, DS:DX = handler)
                    _memory.SetInterruptVector((byte)al, effectiveDs, dx & 0xFFFF);
                    flags &= ~1;
                    break;

                case 0x30: // Get MS-DOS Version (5.0)
                    ax = 0x0005;
                    bx = 0;
                    cx = 0;
                    flags &= ~1;
                    break;

                case 0x35: // Get Interrupt Vector (AL = intNum -> ES:BX)
                {
                    var (seg, off) = _memory.GetInterruptVector((byte)al);
                    outEs = seg;
                    bx = off;
                    flags &= ~1;
                    break;
                }

                case 0x47: // Get Current Directory (DL = drive 0=default/1=A:/3=C:, DS:SI = 64-byte ASCIIZ buffer)
                {
                    int dl = dx & 0xFF;
                    char reqDrive = dl == 0 ? _host.FileSystem.CurrentDrive : (char)('A' + dl - 1);
                    string dir = reqDrive == _host.FileSystem.CurrentDrive
                        ? _host.FileSystem.CurrentDirectory.Trim('\\')
                        : string.Empty;
                    byte[] dirBytes = QBasicLibrary.StringToFixedBytes(dir, Math.Min(63, dir.Length));
                    for (int i = 0; i < dirBytes.Length; i++)
                        _memory.WriteByte(effectiveDs, (si & 0xFFFF) + i, dirBytes[i], _host);
                    _memory.WriteByte(effectiveDs, (si & 0xFFFF) + dirBytes.Length, 0, _host);
                    SyncDgroupBindingFromMemory(effectiveDs, si & 0xFFFF, dirBytes.Length + 1);
                    flags &= ~1;
                    break;
                }

                case 0x48: // Allocate Memory (BX = paragraphs -> AX = segment)
                    if (_memory.AllocateDosParagraphs(bx & 0xFFFF, out int newSeg))
                    {
                        ax = newSeg;
                        flags &= ~1;
                    }
                    else
                    {
                        ax = 0x0008; // Insufficient memory
                        flags |= 1;
                    }
                    break;

                case 0x49: // Free Allocated Memory Block (ES = segment)
                    _memory.FreeDosSegment(effectiveEs);
                    flags &= ~1;
                    break;

                case 0x4E: // Find First Matching File (CX = attributes, DS:DX = ASCIIZ path mask)
                {
                    string mask = ReadAsciiZFromMemory(effectiveDs, dx & 0xFFFF);
                    _dosFindResults = _host.FileSystem.EnumerateDosEntries(mask, cx & 0xFFFF);
                    _dosFindIndex = 0;
                    if (_dosFindIndex < _dosFindResults.Count)
                    {
                        WriteDosDtaEntry(_dosFindResults[_dosFindIndex++]);
                        ax = 0;
                        flags &= ~1;
                    }
                    else
                    {
                        ax = 18; // No more files
                        flags |= 1;
                    }
                    break;
                }

                case 0x4F: // Find Next Matching File
                {
                    if (_dosFindIndex < _dosFindResults.Count)
                    {
                        WriteDosDtaEntry(_dosFindResults[_dosFindIndex++]);
                        ax = 0;
                        flags &= ~1;
                    }
                    else
                    {
                        ax = 18; // No more files
                        flags |= 1;
                    }
                    break;
                }
            }
        }

        private void WriteDosDtaEntry(VirtualFileSystem.DosFindEntry entry)
        {
            // Authentic 43-byte MS-DOS FindFirst/FindNext DTA layout (0-based offsets):
            //  +21 (1-based 22): file attribute byte (0x10=DIR, 0x20=ARCHIVE)
            //  +26..29 (1-based 27..30): 32-bit LE file size
            //  +30..42 (1-based 31..43): null-terminated uppercase filename (up to 12 chars + NUL)
            byte[] dta = new byte[44];
            dta[21] = entry.Attributes;
            byte[] sz = BitConverter.GetBytes(entry.SizeBytes);
            Array.Copy(sz, 0, dta, 26, 4);
            string name = entry.Name.Length > 12 ? entry.Name.Substring(0, 12) : entry.Name;
            byte[] nameBytes = QBasicLibrary.StringToFixedBytes(name, name.Length);
            Array.Copy(nameBytes, 0, dta, 30, nameBytes.Length);
            dta[30 + nameBytes.Length] = 0;

            for (int i = 0; i < dta.Length; i++)
                _memory.WriteByte(_dosDtaSeg, _dosDtaOff + i, dta[i], _host);

            SyncDgroupBindingFromMemory(_dosDtaSeg, _dosDtaOff, dta.Length);
        }

        private void ExecuteInt33h(ref int ax, ref int bx, ref int cx, ref int dx)
        {
            switch (ax & 0xFFFF)
            {
                case 0x0000: // Reset mouse driver & detect presence
                    if (_mouse.IsInstalled)
                    {
                        _mouse.Reset(_host.Screen.PixelWidth, _host.Screen.PixelHeight);
                        ax = 0xFFFF; // -1 (True): installed
                        bx = 2;      // 2-button Microsoft mouse
                    }
                    else
                    {
                        ax = 0;
                        bx = 0;
                    }
                    break;

                case 0x0001: // Show cursor
                    _mouse.Visible = true;
                    break;

                case 0x0002: // Hide cursor
                    _mouse.Visible = false;
                    break;

                case 0x0003: // Get mouse position & button status (BX=buttons, CX=X, DX=Y)
                {
                    var (mx, my, btns) = _mouse.GetStatus();
                    bx = btns;
                    cx = mx;
                    dx = my;
                    break;
                }

                case 0x0004: // Set mouse position (CX=X, DX=Y)
                    _mouse.SetVirtualPosition(cx, dx);
                    break;

                case 0x0007: // Set horizontal min/max bounds (CX=min, DX=max)
                    _mouse.SetBoundsX(cx, dx);
                    break;

                case 0x0008: // Set vertical min/max bounds (CX=min, DX=max)
                    _mouse.SetBoundsY(cx, dx);
                    break;

                case 0x000B: // Read mouse motion counters (CX=dx, DX=dy)
                {
                    var (mdx, mdy) = _mouse.ReadMotionCounters();
                    cx = unchecked((short)mdx) & 0xFFFF;
                    dx = unchecked((short)mdy) & 0xFFFF;
                    break;
                }
            }
        }

        #endregion

        private ArrayStorage AllocateArray(string name, int[] lowers, int[] uppers, QBasicDataType elementType, string udtTypeName, int fixedStringLength = 0)
        {
            lock (_stateLock)
            {
                int seg = _arrays.TryGetValue(name, out var prev) ? prev.SegmentId : _nextSegmentId++;
                var arr = new ArrayStorage
                {
                    Name = name,
                    SegmentId = seg,
                    LowerBounds = lowers,
                    UpperBounds = uppers,
                    ElementType = elementType,
                    UdtTypeName = udtTypeName,
                    FixedStringLength = fixedStringLength
                };
                _arrays[name] = arr;
                _segmentToArray[seg] = name;
                return arr;
            }
        }

        private ArrayStorage GetOrCreateArray(string name)
        {
            lock (_stateLock)
            {
                if (_arrays.TryGetValue(name, out var existing)) return existing;
                return AllocateArray(name, new[] { _program.OptionBase }, new[] { 100 }, _program.ResolveDefaultType(name), null);
            }
        }

        private static string IndexKey(int index) =>
            (uint)index < (uint)SmallIndexKeys.Length ? SmallIndexKeys[index] : index.ToString();

        private QBasicValue GetArrayElement1D(string name, int index)
        {
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, new[] { _program.OptionBase }, new[] { Math.Max(10, index) }, _program.ResolveDefaultType(name), null);
                }
                if (arr.CellsDirty)
                {
                    if (arr.TryReadNumericFromBuffer(index, out var bufVal)) return bufVal;
                    arr.SyncBufferToCellsIfDirty();
                }
                string key = IndexKey(index);
                if (arr.Cells.TryGetValue(key, out var val)) return val;
                return arr.ElementType == QBasicDataType.String
                    ? QBasicValue.FromString(arr.FixedStringLength > 0 ? new string(' ', arr.FixedStringLength) : "")
                    : QBasicValue.FromNumber(0, arr.ElementType);
            }
        }

        private void SetArrayElement1D(string name, int index, QBasicValue value)
        {
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, new[] { _program.OptionBase }, new[] { Math.Max(10, index) }, _program.ResolveDefaultType(name), null);
                }
                if (arr.CellsDirty) arr.SyncBufferToCellsIfDirty();
                string key = IndexKey(index);
                arr.Cells[key] = value.CoerceTo(arr.ElementType);
                arr.BinaryBufferDirty = true;
            }
        }

        private QBasicValue GetArrayElement(string name, int[] indices)
        {
            if (indices.Length == 1) return GetArrayElement1D(name, indices[0]);
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, indices.Select(_ => _program.OptionBase).ToArray(), indices.Select(i => Math.Max(10, i)).ToArray(), _program.ResolveDefaultType(name), null);
                }
                if (arr.CellsDirty) arr.SyncBufferToCellsIfDirty();
                string key = string.Join(",", indices);
                if (arr.Cells.TryGetValue(key, out var val)) return val;
                return arr.ElementType == QBasicDataType.String ? QBasicValue.FromString(arr.FixedStringLength > 0 ? new string(' ', arr.FixedStringLength) : "") : QBasicValue.FromNumber(0, arr.ElementType);
            }
        }

        private void SetArrayElement(string name, int[] indices, QBasicValue value)
        {
            if (indices.Length == 1) { SetArrayElement1D(name, indices[0], value); return; }
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, indices.Select(_ => _program.OptionBase).ToArray(), indices.Select(i => Math.Max(10, i)).ToArray(), _program.ResolveDefaultType(name), null);
                }
                if (arr.CellsDirty) arr.SyncBufferToCellsIfDirty();
                string key = string.Join(",", indices);
                arr.Cells[key] = value.CoerceTo(arr.ElementType);
                arr.BinaryBufferDirty = true;
            }
        }

        private QBasicDataType ParseExplicitType(string explicitType, string varName, ExecutionFrame frame = null)
        {
            if (string.IsNullOrWhiteSpace(explicitType)) return _program.ResolveDefaultType(varName, frame?.DefaultLetterTypes);
            return explicitType.ToUpperInvariant() switch
            {
                "STRING" => QBasicDataType.String,
                "INTEGER" => QBasicDataType.Integer,
                "LONG" => QBasicDataType.Long,
                "DOUBLE" => QBasicDataType.Double,
                "SINGLE" => QBasicDataType.Single,
                _ => _program.ResolveDefaultType(varName, frame?.DefaultLetterTypes)
            };
        }

        #endregion

        private int MapBasToCSharpLine(int basLine)
        {
            if (_basToCSharpLineMap != null && _basToCSharpLineMap.TryGetValue(basLine, out var csLines) && csLines.Count > 0)
                return csLines[0];
            return 0;
        }

        public MachineTelemetrySnapshot CaptureTelemetry()
        {
            var vars = new List<VariableInspectItem>();
            var stack = new List<CallFrameInfo>();
            int dataBytes = 0;
            int offset = 0x1000;
            string activeProc = "MAIN";

            lock (_stateLock)
            {
                foreach (var kv in _globalVars.OrderBy(k => k.Key))
                {
                    int sz = kv.Value.EstimatedByteSize();
                    dataBytes += sz;
                    vars.Add(new VariableInspectItem
                    {
                        Name = kv.Key,
                        BasicType = QBasicValue.TypeDisplayName(kv.Value.DataType),
                        Scope = "SHARED / MAIN",
                        ValueDisplay = kv.Value.FormatForInspector(),
                        EstimatedBytes = sz,
                        VirtualOffset = $"DS:{offset:X4}h"
                    });
                    offset += sz;
                }

                foreach (var kv in _globalUdts.OrderBy(k => k.Key))
                {
                    int sz = kv.Value.Fields.Values.Sum(v => v.EstimatedByteSize());
                    dataBytes += sz;
                    string preview = string.Join(", ", kv.Value.Fields.Take(4).Select(f => $"{f.Key}={f.Value.FormatForInspector()}"));
                    vars.Add(new VariableInspectItem
                    {
                        Name = kv.Key,
                        BasicType = $"TYPE {kv.Value.TypeName}",
                        Scope = "UDT / MAIN",
                        ValueDisplay = $"{{ {preview} }}",
                        EstimatedBytes = sz,
                        VirtualOffset = $"DS:{offset:X4}h"
                    });
                    offset += sz;
                }

                if (_callStack.Count > 0)
                {
                    var top = _callStack.Peek();
                    activeProc = top.ProcedureName;
                    if (!top.IsMain)
                    {
                        foreach (var kv in top.Locals.OrderBy(k => k.Key))
                        {
                            int sz = kv.Value.EstimatedByteSize();
                            dataBytes += sz;
                            vars.Add(new VariableInspectItem
                            {
                                Name = kv.Key,
                                BasicType = QBasicValue.TypeDisplayName(kv.Value.DataType),
                                Scope = $"LOCAL ({top.ProcedureName})",
                                ValueDisplay = kv.Value.FormatForInspector(),
                                EstimatedBytes = sz,
                                VirtualOffset = $"SS:{offset:X4}h"
                            });
                            offset += sz;
                        }
                    }

                    foreach (var fr in _callStack)
                    {
                        stack.Add(new CallFrameInfo
                        {
                            ProcedureName = fr.ProcedureName,
                            Kind = fr.Kind,
                            CurrentBasLine = fr.CurrentBasLine,
                            ReturnBasLine = fr.ReturnBasLine
                        });
                    }
                }

                foreach (var arr in _arrays.Values)
                {
                    int elemCount = 1;
                    for (int i = 0; i < arr.UpperBounds.Length; i++)
                    {
                        int lb = i < arr.LowerBounds.Length ? arr.LowerBounds[i] : 0;
                        elemCount *= Math.Max(1, arr.UpperBounds[i] - lb + 1);
                    }
                    int sz = arr.BinaryBuffer?.Length ?? (elemCount * 4);
                    dataBytes += sz;
                    string typeLabel = !string.IsNullOrEmpty(arr.UdtTypeName)
                        ? $"ARRAY<TYPE {arr.UdtTypeName}>"
                        : (arr.BinaryBuffer != null ? $"SPRITE BUFFER ({arr.BinaryBuffer.Length} B)" : $"ARRAY<{QBasicValue.TypeDisplayName(arr.ElementType)}>");
                    vars.Add(new VariableInspectItem
                    {
                        Name = $"{arr.Name}({string.Join(",", arr.UpperBounds)})",
                        BasicType = typeLabel,
                        Scope = "HEAP",
                        ValueDisplay = arr.BinaryBuffer != null
                            ? $"BSAVE/GET {arr.BinaryBuffer.Length:N0} B (seg {arr.SegmentId:X4}h)"
                            : $"{Math.Max(arr.Cells.Count, arr.UdtCells.Count)} assigned / {elemCount} slots",
                        EstimatedBytes = sz,
                        VirtualOffset = $"{arr.SegmentId:X4}:0000h"
                    });
                }
            }

            int programCodeBytes = Math.Max(1024, Encoding.UTF8.GetByteCount(_program.SourceText ?? string.Empty));
            int stackBytes = Math.Max(2048, stack.Count * 128 + 2048);
            int biosDosBytes = 65536;
            int qbRuntimeBytes = 147456;
            int usedConventional = Math.Min(655360, biosDosBytes + qbRuntimeBytes + programCodeBytes + dataBytes + stackBytes);

            var monitor = _host.Config.ActiveMonitor;
            var modeSpec = _host.Screen.ModeSpec;
            int bytesPerPage = _host.Screen.CalculateBytesPerPage();
            int vramUsed = _host.Screen.CalculateVideoMemoryBytes();
            int vramCap = monitor.VideoRamKb * 1024;
            string effectiveSegment = modeSpec.IsGraphics ? modeSpec.SegmentAddress : monitor.SegmentAddress;
            bool adapterCompatible = monitor.SupportedScreenModes.Contains(_host.Screen.ScreenModeNumber);
            int gfxCount = _host.Screen.GraphicsOperationsCount;

            var segments = new List<MemorySegmentInfo>
            {
                new MemorySegmentInfo { Name = "BIOS & MS-DOS Kernel", AddressRange = "0000:0000 - 0FFF:FFFF", SizeBytes = biosDosBytes, UsedBytes = biosDosBytes, Category = "System", Detail = "Interrupt Vector Table, BIOS Data Area, DOS 5.0 kernel & buffers" },
                new MemorySegmentInfo { Name = "QBasic 1.1 Runtime", AddressRange = "1000:0000 - 33FF:FFFF", SizeBytes = qbRuntimeBytes, UsedBytes = qbRuntimeBytes, Category = "Runtime", Detail = "Tokenized p-code runtime, floating-point emulator, I/O drivers" },
                new MemorySegmentInfo { Name = "Program Code Segment", AddressRange = "3400:0000 - 4FFF:FFFF", SizeBytes = programCodeBytes, UsedBytes = programCodeBytes, Category = "Code", Detail = $"{_program.Name} ({_program.SourceLines.Length} lines, {_program.Procedures.Count} SUB/FUNCTIONs)" },
                new MemorySegmentInfo { Name = "DGROUP (Vars & Stack)", AddressRange = "5000:0000 - 5FFF:FFFF", SizeBytes = 65536, UsedBytes = Math.Min(65536, dataBytes + stackBytes), Category = "Data", Detail = $"{vars.Count} live variables/arrays ({dataBytes:N0} B) + stack ({stackBytes:N0} B)" },
                new MemorySegmentInfo { Name = "Free Conventional RAM", AddressRange = "6000:0000 - 9FFF:FFFF", SizeBytes = Math.Max(0, 655360 - usedConventional), UsedBytes = 0, Category = "Free", Detail = "Available for dynamic strings, arrays, sprites, and SHELL buffers" },
                new MemorySegmentInfo { Name = $"Video RAM ({monitor.Adapter})", AddressRange = $"{effectiveSegment} - BFFF:FFFF", SizeBytes = vramCap, UsedBytes = Math.Min(vramCap, vramUsed), Category = "Video", Detail = $"SCREEN {_host.Screen.ScreenModeNumber} ({modeSpec.PixelWidth}x{modeSpec.PixelHeight}, {modeSpec.BitDepthBpp} bpp, {_host.Screen.TotalPages} pg), {vramUsed:N0} / {vramCap:N0} B" },
                new MemorySegmentInfo { Name = "System & Video ROM BIOS", AddressRange = "C000:0000 - FFFF:FFFF", SizeBytes = 262144, UsedBytes = 262144, Category = "Rom", Detail = "Adapter ROM, VGA character generator font, IBM System BIOS" }
            };

            var allFiles = _host.FileSystem.GetAllFiles();
            double elapsedSec = Math.Max(0.001, _stopwatch.Elapsed.TotalSeconds);

            return new MachineTelemetrySnapshot
            {
                Status = _status,
                ErrorMessage = _errorMessage,
                ProgramName = _program.Name,
                CurrentBasLine = _currentBasLine,
                CurrentCSharpLine = CurrentCSharpLine,
                CurrentStatementPreview = _currentStatementPreview,
                ActiveProcedure = activeProc,
                InstructionsExecuted = _instructionsExecuted,
                MeasuredStatementsPerSec = _status == ExecutionStatus.Running ? Math.Round(_instructionsExecuted / elapsedSec, 1) : 0,
                ElapsedRuntime = _stopwatch.Elapsed,
                TotalConventionalBytes = 655360,
                UsedConventionalBytes = usedConventional,
                ProgramCodeBytes = programCodeBytes,
                VariableDataBytes = dataBytes,
                StackBytes = stackBytes,
                MemorySegments = segments,
                ScreenMode = _host.Screen.ScreenModeNumber,
                IsGraphicsMode = modeSpec.IsGraphics,
                ScreenModeLabel = modeSpec.ModeLabel,
                PixelWidth = modeSpec.PixelWidth,
                PixelHeight = modeSpec.PixelHeight,
                CharCellSize = modeSpec.CharCellSize,
                BitDepthBpp = modeSpec.BitDepthBpp,
                SimultaneousColors = modeSpec.SimultaneousColors,
                PaletteColors = modeSpec.PaletteColors,
                TotalVideoPages = _host.Screen.TotalPages,
                BytesPerVideoPage = bytesPerPage,
                VideoMemoryLayout = modeSpec.MemoryLayout,
                RequiredAdapter = modeSpec.RequiredAdapter,
                IsAdapterCompatible = adapterCompatible,
                GraphicsPrimitivesCount = gfxCount,
                VideoAdapterName = monitor.Name,
                VideoSegmentAddress = effectiveSegment,
                VideoRamCapacityBytes = vramCap,
                VideoRamUsedBytes = vramUsed,
                TextColumns = _host.Screen.Columns,
                TextRows = _host.Screen.Rows,
                CursorRow = _host.Screen.CursorRow,
                CursorCol = _host.Screen.CursorCol,
                CursorVisible = _host.Screen.CursorVisible,
                ActivePage = _host.Screen.ActivePage,
                VisualPage = _host.Screen.VisualPage,
                PageCopyCount = _host.Screen.PageCopyCount,
                PageSwitchCount = _host.Screen.PageSwitchCount,
                LastPcopySummary = _host.Screen.LastPcopySummary,
                PopulatedVideoPages = _host.Screen.SnapshotPopulatedPages(),
                ForegroundColor = _host.Screen.CurrentForeground,
                BackgroundColor = _host.Screen.CurrentBackground,
                BlinkEnabled = _host.Screen.CurrentBlink,
                NonBlankCells = _host.Screen.CountNonBlankCells(),
                BlinkingCells = _host.Screen.CountBlinkingCells(),
                ViewPrintTop = _host.Screen.ViewPrintTop,
                ViewPrintBottom = _host.Screen.ViewPrintBottom,
                Variables = vars,
                CallStack = stack,
                ActiveDrive = _host.FileSystem.CurrentDrive,
                ActiveDirectory = _host.FileSystem.CurrentDirectory,
                LoadedFileCount = allFiles.Count,
                LoadedFilesTotalBytes = allFiles.Sum(f => (long)f.Content.Length),
                OpenFileHandles = _host.FileSystem.GetOpenHandles(),
                LastSpeakerTone = _host.Speaker.LastTone
            };
        }

        private string ResolvePhysicalAudioSource(int physical)
        {
            if (physical <= 0) return null;
            lock (_stateLock)
            {
                if (VirtualEms.IsFrameAddress(physical))
                {
                    int frameOff = physical - 0xD0000;
                    var (emsH, emsLp) = _memory.Ems.GetMappedPage(Math.Max(0, frameOff >> 14));
                    if (emsH >= 0 && emsLp >= 0)
                    {
                        if (_emsPageSourceLabels.TryGetValue((emsH, emsLp), out var lbl))
                            return lbl;
                        if (_trackedImages.TryGetValue($"EMS:H{emsH}:P{emsLp}", out var e) && !string.IsNullOrEmpty(e.FileName))
                            return e.FileName;
                        // Check if this page falls inside a multi-page (e.g. 64 KB) EMS block
                        for (int delta = 1; delta <= 3 && emsLp - delta >= 0; delta++)
                        {
                            if (_emsPageSourceLabels.TryGetValue((emsH, emsLp - delta), out var pLbl))
                                return $"{pLbl} (Pg {emsLp})";
                            if (_trackedImages.TryGetValue($"EMS:H{emsH}:P{emsLp - delta}", out var pe) && !string.IsNullOrEmpty(pe.FileName))
                                return pe.FileName;
                        }
                    }
                }

                // Match exact segment:offset recorded by INT 21h AH=3Fh reads
                foreach (var kv in _memRangeSources)
                {
                    int basePhys = PcMemoryMap.ToPhysicalAddress(kv.Key.Seg, kv.Key.Off);
                    if (basePhys == physical)
                        return kv.Value;
                }
            }
            return null;
        }

        private string ResolveSegmentOffsetSource(int seg, int off)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            if (s == 0 && o == 0) return null;
            lock (_stateLock)
            {
                if (_memRangeSources.TryGetValue((s, o), out var exact))
                    return exact;
            }
            return ResolvePhysicalAudioSource(PcMemoryMap.ToPhysicalAddress(s, o));
        }

        private void RecordSlicedSpriteIfValid(int xPos, int yPos, int srcSeg, int srcOff, int dstSeg, int dstOff)
        {
            if (xPos < 0 || xPos > 319 || yPos < 0 || yPos > 199) return;
            srcSeg &= 0xFFFF;
            srcOff &= 0xFFFF;
            dstSeg &= 0xFFFF;
            dstOff &= 0xFFFF;

            lock (_stateLock)
            {
                if (!_segmentToArray.TryGetValue(dstSeg, out var dstArrName)) return;

                // Resolve the source image buffer (EMS frame, array page, or conventional seg:off)
                TrackedImageEntry srcEntry = null;
                string srcKey = $"{srcSeg:X4}:{srcOff:X4}";
                int srcPhys = PcMemoryMap.ToPhysicalAddress(srcSeg, srcOff);

                if (VirtualEms.IsFrameAddress(srcPhys))
                {
                    var (emsH, emsLp) = _memory.Ems.GetMappedPage(Math.Max(0, srcOff >> 14));
                    if (emsH >= 0 && emsLp >= 0)
                    {
                        srcKey = $"EMS_H{emsH}_P{emsLp}";
                        if (!_trackedImages.TryGetValue($"EMS:H{emsH}:P{emsLp}", out srcEntry))
                        {
                            for (int delta = 1; delta <= 3 && emsLp - delta >= 0; delta++)
                            {
                                if (_trackedImages.TryGetValue($"EMS:H{emsH}:P{emsLp - delta}", out srcEntry))
                                {
                                    srcKey = $"EMS_H{emsH}_P{emsLp - delta}";
                                    break;
                                }
                            }
                        }
                    }
                }
                else if (_segmentToArray.TryGetValue(srcSeg, out var srcArrName))
                {
                    srcKey = $"BUF_{srcArrName.ToUpperInvariant()}";
                    _trackedImages.TryGetValue($"BUF:{srcArrName.ToUpperInvariant()}", out srcEntry);
                }
                else
                {
                    srcEntry = _trackedImages.Values.FirstOrDefault(e =>
                        !string.Equals(e.Method, "SLICE", StringComparison.OrdinalIgnoreCase) &&
                        (e.Segment & 0xFFFF) == srcSeg && (e.Offset & 0xFFFF) == srcOff);
                }

                if (srcEntry == null) return;

                int w = 16;
                int h = 16;
                byte[] spriteBytes = null;

                // Prefer destination buffer if the CALL ABSOLUTE routine wrote a valid QBasic sprite header
                if (_arrays.TryGetValue(dstArrName, out var dstArr) && dstArr.BinaryBuffer != null && dstArr.BinaryBuffer.Length >= 4 + dstOff)
                {
                    int b0 = dstArr.BinaryBuffer[dstOff];
                    int b1 = dstArr.BinaryBuffer[dstOff + 1];
                    int b2 = dstArr.BinaryBuffer[dstOff + 2];
                    int b3 = dstArr.BinaryBuffer[dstOff + 3];
                    int candBitsW = b0 | (b1 << 8);
                    int candH = b2 | (b3 << 8);
                    if (candBitsW >= 32 && candBitsW <= 512 && candBitsW % 8 == 0 && candH >= 4 && candH <= 64)
                    {
                        int candW = candBitsW / 8;
                        int total = 4 + candW * candH;
                        if (dstOff + total <= dstArr.BinaryBuffer.Length)
                        {
                            w = candW;
                            h = candH;
                            spriteBytes = new byte[total];
                            System.Buffer.BlockCopy(dstArr.BinaryBuffer, dstOff, spriteBytes, 0, total);
                        }
                    }
                }

                // Fallback: extract a 16x16 raw 8bpp tile directly from the 320x200 source image
                if (spriteBytes == null && xPos + 16 <= 320 && yPos + 16 <= 200)
                {
                    byte[] sheet = null;
                    int sheetBase = 0;
                    if (srcEntry.EmsHandle >= 0 && srcEntry.EmsStartPage >= 0)
                    {
                        byte[] live = new byte[64000];
                        if (_memory.Ems.TryReadLogicalBlock(srcEntry.EmsHandle, srcEntry.EmsStartPage, live, 64000))
                            sheet = live;
                    }
                    else if (!string.IsNullOrEmpty(srcEntry.ArrayRefName) && _arrays.TryGetValue(srcEntry.ArrayRefName, out var sArr) && sArr.BinaryBuffer != null && sArr.BinaryBuffer.Length >= 64000)
                    {
                        sheet = sArr.BinaryBuffer;
                    }
                    else if (srcEntry.RawBytes != null)
                    {
                        sheet = srcEntry.RawBytes;
                        if (srcEntry.HasBsaveHeader && sheet.Length >= 64007)
                            sheetBase = 7;
                    }

                    if (sheet != null && sheet.Length - sheetBase >= 64000)
                    {
                        w = 16;
                        h = 16;
                        spriteBytes = new byte[4 + w * h];
                        spriteBytes[0] = (byte)((w * 8) & 0xFF);
                        spriteBytes[1] = (byte)(((w * 8) >> 8) & 0xFF);
                        spriteBytes[2] = (byte)(h & 0xFF);
                        spriteBytes[3] = (byte)((h >> 8) & 0xFF);
                        for (int row = 0; row < h; row++)
                        {
                            int srcIdx = sheetBase + (yPos + row) * 320 + xPos;
                            System.Buffer.BlockCopy(sheet, srcIdx, spriteBytes, 4 + row * w, w);
                        }
                    }
                }

                if (spriteBytes == null) return;

                // Skip completely blank / transparent tiles
                bool anyNonZero = false;
                for (int i = 4; i < spriteBytes.Length; i++)
                {
                    if (spriteBytes[i] != 0)
                    {
                        anyNonZero = true;
                        break;
                    }
                }
                if (!anyNonZero) return;

                string id = $"SLICE:{srcKey}:{xPos},{yPos}:{w}x{h}";
                if (!_trackedImages.TryGetValue(id, out var entry))
                {
                    if (!CanAddTrackedImageUnsafe(isSlice: true, spriteBytes.Length)) return;
                    entry = new TrackedImageEntry { Id = id };
                    _trackedImages[id] = entry;
                }

                string srcLabel = !string.IsNullOrEmpty(srcEntry.FileName)
                    ? srcEntry.FileName
                    : (!string.IsNullOrEmpty(srcEntry.VariableName) ? srcEntry.VariableName : srcKey);
                string region = $"{w}×{h} @ ({xPos}, {yPos})";

                if (entry.RawBytes == null || entry.RawBytes.Length != spriteBytes.Length)
                    entry.RawBytes = new byte[spriteBytes.Length];
                System.Buffer.BlockCopy(spriteBytes, 0, entry.RawBytes, 0, spriteBytes.Length);

                entry.Method = "SLICE";
                entry.VariableName = $"{dstArrName} ({xPos},{yPos})";
                entry.FileName = null;
                entry.Segment = srcSeg;
                entry.Offset = srcOff;
                entry.ByteLength = spriteBytes.Length;
                entry.HasBsaveHeader = false;
                entry.SourceBasLine = _currentBasLine;
                entry.ScreenModeAtCapture = 13;
                entry.BitDepthAtCapture = 8;
                entry.FourPlaneAtCapture = false;
                entry.SourceImageRef = srcLabel;
                entry.SourceRegion = region;
                entry.SliceX = xPos;
                entry.SliceY = yPos;
                entry.HitCount++;
                entry.Version++;
            }
        }

        private bool CanAddTrackedImageUnsafe(bool isSlice, int newByteLength)
        {
            int count = 0;
            long totalBytes = 0;
            foreach (var existing in _trackedImages.Values)
            {
                bool existingIsSlice = string.Equals(existing.Method, "SLICE", StringComparison.OrdinalIgnoreCase);
                if (existingIsSlice == isSlice) count++;
                totalBytes += existing.RawBytes?.Length ?? 0;
            }
            int limit = isSlice ? MaxTrackedSliceImages : MaxTrackedNonSliceImages;
            if (count >= limit) return false;
            int clampedNew = Math.Min(Math.Max(0, newByteLength), 65543);
            return totalBytes + clampedNew <= MaxTrackedRawBytes;
        }

        private void RecordTrackedImage(string id, string method, string variableName, string fileName, int segment, int offset, byte[] rawBytes, bool hasBsaveHeader, int basLine, int emsHandle = -1, int emsStartPage = -1)
        {
            if (rawBytes == null || rawBytes.Length == 0) return;
            lock (_stateLock)
            {
                RecordTrackedImageUnsafe(id, method, variableName, fileName, segment, offset, rawBytes, hasBsaveHeader, basLine, emsHandle, emsStartPage);
            }
        }

        private void RecordTrackedImageUnsafe(string id, string method, string variableName, string fileName, int segment, int offset, byte[] rawBytes, bool hasBsaveHeader, int basLine, int emsHandle = -1, int emsStartPage = -1)
        {
            if (rawBytes == null || rawBytes.Length == 0) return;
            if (!_trackedImages.TryGetValue(id, out var entry))
            {
                if (!CanAddTrackedImageUnsafe(isSlice: false, rawBytes.Length)) return;
                entry = new TrackedImageEntry { Id = id };
                _trackedImages[id] = entry;
            }

            // Copy up to 65,543 bytes (full VGA Mode 13h 64 KB page + 7-byte BSAVE header)
            // so subsequent in-place mutations don't tear the snapshot during rendering.
            int copyLen = Math.Min(rawBytes.Length, 65543);
            if (entry.RawBytes == null || entry.RawBytes.Length != copyLen)
                entry.RawBytes = new byte[copyLen];
            System.Buffer.BlockCopy(rawBytes, 0, entry.RawBytes, 0, copyLen);

            entry.Method = method;
            entry.VariableName = string.IsNullOrWhiteSpace(variableName) ? entry.VariableName : variableName;
            entry.FileName = string.IsNullOrWhiteSpace(fileName) ? entry.FileName : fileName;
            entry.Segment = segment;
            entry.Offset = offset;
            entry.ByteLength = rawBytes.Length;
            entry.HasBsaveHeader = hasBsaveHeader;
            entry.SourceBasLine = basLine;
            entry.ScreenModeAtCapture = _host.Screen.ScreenModeNumber;
            entry.BitDepthAtCapture = _host.Screen.ModeSpec.BitDepthBpp;
            entry.FourPlaneAtCapture = _host.Screen.ModeSpec.BitDepthBpp == 4 && _host.Screen.ModeSpec.IsGraphics;
            if (emsHandle >= 0 && emsStartPage >= 0)
            {
                entry.EmsHandle = emsHandle;
                entry.EmsStartPage = emsStartPage;
            }
            entry.HitCount++;
            entry.Version++;
        }

        private void MarkEmsImageDirty(int emsHandle, int startLogicalPage, int byteLength)
        {
            string id = $"EMS:H{emsHandle}:P{startLogicalPage}";
            lock (_stateLock)
            {
                if (!_trackedImages.TryGetValue(id, out var entry))
                {
                    if (!CanAddTrackedImageUnsafe(isSlice: false, 0)) return;
                    int endPage = startLogicalPage + Math.Max(0, (byteLength - 1) / VirtualEms.PageSize);
                    entry = new TrackedImageEntry
                    {
                        Id = id,
                        Method = "EMS",
                        VariableName = endPage > startLogicalPage
                            ? $"EMS H{emsHandle} Pg {startLogicalPage}-{endPage}"
                            : $"EMS H{emsHandle} Pg {startLogicalPage}",
                        Segment = VirtualEms.FrameSegment,
                        Offset = 0,
                        EmsHandle = emsHandle,
                        EmsStartPage = startLogicalPage,
                        ByteLength = byteLength,
                        SourceBasLine = _currentBasLine
                    };
                    _trackedImages[id] = entry;
                }
                entry.ByteLength = Math.Max(entry.ByteLength, byteLength);
                entry.ScreenModeAtCapture = _host.Screen.ScreenModeNumber;
                entry.BitDepthAtCapture = _host.Screen.ModeSpec.BitDepthBpp;
                entry.FourPlaneAtCapture = _host.Screen.ModeSpec.BitDepthBpp == 4 && _host.Screen.ModeSpec.IsGraphics;
                entry.HitCount++;
                entry.Version++;
            }
        }

        private void MarkArrayImageDirty(string arrayName, int segment, int offset, int byteLength)
        {
            string id = $"BUF:{arrayName.ToUpperInvariant()}";
            lock (_stateLock)
            {
                if (!_trackedImages.TryGetValue(id, out var entry))
                {
                    if (!CanAddTrackedImageUnsafe(isSlice: false, 0)) return;
                    entry = new TrackedImageEntry
                    {
                        Id = id,
                        Method = "PAGE",
                        VariableName = $"{arrayName} (64 KB page)",
                        ArrayRefName = arrayName,
                        Segment = segment,
                        Offset = offset,
                        ByteLength = byteLength,
                        SourceBasLine = _currentBasLine
                    };
                    _trackedImages[id] = entry;
                }
                entry.ByteLength = Math.Max(entry.ByteLength, byteLength);
                entry.ScreenModeAtCapture = _host.Screen.ScreenModeNumber;
                entry.BitDepthAtCapture = _host.Screen.ModeSpec.BitDepthBpp;
                entry.FourPlaneAtCapture = _host.Screen.ModeSpec.BitDepthBpp == 4 && _host.Screen.ModeSpec.IsGraphics;
                entry.HitCount++;
                entry.Version++;
            }
        }

        public List<TrackedImageInfo> CaptureTrackedImages()
        {
            var result = new List<TrackedImageInfo>();
            long palVersion = _host.Screen.PaletteVersion;
            long nowTick = Environment.TickCount64;
            byte[] paletteRgb = null;

            lock (_stateLock)
            {
                foreach (var entry in _trackedImages.Values
                    .OrderBy(e =>
                        string.Equals(e.Method, "SLICE", StringComparison.OrdinalIgnoreCase) ? 3
                        : e.Method != null && e.Method.StartsWith("PUT", StringComparison.OrdinalIgnoreCase) ? 0
                        : e.Method != null && e.Method.StartsWith("BLOAD", StringComparison.OrdinalIgnoreCase) ? 1
                        : 2)
                    .ThenBy(e => string.Equals(e.Method, "SLICE", StringComparison.OrdinalIgnoreCase)
                        ? (e.SourceImageRef ?? string.Empty).ToUpperInvariant()
                        : (e.Method ?? string.Empty))
                    .ThenBy(e => string.Equals(e.Method, "SLICE", StringComparison.OrdinalIgnoreCase) ? e.SliceY : e.Segment)
                    .ThenBy(e => string.Equals(e.Method, "SLICE", StringComparison.OrdinalIgnoreCase) ? e.SliceX : e.EmsHandle)
                    .ThenBy(e => e.EmsStartPage)
                    .ThenBy(e => e.Offset))
                {
                    bool isLiveBacked = (entry.EmsHandle >= 0 && entry.EmsStartPage >= 0) || !string.IsNullOrEmpty(entry.ArrayRefName);
                    bool versionChanged = entry.CachedVersion != entry.Version;
                    bool palChanged = entry.CachedPaletteVersion != palVersion;
                    bool throttleReady = !isLiveBacked || entry.CachedVersion < 0 || palChanged || (nowTick - entry.LastEncodeTickMs) >= 400;

                    if ((versionChanged || palChanged) && throttleReady)
                    {
                        byte[] bytesToDecode = entry.RawBytes;
                        if (entry.EmsHandle >= 0 && entry.EmsStartPage >= 0)
                        {
                            int readLen = Math.Clamp(entry.ByteLength, 64000, 65536);
                            byte[] live = new byte[readLen];
                            if (_memory.Ems.TryReadLogicalBlock(entry.EmsHandle, entry.EmsStartPage, live, readLen))
                                bytesToDecode = live;
                        }
                        else if (!string.IsNullOrEmpty(entry.ArrayRefName) && _arrays.TryGetValue(entry.ArrayRefName, out var arr))
                        {
                            if (arr.BinaryBuffer != null && arr.BinaryBuffer.Length >= 64000)
                                bytesToDecode = arr.BinaryBuffer;
                        }

                        paletteRgb ??= _host.Screen.SnapshotPaletteRgb(_host.Config);
                        if (QBasicImageEncoder.TryDecodeSprite(
                                bytesToDecode,
                                entry.ScreenModeAtCapture > 0 ? entry.ScreenModeAtCapture : _host.Screen.ScreenModeNumber,
                                entry.BitDepthAtCapture > 0 ? entry.BitDepthAtCapture : _host.Screen.ModeSpec.BitDepthBpp,
                                entry.FourPlaneAtCapture,
                                out int w,
                                out int h,
                                out string fmt,
                                out byte[] pixels))
                        {
                            entry.CachedWidth = w;
                            entry.CachedHeight = h;
                            entry.CachedFormatLabel = fmt;
                            entry.CachedDataUrl = QBasicImageEncoder.EncodeIndexedBmpDataUrl(pixels, w, h, paletteRgb);
                        }
                        else
                        {
                            entry.CachedWidth = 0;
                            entry.CachedHeight = 0;
                            entry.CachedFormatLabel = entry.HasBsaveHeader ? "BSAVE binary payload" : "Raw binary buffer";
                            entry.CachedDataUrl = null;
                        }
                        entry.CachedVersion = entry.Version;
                        entry.CachedPaletteVersion = palVersion;
                        entry.LastEncodeTickMs = nowTick;
                    }

                    int phys = PcMemoryMap.ToPhysicalAddress(entry.Segment, entry.Offset);
                    string segOff = $"{entry.Segment & 0xFFFF:X4}:{entry.Offset & 0xFFFF:X4}h";
                    string dims = entry.CachedWidth > 0 ? $"{entry.CachedWidth}×{entry.CachedHeight} px" : "Non-sprite / raw";
                    string srcDesc = !string.IsNullOrEmpty(entry.FileName)
                        ? $"File: {entry.FileName}"
                        : (!string.IsNullOrEmpty(entry.SourceImageRef)
                            ? $"From: {entry.SourceImageRef} ({entry.SourceRegion})"
                            : (!string.IsNullOrEmpty(entry.VariableName) ? $"Var: {entry.VariableName}" : "Memory buffer"));
                    string detail = $"{entry.Method} · {srcDesc} · {segOff} (phys {phys:X5}h) · {dims} · {entry.CachedFormatLabel} · {entry.ByteLength:N0} B" +
                        (entry.HasBsaveHeader ? " (0xFD BSAVE header)" : "") +
                        (entry.SourceBasLine > 0 ? $" · Line {entry.SourceBasLine}" : "") +
                        $" · {entry.HitCount:N0}× accessed";

                    result.Add(new TrackedImageInfo
                    {
                        Id = entry.Id,
                        Method = entry.Method,
                        VariableName = string.IsNullOrEmpty(entry.VariableName) ? "—" : entry.VariableName,
                        FileName = entry.FileName,
                        SourceImageRef = entry.SourceImageRef,
                        SourceRegion = entry.SourceRegion,
                        MemoryAddress = segOff,
                        PhysicalAddressHex = $"{phys:X5}h",
                        Segment = entry.Segment,
                        Offset = entry.Offset,
                        Width = entry.CachedWidth,
                        Height = entry.CachedHeight,
                        FormatLabel = entry.CachedFormatLabel,
                        ByteLength = entry.ByteLength,
                        HasBsaveHeader = entry.HasBsaveHeader,
                        SourceBasLine = entry.SourceBasLine,
                        HitCount = entry.HitCount,
                        Version = entry.Version,
                        ThumbnailDataUrl = entry.CachedDataUrl,
                        DetailSummary = detail
                    });
                }
            }

            return result;
        }
    }
}
