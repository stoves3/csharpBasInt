using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using stoves3.basInt.csharp.basFuncs;

namespace stoves3.basInt.csharp.conversion
{
    public class TranspileResult
    {
        public string ProgramClassName { get; init; }
        public string CSharpCode { get; init; }
        public string[] CSharpLines { get; init; }
        public Dictionary<int, List<int>> BasToCSharpLineMap { get; } = new Dictionary<int, List<int>>();
        public Dictionary<int, int> CSharpToBasLineMap { get; } = new Dictionary<int, int>();
    }

    /// <summary>
    /// Converts a parsed QBasicProgram AST into clean, idiomatic, runnable C# code
    /// targeting the shared QBasic .NET middleware, while recording exact bidirectional
    /// BAS &lt;-&gt; C# line mappings for side-by-side inspection and paused execution tracking.
    /// </summary>
    public class QBasicToCSharpTranspiler
    {
        private readonly QBasicProgram _program;
        private readonly List<string> _lines = new List<string>();
        private readonly Dictionary<int, List<int>> _basToCs = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, int> _csToBas = new Dictionary<int, int>();
        private readonly HashSet<string> _sharedVarNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _stringArrayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _indent;

        private QBasicToCSharpTranspiler(QBasicProgram program)
        {
            _program = program;
        }

        public static TranspileResult Transpile(QBasicProgram program)
        {
            var transpiler = new QBasicToCSharpTranspiler(program);
            return transpiler.Generate();
        }

        private TranspileResult Generate()
        {
            string className = SanitizeClassName(_program.Name);
            CollectSharedAndMainVariables();

            EmitLine("using System;", 0);
            EmitLine("using System.Collections.Generic;", 0);
            EmitLine("", 0);
            EmitLine("namespace GeneratedQBasicApp", 0);
            EmitLine("{", 0);
            _indent++;
            EmitLine($"/// <summary>Transpiled from {_program.Name} by csharpBasInt (.NET QBasic Transpiler)</summary>", 0);
            EmitLine($"public class {className} : QBasicProgramBase", 0);
            EmitLine("{", 0);
            _indent++;

            // Emit User-Defined Types (TYPE ... END TYPE)
            if (_program.UserTypes.Count > 0)
            {
                EmitLine("// User-Defined Types (QBasic TYPE ... END TYPE)", 0);
                foreach (var udt in _program.UserTypes.Values.OrderBy(u => u.StartLine))
                {
                    EmitLine($"public class {SanitizeIdentifier(udt.Name)}", udt.StartLine);
                    EmitLine("{", udt.StartLine);
                    _indent++;
                    foreach (var f in udt.Fields)
                    {
                        string ft = f.TypeName.Equals("STRING", StringComparison.OrdinalIgnoreCase) ? "string" : "double";
                        string fdef = ft == "string" ? "\"\"" : "0";
                        EmitLine($"public {ft} {SanitizeVar(f.Name)} = {fdef};", udt.StartLine);
                    }
                    _indent--;
                    EmitLine("}", udt.EndLine);
                }
                EmitLine("", 0);
            }

            // Emit embedded QBasic DATA table (available to READ / RESTORE as numeric, hex sprite, or string data)
            if (_program.DataItems.Count > 0)
            {
                EmitEmbeddedDataTable();
            }

            // Emit shared/module fields
            if (_sharedVarNames.Count > 0)
            {
                EmitLine("// Module-level & SHARED QBasic variables", 0);
                foreach (var v in _sharedVarNames.Where(n => !n.Contains('.')).OrderBy(x => x))
                {
                    var t = _program.ResolveDefaultType(v);
                    string csType = t == QBasicDataType.String ? "string" : "double";
                    string def = t == QBasicDataType.String ? "\"\"" : "0";
                    EmitLine($"private {csType} {SanitizeVar(v)} = {def};", 0);
                }
                EmitLine("", 0);
            }

            // Emit Run() for main module
            EmitLine("public override void Run()", 0);
            EmitLine("{", 0);
            _indent++;
            if (_program.DataItems.Count > 0)
            {
                EmitLine(_program.DataLabelOffsets.Count > 0
                    ? "INIT_DATA(_dataTable, _dataLabelOffsets);"
                    : "INIT_DATA(_dataTable);", 0);
            }
            EmitStatementList(_program.MainStatements, isMain: true, localVars: new HashSet<string>(StringComparer.OrdinalIgnoreCase), declaredLabels: CollectLabels(_program.MainStatements));
            EmitLine("_PROGRAM_END: ;", 0);
            _indent--;
            EmitLine("}", 0);

            // Emit each SUB / FUNCTION
            foreach (var proc in _program.Procedures.Values.OrderBy(p => p.StartLine))
            {
                EmitLine("", 0);
                var localVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var procShared = CollectProcedureShared(proc.Body);
                string retType = proc.IsFunction
                    ? (QBasicValue.InferTypeFromName(proc.Name) == QBasicDataType.String ? "string" : "double")
                    : "void";
                var paramDecls = proc.Parameters.Select(p =>
                {
                    localVars.Add(p);
                    string pt = QBasicValue.InferTypeFromName(p) == QBasicDataType.String ? "string" : "double";
                    return $"{pt} {SanitizeVar(p)}";
                });

                EmitLine($"private {retType} {SanitizeIdentifier(proc.Name)}({string.Join(", ", paramDecls)})", proc.StartLine);
                EmitLine("{", proc.StartLine);
                _indent++;

                // Declare local variables used inside this SUB/FUNCTION
                var usedLocals = CollectAssignedVars(proc.Body)
                    .Where(v => !procShared.Contains(v) && !localVars.Contains(v))
                    .OrderBy(v => v)
                    .ToList();
                if (proc.IsFunction)
                {
                    string fDef = retType == "string" ? "\"\"" : "0";
                    EmitLine($"{retType} {SanitizeVar(proc.Name)} = {fDef};", proc.StartLine);
                    localVars.Add(proc.Name);
                }
                foreach (var lv in usedLocals)
                {
                    var t = QBasicValue.InferTypeFromName(lv);
                    string csType = t == QBasicDataType.String ? "string" : "double";
                    string def = t == QBasicDataType.String ? "\"\"" : "0";
                    EmitLine($"{csType} {SanitizeVar(lv)} = {def};", proc.StartLine);
                    localVars.Add(lv);
                }

                EmitStatementList(proc.Body, isMain: false, localVars: localVars, declaredLabels: CollectLabels(proc.Body));

                if (proc.IsFunction)
                {
                    EmitLine($"return {SanitizeVar(proc.Name)};", proc.EndLine);
                }
                _indent--;
                EmitLine("}", proc.EndLine);
            }

            _indent--;
            EmitLine("}", 0);
            _indent--;
            EmitLine("}", 0);

            var result = new TranspileResult
            {
                ProgramClassName = className,
                CSharpCode = string.Join(Environment.NewLine, _lines),
                CSharpLines = _lines.ToArray()
            };
            foreach (var kv in _basToCs) result.BasToCSharpLineMap[kv.Key] = kv.Value;
            foreach (var kv in _csToBas) result.CSharpToBasLineMap[kv.Key] = kv.Value;
            return result;
        }

