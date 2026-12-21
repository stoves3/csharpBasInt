using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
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
        ExitFor,
        ExitDo,
        ExitSub,
        ExitFunction,
        EndProgram
    }

    internal struct FlowSignal
    {
        public FlowSignalKind Kind { get; init; }
        public string TargetLabel { get; init; }

        public static FlowSignal None => new FlowSignal { Kind = FlowSignalKind.None };
        public static FlowSignal Goto(string label) => new FlowSignal { Kind = FlowSignalKind.Goto, TargetLabel = label };
        public static FlowSignal Return(string label = null) => new FlowSignal { Kind = FlowSignalKind.GosubReturn, TargetLabel = label };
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
    /// Interactive, asynchronous, pausable & single-steppable QBasic execution engine.
    /// Supports CPU clock throttling, breakpoints, live variable & memory telemetry,
    /// full SUB/FUNCTION/SHARED/GOSUB scoping, PC speaker MML audio, and virtual DOS disk I/O.
    /// </summary>
    public class QBasicInterpreter
    {
        private class ArrayStorage
        {
            public string Name { get; init; }
            public int[] UpperBounds { get; init; }
            public QBasicDataType ElementType { get; init; }
            public Dictionary<string, QBasicValue> Cells { get; } = new Dictionary<string, QBasicValue>();
        }

        private class ExecutionFrame
        {
            public string ProcedureName { get; init; }
            public string Kind { get; init; }
            public int CurrentBasLine { get; set; }
            public int ReturnBasLine { get; init; }
            public Dictionary<string, QBasicValue> Locals { get; } = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> SharedBindings { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool IsMain { get; init; }
            public List<BasStatement> ProcedureStatements { get; set; }
            public Dictionary<string, int> ProcedureLabelIndex { get; set; }
        }

        private readonly QBasicProgram _program;
        private readonly IQBasicHost _host;
        private readonly QBasicLibrary _lib = new QBasicLibrary();
        private readonly QBasicFileManager _fileManager;
        private readonly IReadOnlyDictionary<int, List<int>> _basToCSharpLineMap;

        private readonly Dictionary<string, QBasicValue> _globalVars = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, QBasicValue> _constants = new Dictionary<string, QBasicValue>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ArrayStorage> _arrays = new Dictionary<string, ArrayStorage>(StringComparer.OrdinalIgnoreCase);
        private readonly Stack<ExecutionFrame> _callStack = new Stack<ExecutionFrame>();
        private readonly HashSet<int> _breakpoints = new HashSet<int>();
        private readonly object _stateLock = new object();

        private int _dataPointer;
        private long _instructionsExecuted;
        private Stopwatch _stopwatch = new Stopwatch();
        private int _currentBasLine;
        private string _currentStatementPreview = string.Empty;
        private ExecutionStatus _status = ExecutionStatus.Ready;
        private string _errorMessage;

        // Pause / Step synchronization
        private volatile bool _pauseRequested;
        private volatile bool _stepOneRequested;
        private TaskCompletionSource<bool> _resumeTcs;
        private double _cpuDebtMs;
        private long _pollEmptyCounter;

        public ExecutionStatus Status => _status;
        public int CurrentBasLine => _currentBasLine;
        public int CurrentCSharpLine => MapBasToCSharpLine(_currentBasLine);
        public string ErrorMessage => _errorMessage;
        public IReadOnlyCollection<int> Breakpoints { get { lock (_stateLock) return _breakpoints.ToList(); } }

        public event Action StateChanged;

        public QBasicInterpreter(
            QBasicProgram program,
            IQBasicHost host,
            IReadOnlyDictionary<int, List<int>> basToCSharpLineMap = null)
        {
            _program = program ?? throw new ArgumentNullException(nameof(program));
            _host = host ?? throw new ArgumentNullException(nameof(host));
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
            ResetRuntimeState();
            _status = ExecutionStatus.Running;
            _stopwatch.Restart();
            StateChanged?.Invoke();

            var mainFrame = new ExecutionFrame
            {
                ProcedureName = "MAIN",
                Kind = "MAIN",
                IsMain = true,
                CurrentBasLine = _program.MainStatements.FirstOrDefault()?.SourceLine ?? 1
            };

            lock (_stateLock) _callStack.Push(mainFrame);

            try
            {
                var sig = await ExecuteStatementListAsync(_program.MainStatements, mainFrame, cancellationToken);
                if (sig.Kind == FlowSignalKind.EndProgram || sig.Kind == FlowSignalKind.None)
                {
                    _status = ExecutionStatus.Completed;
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
                _fileManager.Close();
                _stopwatch.Stop();
                StateChanged?.Invoke();
            }
        }

        private void ResetRuntimeState()
        {
            lock (_stateLock)
            {
                _globalVars.Clear();
                _constants.Clear();
                _arrays.Clear();
                _callStack.Clear();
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
            _host.Speaker.Reset();
            _host.Screen.SetScreenMode(0);
        }

        private async Task<FlowSignal> ExecuteStatementListAsync(List<BasStatement> statements, ExecutionFrame frame, CancellationToken ct, int startIp = 0)
        {
            // Build label lookup index for this statement list
            var labelIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < statements.Count; i++)
            {
                if (statements[i] is LabelStmt lbl)
                {
                    labelIndex[lbl.LabelName] = i;
                }
            }

            if (frame.ProcedureStatements == null)
            {
                frame.ProcedureStatements = statements;
                frame.ProcedureLabelIndex = labelIndex;
            }

            var gosubReturnStack = new Stack<int>();
            int ip = startIp;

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

                var sig = await ExecuteStatementAsync(stmt, frame, labelIndex, gosubReturnStack, ip, ct);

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
                            // Propagate upward (e.g., GOTO from inside IF/SELECT/FOR to outer label in same procedure!)
                            return sig;
                        }
                        break;

                    case FlowSignalKind.GosubReturn:
                        if (!string.IsNullOrEmpty(sig.TargetLabel) && labelIndex.TryGetValue(sig.TargetLabel, out int retTarget))
                        {
                            if (gosubReturnStack.Count > 0) gosubReturnStack.Pop();
                            ip = retTarget;
                        }
                        else if (gosubReturnStack.Count > 0)
                        {
                            ip = gosubReturnStack.Pop();
                            lock (_stateLock)
                            {
                                if (_callStack.Count > 0 && _callStack.Peek().Kind == "GOSUB")
                                    _callStack.Pop();
                            }
                        }
                        else
                        {
                            return sig;
                        }
                        break;

                    case FlowSignalKind.EndProgram:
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
                // Execute this single statement, then pause before the next one
                lock (_stateLock)
                {
                    _stepOneRequested = false;
                    _pauseRequested = true;
                }
                StateChanged?.Invoke();
            }

            // Simulate historical CPU speed
            double targetSps = _host.Config.EffectiveStatementsPerSecond;
            if (targetSps > 0)
            {
                _cpuDebtMs += 1000.0 / targetSps;
                if (_cpuDebtMs >= 15.0)
                {
                    int sleepMs = Math.Min(60, (int)_cpuDebtMs);
                    _cpuDebtMs -= sleepMs;
                    await Task.Delay(sleepMs, ct);
                }
            }
            else if (_instructionsExecuted % 400 == 0)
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

        private async Task<FlowSignal> ExecuteStatementAsync(
            BasStatement stmt,
            ExecutionFrame frame,
            Dictionary<string, int> currentLabelIndex,
            Stack<int> gosubReturnStack,
            int currentIp,
            CancellationToken ct)
        {
            switch (stmt)
            {
                case NoOpStmt:
                    return FlowSignal.None;

                case SharedStmt shared:
                    foreach (var v in shared.VariableNames)
                        frame.SharedBindings.Add(v);
                    return FlowSignal.None;

                case DimStmt dim:
                    foreach (var decl in dim.Declarations)
                    {
                        if (decl.Dimensions.Count > 0)
                        {
                            var bounds = new int[decl.Dimensions.Count];
                            for (int i = 0; i < decl.Dimensions.Count; i++)
                                bounds[i] = Math.Max(0, EvalExpr(decl.Dimensions[i], frame).AsInt());
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name);
                            _arrays[decl.Name] = new ArrayStorage { Name = decl.Name, UpperBounds = bounds, ElementType = type };
                        }
                        else
                        {
                            if (dim.IsShared) frame.SharedBindings.Add(decl.Name);
                            var type = ParseExplicitType(decl.ExplicitType, decl.Name);
                            var def = type == QBasicDataType.String ? QBasicValue.FromString("") : QBasicValue.FromNumber(0, type);
                            SetVariable(decl.Name, def, frame, forceGlobal: dim.IsShared);
                        }
                    }
                    return FlowSignal.None;

                case ConstStmt c:
                    _constants[c.Name] = EvalExpr(c.Value, frame);
                    return FlowSignal.None;

                case AssignStmt assign:
                {
                    var val = EvalExpr(assign.Value, frame);
                    if (assign.ArrayIndices != null && assign.ArrayIndices.Count > 0)
                    {
                        SetArrayElement(assign.VariableName, assign.ArrayIndices.Select(e => EvalExpr(e, frame).AsInt()).ToArray(), val);
                    }
                    else
                    {
                        SetVariable(assign.VariableName, val, frame);
                    }
                    return FlowSignal.None;
                }

                case ClsStmt:
                    _host.Screen.Cls();
                    return FlowSignal.None;

                case ScreenStmt scr:
                {
                    int mode = scr.Mode != null ? EvalExpr(scr.Mode, frame).AsInt() : 0;
                    int cs = scr.ColorSwitch != null ? EvalExpr(scr.ColorSwitch, frame).AsInt() : 0;
                    int ap = scr.ActivePage != null ? EvalExpr(scr.ActivePage, frame).AsInt() : 0;
                    int vp = scr.VisualPage != null ? EvalExpr(scr.VisualPage, frame).AsInt() : 0;
                    _host.Screen.SetScreenMode(mode, cs, ap, vp);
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
                    int? r = loc.Row != null ? EvalExpr(loc.Row, frame).AsInt() : null;
                    int? c = loc.Column != null ? EvalExpr(loc.Column, frame).AsInt() : null;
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
                    // Fallback: if label is actually a SUB name
                    if (_program.Procedures.ContainsKey(gs.TargetLabel))
                    {
                        return await InvokeProcedureAsync(gs.TargetLabel, Array.Empty<QBasicValue>(), stmt.SourceLine, ct);
                    }
                    throw new InvalidOperationException($"GOSUB target label not found: {gs.TargetLabel}");

                case ReturnStmt ret:
                    return FlowSignal.Return(ret.TargetLabel);

                case CallStmt call:
                {
                    var argVals = call.Arguments.Select(a => EvalExpr(a, frame)).ToList();
                    var sig = await InvokeProcedureAsync(call.ProcedureName, argVals, stmt.SourceLine, ct);
                    return sig.Kind == FlowSignalKind.EndProgram ? sig : FlowSignal.None;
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
                {
                    var testVal = EvalExpr(sel.TestExpression, frame);
                    foreach (var clause in sel.Cases)
                    {
                        if (clause.IsElse || MatchesCaseClause(testVal, clause, frame))
                        {
                            return await ExecuteStatementListAsync(clause.Statements, frame, ct);
                        }
                    }
                    return FlowSignal.None;
                }

                case ForStmt forStmt:
                {
                    double start = EvalExpr(forStmt.StartExpr, frame).AsDouble();
                    double end = EvalExpr(forStmt.EndExpr, frame).AsDouble();
                    double step = forStmt.StepExpr != null ? EvalExpr(forStmt.StepExpr, frame).AsDouble() : 1.0;
                    var varType = QBasicValue.InferTypeFromName(forStmt.LoopVar);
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

                case RandomizeStmt rand:
                    _lib.Randomize(rand.Seed != null ? EvalExpr(rand.Seed, frame).AsDouble() : null);
                    return FlowSignal.None;

                case SwapStmt swap:
                {
                    var a = GetVariable(swap.VarA, frame);
                    var b = GetVariable(swap.VarB, frame);
                    SetVariable(swap.VarA, b, frame);
                    SetVariable(swap.VarB, a, frame);
                    return FlowSignal.None;
                }

                case ReadStmt read:
                    foreach (var vName in read.TargetVariables)
                    {
                        if (_dataPointer >= _program.DataItems.Count)
                            throw new InvalidOperationException("Out of DATA");
                        object item = _program.DataItems[_dataPointer++];
                        var targetType = QBasicValue.InferTypeFromName(vName);
                        QBasicValue val = item is double d
                            ? QBasicValue.FromNumber(d, targetType)
                            : QBasicValue.FromString(item?.ToString() ?? string.Empty).CoerceTo(targetType);
                        SetVariable(vName, val, frame);
                    }
                    return FlowSignal.None;

                case RestoreStmt:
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

                case FilesListStmt:
                {
                    var files = _host.FileSystem.GetFilesOnDrive(_host.FileSystem.CurrentDrive);
                    _host.Screen.WriteText($"{_host.FileSystem.CurrentDrive}:{_host.FileSystem.CurrentDirectory}", true);
                    foreach (var f in files)
                        _host.Screen.WriteText($"  {f.FileName,-16} {f.Content.Length,8:N0} bytes", true);
                    return FlowSignal.None;
                }

                case GraphicsStmt gfx:
                {
                    int cIdx = gfx.ColorExpr != null ? EvalExpr(gfx.ColorExpr, frame).AsInt() : _host.Screen.CurrentForeground;
                    _host.Screen.AddGraphicsCommand(new GraphicsDrawCommand
                    {
                        Kind = gfx.Command,
                        X1 = gfx.X1 != null ? EvalExpr(gfx.X1, frame).AsDouble() : 0,
                        Y1 = gfx.Y1 != null ? EvalExpr(gfx.Y1, frame).AsDouble() : 0,
                        X2 = gfx.X2 != null ? EvalExpr(gfx.X2, frame).AsDouble() : 0,
                        Y2 = gfx.Y2 != null ? EvalExpr(gfx.Y2, frame).AsDouble() : 0,
                        Radius = gfx.Radius != null ? EvalExpr(gfx.Radius, frame).AsDouble() : 0,
                        ColorIndex = cIdx,
                        IsBox = gfx.BoxFlag == "B" || gfx.BoxFlag == "BF",
                        Filled = gfx.BoxFlag == "BF"
                    });
                    return FlowSignal.None;
                }

                default:
                    return FlowSignal.None;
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
            if (input.FileHandle != null)
            {
                int handle = EvalExpr(input.FileHandle, frame).AsInt();
                foreach (var varName in input.TargetVariables)
                {
                    string raw = input.IsLineInput ? _fileManager.ReadLine(handle) : _fileManager.ReadField(handle);
                    var t = QBasicValue.InferTypeFromName(varName);
                    var val = t == QBasicDataType.String
                        ? QBasicValue.FromString(raw)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(raw), t);
                    SetVariable(varName, val, frame);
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

            if (_pauseRequested)
            {
                await WaitWhilePausedAsync(ct);
            }
            _status = ExecutionStatus.Running;
            StateChanged?.Invoke();

            if (input.IsLineInput || input.TargetVariables.Count <= 1)
            {
                if (input.TargetVariables.Count >= 1)
                {
                    string v = input.TargetVariables[0];
                    var t = QBasicValue.InferTypeFromName(v);
                    SetVariable(v, t == QBasicDataType.String
                        ? QBasicValue.FromString(line)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(line), t), frame);
                }
            }
            else
            {
                string[] parts = (line ?? string.Empty).Split(',');
                for (int i = 0; i < input.TargetVariables.Count; i++)
                {
                    string v = input.TargetVariables[i];
                    string part = i < parts.Length ? parts[i].Trim() : string.Empty;
                    var t = QBasicValue.InferTypeFromName(v);
                    SetVariable(v, t == QBasicDataType.String
                        ? QBasicValue.FromString(part)
                        : QBasicValue.FromNumber(QBasicLibrary.Val(part), t), frame);
                }
            }
        }

        private async Task ExecuteSleepAsync(SleepStmt sleep, ExecutionFrame frame, CancellationToken ct)
        {
            int seconds = sleep.Seconds != null ? Math.Max(0, EvalExpr(sleep.Seconds, frame).AsInt()) : 0;

            if (seconds == 0 && sleep.Seconds == null)
            {
                // SLEEP with no args waits until a key is pressed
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
                    // Authentic QBasic: any keypress interrupts SLEEP!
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

        private async Task<FlowSignal> InvokeProcedureAsync(string procName, IReadOnlyList<QBasicValue> args, int callLine, CancellationToken ct)
        {
            if (!_program.Procedures.TryGetValue(procName, out var proc))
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

            for (int i = 0; i < proc.Parameters.Count; i++)
            {
                subFrame.Locals[proc.Parameters[i]] = i < args.Count
                    ? args[i]
                    : QBasicValue.DefaultForVariableName(proc.Parameters[i]);
            }

            lock (_stateLock) _callStack.Push(subFrame);
            try
            {
                return await ExecuteStatementListAsync(proc.Body, subFrame, ct);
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
                    return GetVariable(v.Name, frame);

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
                    var argVals = call.Arguments.Select(a => EvalExpr(a, frame)).ToList();

                    if (upper == "UBOUND" && call.Arguments.Count >= 1 && call.Arguments[0] is VariableExpr arrVar)
                    {
                        int dim = call.Arguments.Count >= 2 ? Math.Max(1, EvalExpr(call.Arguments[1], frame).AsInt()) - 1 : 0;
                        if (_arrays.TryGetValue(arrVar.Name, out var st) && dim < st.UpperBounds.Length)
                            return QBasicValue.FromInt(st.UpperBounds[dim]);
                        return QBasicValue.FromInt(0);
                    }
                    if (upper == "LBOUND") return QBasicValue.FromInt(0);

                    // Array lookup if defined as array
                    if (_arrays.ContainsKey(upper))
                    {
                        return GetArrayElement(upper, argVals.Select(a => a.AsInt()).ToArray());
                    }

                    // Built-in function
                    if (QBasicLibrary.IsBuiltInFunction(upper))
                    {
                        var result = _lib.InvokeFunction(upper, argVals, _host, _fileManager);
                        // Gentle yield in tight INKEY$ polling loops (like CHOICE: A$ = INKEY$ : GOTO CHOICE)
                        if (upper == "INKEY$")
                        {
                            if (string.IsNullOrEmpty(result.AsString()))
                            {
                                _pollEmptyCounter++;
                                if (_pollEmptyCounter % 8 == 0) Thread.Sleep(8);
                            }
                            else
                            {
                                _pollEmptyCounter = 0;
                            }
                        }
                        return result;
                    }

                    // User-defined FUNCTION
                    if (_program.Procedures.TryGetValue(upper, out var fn) && fn.IsFunction)
                    {
                        var fnFrame = new ExecutionFrame
                        {
                            ProcedureName = fn.Name,
                            Kind = "FUNCTION",
                            CurrentBasLine = fn.StartLine,
                            IsMain = false
                        };
                        for (int i = 0; i < fn.Parameters.Count; i++)
                            fnFrame.Locals[fn.Parameters[i]] = i < argVals.Count ? argVals[i] : QBasicValue.DefaultForVariableName(fn.Parameters[i]);
                        fnFrame.Locals[fn.Name] = QBasicValue.DefaultForVariableName(fn.Name);

                        lock (_stateLock) _callStack.Push(fnFrame);
                        try
                        {
                            ExecuteStatementListAsync(fn.Body, fnFrame, CancellationToken.None).GetAwaiter().GetResult();
                            return fnFrame.Locals[fn.Name];
                        }
                        finally
                        {
                            lock (_stateLock) { if (_callStack.Count > 0) _callStack.Pop(); }
                        }
                    }

                    // Implicitly dimensioned 1D array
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

        private QBasicValue GetVariable(string name, ExecutionFrame frame)
        {
            lock (_stateLock)
            {
                if (frame.IsMain || frame.SharedBindings.Contains(name))
                {
                    if (_globalVars.TryGetValue(name, out var g)) return g;
                    var def = QBasicValue.DefaultForVariableName(name);
                    _globalVars[name] = def;
                    return def;
                }

                if (frame.Locals.TryGetValue(name, out var l)) return l;
                var localDef = QBasicValue.DefaultForVariableName(name);
                frame.Locals[name] = localDef;
                return localDef;
            }
        }

        private void SetVariable(string name, QBasicValue value, ExecutionFrame frame, bool forceGlobal = false)
        {
            var coerced = value.CoerceTo(QBasicValue.InferTypeFromName(name));
            lock (_stateLock)
            {
                if (forceGlobal || frame.IsMain || frame.SharedBindings.Contains(name))
                {
                    _globalVars[name] = coerced;
                }
                else
                {
                    frame.Locals[name] = coerced;
                }
            }
        }

        private QBasicValue GetArrayElement(string name, int[] indices)
        {
            lock (_stateLock)
            {
                if (!_arrays.TryGetValue(name, out var arr))
                {
                    arr = new ArrayStorage
                    {
                        Name = name,
                        UpperBounds = indices.Select(_ => 10).ToArray(),
                        ElementType = QBasicValue.InferTypeFromName(name)
                    };
                    _arrays[name] = arr;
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
                    arr = new ArrayStorage
                    {
                        Name = name,
                        UpperBounds = indices.Select(idx => Math.Max(10, idx)).ToArray(),
                        ElementType = QBasicValue.InferTypeFromName(name)
                    };
                    _arrays[name] = arr;
                }
                string key = string.Join(",", indices);
                arr.Cells[key] = value.CoerceTo(arr.ElementType);
            }
        }

        private static QBasicDataType ParseExplicitType(string explicitType, string varName)
        {
            if (string.IsNullOrWhiteSpace(explicitType)) return QBasicValue.InferTypeFromName(varName);
            return explicitType.ToUpperInvariant() switch
            {
                "STRING" => QBasicDataType.String,
                "INTEGER" => QBasicDataType.Integer,
                "LONG" => QBasicDataType.Long,
                "DOUBLE" => QBasicDataType.Double,
                "SINGLE" => QBasicDataType.Single,
                _ => QBasicValue.InferTypeFromName(varName)
            };
        }

        private int MapBasToCSharpLine(int basLine)
        {
            if (_basToCSharpLineMap != null && _basToCSharpLineMap.TryGetValue(basLine, out var csLines) && csLines.Count > 0)
                return csLines[0];
            return 0;
        }

        /// <summary>
        /// Builds a live "Behind the Scenes" snapshot of the simulated PC's memory, variables,
        /// video RAM, call stack, and disk I/O for the Web Studio inspector panel.
        /// </summary>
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
                    int elemCount = arr.UpperBounds.Aggregate(1, (acc, ub) => acc * (ub + 1));
                    int sz = elemCount * 4;
                    dataBytes += sz;
                    vars.Add(new VariableInspectItem
                    {
                        Name = $"{arr.Name}({string.Join(",", arr.UpperBounds)})",
                        BasicType = $"ARRAY<{QBasicValue.TypeDisplayName(arr.ElementType)}>",
                        Scope = "HEAP",
                        ValueDisplay = $"{arr.Cells.Count} assigned / {elemCount} slots",
                        EstimatedBytes = sz,
                        VirtualOffset = $"ES:{offset:X4}h"
                    });
                    offset += sz;
                }
            }

            int programCodeBytes = Math.Max(1024, Encoding.UTF8.GetByteCount(_program.SourceText ?? string.Empty));
            int stackBytes = Math.Max(2048, stack.Count * 128 + 2048);
            int biosDosBytes = 65536;    // 64 KB BIOS/IVT + MS-DOS kernel
            int qbRuntimeBytes = 147456; // ~144 KB QBasic 1.1 runtime + interpreter engine
            int usedConventional = Math.Min(655360, biosDosBytes + qbRuntimeBytes + programCodeBytes + dataBytes + stackBytes);

            var monitor = _host.Config.ActiveMonitor;
            var modeSpec = _host.Screen.ModeSpec;
            int bytesPerPage = _host.Screen.CalculateBytesPerPage();
            int vramUsed = _host.Screen.CalculateVideoMemoryBytes();
            int vramCap = monitor.VideoRamKb * 1024;
            string effectiveSegment = modeSpec.IsGraphics ? modeSpec.SegmentAddress : monitor.SegmentAddress;
            bool adapterCompatible = monitor.SupportedScreenModes.Contains(_host.Screen.ScreenModeNumber);
            int gfxCount = _host.Screen.SnapshotGraphicsCommands().Count;

            var segments = new List<MemorySegmentInfo>
            {
                new MemorySegmentInfo { Name = "BIOS & MS-DOS Kernel", AddressRange = "0000:0000 - 0FFF:FFFF", SizeBytes = biosDosBytes, UsedBytes = biosDosBytes, Category = "System", Detail = "Interrupt Vector Table, BIOS Data Area, DOS 5.0 kernel & buffers" },
                new MemorySegmentInfo { Name = "QBasic 1.1 Runtime", AddressRange = "1000:0000 - 33FF:FFFF", SizeBytes = qbRuntimeBytes, UsedBytes = qbRuntimeBytes, Category = "Runtime", Detail = "Tokenized p-code runtime, floating-point emulator, I/O drivers" },
                new MemorySegmentInfo { Name = "Program Code Segment", AddressRange = "3400:0000 - 4FFF:FFFF", SizeBytes = programCodeBytes, UsedBytes = programCodeBytes, Category = "Code", Detail = $"{_program.Name} ({_program.SourceLines.Length} lines, {_program.Procedures.Count} SUB/FUNCTIONs)" },
                new MemorySegmentInfo { Name = "DGROUP (Vars & Stack)", AddressRange = "5000:0000 - 5FFF:FFFF", SizeBytes = 65536, UsedBytes = Math.Min(65536, dataBytes + stackBytes), Category = "Data", Detail = $"{vars.Count} live variables/arrays ({dataBytes:N0} B) + stack ({stackBytes:N0} B)" },
                new MemorySegmentInfo { Name = "Free Conventional RAM", AddressRange = "6000:0000 - 9FFF:FFFF", SizeBytes = Math.Max(0, 655360 - usedConventional), UsedBytes = 0, Category = "Free", Detail = "Available for dynamic strings, arrays, and SHELL buffers" },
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
                ActivePage = _host.Screen.ActivePage,
                VisualPage = _host.Screen.VisualPage,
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
