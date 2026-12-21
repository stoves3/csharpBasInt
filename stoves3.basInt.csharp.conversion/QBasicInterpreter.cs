using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    public class QBasicInterpreter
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
            public Dictionary<string, QBasicValue> Cells { get; } = new Dictionary<string, QBasicValue>();
            public Dictionary<string, UdtInstance> UdtCells { get; } = new Dictionary<string, UdtInstance>();
            public byte[] BinaryBuffer { get; set; }
            public bool BinaryBufferDirty { get; set; } = true;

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
                    Array.Copy(BinaryBuffer, packed, Math.Min(BinaryBuffer.Length, packed.Length));
                }

                for (int i = 0; i < count; i++)
                {
                    int idx = lb + i;
                    if (!Cells.TryGetValue(idx.ToString(), out var v)) continue;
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
                            Array.Copy(bytes, 0, packed, off, 4);
                            break;
                        }
                        case QBasicDataType.Double:
                        {
                            var bytes = BitConverter.GetBytes(num);
                            Array.Copy(bytes, 0, packed, off, 8);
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
                return packed;
            }

            public void WriteSpriteAtIndex(int? startIndex, byte[] spriteBytes)
            {
                if (spriteBytes == null || spriteBytes.Length == 0) return;
                int byteOff = startIndex.HasValue ? GetByteOffsetForIndex(startIndex.Value) : 0;
                int needed = byteOff + spriteBytes.Length;

                if (BinaryBuffer == null || BinaryBuffer.Length < needed)
                {
                    byte[] grown = new byte[Math.Max(DeclaredByteCapacity, needed)];
                    if (BinaryBuffer != null) Array.Copy(BinaryBuffer, grown, BinaryBuffer.Length);
                    BinaryBuffer = grown;
                }
                Array.Copy(spriteBytes, 0, BinaryBuffer, byteOff, spriteBytes.Length);
                BinaryBufferDirty = false;

                // Sync written bytes back into numeric array elements (so loops like oldback(i) = back(i) preserve sprite bytes)
                SyncRangeToCells(byteOff, spriteBytes.Length);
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
                Array.Copy(buf, byteOff, slice, 0, slice.Length);
                return slice;
            }

            public byte ReadRawByte(int byteOffset)
            {
                var buf = GetOrPackSpriteBytes();
                if (buf == null || (uint)byteOffset >= (uint)buf.Length) return 0;
                return buf[byteOffset];
            }

            public void WriteRawByte(int byteOffset, byte value)
            {
                if (byteOffset < 0) return;
                var buf = GetOrPackSpriteBytes();
                if (buf == null || byteOffset >= buf.Length)
                {
                    int newLen = Math.Max(DeclaredByteCapacity, byteOffset + 16);
                    byte[] grown = new byte[newLen];
                    if (buf != null) Array.Copy(buf, grown, buf.Length);
                    BinaryBuffer = grown;
                    buf = grown;
                }
                buf[byteOffset] = value;
                BinaryBufferDirty = false;
                SyncRangeToCells(byteOffset, 1);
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
            public Dictionary<string, QBasicValue> Locals { get; } = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, UdtInstance> LocalUdts { get; } = new Dictionary<string, UdtInstance>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> SharedBindings { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool IsMain { get; init; }
            public List<BasStatement> ProcedureStatements { get; set; }
            public Dictionary<string, int> ProcedureLabelIndex { get; set; }
        }

        private QBasicProgram _program;
        private readonly IQBasicHost _host;
        private readonly PcMemoryMap _memory;
        private readonly QBasicLibrary _lib = new QBasicLibrary();
        private readonly QBasicFileManager _fileManager;
        private IReadOnlyDictionary<int, List<int>> _basToCSharpLineMap;

        private readonly Dictionary<string, QBasicValue> _globalVars = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UdtInstance> _globalUdts = new Dictionary<string, UdtInstance>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _dimSharedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, QBasicValue> _constants = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ArrayStorage> _arrays = new Dictionary<string, ArrayStorage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, string> _segmentToArray = new Dictionary<int, string>();
        private readonly Stack<ExecutionFrame> _callStack = new Stack<ExecutionFrame>();
        private readonly HashSet<int> _breakpoints = new HashSet<int>();
        private readonly object _stateLock = new object();

        private int _nextSegmentId = 0x6000;
        private int _currentDefSeg = 0x5000;
        private string _errorHandlerLabel;
        private int _lastErrorCode;
        private int _lastErrorLine;
        private bool _inErrorHandler;

        private int _dataPointer;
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
        private double _cpuDebtMs;
        private long _pollEmptyCounter;

        public ExecutionStatus Status => _status;
        public int CurrentBasLine => _currentBasLine;
        public int CurrentCSharpLine => MapBasToCSharpLine(_currentBasLine);
        public string ErrorMessage => _errorMessage;
        public QBasicProgram ActiveProgram => _program;
        public PcMemoryMap Memory => _memory;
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
            _fileManager = new QBasicFileManager(host.FileSystem);
            _basToCSharpLineMap = basToCSharpLineMap;
        }

        public void ToggleBreakpoint(int basLine)
        {
            lock (_stateLock)
            {
                if (!_breakpoints.Add(basLine)) _breakpoints.Remove(basLine);
            }
            StateChanged?.Invoke();
        }

        public void ClearBreakpoints()
        {
            lock (_stateLock) _breakpoints.Clear();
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

            _program = QBasicParser.Parse(sourceText, resolvedName);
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
                _globalUdts.Clear();
                _dimSharedNames.Clear();
                _constants.Clear();
                _arrays.Clear();
                _segmentToArray.Clear();
                _callStack.Clear();
                _nextSegmentId = 0x6000;
                _currentDefSeg = 0x5000;
                _errorHandlerLabel = null;
                _lastErrorCode = 0;
                _lastErrorLine = 0;
                _inErrorHandler = false;
                _dataPointer = 0;
                _instructionsExecuted = 0;
                _currentBasLine = 0;
                _currentStatementPreview = string.Empty;
                _errorMessage = null;
                _pauseRequested = false;
                _stepOneRequested = false;
                _resumeTcs = null;
                _cpuDebtMs = 0;
                _pollEmptyCounter = 0;
            }
            _memory.Reset();
            _host.Speaker.Reset();
            _host.Screen.SetScreenMode(0, forceReset: true);
        }

        private async Task<FlowSignal> ExecuteStatementListAsync(List<BasStatement> statements, ExecutionFrame frame, CancellationToken ct, int startIp = 0)
        {
            var labelIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < statements.Count; i++)
            {
                if (statements[i] is LabelStmt lbl)
                    labelIndex[lbl.LabelName] = i;
            }

            if (frame.ProcedureStatements == null)
            {
                frame.ProcedureStatements = statements;
                frame.ProcedureLabelIndex = labelIndex;
            }

            int ip = startIp;
            int errorResumeIp = -1;

            while (ip < statements.Count)
            {
                ct.ThrowIfCancellationRequested();
                var stmt = statements[ip];

                if (stmt is LabelStmt)
                {
                    ip++;
                    continue;
                }

                await BeforeStatementAsync(stmt, frame, ct);

                FlowSignal sig;
                try
                {
                    sig = await ExecuteStatementAsync(stmt, frame, ct);
                }
                catch (Exception ex) when (!string.IsNullOrEmpty(_errorHandlerLabel) && _errorHandlerLabel != "0" && ex is not OperationCanceledException)
                {
                    _lastErrorCode = ex is FileNotFoundException ? 53 : 5;
                    _lastErrorLine = stmt.SourceLine;

                    if (_errorHandlerLabel == "__RESUME_NEXT__")
                    {
                        ip++;
                        continue;
                    }

                    if (!_inErrorHandler && labelIndex.TryGetValue(_errorHandlerLabel, out int errIp))
                    {
                        _inErrorHandler = true;
                        errorResumeIp = ip;
                        ip = errIp;
                        continue;
                    }
                    throw;
                }

                switch (sig.Kind)
                {
                    case FlowSignalKind.None:
                        ip++;
                        break;

                    case FlowSignalKind.Goto:
                        if (labelIndex.TryGetValue(sig.TargetLabel, out int targetIdx))
                        {
                            ip = targetIdx;
                        }
                        else
                        {
                            return sig;
                        }
                        break;

                    case FlowSignalKind.ResumeNext:
                        _inErrorHandler = false;
                        if (errorResumeIp >= 0)
                        {
                            ip = errorResumeIp + 1;
                            errorResumeIp = -1;
                        }
                        else
                        {
                            ip++;
                        }
                        break;

                    case FlowSignalKind.ResumeRetry:
                        _inErrorHandler = false;
                        if (errorResumeIp >= 0)
                        {
                            ip = errorResumeIp;
                            errorResumeIp = -1;
                        }
                        else
                        {
                            ip++;
                        }
                        break;

                    case FlowSignalKind.GosubReturn:
                    case FlowSignalKind.EndProgram:
                    case FlowSignalKind.RunProgram:
                    case FlowSignalKind.ExitSub:
                    case FlowSignalKind.ExitFunction:
                    case FlowSignalKind.ExitFor:
                    case FlowSignalKind.ExitDo:
                        return sig;
                }
            }

            return FlowSignal.None;
        }

        private async Task BeforeStatementAsync(BasStatement stmt, ExecutionFrame frame, CancellationToken ct)
        {
            _currentBasLine = stmt.SourceLine;
            _currentStatementPreview = stmt.SourcePreview;
            frame.CurrentBasLine = stmt.SourceLine;
            Interlocked.Increment(ref _instructionsExecuted);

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

            double targetSps = _host.Config.EffectiveStatementsPerSecond;
            if (targetSps > 0)
            {
                _cpuDebtMs += 1000.0 / targetSps;
                if (_cpuDebtMs >= 15.0)
                {
                    int sleepMs = Math.Min(50, (int)_cpuDebtMs);
                    _cpuDebtMs -= sleepMs;
                    await Task.Delay(sleepMs, ct);
                }
            }
            else if (_instructionsExecuted % 500 == 0)
            {
                await Task.Yield();
            }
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

        private async Task<FlowSignal> ExecuteStatementAsync(BasStatement stmt, ExecutionFrame frame, CancellationToken ct)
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
                        if (dim.IsShared)
                        {
                            _dimSharedNames.Add(canonName);
                            frame.SharedBindings.Add(canonName);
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
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name);
                            AllocateArray(decl.Name, lowers, uppers, type, isUdt ? decl.ExplicitType : null);
                        }
                        else if (isUdt)
                        {
                            var inst = CreateUdtInstance(decl.ExplicitType);
                            lock (_stateLock)
                            {
                                if (dim.IsShared || frame.IsMain) _globalUdts[decl.Name] = inst;
                                else frame.LocalUdts[decl.Name] = inst;
                            }
                        }
                        else
                        {
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name);
                            var def = type == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, type);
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
                    var val = EvalExpr(assign.Value, frame);
                    AssignToTarget(new AssignTarget
                    {
                        VariableName = assign.VariableName,
                        ArrayIndices = assign.ArrayIndices,
                        MemberField = assign.MemberField
                    }, val, frame);
                    return FlowSignal.None;
                }

                case ClsStmt cls:
                {
                    int mode = cls.Mode != null ? EvalExpr(cls.Mode, frame).AsInt() : 0;
                    _host.Screen.Cls(mode);
                    return FlowSignal.None;
                }

                case ScreenStmt scr:
                {
                    int mode = scr.Mode != null ? EvalExpr(scr.Mode, frame).AsInt() : 0;
                    int cs = scr.ColorSwitch != null ? EvalExpr(scr.ColorSwitch, frame).AsInt() : 0;
                    int ap = scr.ActivePage != null ? EvalExpr(scr.ActivePage, frame).AsInt() : 0;
                    int vp = scr.VisualPage != null ? EvalExpr(scr.VisualPage, frame).AsInt() : 0;
                    _host.Screen.SetScreenMode(mode, cs, ap, vp);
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
                    var varType = _program.ResolveDefaultType(forStmt.LoopVar);
                    SetVariable(forStmt.LoopVar, QBasicValue.FromNumber(start, varType), frame);

                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        double cur = GetVariable(forStmt.LoopVar, frame).AsDouble();
                        if ((step >= 0 && cur > end + 1e-9) || (step < 0 && cur < end - 1e-9))
                            break;

                        var sig = await ExecuteStatementListAsync(forStmt.Body, frame, ct);
                        if (sig.Kind == FlowSignalKind.ExitFor) break;
                        if (sig.Kind != FlowSignalKind.None) return sig;

                        double updated = GetVariable(forStmt.LoopVar, frame).AsDouble() + step;
                        SetVariable(forStmt.LoopVar, QBasicValue.FromNumber(updated, varType), frame);
                    }
                    return FlowSignal.None;
                }

                case WhileStmt whileStmt:
                    while (EvalExpr(whileStmt.Condition, frame).IsTruthy())
                    {
                        ct.ThrowIfCancellationRequested();
                        var sig = await ExecuteStatementListAsync(whileStmt.Body, frame, ct);
                        if (sig.Kind != FlowSignalKind.None) return sig;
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

                        var sig = await ExecuteStatementListAsync(doStmt.Body, frame, ct);
                        if (sig.Kind == FlowSignalKind.ExitDo) break;
                        if (sig.Kind != FlowSignalKind.None) return sig;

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
                    return FlowSignal.None;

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
                        if (_dataPointer >= _program.DataItems.Count)
                            throw new InvalidOperationException("Out of DATA");
                        object item = _program.DataItems[_dataPointer++];
                        var targetType = ResolveTargetType(t, frame);
                        QBasicValue val = item is double d
                            ? QBasicValue.FromNumber(d, targetType)
                            : QBasicValue.FromString(item?.ToString() ?? string.Empty).CoerceTo(targetType);
                        AssignToTarget(t, val, frame);
                    }
                    return FlowSignal.None;
                }

                case RestoreStmt rest:
                    if (!string.IsNullOrEmpty(rest.TargetLabel) && _program.DataLabelOffsets.TryGetValue(rest.TargetLabel, out int off))
                        _dataPointer = off;
                    else
                        _dataPointer = 0;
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
                    var (drv, dir, _) = _host.FileSystem.ParseDosPath(path + "\\DUMMY");
                    _host.FileSystem.SetWorkingLocation(drv, dir);
                    return FlowSignal.None;
                }

                case MkDirStmt mk:
                    _host.LogEvent($"Virtual DOS MKDIR: {EvalExpr(mk.Path, frame).AsString()}");
                    return FlowSignal.None;

                case FilesListStmt:
                {
                    var files = _host.FileSystem.GetFilesOnDrive(_host.FileSystem.CurrentDrive);
                    _host.Screen.WriteText($"{_host.FileSystem.CurrentDrive}:{_host.FileSystem.CurrentDirectory}", true);
                    foreach (var f in files)
                        _host.Screen.WriteText($"  {f.FileName,-16} {f.Content.Length,8:N0} bytes", true);
                    return FlowSignal.None;
                }

                case GraphicsStmt gfx:
                    ExecuteGraphics(gfx, frame);
                    return FlowSignal.None;

                case GetGraphicsStmt getGfx:
                {
                    int x1 = EvalExpr(getGfx.X1, frame).AsInt();
                    int y1 = EvalExpr(getGfx.Y1, frame).AsInt();
                    int x2 = EvalExpr(getGfx.X2, frame).AsInt();
                    int y2 = EvalExpr(getGfx.Y2, frame).AsInt();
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
                    return FlowSignal.None;
                }

                case PutGraphicsStmt putGfx:
                {
                    int x = EvalExpr(putGfx.X, frame).AsInt();
                    int y = EvalExpr(putGfx.Y, frame).AsInt();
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
                    }
                    return FlowSignal.None;
                }

                case DefSegStmt defSeg:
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
                    int offset = bload.OffsetExpr != null ? EvalExpr(bload.OffsetExpr, frame).AsInt() : 0;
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

                case PaletteStmt pal:
                {
                    if (pal.AttributeExpr != null && pal.ColorExpr != null)
                    {
                        int attr = EvalExpr(pal.AttributeExpr, frame).AsInt();
                        int packed = EvalExpr(pal.ColorExpr, frame).AsInt();
                        // VGA 18-bit packed: R + G*256 + B*65536 (0..63 each)
                        byte r = (byte)Math.Min(255, (packed & 0x3F) * 4);
                        byte g = (byte)Math.Min(255, ((packed >> 8) & 0x3F) * 4);
                        byte b = (byte)Math.Min(255, ((packed >> 16) & 0x3F) * 4);
                        _host.Screen.SetPaletteColor(attr, r, g, b);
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

        private async Task<FlowSignal> ExecuteSelectCaseAsync(SelectCaseStmt sel, ExecutionFrame frame, CancellationToken ct)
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
            int x1 = gfx.X1 != null ? EvalExpr(gfx.X1, frame).AsInt() : _host.Screen.LastGfxX;
            int y1 = gfx.Y1 != null ? EvalExpr(gfx.Y1, frame).AsInt() : _host.Screen.LastGfxY;
            if (gfx.Step1 && gfx.X1 != null)
            {
                x1 += _host.Screen.LastGfxX;
                y1 += _host.Screen.LastGfxY;
            }

            int color = gfx.ColorExpr != null
                ? EvalExpr(gfx.ColorExpr, frame).AsInt()
                : (gfx.Command == "PRESET" ? _host.Screen.CurrentBackground : _host.Screen.CurrentForeground);

            switch (gfx.Command)
            {
                case "PSET":
                case "PRESET":
                    _host.Screen.DrawPset(x1, y1, color);
                    break;

                case "LINE":
                {
                    int x2 = gfx.X2 != null ? EvalExpr(gfx.X2, frame).AsInt() : x1;
                    int y2 = gfx.Y2 != null ? EvalExpr(gfx.Y2, frame).AsInt() : y1;
                    if (gfx.Step2)
                    {
                        x2 += x1;
                        y2 += y1;
                    }
                    bool isBox = gfx.BoxFlag == "B" || gfx.BoxFlag == "BF";
                    bool filled = gfx.BoxFlag == "BF";
                    _host.Screen.DrawLine(x1, y1, x2, y2, color, isBox, filled);
                    break;
                }

                case "CIRCLE":
                {
                    int radius = gfx.Radius != null ? EvalExpr(gfx.Radius, frame).AsInt() : 1;
                    _host.Screen.DrawCircle(x1, y1, radius, color);
                    break;
                }

                case "PAINT":
                {
                    int? border = gfx.BorderColorExpr != null ? EvalExpr(gfx.BorderColorExpr, frame).AsInt() : null;
                    _host.Screen.DrawPaint(x1, y1, color, border);
                    break;
                }
            }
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
                byte[] src = arr.GetOrPackSpriteBytes() ?? Array.Empty<byte>();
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
        }

        private void ExecuteBload(string fileName, int offset)
        {
            if (!_host.FileSystem.TryGetFile(fileName, out var entry))
            {
                if (!string.IsNullOrEmpty(_errorHandlerLabel) && _errorHandlerLabel != "0")
                {
                    throw new FileNotFoundException($"BSAVE/BLOAD file not found: {fileName}");
                }
                _host.LogEvent($"BLOAD notice: '{fileName}' not found on virtual disk (using blank tile).");
                return;
            }

            byte[] raw = entry.Content ?? Array.Empty<byte>();
            byte[] payload;
            if (raw.Length >= 7 && raw[0] == 0xFD)
            {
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

            if (_currentDefSeg == 0xA000)
            {
                _host.Screen.WriteVideoMemory(offset, payload);
            }
            else if (_segmentToArray.TryGetValue(_currentDefSeg, out var arrName))
            {
                var arr = GetOrCreateArray(arrName);
                arr.BinaryBuffer = payload;
                arr.BinaryBufferDirty = false;
            }
            else
            {
                // Fallback: load directly to video memory if 64000-byte full screen BSAVE
                if (payload.Length >= 60000) _host.Screen.WriteVideoMemory(offset, payload);
            }
        }

        /// <summary>
        /// Emulates common MS-DOS SHELL commands used by QBasic programs (PXPNTPLS, MAPGEN, WORLDGEN, CHARGEN, TLMERGE):
        /// DIR /B [pattern] > outfile, ERASE/DEL file, MD/MKDIR dir, COPY src dst.
        /// </summary>
        private void ExecuteVirtualDosShell(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return;
            string cmd = command.Trim();
            _host.LogEvent($"Virtual DOS SHELL: {cmd}");

            // Handle redirection ">"
            string redirectOut = null;
            int gtIdx = cmd.IndexOf('>');
            if (gtIdx >= 0)
            {
                redirectOut = cmd.Substring(gtIdx + 1).Trim().Trim('"');
                cmd = cmd.Substring(0, gtIdx).Trim();
            }

            string upper = cmd.ToUpperInvariant();

            if (upper.StartsWith("DIR"))
            {
                // Extract optional wildcard pattern after DIR and any /B /W /P flags
                string rest = cmd.Substring(3).Trim();
                var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(p => !p.StartsWith("/"))
                    .ToList();
                string pattern = parts.Count > 0 ? parts[0] : "*.*";
                string filePattern = Path.GetFileName(pattern.Replace('\\', '/'));
                if (string.IsNullOrEmpty(filePattern)) filePattern = "*.*";

                string regexPattern = "^" + Regex.Escape(filePattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                var rx = new Regex(regexPattern, RegexOptions.IgnoreCase);

                var matching = _host.FileSystem.GetAllFiles()
                    .Where(f => rx.IsMatch(f.FileName))
                    .Select(f => f.FileName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n)
                    .ToList();

                string outputText = matching.Count > 0 ? string.Join("\r\n", matching) + "\r\n" : string.Empty;
                if (!string.IsNullOrEmpty(redirectOut))
                {
                    _host.FileSystem.WriteTextFile(redirectOut, outputText, "Data");
                }
                else
                {
                    foreach (var name in matching) _host.Screen.WriteText(name, true);
                }
                return;
            }

            if (upper.StartsWith("ERASE ") || upper.StartsWith("DEL "))
            {
                string target = cmd.Substring(cmd.IndexOf(' ') + 1).Trim().Trim('"');
                _host.FileSystem.DeleteFile(target);
                return;
            }

            if (upper.StartsWith("COPY "))
            {
                var parts = cmd.Substring(5).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && _host.FileSystem.TryGetFile(parts[0], out var src))
                {
                    _host.FileSystem.WriteFile(parts[1], src.Content.ToArray(), src.Category);
                }
            }
        }

        private void ExecutePrint(PrintStmt print, ExecutionFrame frame)
        {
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
        }

        private bool TryResolveProcedure(string procName, out BasProcedure proc)
        {
            if (string.IsNullOrWhiteSpace(procName))
            {
                proc = null;
                return false;
            }
            if (_program.Procedures.TryGetValue(procName, out proc))
                return true;

            string stripped = StripTypeSuffix(procName);
            if (!stripped.Equals(procName, StringComparison.OrdinalIgnoreCase) &&
                _program.Procedures.TryGetValue(stripped, out proc))
                return true;

            foreach (var kv in _program.Procedures)
            {
                if (StripTypeSuffix(kv.Key).Equals(stripped, StringComparison.OrdinalIgnoreCase))
                {
                    proc = kv.Value;
                    return true;
                }
            }

            proc = null;
            return false;
        }

        /// <summary>
        /// Invokes a SUB with authentic QBasic ByRef parameter passing (including UDT variables
        /// like `movequeen queen` and array-of-UDT elements like `movebee bees(i), queen`!).
        /// </summary>
        private async Task<FlowSignal> InvokeProcedureAsync(string procName, IReadOnlyList<BasExpr> argExprs, ExecutionFrame callerFrame, int callLine, CancellationToken ct)
        {
            if (!TryResolveProcedure(procName, out var proc))
            {
                throw new InvalidOperationException($"Undefined SUB or FUNCTION: {procName}");
            }

            var subFrame = new ExecutionFrame
            {
                ProcedureName = proc.Name,
                Kind = proc.IsFunction ? "FUNCTION" : "SUB",
                CurrentBasLine = proc.StartLine,
                ReturnBasLine = callLine,
                IsMain = false
            };

            // Track ByRef scalar write-backs on return
            var scalarByRefBackups = new List<(string ParamName, AssignTarget CallerTarget)>();

            for (int i = 0; i < proc.Parameters.Count; i++)
            {
                string rawParamName = proc.Parameters[i];
                string paramName = CanonicalVarKey(rawParamName);
                if (i < argExprs.Count)
                {
                    var argExpr = argExprs[i];

                    // Case 1: UDT scalar passed ByRef (e.g. movequeen queen)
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
                    subFrame.Locals[paramName] = val;
                    if (argExpr is VariableExpr scalarVar && !_constants.ContainsKey(scalarVar.Name))
                    {
                        scalarByRefBackups.Add((paramName, new AssignTarget { VariableName = scalarVar.Name }));
                    }
                }
                else
                {
                    var defType = _program.ResolveDefaultType(rawParamName);
                    subFrame.Locals[paramName] = defType == QBasicDataType.String
                        ? QBasicValue.FromString("")
                        : QBasicValue.FromNumber(0, defType);
                }
            }

            lock (_stateLock) _callStack.Push(subFrame);
            try
            {
                var sig = await ExecuteStatementListAsync(proc.Body, subFrame, ct);

                // Copy back modified ByRef scalar params
                foreach (var (paramName, callerTarget) in scalarByRefBackups)
                {
                    if (subFrame.Locals.TryGetValue(paramName, out var updatedVal))
                    {
                        AssignToTarget(callerTarget, updatedVal, callerFrame);
                    }
                }
                return sig;
            }
            finally
            {
                lock (_stateLock)
                {
                    while (_callStack.Count > 0 && _callStack.Peek() != subFrame)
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

                    // VARSEG(arr(1)) & VARPTR(arr(1)) for authentic BSAVE / BLOAD targeting!
                    if (upper == "VARSEG")
                    {
                        string targetArr = ExtractArrayNameFromExpr(call.Arguments.FirstOrDefault());
                        if (!string.IsNullOrEmpty(targetArr))
                        {
                            var arr = GetOrCreateArray(targetArr);
                            return QBasicValue.FromInt(arr.SegmentId);
                        }
                        return QBasicValue.FromInt(0x5000);
                    }
                    if (upper == "VARPTR")
                    {
                        if (call.Arguments.Count >= 1 && call.Arguments[0] is CallOrArrayExpr arrRef)
                        {
                            var arr = GetOrCreateArray(arrRef.Name);
                            int idx = arrRef.Arguments.Count >= 1 ? EvalExpr(arrRef.Arguments[0], frame).AsInt() : (arr.LowerBounds.Length > 0 ? arr.LowerBounds[0] : 0);
                            return QBasicValue.FromInt(arr.GetByteOffsetForIndex(idx));
                        }
                        return QBasicValue.FromInt(0);
                    }
                    if (upper == "PEEK")
                    {
                        int addr = call.Arguments.Count >= 1 ? EvalExpr(call.Arguments[0], frame).AsInt() : 0;
                        if (_segmentToArray.TryGetValue(_currentDefSeg, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
                        {
                            return QBasicValue.FromInt(arr.ReadRawByte(addr));
                        }
                        return QBasicValue.FromInt(_memory.ReadByte(_currentDefSeg, addr, _host));
                    }
                    if (upper == "ERR") return QBasicValue.FromInt(_lastErrorCode);
                    if (upper == "ERL") return QBasicValue.FromInt(_lastErrorLine);

                    var argVals = call.Arguments.Select(a => EvalExpr(a, frame)).ToList();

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

                    // User-defined FUNCTION or DEF FN (case-insensitive & suffix-resilient) takes priority over array auto-creation
                    if (TryResolveProcedure(call.Name, out var fn) && fn.IsFunction)
                    {
                        var fnFrame = new ExecutionFrame
                        {
                            ProcedureName = fn.Name,
                            Kind = "FUNCTION",
                            CurrentBasLine = fn.StartLine,
                            IsMain = false
                        };
                        for (int i = 0; i < fn.Parameters.Count; i++)
                            fnFrame.Locals[CanonicalVarKey(fn.Parameters[i])] = i < argVals.Count ? argVals[i] : QBasicValue.DefaultForVariableName(fn.Parameters[i]);
                        string fnRetKey = CanonicalVarKey(fn.Name);
                        fnFrame.Locals[fnRetKey] = QBasicValue.DefaultForVariableName(fn.Name);

                        lock (_stateLock) _callStack.Push(fnFrame);
                        try
                        {
                            ExecuteStatementListAsync(fn.Body, fnFrame, _activeCt).GetAwaiter().GetResult();
                            return fnFrame.Locals[fnRetKey];
                        }
                        finally
                        {
                            lock (_stateLock)
                            {
                                while (_callStack.Count > 0 && _callStack.Peek() != fnFrame)
                                    _callStack.Pop();
                                if (_callStack.Count > 0) _callStack.Pop();
                            }
                        }
                    }

                    if (_arrays.ContainsKey(upper))
                    {
                        return GetArrayElement(upper, argVals.Select(a => a.AsInt()).ToArray());
                    }

                    if (QBasicLibrary.IsBuiltInFunction(upper))
                    {
                        var result = _lib.InvokeFunction(upper, argVals, _host, _fileManager);
                        if (upper == "INKEY$")
                        {
                            if (string.IsNullOrEmpty(result.AsString()))
                            {
                                _pollEmptyCounter++;
                                if (_pollEmptyCounter % 8 == 0) Thread.Sleep(6);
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
                        ? QBasicValue.FromString("")
                        : QBasicValue.FromNumber(0, dt);
                }
            }
            return inst;
        }

        private string CanonicalVarKey(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return rawName;
            char last = rawName[rawName.Length - 1];
            bool hasSuffix = last is '$' or '%' or '&' or '!' or '#';
            string baseName = hasSuffix ? rawName.Substring(0, rawName.Length - 1) : rawName;
            if (string.IsNullOrEmpty(baseName)) return rawName.ToUpperInvariant();

            var resolvedType = _program.ResolveDefaultType(rawName);
            var defaultType = _program.ResolveDefaultType(baseName);
            if (resolvedType == defaultType)
                return baseName.ToUpperInvariant();

            string suffix = resolvedType switch
            {
                QBasicDataType.String => "$",
                QBasicDataType.Integer => "%",
                QBasicDataType.Long => "&",
                QBasicDataType.Single => "!",
                QBasicDataType.Double => "#",
                _ => ""
            };
            return baseName.ToUpperInvariant() + suffix;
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

        private bool TryGetUdtArrayElement(string arrayName, int[] indices, out UdtInstance udt)
        {
            lock (_stateLock)
            {
                if (_arrays.TryGetValue(arrayName, out var arr) && !string.IsNullOrEmpty(arr.UdtTypeName))
                {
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
            udt.Fields[targetField] = val.CoerceTo(dt);
        }

        private QBasicDataType ResolveTargetType(AssignTarget target, ExecutionFrame frame)
        {
            if (!string.IsNullOrEmpty(target.MemberField))
                return _program.ResolveDefaultType(target.MemberField);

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

            return _program.ResolveDefaultType(target.VariableName);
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
                        SetUdtField(udt, target.MemberField, val);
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
                if (frame.IsMain || frame.SharedBindings.Contains(key) || _dimSharedNames.Contains(key))
                {
                    if (_globalVars.TryGetValue(key, out var g)) return g;
                    var dt = _program.ResolveDefaultType(name);
                    var def = dt == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, dt);
                    _globalVars[key] = def;
                    return def;
                }

                if (frame.Locals.TryGetValue(key, out var l)) return l;
                var ldt = _program.ResolveDefaultType(name);
                var localDef = ldt == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, ldt);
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
            var targetType = _program.ResolveDefaultType(name);
            var coerced = value.CoerceTo(targetType);
            lock (_stateLock)
            {
                if (forceGlobal || frame.IsMain || frame.SharedBindings.Contains(key) || _dimSharedNames.Contains(key))
                {
                    _globalVars[key] = coerced;
                }
                else
                {
                    frame.Locals[key] = coerced;
                }
            }
        }

        private ArrayStorage AllocateArray(string name, int[] lowers, int[] uppers, QBasicDataType elementType, string udtTypeName)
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
                    UdtTypeName = udtTypeName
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

        private QBasicValue GetArrayElement(string name, int[] indices)
        {
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, indices.Select(_ => _program.OptionBase).ToArray(), indices.Select(i => Math.Max(10, i)).ToArray(), _program.ResolveDefaultType(name), null);
                }
                string key = string.Join(",", indices);
                if (arr.Cells.TryGetValue(key, out var val)) return val;
                return arr.ElementType == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, arr.ElementType);
            }
        }

        private void SetArrayElement(string name, int[] indices, QBasicValue value)
        {
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = AllocateArray(name, indices.Select(_ => _program.OptionBase).ToArray(), indices.Select(i => Math.Max(10, i)).ToArray(), _program.ResolveDefaultType(name), null);
                }
                string key = string.Join(",", indices);
                arr.Cells[key] = value.CoerceTo(arr.ElementType);
                arr.BinaryBufferDirty = true;
            }
        }

        private QBasicDataType ParseExplicitType(string explicitType, string varName)
        {
            if (string.IsNullOrWhiteSpace(explicitType)) return _program.ResolveDefaultType(varName);
            return explicitType.ToUpperInvariant() switch
            {
                "STRING" => QBasicDataType.String,
                "INTEGER" => QBasicDataType.Integer,
                "LONG" => QBasicDataType.Long,
                "DOUBLE" => QBasicDataType.Double,
                "SINGLE" => QBasicDataType.Single,
                _ => _program.ResolveDefaultType(varName)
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
    }
}