        private void EmitStatementList(List<BasStatement> stmts, bool isMain, HashSet<string> localVars, HashSet<string> declaredLabels)
        {
            // Check if this list uses GOSUB/RETURN (e.g., LEFTPICTURE1, PAUSE1)
            bool hasGosub = ContainsGosub(stmts);
            var gosubSubLabels = hasGosub ? FindGosubTargets(stmts) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Split off trailing GOSUB subroutines into C# local functions if present!
            if (hasGosub && gosubSubLabels.Count > 0)
            {
                EmitWithGosubLocalFunctions(stmts, gosubSubLabels);
                return;
            }

            foreach (var s in stmts)
            {
                EmitStatement(s, gosubSubLabels);
            }
        }

        private void EmitWithGosubLocalFunctions(List<BasStatement> stmts, HashSet<string> gosubLabels)
        {
            // Emit main flow skipping inline GOSUB label blocks, then emit each GOSUB target as a C# local function
            var extractedBlocks = new Dictionary<string, List<BasStatement>>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            while (i < stmts.Count)
            {
                if (stmts[i] is LabelStmt lbl && gosubLabels.Contains(lbl.LabelName))
                {
                    var block = new List<BasStatement>();
                    i++;
                    while (i < stmts.Count)
                    {
                        if (stmts[i] is ReturnStmt)
                        {
                            i++;
                            break;
                        }
                        if (stmts[i] is LabelStmt nextLbl && !gosubLabels.Contains(nextLbl.LabelName))
                        {
                            break;
                        }
                        block.Add(stmts[i]);
                        i++;
                    }
                    extractedBlocks[lbl.LabelName] = block;
                }
                else
                {
                    EmitStatement(stmts[i], gosubLabels);
                    i++;
                }
            }

            if (extractedBlocks.Count > 0)
            {
                EmitLine("", 0);
                EmitLine("// Local C# functions generated from QBasic GOSUB subroutines", 0);
                foreach (var kv in extractedBlocks)
                {
                    int firstLine = kv.Value.FirstOrDefault()?.SourceLine ?? 0;
                    EmitLine($"void GOSUB_{SanitizeIdentifier(kv.Key)}()", firstLine);
                    EmitLine("{", firstLine);
                    _indent++;
                    foreach (var bs in kv.Value) EmitStatement(bs, gosubLabels);
                    _indent--;
                    EmitLine("}", firstLine);
                }
            }
        }

        private void EmitStatement(BasStatement stmt, HashSet<string> gosubLabels)
        {
            int line = stmt.SourceLine;
            switch (stmt)
            {
                case LabelStmt lbl:
                    EmitLine($"{SanitizeLabel(lbl.LabelName)}: ;", line);
                    break;

                case SharedStmt sh:
                    EmitLine($"// SHARED {string.Join(", ", sh.VariableNames)}", line);
                    break;

                case DimStmt dim:
                    EmitLine($"// DIM {string.Join(", ", dim.Declarations.Select(d => d.Name))}", line);
                    break;

                case ConstStmt c:
                    if (c.Definitions.Count > 0)
                    {
                        foreach (var (cName, cVal) in c.Definitions)
                            EmitLine($"var {SanitizeVar(cName)} = {EmitExpr(cVal)};", line);
                    }
                    else
                    {
                        EmitLine($"var {SanitizeVar(c.Name)} = {EmitExpr(c.Value)};", line);
                    }
                    break;

                case AssignStmt a:
                    if (a.ArrayIndices != null && a.ArrayIndices.Count > 0)
                    {
                        EmitLine($"SET_ARRAY(\"{a.VariableName}\", {EmitExpr(a.Value)}, {string.Join(", ", a.ArrayIndices.Select(EmitExpr))});", line);
                    }
                    else
                    {
                        EmitLine($"{SanitizeVar(a.VariableName)} = {EmitExpr(a.Value)};", line);
                    }
                    break;

                case ClsStmt:
                    EmitLine("CLS();", line);
                    break;

                case ScreenStmt scr:
                    if (scr.ActivePage != null || scr.VisualPage != null)
                        EmitLine($"SCREEN({(scr.Mode != null ? EmitExpr(scr.Mode) : "0")}, {(scr.ColorSwitch != null ? EmitExpr(scr.ColorSwitch) : "0")}, {(scr.ActivePage != null ? EmitExpr(scr.ActivePage) : "0")}, {(scr.VisualPage != null ? EmitExpr(scr.VisualPage) : "0")});", line);
                    else
                        EmitLine($"SCREEN({(scr.Mode != null ? EmitExpr(scr.Mode) : "0")}, {(scr.ColorSwitch != null ? EmitExpr(scr.ColorSwitch) : "0")});", line);
                    break;

                case PcopyStmt pcopy:
                    EmitLine($"PCOPY({(pcopy.SourcePage != null ? EmitExpr(pcopy.SourcePage) : "0")}, {(pcopy.DestPage != null ? EmitExpr(pcopy.DestPage) : "0")}); // Copies VRAM page source -> dest (multi-page swap)", line);
                    break;

                case ColorStmt col:
                    if (col.Background != null)
                        EmitLine($"COLOR({(col.Foreground != null ? EmitExpr(col.Foreground) : "null")}, {EmitExpr(col.Background)});", line);
                    else
                        EmitLine($"COLOR({(col.Foreground != null ? EmitExpr(col.Foreground) : "7")});", line);
                    break;

                case LocateStmt loc:
                    if (loc.Cursor != null)
                        EmitLine($"LOCATE({(loc.Row != null ? EmitExpr(loc.Row) : "null")}, {(loc.Column != null ? EmitExpr(loc.Column) : "null")}, {EmitExpr(loc.Cursor)});", line);
                    else
                        EmitLine($"LOCATE({(loc.Row != null ? EmitExpr(loc.Row) : "null")}, {(loc.Column != null ? EmitExpr(loc.Column) : "null")});", line);
                    break;

                case WidthStmt w:
                    EmitLine($"WIDTH({(w.Columns != null ? EmitExpr(w.Columns) : "80")}, {(w.Rows != null ? EmitExpr(w.Rows) : "25")});", line);
                    break;

                case MidAssignStmt midA:
                {
                    string tName = SanitizeVar(midA.Target.VariableName);
                    string lenArg = midA.LengthExpr != null ? EmitExpr(midA.LengthExpr) : "null";
                    EmitLine($"{tName} = MID_ASSIGN({tName}, {EmitExpr(midA.StartExpr)}, {lenArg}, {EmitExpr(midA.ValueExpr)});", line);
                    break;
                }

                case ViewPrintStmt vp:
                    EmitLine($"VIEW_PRINT({(vp.TopRow != null ? EmitExpr(vp.TopRow) : "1")}, {(vp.BottomRow != null ? EmitExpr(vp.BottomRow) : "25")});", line);
                    break;

                case ViewGraphicsStmt vg:
                    if (vg.IsReset)
                        EmitLine("VIEW_SCREEN_RESET();", line);
                    else
                        EmitLine($"VIEW_SCREEN({EmitExpr(vg.X1)}, {EmitExpr(vg.Y1)}, {EmitExpr(vg.X2)}, {EmitExpr(vg.Y2)}, {(vg.IsScreenCoords ? "true" : "false")});", line);
                    break;

                case SeekStmt sk:
                    EmitLine($"SEEK({EmitExpr(sk.FileHandle)}, {EmitExpr(sk.PositionExpr)});", line);
                    break;

                case GetFileStmt gf:
                    EmitLine($"GET_FILE({EmitExpr(gf.FileHandle)}, {(gf.RecordPosition != null ? EmitExpr(gf.RecordPosition) : "null")}, ref {(gf.Target != null ? SanitizeVar(gf.Target.VariableName) : "_tmp")});", line);
                    break;

                case PutFileStmt pf:
                    EmitLine($"PUT_FILE({EmitExpr(pf.FileHandle)}, {(pf.RecordPosition != null ? EmitExpr(pf.RecordPosition) : "null")}, {(pf.Target != null ? SanitizeVar(pf.Target.VariableName) : "0")});", line);
                    break;

                case PrintStmt p:
                    EmitPrint(p, line);
                    break;

                case InputStmt inp:
                {
                    string promptLit = EscapeString(inp.Prompt ?? string.Empty);
                    string targets = string.Join(", ", inp.TargetVariables.Select(SanitizeVar));
                    if (inp.TargetVariables.Count == 1)
                    {
                        string v = inp.TargetVariables[0];
                        var t = QBasicValue.InferTypeFromName(v);
                        string fn = t == QBasicDataType.String ? "INPUT_STR" : "INPUT_NUM";
                        EmitLine($"{SanitizeVar(v)} = {fn}({promptLit}, {(inp.ShowQuestionMark ? "true" : "false")});", line);
                    }
                    else if (inp.TargetVariables.Count > 1)
                    {
                        EmitLine($"// Multi-variable INPUT into {targets}", line);
                        foreach (var v in inp.TargetVariables)
                        {
                            var t = QBasicValue.InferTypeFromName(v);
                            string fn = t == QBasicDataType.String ? "INPUT_STR" : "INPUT_NUM";
                            EmitLine($"{SanitizeVar(v)} = {fn}({promptLit}, {(inp.ShowQuestionMark ? "true" : "false")});", line);
                        }
                    }
                    break;
                }

                case SleepStmt sl:
                    EmitLine($"SLEEP({(sl.Seconds != null ? EmitExpr(sl.Seconds) : "0")});", line);
                    break;

                case PlayStmt pl:
                    EmitLine($"PLAY({EmitExpr(pl.MusicString)});", line);
                    break;

                case SoundStmt snd:
                    EmitLine($"SOUND({EmitExpr(snd.Frequency)}, {EmitExpr(snd.DurationTicks)});", line);
                    break;

                case BeepStmt:
                    EmitLine("BEEP();", line);
                    break;

                case GotoStmt g:
                    EmitLine($"goto {SanitizeLabel(g.TargetLabel)};", line);
                    break;

                case GosubStmt gs:
                    if (gosubLabels.Contains(gs.TargetLabel))
                        EmitLine($"GOSUB_{SanitizeIdentifier(gs.TargetLabel)}();", line);
                    else
                        EmitLine($"{SanitizeIdentifier(gs.TargetLabel)}();", line);
                    break;

                case ReturnStmt:
                    EmitLine("return;", line);
                    break;

                case CallStmt call:
                    EmitLine($"{SanitizeIdentifier(call.ProcedureName)}({string.Join(", ", call.Arguments.Select(EmitExpr))});", line);
                    break;

                case IfStmt ifStmt:
                    for (int i = 0; i < ifStmt.Branches.Count; i++)
                    {
                        var br = ifStmt.Branches[i];
                        if (i == 0)
                            EmitLine($"if ({EmitBoolExpr(br.Condition)})", br.SourceLine);
                        else if (br.Condition != null)
                            EmitLine($"else if ({EmitBoolExpr(br.Condition)})", br.SourceLine);
                        else
                            EmitLine("else", br.SourceLine);

                        EmitLine("{", br.SourceLine);
                        _indent++;
                        foreach (var s in br.Statements) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", br.SourceLine);
                    }
                    break;

                case SelectCaseStmt sel:
                {
                    string tempVar = $"_sel_{line}";
                    EmitLine($"var {tempVar} = {EmitExpr(sel.TestExpression)};", line);
                    for (int i = 0; i < sel.Cases.Count; i++)
                    {
                        var cl = sel.Cases[i];
                        if (cl.IsElse)
                        {
                            EmitLine("else", cl.SourceLine);
                        }
                        else
                        {
                            string cond = string.Join(" || ", cl.Matches.Select(m => EmitCaseMatch(tempVar, m)));
                            EmitLine(i == 0 ? $"if ({cond})" : $"else if ({cond})", cl.SourceLine);
                        }
                        EmitLine("{", cl.SourceLine);
                        _indent++;
                        foreach (var s in cl.Statements) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", cl.SourceLine);
                    }
                    break;
                }

                case ForStmt f:
                {
                    string lv = SanitizeVar(f.LoopVar);
                    string step = f.StepExpr != null ? EmitExpr(f.StepExpr) : "1";
                    EmitLine($"for ({lv} = {EmitExpr(f.StartExpr)}; ({step} >= 0 ? {lv} <= {EmitExpr(f.EndExpr)} : {lv} >= {EmitExpr(f.EndExpr)}); {lv} += {step})", line);
                    EmitLine("{", line);
                    _indent++;
                    foreach (var s in f.Body) EmitStatement(s, gosubLabels);
                    _indent--;
                    EmitLine("}", line);
                    break;
                }

                case WhileStmt w:
                    EmitLine($"while ({EmitBoolExpr(w.Condition)})", line);
                    EmitLine("{", line);
                    _indent++;
                    foreach (var s in w.Body) EmitStatement(s, gosubLabels);
                    _indent--;
                    EmitLine("}", line);
                    break;

                case DoLoopStmt d:
                    if (d.PreCondition != null)
                    {
                        string cond = d.PreIsUntil ? $"!({EmitBoolExpr(d.PreCondition)})" : EmitBoolExpr(d.PreCondition);
                        EmitLine($"while ({cond})", line);
                        EmitLine("{", line);
                        _indent++;
                        foreach (var s in d.Body) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", line);
                    }
                    else if (d.PostCondition != null)
                    {
                        string cond = d.PostIsUntil ? $"!({EmitBoolExpr(d.PostCondition)})" : EmitBoolExpr(d.PostCondition);
                        EmitLine("do", line);
                        EmitLine("{", line);
                        _indent++;
                        foreach (var s in d.Body) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine($"}} while ({cond});", line);
                    }
                    else
                    {
                        EmitLine("while (true)", line);
                        EmitLine("{", line);
                        _indent++;
                        foreach (var s in d.Body) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", line);
                    }
                    break;

                case ExitStmt ex:
                    EmitLine(ex.TargetKind is "FOR" or "DO" ? "break;" : "return;", line);
                    break;

                case EndProgramStmt:
                    EmitLine("END_PROGRAM();", line);
                    break;

                case RandomizeStmt r:
                    EmitLine($"RANDOMIZE({(r.Seed != null ? EmitExpr(r.Seed) : "null")});", line);
                    break;

                case OpenStmt o:
                    EmitLine($"OPEN({EmitExpr(o.FileName)}, \"{o.Mode}\", (int)({EmitExpr(o.Handle)}));", line);
                    break;

                case CloseStmt cl:
                    if (cl.Handles.Count == 0) EmitLine("CLOSE();", line);
                    else foreach (var h in cl.Handles) EmitLine($"CLOSE((int)({EmitExpr(h)}));", line);
                    break;

                case GraphicsStmt g:
                    if (g.Command == "PSET" || g.Command == "PRESET")
                        EmitLine($"{g.Command}({EmitExpr(g.X1)}, {EmitExpr(g.Y1)}, {(g.ColorExpr != null ? EmitExpr(g.ColorExpr) : "null")});", line);
                    else if (g.Command == "LINE")
                        EmitLine($"LINE({(g.X1 != null ? EmitExpr(g.X1) : "null")}, {(g.Y1 != null ? EmitExpr(g.Y1) : "null")}, {EmitExpr(g.X2)}, {EmitExpr(g.Y2)}, {(g.ColorExpr != null ? EmitExpr(g.ColorExpr) : "null")}, \"{g.BoxFlag ?? ""}\");", line);
                    else if (g.Command == "CIRCLE")
                        EmitLine($"CIRCLE({EmitExpr(g.X1)}, {EmitExpr(g.Y1)}, {EmitExpr(g.Radius)}, {(g.ColorExpr != null ? EmitExpr(g.ColorExpr) : "null")});", line);
                    else if (g.Command == "PAINT")
                        EmitLine($"PAINT({EmitExpr(g.X1)}, {EmitExpr(g.Y1)}, {(g.ColorExpr != null ? EmitExpr(g.ColorExpr) : "null")}, {(g.BorderColorExpr != null ? EmitExpr(g.BorderColorExpr) : "null")});", line);
                    break;

                case GetGraphicsStmt gg:
                    EmitLine($"GET_SPRITE({EmitExpr(gg.X1)}, {EmitExpr(gg.Y1)}, {EmitExpr(gg.X2)}, {EmitExpr(gg.Y2)}, \"{gg.ArrayName}\");", line);
                    break;

                case PutGraphicsStmt pg:
                    EmitLine($"PUT_SPRITE({EmitExpr(pg.X)}, {EmitExpr(pg.Y)}, \"{pg.ArrayName}\", \"{pg.Action ?? "XOR"}\");", line);
                    break;

                case DefSegStmt ds:
                    EmitLine($"DEF_SEG({(ds.SegmentExpr != null ? EmitExpr(ds.SegmentExpr) : "null")});", line);
                    break;

                case BsaveStmt bs:
                    EmitLine($"BSAVE({EmitExpr(bs.FileName)}, {EmitExpr(bs.OffsetExpr)}, {EmitExpr(bs.LengthExpr)});", line);
                    break;

                case BloadStmt bl:
                    EmitLine($"BLOAD({EmitExpr(bl.FileName)}, {(bl.OffsetExpr != null ? EmitExpr(bl.OffsetExpr) : "0")});", line);
                    break;

                case PokeStmt pk:
                    EmitLine($"POKE({EmitExpr(pk.AddressExpr)}, {EmitExpr(pk.ValueExpr)});", line);
                    break;

                case OutStmt oStmt:
                    EmitLine($"OUT({EmitExpr(oStmt.PortExpr)}, {EmitExpr(oStmt.ValueExpr)});", line);
                    break;

                case ReadStmt r:
                {
                    var targets = r.Targets.Count > 0
                        ? r.Targets
                        : r.TargetVariables.Select(v => new AssignTarget { VariableName = v }).ToList();
                    foreach (var t in targets)
                    {
                        bool isStr = IsStringTarget(t);
                        string readCall = isStr ? "READ_STR()" : "READ_NUM()";
                        if (t.ArrayIndices != null && t.ArrayIndices.Count > 0)
                        {
                            EmitLine($"SET_ARRAY(\"{t.VariableName}\", {readCall}, {string.Join(", ", t.ArrayIndices.Select(EmitExpr))});", line);
                        }
                        else if (!string.IsNullOrEmpty(t.MemberField))
                        {
                            EmitLine($"{SanitizeVar(t.VariableName)}.{SanitizeVar(t.MemberField)} = {readCall};", line);
                        }
                        else
                        {
                            EmitLine($"{SanitizeVar(t.VariableName)} = {readCall};", line);
                        }
                    }
                    break;
                }

                case RestoreStmt rest:
                    EmitLine(string.IsNullOrEmpty(rest.TargetLabel)
                        ? "RESTORE();"
                        : $"RESTORE(\"{rest.TargetLabel}\");", line);
                    break;

                case DataStmt data:
                    EmitLine($"// DATA block loaded into _dataTable[{data.StartOffset}..{data.StartOffset + Math.Max(0, data.Items.Count - 1)}] ({data.Items.Count} item{(data.Items.Count == 1 ? "" : "s")})", line);
                    break;

                case RunProgramStmt rp:
                    EmitLine($"RUN_PROGRAM({(rp.TargetProgram != null ? EmitExpr(rp.TargetProgram) : "\"\"")});", line);
                    break;

                case ShellStmt sh:
                    EmitLine($"SHELL({(sh.CommandExpr != null ? EmitExpr(sh.CommandExpr) : "\"\"")});", line);
                    break;

                default:
                    if (!string.IsNullOrWhiteSpace(stmt.SourcePreview))
                        EmitLine($"// {stmt.SourcePreview}", line);
                    break;
            }
        }

        private void EmitPrint(PrintStmt p, int line)
        {
            if (p.Items.Count == 0)
            {
                EmitLine("PRINT_LINE();", line);
                return;
            }

            var parts = new List<string>();
            foreach (var item in p.Items)
            {
                if (item.Expression != null)
                {
                    if (item.IsTabCall) parts.Add($"PRINT_TAB((int)({EmitExpr(item.Expression)}));");
                    else if (item.IsSpcCall) parts.Add($"PRINT_RAW(new string(' ', (int)({EmitExpr(item.Expression)})));");
                    else parts.Add($"PRINT_VAL({EmitExpr(item.Expression)});");
                }
                if (item.Separator == ",") parts.Add("PRINT_ZONE();");
            }
            if (!p.SuppressNewLine) parts.Add("PRINT_LINE();");

            EmitLine(string.Join(" ", parts), line);
        }

        private string EmitCaseMatch(string tempVar, CaseMatch m)
        {
            if (m.RangeEnd != null)
                return $"({tempVar} >= {EmitExpr(m.Value)} && {tempVar} <= {EmitExpr(m.RangeEnd)})";
            string op = (m.ComparisonOp ?? "=") switch
            {
                "=" => "==",
                "<>" => "!=",
                var other => other
            };
            return $"({tempVar} {op} {EmitExpr(m.Value)})";
        }

        private string EmitBoolExpr(BasExpr expr)
        {
            if (expr is BinaryExpr b && b.Operator is "=" or "<>" or "<" or "<=" or ">" or ">=" or "AND" or "OR")
            {
                return EmitExpr(expr);
            }
            return $"IS_TRUE({EmitExpr(expr)})";
        }

        private string EmitExpr(BasExpr expr)
        {
            switch (expr)
            {
                case NumberLiteralExpr n:
                    return n.Value.ToString(CultureInfo.InvariantCulture);
                case StringLiteralExpr s:
                    return EscapeString(s.Value);
                case VariableExpr v:
                    return SanitizeVar(v.Name);
                case MemberAccessExpr ma:
                    return $"{EmitExpr(ma.Target)}.{SanitizeVar(ma.FieldName)}";
                case ByValExpr bv:
                    return EmitExpr(bv.Inner);
                case UnaryExpr u:
                    return u.Operator == "NOT"
                        ? $"!IS_TRUE({EmitExpr(u.Operand)})"
                        : $"({u.Operator}{EmitExpr(u.Operand)})";
                case BinaryExpr b:
                {
                    string l = EmitExpr(b.Left);
                    string r = EmitExpr(b.Right);
                    return b.Operator switch
                    {
                        "=" => $"({l} == {r})",
                        "<>" => $"({l} != {r})",
                        "AND" => $"({EmitBoolExpr(b.Left)} && {EmitBoolExpr(b.Right)})",
                        "OR" => $"({EmitBoolExpr(b.Left)} || {EmitBoolExpr(b.Right)})",
                        "^" => $"Math.Pow({l}, {r})",
                        "\\" => $"((int)({l}) / (int)({r}))",
                        "MOD" => $"((int)({l}) % (int)({r}))",
                        _ => $"({l} {b.Operator} {r})"
                    };
                }
                case CallOrArrayExpr call:
                {
                    string upper = call.Name.ToUpperInvariant();
                    var args = string.Join(", ", call.Arguments.Select(EmitExpr));
                    if (QBasicLibrary.IsBuiltInFunction(upper))
                    {
                        return $"{SanitizeBuiltIn(upper)}({args})";
                    }
                    return $"{SanitizeIdentifier(upper)}({args})";
                }
                default:
                    return "0";
            }
        }

        private void EmitLine(string text, int basLine)
        {
            string indented = string.IsNullOrEmpty(text) ? string.Empty : new string(' ', _indent * 4) + text;
            _lines.Add(indented);
            int csLine = _lines.Count;
            if (basLine > 0)
            {
                if (!_basToCs.TryGetValue(basLine, out var list))
                {
                    list = new List<int>();
                    _basToCs[basLine] = list;
                }
                list.Add(csLine);
                _csToBas[csLine] = basLine;
            }
        }

        private void EmitEmbeddedDataTable()
        {
            EmitLine($"// Embedded QBasic DATA table ({_program.DataItems.Count:N0} items — loaded at runtime for READ / RESTORE & raw sprite arrays)", 0);
            EmitLine("private static readonly object[] _dataTable = new object[]", 0);
            EmitLine("{", 0);
            _indent++;
            const int perLine = 8;
            for (int i = 0; i < _program.DataItems.Count; i += perLine)
            {
                var chunk = new List<string>();
                int end = Math.Min(_program.DataItems.Count, i + perLine);
                for (int j = i; j < end; j++)
                {
                    object item = _program.DataItems[j];
                    if (item is double d)
                    {
                        if (Math.Abs(d - Math.Truncate(d)) < 1e-10 && d >= 0 && d <= 65535)
                            chunk.Add($"0x{(int)d:X4}");
                        else
                            chunk.Add(d.ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        chunk.Add(EscapeString(item?.ToString() ?? string.Empty));
                    }
                }
                string suffix = end < _program.DataItems.Count ? "," : "";
                EmitLine(string.Join(", ", chunk) + suffix, 0);
            }
            _indent--;
            EmitLine("};", 0);

            if (_program.DataLabelOffsets.Count > 0)
            {
                EmitLine("private static readonly Dictionary<string, int> _dataLabelOffsets = new(StringComparer.OrdinalIgnoreCase)", 0);
                EmitLine("{", 0);
                _indent++;
                int idx = 0;
                foreach (var kv in _program.DataLabelOffsets.OrderBy(k => k.Value))
                {
                    idx++;
                    string comma = idx < _program.DataLabelOffsets.Count ? "," : "";
                    EmitLine($"[{EscapeString(kv.Key)}] = {kv.Value}{comma}", 0);
                }
                _indent--;
                EmitLine("};", 0);
            }
            EmitLine("", 0);
        }

        private bool IsStringTarget(AssignTarget target)
        {
            if (target == null) return false;
            if (!string.IsNullOrEmpty(target.MemberField))
                return _program.ResolveDefaultType(target.MemberField) == QBasicDataType.String;
            if (target.ArrayIndices != null && target.ArrayIndices.Count > 0 && _stringArrayNames.Contains(target.VariableName))
                return true;
            return _program.ResolveDefaultType(target.VariableName) == QBasicDataType.String;
        }

        private void CollectSharedAndMainVariables()
        {
            foreach (var v in CollectAssignedVars(_program.MainStatements))
                _sharedVarNames.Add(v);
            CollectStringArrayDeclarations(_program.MainStatements);
            foreach (var proc in _program.Procedures.Values)
            {
                foreach (var v in CollectProcedureShared(proc.Body))
                    _sharedVarNames.Add(v);
                CollectStringArrayDeclarations(proc.Body);
            }
        }

        private void CollectStringArrayDeclarations(IEnumerable<BasStatement> stmts)
        {
            foreach (var s in stmts)
            {
                if (s is DimStmt dim)
                {
                    foreach (var d in dim.Declarations)
                    {
                        if (d.Dimensions.Count > 0 &&
                            (string.Equals(d.ExplicitType, "STRING", StringComparison.OrdinalIgnoreCase) ||
                             d.Name.EndsWith("$", StringComparison.Ordinal)))
                        {
                            _stringArrayNames.Add(d.Name);
                        }
                    }
                }
            }
        }

        private static HashSet<string> CollectProcedureShared(List<BasStatement> body)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in body)
            {
                if (s is SharedStmt sh) foreach (var v in sh.VariableNames) set.Add(v);
                else if (s is DimStmt d && d.IsShared) foreach (var decl in d.Declarations) set.Add(decl.Name);
            }
            return set;
        }

        private static HashSet<string> CollectAssignedVars(List<BasStatement> stmts)
        {
            var vars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(IEnumerable<BasStatement> list)
            {
                foreach (var s in list)
                {
                    switch (s)
                    {
                        case AssignStmt a when a.ArrayIndices == null: vars.Add(a.VariableName); break;
                        case InputStmt inp: foreach (var v in inp.TargetVariables) vars.Add(v); break;
                        case ForStmt f: vars.Add(f.LoopVar); Walk(f.Body); break;
                        case WhileStmt w: Walk(w.Body); break;
                        case DoLoopStmt d: Walk(d.Body); break;
                        case IfStmt i: foreach (var b in i.Branches) Walk(b.Statements); break;
                        case SelectCaseStmt sc: foreach (var c in sc.Cases) Walk(c.Statements); break;
                        case ReadStmt r:
                            foreach (var t in r.Targets)
                                if (t.ArrayIndices == null || t.ArrayIndices.Count == 0) vars.Add(t.VariableName);
                            if (r.Targets.Count == 0)
                                foreach (var v in r.TargetVariables) vars.Add(v);
                            break;
                    }
                }
            }
            Walk(stmts);
            return vars;
        }

        private static HashSet<string> CollectLabels(List<BasStatement> stmts)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in stmts) if (s is LabelStmt l) set.Add(l.LabelName);
            return set;
        }

        private static bool ContainsGosub(List<BasStatement> stmts)
        {
            foreach (var s in stmts)
            {
                if (s is GosubStmt) return true;
                if (s is IfStmt i && i.Branches.Any(b => ContainsGosub(b.Statements))) return true;
                if (s is SelectCaseStmt sc && sc.Cases.Any(c => ContainsGosub(c.Statements))) return true;
                if (s is ForStmt f && ContainsGosub(f.Body)) return true;
            }
            return false;
        }

        private static HashSet<string> FindGosubTargets(List<BasStatement> stmts)
        {
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(IEnumerable<BasStatement> list)
            {
                foreach (var s in list)
                {
                    if (s is GosubStmt g) targets.Add(g.TargetLabel);
                    else if (s is IfStmt i) foreach (var b in i.Branches) Walk(b.Statements);
                    else if (s is SelectCaseStmt sc) foreach (var c in sc.Cases) Walk(c.Statements);
                    else if (s is ForStmt f) Walk(f.Body);
                }
            }
            Walk(stmts);
            return targets;
        }

        public static string SanitizeClassName(string fileName)
        {
            string baseName = System.IO.Path.GetFileNameWithoutExtension(fileName ?? "QBasicProgram");
            string cleaned = Regex.Replace(baseName, @"[^A-Za-z0-9_]", "_");
            if (string.IsNullOrEmpty(cleaned) || char.IsDigit(cleaned[0])) cleaned = "Bas_" + cleaned;
            return cleaned;
        }

        private static string SanitizeVar(string name)
        {
            string suffix = name.EndsWith("$") ? "_str"
                : name.EndsWith("%") ? "_int"
                : name.EndsWith("&") ? "_lng"
                : name.EndsWith("#") ? "_dbl"
                : name.EndsWith("!") ? "_sng"
                : "";
            string core = name.TrimEnd('$', '%', '&', '#', '!');
            core = Regex.Replace(core, @"[^A-Za-z0-9_]", "_");
            string full = core + suffix;
            return CSharpReserved.Contains(full) ? "@" + full : full;
        }

        private static string SanitizeIdentifier(string name)
        {
            string core = Regex.Replace(name.TrimEnd('$', '%', '&', '#', '!'), @"[^A-Za-z0-9_]", "_");
            if (string.IsNullOrEmpty(core) || char.IsDigit(core[0])) core = "P_" + core;
            return CSharpReserved.Contains(core) ? "QB_" + core : core;
        }

        private static string SanitizeLabel(string label)
        {
            string core = Regex.Replace(label ?? "LBL", @"[^A-Za-z0-9_]", "_");
            return "LBL_" + core;
        }

        private static string SanitizeBuiltIn(string fn) => fn.Replace("$", "_STR");

        private static string EscapeString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? string.Empty)
            {
                sb.Append(c switch
                {
                    '\\' => "\\\\",
                    '"' => "\\\"",
                    '\r' => "\\r",
                    '\n' => "\\n",
                    '\t' => "\\t",
                    _ => c.ToString()
                });
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static readonly HashSet<string> CSharpReserved = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while"
        };
    }
}
