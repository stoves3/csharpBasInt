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
        private readonly HashSet<string> _arrayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _constNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _constStringNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _explicitStringVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _emittedConstFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _udtVarTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _arrayUdtTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _currentLocalUdtTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _currentProcParamMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _currentProcLocalDeclared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _currentProcLocalStringVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Stack<string> _loopBreakStack = new Stack<string>();
        private bool _flattenControlFlow;
        private int _flatCounter;
        private BasProcedure _currentProc;
        private int _indent;

        private static string StripTypeSuffix(string name) =>
            string.IsNullOrEmpty(name) ? string.Empty : name.TrimEnd('$', '%', '&', '#', '!');

        private bool IsKnownUdtVar(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return _currentLocalUdtTypes.ContainsKey(name)
                || _udtVarTypes.ContainsKey(name)
                || (_currentProc?.ParameterTypes != null
                    && _currentProc.ParameterTypes.TryGetValue(name, out var pt)
                    && !string.IsNullOrEmpty(pt)
                    && _program.UserTypes.ContainsKey(pt));
        }

        private string ResolveUdtTypeName(string varName)
        {
            if (string.IsNullOrEmpty(varName)) return null;
            if (_currentLocalUdtTypes.TryGetValue(varName, out var lt)) return lt;
            if (_udtVarTypes.TryGetValue(varName, out var gt)) return gt;
            if (_currentProc?.ParameterTypes != null && _currentProc.ParameterTypes.TryGetValue(varName, out var pt) && _program.UserTypes.ContainsKey(pt))
                return pt;
            return null;
        }

        private bool IsUdtFieldRef(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            int dot = name.IndexOf('.');
            if (dot <= 0) return false;
            return IsKnownUdtVar(name[..dot]);
        }

        private string FormatVarRef(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_tmp";
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                string prefix = name[..dot];
                string rest = name[(dot + 1)..];
                if (IsKnownUdtVar(prefix))
                {
                    string udtTypeName = ResolveUdtTypeName(prefix);
                    if (!string.IsNullOrEmpty(udtTypeName) && _program.UserTypes.TryGetValue(udtTypeName, out var udt))
                    {
                        string bareRest = StripTypeSuffix(rest);
                        var matched = udt.Fields.FirstOrDefault(f =>
                            f.Name.Equals(rest, StringComparison.OrdinalIgnoreCase) ||
                            StripTypeSuffix(f.Name).Equals(bareRest, StringComparison.OrdinalIgnoreCase));
                        if (matched != null)
                            return $"{SanitizeVar(prefix)}.{SanitizeVar(matched.Name)}";
                    }
                    return $"{SanitizeVar(prefix)}.{SanitizeVar(rest)}";
                }
            }
            else if (_currentProcParamMap.Count > 0)
            {
                if (_currentProcParamMap.TryGetValue(name, out var exactParam))
                    return exactParam;
                if (!name.EndsWith("$", StringComparison.Ordinal) &&
                    _currentProcParamMap.TryGetValue(StripTypeSuffix(name), out var strippedParam))
                    return strippedParam;
            }
            return SanitizeVar(name);
        }

        private bool IsStringVarOrField(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                string prefix = name[..dot];
                string rest = name[(dot + 1)..];
                string udtTypeName = ResolveUdtTypeName(prefix);
                if (!string.IsNullOrEmpty(udtTypeName) && _program.UserTypes.TryGetValue(udtTypeName, out var udt))
                {
                    string bareRest = StripTypeSuffix(rest);
                    var matched = udt.Fields.FirstOrDefault(f =>
                        f.Name.Equals(rest, StringComparison.OrdinalIgnoreCase) ||
                        StripTypeSuffix(f.Name).Equals(bareRest, StringComparison.OrdinalIgnoreCase));
                    if (matched != null)
                        return !string.IsNullOrEmpty(matched.TypeName) && matched.TypeName.StartsWith("STRING", StringComparison.OrdinalIgnoreCase);
                }
                return rest.EndsWith("$", StringComparison.Ordinal);
            }
            return _currentProcLocalStringVars.Contains(name) || _explicitStringVars.Contains(name) || QBasicValue.InferTypeFromName(name) == QBasicDataType.String;
        }

        private bool IsStringArrayField(string arrayName, string fieldName)
        {
            if (string.IsNullOrEmpty(arrayName) || string.IsNullOrEmpty(fieldName)) return false;
            if (_arrayUdtTypes.TryGetValue(arrayName, out var udtName) &&
                _program.UserTypes.TryGetValue(udtName, out var udt))
            {
                string bare = StripTypeSuffix(fieldName);
                var f = udt.Fields.FirstOrDefault(x =>
                    x.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase) ||
                    StripTypeSuffix(x.Name).Equals(bare, StringComparison.OrdinalIgnoreCase));
                if (f != null)
                    return !string.IsNullOrEmpty(f.TypeName) && f.TypeName.StartsWith("STRING", StringComparison.OrdinalIgnoreCase);
            }
            return fieldName.EndsWith("$", StringComparison.Ordinal);
        }

        private string ResolveParameterCsType(BasProcedure proc, string paramName)
        {
            if (proc?.ParameterTypes != null && proc.ParameterTypes.TryGetValue(paramName, out string explicitType) && !string.IsNullOrWhiteSpace(explicitType))
            {
                if (explicitType.StartsWith("STRING", StringComparison.OrdinalIgnoreCase)) return "string";
                if (_program.UserTypes.ContainsKey(explicitType)) return SanitizeIdentifier(explicitType);
                return "double";
            }
            return QBasicValue.InferTypeFromName(paramName) == QBasicDataType.String ? "string" : "double";
        }

        private string _currentClassName = string.Empty;

        private string SanitizeProcName(string name)
        {
            string id = SanitizeIdentifier(name);
            return !string.IsNullOrEmpty(_currentClassName) && id.Equals(_currentClassName, StringComparison.OrdinalIgnoreCase)
                ? "SUB_" + id
                : id;
        }

        private bool TryFindProcedure(string name, out BasProcedure proc)
        {
            if (string.IsNullOrEmpty(name)) { proc = null; return false; }
            if (_program.Procedures.TryGetValue(name, out proc)) return true;
            string stripped = StripTypeSuffix(name);
            proc = _program.Procedures.Values.FirstOrDefault(p =>
                StripTypeSuffix(p.Name).Equals(stripped, StringComparison.OrdinalIgnoreCase));
            return proc != null;
        }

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
            _currentClassName = className;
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
                        string ft = (!string.IsNullOrEmpty(f.TypeName) && f.TypeName.StartsWith("STRING", StringComparison.OrdinalIgnoreCase)) ? "string" : "double";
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

            // Emit shared/module fields (skip names that collide with SUB/FUNCTION or UDT member paths)
            var emittedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var procMethodNames = new HashSet<string>(_program.Procedures.Keys.Select(SanitizeIdentifier), StringComparer.OrdinalIgnoreCase);
            var fieldCandidates = _sharedVarNames
                .Where(n => !IsUdtFieldRef(n))
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (fieldCandidates.Count > 0 || _udtVarTypes.Count > 0)
            {
                EmitLine("// Module-level & SHARED QBasic variables", 0);
                foreach (var kv in _udtVarTypes.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    string san = SanitizeVar(kv.Key);
                    if (emittedFields.Contains(san) || procMethodNames.Contains(san)) continue;
                    emittedFields.Add(san);
                    EmitLine($"private {SanitizeIdentifier(kv.Value)} {san} = new {SanitizeIdentifier(kv.Value)}();", 0);
                }
                foreach (var v in fieldCandidates)
                {
                    string san = SanitizeVar(v);
                    if (emittedFields.Contains(san) || procMethodNames.Contains(san) || _constNames.Contains(v)) continue;
                    emittedFields.Add(san);
                    var t = _program.ResolveDefaultType(v);
                    string csType = (_explicitStringVars.Contains(v) || t == QBasicDataType.String) ? "string" : "double";
                    string def = csType == "string" ? "\"\"" : "0";
                    EmitLine($"private {csType} {san} = {def};", 0);
                }
                foreach (var cName in _constNames.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string san = SanitizeVar(cName);
                    if (emittedFields.Contains(san) || procMethodNames.Contains(san)) continue;
                    emittedFields.Add(san);
                    _emittedConstFields.Add(san);
                    var t = _program.ResolveDefaultType(cName);
                    string csType = (_constStringNames.Contains(cName) || t == QBasicDataType.String) ? "string" : "double";
                    string def = csType == "string" ? "\"\"" : "0";
                    EmitLine($"private {csType} {san} = {def};", 0);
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
            _currentProc = null;
            _currentLocalUdtTypes.Clear();
            _currentProcParamMap.Clear();
            _currentProcLocalDeclared.Clear();
            _currentProcLocalStringVars.Clear();
            EmitStatementList(_program.MainStatements, isMain: true, localVars: new HashSet<string>(StringComparer.OrdinalIgnoreCase), declaredLabels: CollectLabels(_program.MainStatements));
            EmitLine("_PROGRAM_END: ;", 0);
            _indent--;
            EmitLine("}", 0);

            // Emit each SUB / FUNCTION
            foreach (var proc in _program.Procedures.Values.OrderBy(p => p.StartLine))
            {
                EmitLine("", 0);
                _currentProc = proc;
                _currentLocalUdtTypes.Clear();
                _currentProcParamMap.Clear();
                _currentProcLocalDeclared.Clear();
                _currentProcLocalStringVars.Clear();
                var localVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var emittedLocalSan = _currentProcLocalDeclared;
                var procShared = CollectProcedureShared(proc.Body);
                string retType = proc.IsFunction
                    ? (QBasicValue.InferTypeFromName(proc.Name) == QBasicDataType.String ? "string" : "double")
                    : "void";
                var paramDecls = new List<string>();
                foreach (var p in proc.Parameters)
                {
                    string pt = ResolveParameterCsType(proc, p);
                    string san = SanitizeVar(p);
                    if (!emittedLocalSan.Add(san)) san = $"{san}_{emittedLocalSan.Count}";
                    localVars.Add(p);
                    _currentProcParamMap[p] = san;
                    if (!p.EndsWith("$", StringComparison.Ordinal))
                    {
                        string stripped = StripTypeSuffix(p);
                        if (!string.IsNullOrEmpty(stripped) && !_currentProcParamMap.ContainsKey(stripped))
                            _currentProcParamMap[stripped] = san;
                    }
                    paramDecls.Add($"{pt} {san}");
                }

                EmitLine($"private {retType} {SanitizeProcName(proc.Name)}({string.Join(", ", paramDecls)})", proc.StartLine);
                EmitLine("{", proc.StartLine);
                _indent++;

                if (proc.IsFunction)
                {
                    string fnRetVar = SanitizeVar(proc.Name);
                    if (emittedLocalSan.Add(fnRetVar))
                    {
                        string fDef = retType == "string" ? "\"\"" : "0";
                        EmitLine($"{retType} {fnRetVar} = {fDef};", proc.StartLine);
                    }
                    localVars.Add(proc.Name);
                }

                // Declare local variables used inside this SUB/FUNCTION (deduplicated after sanitization)
                var procLocalStringVars = _currentProcLocalStringVars;
                CollectLocalDimTypes(proc.Body, procLocalStringVars, _currentLocalUdtTypes);
                var usedLocals = CollectAssignedVars(proc.Body)
                    .Where(v =>
                        !procShared.Contains(v) &&
                        !localVars.Contains(v) &&
                        !_currentProcParamMap.ContainsKey(v) &&
                        (!v.EndsWith("$", StringComparison.Ordinal) ? !_currentProcParamMap.ContainsKey(StripTypeSuffix(v)) : true) &&
                        !emittedFields.Contains(SanitizeVar(v)) &&
                        !_constNames.Contains(v) &&
                        !IsUdtFieldRef(v) &&
                        !procMethodNames.Contains(SanitizeIdentifier(v)))
                    .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var lv in usedLocals)
                {
                    string san = SanitizeVar(lv);
                    if (!emittedLocalSan.Add(san)) continue;
                    if (_currentLocalUdtTypes.TryGetValue(lv, out var localUdtType))
                    {
                        string udtCs = SanitizeIdentifier(localUdtType);
                        EmitLine($"{udtCs} {san} = new {udtCs}();", proc.StartLine);
                    }
                    else
                    {
                        var t = QBasicValue.InferTypeFromName(lv);
                        string csType = (procLocalStringVars.Contains(lv) || t == QBasicDataType.String) ? "string" : "double";
                        string def = csType == "string" ? "\"\"" : "0";
                        EmitLine($"{csType} {san} = {def};", proc.StartLine);
                    }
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
            _currentProc = null;
            _currentLocalUdtTypes.Clear();
            _currentProcParamMap.Clear();
            _currentProcLocalDeclared.Clear();
            _currentProcLocalStringVars.Clear();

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

        private static bool HasCrossScopeGoto(List<BasStatement> stmts)
        {
            var scopeStack = new List<HashSet<string>>();
            var allLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var gotos = new List<(string Label, List<HashSet<string>> Visible)>();

            void CollectAll(IEnumerable<BasStatement> list)
            {
                foreach (var s in list)
                {
                    switch (s)
                    {
                        case LabelStmt l: allLabels.Add(l.LabelName); break;
                        case IfStmt i: foreach (var b in i.Branches) CollectAll(b.Statements); break;
                        case SelectCaseStmt sc: foreach (var c in sc.Cases) CollectAll(c.Statements); break;
                        case ForStmt f: CollectAll(f.Body); break;
                        case WhileStmt w: CollectAll(w.Body); break;
                        case DoLoopStmt d: CollectAll(d.Body); break;
                    }
                }
            }
            CollectAll(stmts);
            if (allLabels.Count == 0) return false;

            void Walk(IEnumerable<BasStatement> list)
            {
                var cur = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in list)
                    if (s is LabelStmt l) cur.Add(l.LabelName);
                scopeStack.Add(cur);

                foreach (var s in list)
                {
                    switch (s)
                    {
                        case GotoStmt g:
                            gotos.Add((g.TargetLabel, scopeStack.ToList()));
                            break;
                        case IfStmt i:
                            foreach (var b in i.Branches) Walk(b.Statements);
                            break;
                        case SelectCaseStmt sc:
                            foreach (var c in sc.Cases) Walk(c.Statements);
                            break;
                        case ForStmt f: Walk(f.Body); break;
                        case WhileStmt w: Walk(w.Body); break;
                        case DoLoopStmt d: Walk(d.Body); break;
                    }
                }
                scopeStack.RemoveAt(scopeStack.Count - 1);
            }
            Walk(stmts);

            foreach (var (lbl, visible) in gotos)
            {
                if (!allLabels.Contains(lbl)) continue;
                if (!visible.Any(set => set.Contains(lbl)))
                    return true;
            }
            return false;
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

            bool prevFlatten = _flattenControlFlow;
            _flattenControlFlow = HasCrossScopeGoto(stmts);
            _loopBreakStack.Clear();
            try
            {
                foreach (var s in stmts)
                {
                    EmitStatement(s, gosubSubLabels);
                }
            }
            finally
            {
                _flattenControlFlow = prevFlatten;
                _loopBreakStack.Clear();
            }
        }

        private void EmitWithGosubLocalFunctions(List<BasStatement> stmts, HashSet<string> gosubLabels)
        {
            // Recursively extract GOSUB label blocks (even when nested inside DO / SELECT CASE / IF / FOR / WHILE,
            // such as CHANCE:/BCHANCE: in MS.BAS) without mutating the original AST, then emit each as a C# local function.
            var extractedBlocks = new Dictionary<string, (List<BasStatement> Body, string FallthroughLabel)>(StringComparer.OrdinalIgnoreCase);
            var mainFlow = ExtractGosubBlocks(stmts, gosubLabels, extractedBlocks);

            bool prevFlatten = _flattenControlFlow;
            _flattenControlFlow = HasCrossScopeGoto(mainFlow);
            _loopBreakStack.Clear();
            try
            {
                foreach (var ms in mainFlow) EmitStatement(ms, gosubLabels);
            }
            finally
            {
                _flattenControlFlow = prevFlatten;
                _loopBreakStack.Clear();
            }

            // Guarantee every GOSUB target referenced in this scope has a matching local function
            foreach (var lbl in gosubLabels)
            {
                if (!extractedBlocks.ContainsKey(lbl))
                    extractedBlocks[lbl] = (new List<BasStatement>(), null);
            }

            if (extractedBlocks.Count > 0)
            {
                EmitLine("", 0);
                EmitLine("// Local C# functions generated from QBasic GOSUB subroutines", 0);
                foreach (var kv in extractedBlocks)
                {
                    int firstLine = kv.Value.Body.FirstOrDefault()?.SourceLine ?? 0;
                    EmitLine($"void GOSUB_{SanitizeIdentifier(kv.Key)}()", firstLine);
                    EmitLine("{", firstLine);
                    _indent++;
                    bool prevSubFlatten = _flattenControlFlow;
                    _flattenControlFlow = HasCrossScopeGoto(kv.Value.Body);
                    _loopBreakStack.Clear();
                    try
                    {
                        foreach (var bs in kv.Value.Body) EmitStatement(bs, gosubLabels);
                        if (!string.IsNullOrEmpty(kv.Value.FallthroughLabel))
                            EmitLine($"GOSUB_{SanitizeIdentifier(kv.Value.FallthroughLabel)}();", firstLine);
                    }
                    finally
                    {
                        _flattenControlFlow = prevSubFlatten;
                        _loopBreakStack.Clear();
                    }
                    _indent--;
                    EmitLine("}", firstLine);
                }
            }
        }

        private static List<BasStatement> ExtractGosubBlocks(
            List<BasStatement> stmts,
            HashSet<string> gosubLabels,
            Dictionary<string, (List<BasStatement> Body, string FallthroughLabel)> extractedBlocks)
        {
            var remaining = new List<BasStatement>();
            int i = 0;
            while (i < stmts.Count)
            {
                if (stmts[i] is LabelStmt lbl && gosubLabels.Contains(lbl.LabelName))
                {
                    var block = new List<BasStatement>();
                    string fallthrough = null;
                    i++;
                    while (i < stmts.Count)
                    {
                        if (stmts[i] is ReturnStmt)
                        {
                            i++;
                            break;
                        }
                        if (stmts[i] is LabelStmt nextLbl)
                        {
                            if (gosubLabels.Contains(nextLbl.LabelName))
                                fallthrough = nextLbl.LabelName;
                            break;
                        }
                        block.Add(stmts[i]);
                        i++;
                    }
                    var cleanedBlock = ExtractGosubBlocks(block, gosubLabels, extractedBlocks);
                    if (!extractedBlocks.ContainsKey(lbl.LabelName))
                        extractedBlocks[lbl.LabelName] = (cleanedBlock, fallthrough);
                }
                else
                {
                    remaining.Add(StripNestedGosubBlocks(stmts[i], gosubLabels, extractedBlocks));
                    i++;
                }
            }
            return remaining;
        }

        private static BasStatement StripNestedGosubBlocks(
            BasStatement stmt,
            HashSet<string> gosubLabels,
            Dictionary<string, (List<BasStatement> Body, string FallthroughLabel)> extractedBlocks)
        {
            switch (stmt)
            {
                case IfStmt iff:
                {
                    var clone = new IfStmt { SourceLine = iff.SourceLine, SourcePreview = iff.SourcePreview };
                    foreach (var br in iff.Branches)
                    {
                        var brClone = new IfBranch { Condition = br.Condition, SourceLine = br.SourceLine };
                        brClone.Statements.AddRange(ExtractGosubBlocks(br.Statements, gosubLabels, extractedBlocks));
                        clone.Branches.Add(brClone);
                    }
                    return clone;
                }
                case SelectCaseStmt sc:
                {
                    var clone = new SelectCaseStmt { TestExpression = sc.TestExpression, SourceLine = sc.SourceLine, SourcePreview = sc.SourcePreview };
                    foreach (var cl in sc.Cases)
                    {
                        var clClone = new CaseClause { IsElse = cl.IsElse, SourceLine = cl.SourceLine };
                        clClone.Matches.AddRange(cl.Matches);
                        clClone.Statements.AddRange(ExtractGosubBlocks(cl.Statements, gosubLabels, extractedBlocks));
                        clone.Cases.Add(clClone);
                    }
                    return clone;
                }
                case ForStmt f:
                {
                    var clone = new ForStmt
                    {
                        LoopVar = f.LoopVar,
                        StartExpr = f.StartExpr,
                        EndExpr = f.EndExpr,
                        StepExpr = f.StepExpr,
                        SourceLine = f.SourceLine,
                        SourcePreview = f.SourcePreview
                    };
                    clone.Body.AddRange(ExtractGosubBlocks(f.Body, gosubLabels, extractedBlocks));
                    return clone;
                }
                case WhileStmt w:
                {
                    var clone = new WhileStmt { Condition = w.Condition, SourceLine = w.SourceLine, SourcePreview = w.SourcePreview };
                    clone.Body.AddRange(ExtractGosubBlocks(w.Body, gosubLabels, extractedBlocks));
                    return clone;
                }
                case DoLoopStmt d:
                {
                    var clone = new DoLoopStmt
                    {
                        PreCondition = d.PreCondition,
                        PreIsUntil = d.PreIsUntil,
                        PostCondition = d.PostCondition,
                        PostIsUntil = d.PostIsUntil,
                        SourceLine = d.SourceLine,
                        SourcePreview = d.SourcePreview
                    };
                    clone.Body.AddRange(ExtractGosubBlocks(d.Body, gosubLabels, extractedBlocks));
                    return clone;
                }
                default:
                    return stmt;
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
                        {
                            string san = SanitizeVar(cName);
                            bool declared = _emittedConstFields.Contains(san) || !_currentProcLocalDeclared.Add(san);
                            EmitLine(declared ? $"{san} = {EmitExpr(cVal)};" : $"var {san} = {EmitExpr(cVal)};", line);
                        }
                    }
                    else
                    {
                        string san = SanitizeVar(c.Name);
                        bool declared = _emittedConstFields.Contains(san) || !_currentProcLocalDeclared.Add(san);
                        EmitLine(declared ? $"{san} = {EmitExpr(c.Value)};" : $"var {san} = {EmitExpr(c.Value)};", line);
                    }
                    break;

                case AssignStmt a:
                    if (a.ArrayIndices != null && a.ArrayIndices.Count > 0 && !string.IsNullOrEmpty(a.MemberField))
                    {
                        EmitLine($"SET_ARRAY_FIELD(\"{a.VariableName.ToUpperInvariant()}\", \"{a.MemberField.ToUpperInvariant()}\", {EmitExpr(a.Value)}, {string.Join(", ", a.ArrayIndices.Select(EmitExpr))});", line);
                    }
                    else if (a.ArrayIndices != null && a.ArrayIndices.Count > 0)
                    {
                        EmitLine($"SET_ARRAY(\"{a.VariableName.ToUpperInvariant()}\", {EmitExpr(a.Value)}, {string.Join(", ", a.ArrayIndices.Select(EmitExpr))});", line);
                    }
                    else if (!string.IsNullOrEmpty(a.MemberField))
                    {
                        EmitLine($"{SanitizeVar(a.VariableName)}.{SanitizeVar(a.MemberField)} = {EmitExpr(a.Value)};", line);
                    }
                    else
                    {
                        EmitLine($"{FormatVarRef(a.VariableName)} = {EmitExpr(a.Value)};", line);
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
                    string lenArg = midA.LengthExpr != null ? EmitExpr(midA.LengthExpr) : "null";
                    string startArg = EmitExpr(midA.StartExpr);
                    string valArg = EmitExpr(midA.ValueExpr);
                    var mt = midA.Target;
                    if (mt.ArrayIndices != null && mt.ArrayIndices.Count > 0 && !string.IsNullOrEmpty(mt.MemberField))
                    {
                        string arrUpper = mt.VariableName.ToUpperInvariant();
                        string fldUpper = mt.MemberField.ToUpperInvariant();
                        string idxArgs = string.Join(", ", mt.ArrayIndices.Select(EmitExpr));
                        EmitLine($"SET_ARRAY_FIELD(\"{arrUpper}\", \"{fldUpper}\", MID_ASSIGN(GET_ARRAY_FIELD_STR(\"{arrUpper}\", \"{fldUpper}\", {idxArgs}), {startArg}, {lenArg}, {valArg}), {idxArgs});", line);
                    }
                    else if (mt.ArrayIndices != null && mt.ArrayIndices.Count > 0)
                    {
                        string arrUpper = mt.VariableName.ToUpperInvariant();
                        string idxArgs = string.Join(", ", mt.ArrayIndices.Select(EmitExpr));
                        EmitLine($"SET_ARRAY(\"{arrUpper}\", MID_ASSIGN(GET_ARRAY_STR(\"{arrUpper}\", {idxArgs}), {startArg}, {lenArg}, {valArg}), {idxArgs});", line);
                    }
                    else if (!string.IsNullOrEmpty(mt.MemberField))
                    {
                        string tName = $"{FormatVarRef(mt.VariableName)}.{SanitizeVar(mt.MemberField)}";
                        EmitLine($"{tName} = MID_ASSIGN({tName}, {startArg}, {lenArg}, {valArg});", line);
                    }
                    else
                    {
                        string tName = FormatVarRef(mt.VariableName);
                        EmitLine($"{tName} = MID_ASSIGN({tName}, {startArg}, {lenArg}, {valArg});", line);
                    }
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

                case WindowStmt win:
                    if (win.IsReset)
                        EmitLine("WINDOW_RESET();", line);
                    else
                        EmitLine($"WINDOW_SCREEN({EmitExpr(win.X1)}, {EmitExpr(win.Y1)}, {EmitExpr(win.X2)}, {EmitExpr(win.Y2)}, {(win.IsScreenCoords ? "true" : "false")});", line);
                    break;

                case DrawStmt dr:
                    EmitLine($"DRAW({EmitExpr(dr.CommandExpr)});", line);
                    break;

                case SeekStmt sk:
                    EmitLine($"SEEK({EmitExpr(sk.FileHandle)}, {EmitExpr(sk.PositionExpr)});", line);
                    break;

                case GetFileStmt gf:
                {
                    string hArg = EmitExpr(gf.FileHandle);
                    string pArg = gf.RecordPosition != null ? EmitExpr(gf.RecordPosition) : "null";
                    var gt = gf.Target;
                    if (gt == null)
                    {
                        EmitLine($"GET_FILE({hArg}, {pArg}, (object)null);", line);
                    }
                    else if (gt.ArrayIndices != null && gt.ArrayIndices.Count > 0 && !string.IsNullOrEmpty(gt.MemberField))
                    {
                        string arrUpper = gt.VariableName.ToUpperInvariant();
                        string fldUpper = gt.MemberField.ToUpperInvariant();
                        string idxArgs = string.Join(", ", gt.ArrayIndices.Select(EmitExpr));
                        bool isStr = IsStringArrayField(gt.VariableName, gt.MemberField);
                        string tmp = $"_gf_{line}";
                        EmitLine($"{{ {(isStr ? "string" : "double")} {tmp} = {(isStr ? "GET_ARRAY_FIELD_STR" : "GET_ARRAY_FIELD")}(\"{arrUpper}\", \"{fldUpper}\", {idxArgs}); GET_FILE({hArg}, {pArg}, ref {tmp}); SET_ARRAY_FIELD(\"{arrUpper}\", \"{fldUpper}\", {tmp}, {idxArgs}); }}", line);
                    }
                    else if (gt.ArrayIndices != null && gt.ArrayIndices.Count > 0)
                    {
                        string arrUpper = gt.VariableName.ToUpperInvariant();
                        string idxArgs = string.Join(", ", gt.ArrayIndices.Select(EmitExpr));
                        if (_arrayUdtTypes.ContainsKey(gt.VariableName))
                        {
                            EmitLine($"GET_FILE({hArg}, {pArg}, (object)GET_ARRAY_NUM(\"{arrUpper}\", {idxArgs}));", line);
                        }
                        else
                        {
                            bool isStr = _stringArrayNames.Contains(gt.VariableName) || gt.VariableName.EndsWith("$", StringComparison.Ordinal);
                            string tmp = $"_gf_{line}";
                            EmitLine($"{{ {(isStr ? "string" : "double")} {tmp} = {(isStr ? "GET_ARRAY_STR" : "GET_ARRAY_NUM")}(\"{arrUpper}\", {idxArgs}); GET_FILE({hArg}, {pArg}, ref {tmp}); SET_ARRAY(\"{arrUpper}\", {tmp}, {idxArgs}); }}", line);
                        }
                    }
                    else if (!string.IsNullOrEmpty(gt.MemberField))
                    {
                        EmitLine($"GET_FILE({hArg}, {pArg}, ref {FormatVarRef(gt.VariableName)}.{SanitizeVar(gt.MemberField)});", line);
                    }
                    else if (IsKnownUdtVar(gt.VariableName) || _arrayNames.Contains(gt.VariableName))
                    {
                        EmitLine($"GET_FILE({hArg}, {pArg}, (object){FormatVarRef(gt.VariableName)});", line);
                    }
                    else
                    {
                        EmitLine($"GET_FILE({hArg}, {pArg}, ref {FormatVarRef(gt.VariableName)});", line);
                    }
                    break;
                }

                case PutFileStmt pf:
                {
                    string hArg = EmitExpr(pf.FileHandle);
                    string pArg = pf.RecordPosition != null ? EmitExpr(pf.RecordPosition) : "null";
                    var pt = pf.Target;
                    if (pt == null)
                    {
                        EmitLine($"PUT_FILE({hArg}, {pArg}, 0);", line);
                    }
                    else if (pt.ArrayIndices != null && pt.ArrayIndices.Count > 0 && !string.IsNullOrEmpty(pt.MemberField))
                    {
                        string arrUpper = pt.VariableName.ToUpperInvariant();
                        string fldUpper = pt.MemberField.ToUpperInvariant();
                        string idxArgs = string.Join(", ", pt.ArrayIndices.Select(EmitExpr));
                        bool isStr = IsStringArrayField(pt.VariableName, pt.MemberField);
                        EmitLine($"PUT_FILE({hArg}, {pArg}, {(isStr ? "GET_ARRAY_FIELD_STR" : "GET_ARRAY_FIELD")}(\"{arrUpper}\", \"{fldUpper}\", {idxArgs}));", line);
                    }
                    else if (pt.ArrayIndices != null && pt.ArrayIndices.Count > 0)
                    {
                        string arrUpper = pt.VariableName.ToUpperInvariant();
                        string idxArgs = string.Join(", ", pt.ArrayIndices.Select(EmitExpr));
                        bool isStr = _stringArrayNames.Contains(pt.VariableName) || pt.VariableName.EndsWith("$", StringComparison.Ordinal);
                        EmitLine($"PUT_FILE({hArg}, {pArg}, {(isStr ? "GET_ARRAY_STR" : "GET_ARRAY_NUM")}(\"{arrUpper}\", {idxArgs}));", line);
                    }
                    else if (!string.IsNullOrEmpty(pt.MemberField))
                    {
                        EmitLine($"PUT_FILE({hArg}, {pArg}, {FormatVarRef(pt.VariableName)}.{SanitizeVar(pt.MemberField)});", line);
                    }
                    else
                    {
                        EmitLine($"PUT_FILE({hArg}, {pArg}, {FormatVarRef(pt.VariableName)});", line);
                    }
                    break;
                }

                case PrintStmt p:
                    EmitPrint(p, line);
                    break;

                case InputStmt inp:
                {
                    string promptLit = EscapeString(inp.Prompt ?? string.Empty);
                    string targets = string.Join(", ", inp.TargetVariables.Select(FormatVarRef));
                    if (inp.TargetVariables.Count == 1)
                    {
                        string v = inp.TargetVariables[0];
                        string fn = IsStringVarOrField(v) ? "INPUT_STR" : "INPUT_NUM";
                        EmitLine($"{FormatVarRef(v)} = {fn}({promptLit}, {(inp.ShowQuestionMark ? "true" : "false")});", line);
                    }
                    else if (inp.TargetVariables.Count > 1)
                    {
                        EmitLine($"// Multi-variable INPUT into {targets}", line);
                        foreach (var v in inp.TargetVariables)
                        {
                            string fn = IsStringVarOrField(v) ? "INPUT_STR" : "INPUT_NUM";
                            EmitLine($"{FormatVarRef(v)} = {fn}({promptLit}, {(inp.ShowQuestionMark ? "true" : "false")});", line);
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
                    EmitLine($"{SanitizeProcName(call.ProcedureName)}({string.Join(", ", call.Arguments.Select(EmitExpr))});", line);
                    break;

                case IfStmt ifStmt:
                    if (_flattenControlFlow)
                    {
                        int id = ++_flatCounter;
                        string endLbl = $"_IF_END_{id}";
                        for (int i = 0; i < ifStmt.Branches.Count; i++)
                        {
                            var br = ifStmt.Branches[i];
                            string nextLbl = (i == ifStmt.Branches.Count - 1) ? endLbl : $"_IF_BR_{id}_{i + 1}";
                            if (br.Condition != null)
                                EmitLine($"if (!({EmitBoolExpr(br.Condition)})) goto {nextLbl};", br.SourceLine);
                            foreach (var s in br.Statements) EmitStatement(s, gosubLabels);
                            if (i < ifStmt.Branches.Count - 1)
                                EmitLine($"goto {endLbl};", br.SourceLine);
                            if (i < ifStmt.Branches.Count - 1)
                                EmitLine($"{nextLbl}: ;", br.SourceLine);
                        }
                        EmitLine($"{endLbl}: ;", line);
                    }
                    else
                    {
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
                    }
                    break;

                case SelectCaseStmt sel:
                {
                    string tempVar = $"_sel_{line}_{++_flatCounter}";
                    bool isStringTest = IsStringExpr(sel.TestExpression);
                    EmitLine($"var {tempVar} = {EmitExpr(sel.TestExpression)};", line);
                    if (_flattenControlFlow)
                    {
                        int id = _flatCounter;
                        string endLbl = $"_SEL_END_{id}";
                        for (int i = 0; i < sel.Cases.Count; i++)
                        {
                            var cl = sel.Cases[i];
                            string nextLbl = (i == sel.Cases.Count - 1) ? endLbl : $"_SEL_BR_{id}_{i + 1}";
                            if (!cl.IsElse)
                            {
                                string cond = string.Join(" || ", cl.Matches.Select(m => EmitCaseMatch(tempVar, m, isStringTest)));
                                EmitLine($"if (!({cond})) goto {nextLbl};", cl.SourceLine);
                            }
                            foreach (var s in cl.Statements) EmitStatement(s, gosubLabels);
                            if (i < sel.Cases.Count - 1)
                                EmitLine($"goto {endLbl};", cl.SourceLine);
                            if (i < sel.Cases.Count - 1)
                                EmitLine($"{nextLbl}: ;", cl.SourceLine);
                        }
                        EmitLine($"{endLbl}: ;", line);
                    }
                    else
                    {
                        for (int i = 0; i < sel.Cases.Count; i++)
                        {
                            var cl = sel.Cases[i];
                            if (cl.IsElse)
                            {
                                EmitLine("else", cl.SourceLine);
                            }
                            else
                            {
                                string cond = string.Join(" || ", cl.Matches.Select(m => EmitCaseMatch(tempVar, m, isStringTest)));
                                EmitLine(i == 0 ? $"if ({cond})" : $"else if ({cond})", cl.SourceLine);
                            }
                            EmitLine("{", cl.SourceLine);
                            _indent++;
                            foreach (var s in cl.Statements) EmitStatement(s, gosubLabels);
                            _indent--;
                            EmitLine("}", cl.SourceLine);
                        }
                    }
                    break;
                }

                case ForStmt f:
                {
                    string lv = FormatVarRef(f.LoopVar);
                    string step = f.StepExpr != null ? EmitExpr(f.StepExpr) : "1";
                    if (_flattenControlFlow)
                    {
                        int id = ++_flatCounter;
                        string topLbl = $"_FOR_{id}";
                        string endLbl = $"_FOR_END_{id}";
                        string stepVar = $"_fstep_{id}";
                        string endVar = $"_fend_{id}";
                        EmitLine($"double {endVar} = {EmitExpr(f.EndExpr)};", line);
                        EmitLine($"double {stepVar} = {step};", line);
                        EmitLine($"{lv} = {EmitExpr(f.StartExpr)};", line);
                        EmitLine($"{topLbl}: ;", line);
                        EmitLine($"if (!({stepVar} >= 0 ? {lv} <= {endVar} : {lv} >= {endVar})) goto {endLbl};", line);
                        _loopBreakStack.Push(endLbl);
                        foreach (var s in f.Body) EmitStatement(s, gosubLabels);
                        _loopBreakStack.Pop();
                        EmitLine($"{lv} += {stepVar};", line);
                        EmitLine($"goto {topLbl};", line);
                        EmitLine($"{endLbl}: ;", line);
                    }
                    else
                    {
                        EmitLine($"for ({lv} = {EmitExpr(f.StartExpr)}; ({step} >= 0 ? {lv} <= {EmitExpr(f.EndExpr)} : {lv} >= {EmitExpr(f.EndExpr)}); {lv} += {step})", line);
                        EmitLine("{", line);
                        _indent++;
                        foreach (var s in f.Body) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", line);
                    }
                    break;
                }

                case WhileStmt w:
                    if (_flattenControlFlow)
                    {
                        int id = ++_flatCounter;
                        string topLbl = $"_WH_{id}";
                        string endLbl = $"_WH_END_{id}";
                        EmitLine($"{topLbl}: ;", line);
                        EmitLine($"if (!({EmitBoolExpr(w.Condition)})) goto {endLbl};", line);
                        _loopBreakStack.Push(endLbl);
                        foreach (var s in w.Body) EmitStatement(s, gosubLabels);
                        _loopBreakStack.Pop();
                        EmitLine($"goto {topLbl};", line);
                        EmitLine($"{endLbl}: ;", line);
                    }
                    else
                    {
                        EmitLine($"while ({EmitBoolExpr(w.Condition)})", line);
                        EmitLine("{", line);
                        _indent++;
                        foreach (var s in w.Body) EmitStatement(s, gosubLabels);
                        _indent--;
                        EmitLine("}", line);
                    }
                    break;

                case DoLoopStmt d:
                    if (_flattenControlFlow)
                    {
                        int id = ++_flatCounter;
                        string topLbl = $"_DO_{id}";
                        string endLbl = $"_DO_END_{id}";
                        EmitLine($"{topLbl}: ;", line);
                        if (d.PreCondition != null)
                        {
                            string cond = d.PreIsUntil ? $"!({EmitBoolExpr(d.PreCondition)})" : EmitBoolExpr(d.PreCondition);
                            EmitLine($"if (!({cond})) goto {endLbl};", line);
                        }
                        _loopBreakStack.Push(endLbl);
                        foreach (var s in d.Body) EmitStatement(s, gosubLabels);
                        _loopBreakStack.Pop();
                        if (d.PostCondition != null)
                        {
                            string cond = d.PostIsUntil ? $"!({EmitBoolExpr(d.PostCondition)})" : EmitBoolExpr(d.PostCondition);
                            EmitLine($"if ({cond}) goto {topLbl};", line);
                        }
                        else
                        {
                            EmitLine($"goto {topLbl};", line);
                        }
                        EmitLine($"{endLbl}: ;", line);
                    }
                    else if (d.PreCondition != null)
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
                    if (ex.TargetKind is "FOR" or "DO")
                    {
                        if (_flattenControlFlow && _loopBreakStack.Count > 0)
                            EmitLine($"goto {_loopBreakStack.Peek()};", line);
                        else
                            EmitLine("break;", line);
                    }
                    else if (_currentProc != null && _currentProc.IsFunction && (ex.TargetKind == "FUNCTION" || ex.TargetKind != "SUB"))
                        EmitLine($"return {SanitizeVar(_currentProc.Name)};", line);
                    else
                        EmitLine("return;", line);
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

                case WaitStmt wStmt:
                    EmitLine($"WAIT({EmitExpr(wStmt.PortExpr)}, {EmitExpr(wStmt.AndMaskExpr)}, {(wStmt.XorMaskExpr != null ? EmitExpr(wStmt.XorMaskExpr) : "0")});", line);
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
                            EmitLine($"SET_ARRAY(\"{t.VariableName.ToUpperInvariant()}\", {readCall}, {string.Join(", ", t.ArrayIndices.Select(EmitExpr))});", line);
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

        private bool IsStringExpr(BasExpr expr)
        {
            switch (expr)
            {
                case StringLiteralExpr:
                    return true;
                case VariableExpr v:
                    return IsStringVarOrField(v.Name) || _constStringNames.Contains(v.Name);
                case MemberAccessExpr ma:
                    if (ma.Target is CallOrArrayExpr arrCall)
                        return IsStringArrayField(arrCall.Name, ma.FieldName);
                    return ma.FieldName.EndsWith("$", StringComparison.Ordinal);
                case ByValExpr bv:
                    return IsStringExpr(bv.Inner);
                case BinaryExpr b when b.Operator == "+":
                    return IsStringExpr(b.Left) || IsStringExpr(b.Right);
                case CallOrArrayExpr call:
                {
                    string u = call.Name.ToUpperInvariant();
                    if (u.EndsWith("$", StringComparison.Ordinal)) return true;
                    if (_stringArrayNames.Contains(u)) return true;
                    if (_program.Procedures.TryGetValue(u, out var proc) && proc.IsFunction)
                        return QBasicValue.InferTypeFromName(proc.Name) == QBasicDataType.String;
                    return false;
                }
                default:
                    return false;
            }
        }

        private string EmitCaseMatch(string tempVar, CaseMatch m, bool isStringTest)
        {
            bool useStr = isStringTest || IsStringExpr(m.Value) || (m.RangeEnd != null && IsStringExpr(m.RangeEnd));
            if (m.RangeEnd != null)
            {
                if (useStr)
                    return $"(string.CompareOrdinal({tempVar}, {EmitExpr(m.Value)}) >= 0 && string.CompareOrdinal({tempVar}, {EmitExpr(m.RangeEnd)}) <= 0)";
                return $"({tempVar} >= {EmitExpr(m.Value)} && {tempVar} <= {EmitExpr(m.RangeEnd)})";
            }
            string op = (m.ComparisonOp ?? "=") switch
            {
                "=" => "==",
                "<>" => "!=",
                var other => other
            };
            if (useStr && op is "<" or "<=" or ">" or ">=")
                return $"(string.CompareOrdinal({tempVar}, {EmitExpr(m.Value)}) {op} 0)";
            return $"({tempVar} {op} {EmitExpr(m.Value)})";
        }

        private string EmitBoolExpr(BasExpr expr)
        {
            if (expr is UnaryExpr u && u.Operator == "NOT")
                return $"!({EmitBoolExpr(u.Operand)})";
            if (expr is BinaryExpr b)
            {
                switch (b.Operator)
                {
                    case "=": return $"({EmitExpr(b.Left)} == {EmitExpr(b.Right)})";
                    case "<>": return $"({EmitExpr(b.Left)} != {EmitExpr(b.Right)})";
                    case "<":
                    case "<=":
                    case ">":
                    case ">=":
                        if (IsStringExpr(b.Left) || IsStringExpr(b.Right))
                            return $"(string.CompareOrdinal({EmitExpr(b.Left)}, {EmitExpr(b.Right)}) {b.Operator} 0)";
                        return $"({EmitExpr(b.Left)} {b.Operator} {EmitExpr(b.Right)})";
                    case "AND": return $"({EmitBoolExpr(b.Left)} && {EmitBoolExpr(b.Right)})";
                    case "OR": return $"({EmitBoolExpr(b.Left)} || {EmitBoolExpr(b.Right)})";
                }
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
                {
                    string uv = v.Name.ToUpperInvariant();
                    if (_program.Procedures.TryGetValue(v.Name, out var vp) ||
                        (vp = _program.Procedures.Values.FirstOrDefault(p =>
                            p.IsFunction &&
                            p.Parameters.Count == 0 &&
                            p.Name.TrimEnd('$', '%', '&', '#', '!').Equals(v.Name.TrimEnd('$', '%', '&', '#', '!'), StringComparison.OrdinalIgnoreCase))) != null)
                    {
                        if (vp.IsFunction &&
                            vp.Parameters.Count == 0 &&
                            (_currentProc == null || !_currentProc.Name.TrimEnd('$', '%', '&', '#', '!').Equals(v.Name.TrimEnd('$', '%', '&', '#', '!'), StringComparison.OrdinalIgnoreCase)))
                        {
                            return $"{SanitizeProcName(vp.Name)}()";
                        }
                    }
                    if (uv.Contains('.'))
                        return FormatVarRef(v.Name);
                    if (uv == "ERR") return "ERR()";
                    if (uv == "ERL") return "ERL()";
                    if (uv == "TRUE" && !_constNames.Contains(v.Name) && !_sharedVarNames.Contains(v.Name)) return "(-1)";
                    if (uv == "FALSE" && !_constNames.Contains(v.Name) && !_sharedVarNames.Contains(v.Name)) return "0";
                    if (QBasicLibrary.IsBuiltInFunction(uv) && uv is "TIMER" or "CSRLIN" or "INKEY$" or "DATE$" or "TIME$" or "FREEFILE" or "COMMAND$")
                        return $"{SanitizeBuiltIn(uv)}()";
                    return FormatVarRef(v.Name);
                }
                case MemberAccessExpr ma:
                {
                    if (ma.Target is CallOrArrayExpr arrCall)
                    {
                        string getter = IsStringArrayField(arrCall.Name, ma.FieldName) ? "GET_ARRAY_FIELD_STR" : "GET_ARRAY_FIELD";
                        return $"{getter}(\"{arrCall.Name.ToUpperInvariant()}\", \"{ma.FieldName.ToUpperInvariant()}\", {string.Join(", ", arrCall.Arguments.Select(EmitExpr))})";
                    }
                    return $"{EmitExpr(ma.Target)}.{SanitizeVar(ma.FieldName)}";
                }
                case ByValExpr bv:
                    return EmitExpr(bv.Inner);
                case UnaryExpr u:
                    return u.Operator == "NOT"
                        ? $"((double)(~(int)({EmitExpr(u.Operand)})))"
                        : $"({u.Operator}{EmitExpr(u.Operand)})";
                case BinaryExpr b:
                {
                    string l = EmitExpr(b.Left);
                    string r = EmitExpr(b.Right);
                    bool strRel = b.Operator is "<" or "<=" or ">" or ">=" && (IsStringExpr(b.Left) || IsStringExpr(b.Right));
                    if (strRel)
                        return $"(string.CompareOrdinal({l}, {r}) {b.Operator} 0 ? -1.0 : 0.0)";
                    return b.Operator switch
                    {
                        "=" => $"(({l}) == ({r}) ? -1.0 : 0.0)",
                        "<>" => $"(({l}) != ({r}) ? -1.0 : 0.0)",
                        "<" => $"(({l}) < ({r}) ? -1.0 : 0.0)",
                        "<=" => $"(({l}) <= ({r}) ? -1.0 : 0.0)",
                        ">" => $"(({l}) > ({r}) ? -1.0 : 0.0)",
                        ">=" => $"(({l}) >= ({r}) ? -1.0 : 0.0)",
                        "AND" => $"((double)((int)({l}) & (int)({r})))",
                        "OR" => $"((double)((int)({l}) | (int)({r})))",
                        "XOR" => $"((double)((int)({l}) ^ (int)({r})))",
                        "EQV" => $"((double)(~((int)({l}) ^ (int)({r}))))",
                        "IMP" => $"((double)((~(int)({l})) | (int)({r})))",
                        "^" => $"Math.Pow({l}, {r})",
                        "\\" => $"((int)({l}) / (int)({r}))",
                        "MOD" => $"((int)({l}) % (int)({r}))",
                        _ => $"({l} {b.Operator} {r})"
                    };
                }
                case CallOrArrayExpr call:
                {
                    string upper = call.Name.ToUpperInvariant();
                    if (upper is "VARSEG" or "VARPTR" or "SADD" or "VARPTR$")
                    {
                        string sym = call.Arguments.Count > 0 ? ExtractSymbolName(call.Arguments[0]) : "";
                        string fnName = upper == "VARPTR$" ? "VARPTR_STR" : upper;
                        return $"{fnName}({EscapeString(sym)})";
                    }
                    if (upper is "LBOUND" or "UBOUND")
                    {
                        string sym = call.Arguments.Count > 0 ? ExtractSymbolName(call.Arguments[0]) : "";
                        if (call.Arguments.Count > 1)
                            return $"{upper}({EscapeString(sym)}, {EmitExpr(call.Arguments[1])})";
                        return $"{upper}({EscapeString(sym)})";
                    }
                    if (upper == "SCREEN")
                    {
                        var scrArgs = string.Join(", ", call.Arguments.Select(EmitExpr));
                        return $"SCREEN_CELL({scrArgs})";
                    }
                    var args = string.Join(", ", call.Arguments.Select(EmitExpr));
                    if (QBasicLibrary.IsBuiltInFunction(upper))
                    {
                        return $"{SanitizeBuiltIn(upper)}({args})";
                    }
                    if (TryFindProcedure(upper, out var matchedProc))
                    {
                        return $"{SanitizeProcName(matchedProc.Name)}({args})";
                    }
                    // QBasic array indexing (either explicitly DIM'd or implicitly referenced)
                    if (_arrayUdtTypes.TryGetValue(upper, out var elemUdt))
                    {
                        string udtCs = SanitizeIdentifier(elemUdt);
                        return call.Arguments.Count > 0
                            ? $"GET_ARRAY_UDT<{udtCs}>({EscapeString(upper)}, {args})"
                            : $"GET_ARRAY_UDT<{udtCs}>({EscapeString(upper)})";
                    }
                    string getter = (_stringArrayNames.Contains(upper) || upper.EndsWith("$", StringComparison.Ordinal))
                        ? "GET_ARRAY_STR"
                        : "GET_ARRAY_NUM";
                    return call.Arguments.Count > 0
                        ? $"{getter}({EscapeString(upper)}, {args})"
                        : $"{getter}({EscapeString(upper)})";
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
                return IsStringArrayField(target.VariableName, target.MemberField)
                    || IsStringVarOrField($"{target.VariableName}.{target.MemberField}")
                    || _program.ResolveDefaultType(target.MemberField) == QBasicDataType.String;
            if (target.ArrayIndices != null && target.ArrayIndices.Count > 0 && _stringArrayNames.Contains(target.VariableName))
                return true;
            return IsStringVarOrField(target.VariableName) || _program.ResolveDefaultType(target.VariableName) == QBasicDataType.String;
        }

        private void CollectSharedAndMainVariables()
        {
            foreach (var v in CollectAssignedVars(_program.MainStatements))
                _sharedVarNames.Add(v);
            CollectDeclarationsRecursive(_program.MainStatements, isMain: true);
            foreach (var proc in _program.Procedures.Values)
            {
                foreach (var v in CollectProcedureShared(proc.Body))
                    _sharedVarNames.Add(v);
                CollectDeclarationsRecursive(proc.Body, isMain: false);
            }
        }

        private void CollectDeclarationsRecursive(IEnumerable<BasStatement> stmts, bool isMain)
        {
            foreach (var s in stmts)
            {
                switch (s)
                {
                    case ConstStmt c when isMain:
                        if (c.Definitions.Count > 0)
                        {
                            foreach (var (cName, cVal) in c.Definitions)
                            {
                                _constNames.Add(cName);
                                if (cVal is StringLiteralExpr || cName.EndsWith("$", StringComparison.Ordinal))
                                    _constStringNames.Add(cName);
                            }
                        }
                        else if (!string.IsNullOrEmpty(c.Name))
                        {
                            _constNames.Add(c.Name);
                            if (c.Value is StringLiteralExpr || c.Name.EndsWith("$", StringComparison.Ordinal))
                                _constStringNames.Add(c.Name);
                        }
                        break;
                    case DimStmt dim:
                        foreach (var d in dim.Declarations)
                        {
                            if (d.Dimensions.Count > 0)
                            {
                                _arrayNames.Add(d.Name);
                                if (!string.IsNullOrEmpty(d.ExplicitType) && _program.UserTypes.ContainsKey(d.ExplicitType))
                                {
                                    _arrayUdtTypes[d.Name] = d.ExplicitType;
                                }
                                if ((!string.IsNullOrEmpty(d.ExplicitType) && d.ExplicitType.StartsWith("STRING", StringComparison.OrdinalIgnoreCase)) ||
                                    d.Name.EndsWith("$", StringComparison.Ordinal))
                                {
                                    _stringArrayNames.Add(d.Name);
                                }
                            }
                            else if ((isMain || dim.IsShared) && !string.IsNullOrEmpty(d.ExplicitType) && _program.UserTypes.ContainsKey(d.ExplicitType))
                            {
                                _udtVarTypes[d.Name] = d.ExplicitType;
                            }
                            else if (isMain || dim.IsShared)
                            {
                                _sharedVarNames.Add(d.Name);
                                if (!string.IsNullOrEmpty(d.ExplicitType) && d.ExplicitType.StartsWith("STRING", StringComparison.OrdinalIgnoreCase))
                                    _explicitStringVars.Add(d.Name);
                            }
                        }
                        break;
                    case ForStmt f: CollectDeclarationsRecursive(f.Body, isMain); break;
                    case WhileStmt w: CollectDeclarationsRecursive(w.Body, isMain); break;
                    case DoLoopStmt dl: CollectDeclarationsRecursive(dl.Body, isMain); break;
                    case IfStmt i: foreach (var b in i.Branches) CollectDeclarationsRecursive(b.Statements, isMain); break;
                    case SelectCaseStmt sc: foreach (var cl in sc.Cases) CollectDeclarationsRecursive(cl.Statements, isMain); break;
                }
            }
        }

        private void CollectLocalDimTypes(IEnumerable<BasStatement> stmts, HashSet<string> localStringVars, Dictionary<string, string> localUdtTypes)
        {
            foreach (var s in stmts)
            {
                switch (s)
                {
                    case DimStmt ld when !ld.IsShared:
                        foreach (var dec in ld.Declarations)
                        {
                            if (dec.Dimensions.Count > 0 || string.IsNullOrEmpty(dec.ExplicitType)) continue;
                            if (dec.ExplicitType.StartsWith("STRING", StringComparison.OrdinalIgnoreCase))
                                localStringVars.Add(dec.Name);
                            else if (_program.UserTypes.ContainsKey(dec.ExplicitType))
                                localUdtTypes[dec.Name] = dec.ExplicitType;
                        }
                        break;
                    case ForStmt f: CollectLocalDimTypes(f.Body, localStringVars, localUdtTypes); break;
                    case WhileStmt w: CollectLocalDimTypes(w.Body, localStringVars, localUdtTypes); break;
                    case DoLoopStmt dl: CollectLocalDimTypes(dl.Body, localStringVars, localUdtTypes); break;
                    case IfStmt i: foreach (var b in i.Branches) CollectLocalDimTypes(b.Statements, localStringVars, localUdtTypes); break;
                    case SelectCaseStmt sc: foreach (var cl in sc.Cases) CollectLocalDimTypes(cl.Statements, localStringVars, localUdtTypes); break;
                }
            }
        }

        private static string ExtractSymbolName(BasExpr expr) => expr switch
        {
            VariableExpr v => v.Name.ToUpperInvariant(),
            CallOrArrayExpr c => c.Name.ToUpperInvariant(),
            MemberAccessExpr m => ExtractSymbolName(m.Target),
            ByValExpr bv => ExtractSymbolName(bv.Inner),
            _ => string.Empty
        };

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
            void WalkExpr(BasExpr expr)
            {
                switch (expr)
                {
                    case VariableExpr v when !v.Name.Contains('.'):
                        string uv = v.Name.ToUpperInvariant();
                        if (uv is not ("ERR" or "ERL" or "TRUE" or "FALSE" or "TIMER" or "CSRLIN" or "INKEY$" or "DATE$" or "TIME$" or "FREEFILE" or "COMMAND$"))
                            vars.Add(v.Name);
                        break;
                    case UnaryExpr u: WalkExpr(u.Operand); break;
                    case BinaryExpr b: WalkExpr(b.Left); WalkExpr(b.Right); break;
                    case ByValExpr bv: WalkExpr(bv.Inner); break;
                    case MemberAccessExpr ma: WalkExpr(ma.Target); break;
                    case CallOrArrayExpr call:
                        if (!call.Name.Equals("VARSEG", StringComparison.OrdinalIgnoreCase) &&
                            !call.Name.Equals("VARPTR", StringComparison.OrdinalIgnoreCase) &&
                            !call.Name.Equals("VARPTR$", StringComparison.OrdinalIgnoreCase) &&
                            !call.Name.Equals("SADD", StringComparison.OrdinalIgnoreCase) &&
                            !call.Name.Equals("LBOUND", StringComparison.OrdinalIgnoreCase) &&
                            !call.Name.Equals("UBOUND", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var a in call.Arguments) WalkExpr(a);
                        }
                        else if ((call.Name.Equals("LBOUND", StringComparison.OrdinalIgnoreCase) ||
                                  call.Name.Equals("UBOUND", StringComparison.OrdinalIgnoreCase)) &&
                                 call.Arguments.Count > 1)
                        {
                            for (int ai = 1; ai < call.Arguments.Count; ai++) WalkExpr(call.Arguments[ai]);
                        }
                        break;
                }
            }
            void Walk(IEnumerable<BasStatement> list)
            {
                foreach (var s in list)
                {
                    switch (s)
                    {
                        case DimStmt dim:
                            foreach (var d in dim.Declarations)
                                if (d.Dimensions.Count == 0 && !dim.IsShared) vars.Add(d.Name);
                            break;
                        case AssignStmt a:
                            if (a.ArrayIndices == null && string.IsNullOrEmpty(a.MemberField)) vars.Add(a.VariableName);
                            if (a.ArrayIndices != null) foreach (var idx in a.ArrayIndices) WalkExpr(idx);
                            WalkExpr(a.Value);
                            break;
                        case InputStmt inp: foreach (var v in inp.TargetVariables) vars.Add(v); break;
                        case SwapStmt sw:
                            if (!string.IsNullOrEmpty(sw.VarA) && !sw.VarA.Contains('.')) vars.Add(sw.VarA);
                            if (!string.IsNullOrEmpty(sw.VarB) && !sw.VarB.Contains('.')) vars.Add(sw.VarB);
                            break;
                        case PrintStmt p:
                            foreach (var it in p.Items) if (it.Expression != null) WalkExpr(it.Expression);
                            break;
                        case ForStmt f:
                            vars.Add(f.LoopVar);
                            WalkExpr(f.StartExpr); WalkExpr(f.EndExpr); if (f.StepExpr != null) WalkExpr(f.StepExpr);
                            Walk(f.Body);
                            break;
                        case WhileStmt w: WalkExpr(w.Condition); Walk(w.Body); break;
                        case DoLoopStmt d:
                            if (d.PreCondition != null) WalkExpr(d.PreCondition);
                            if (d.PostCondition != null) WalkExpr(d.PostCondition);
                            Walk(d.Body);
                            break;
                        case IfStmt i:
                            foreach (var b in i.Branches) { if (b.Condition != null) WalkExpr(b.Condition); Walk(b.Statements); }
                            break;
                        case SelectCaseStmt sc:
                            WalkExpr(sc.TestExpression);
                            foreach (var c in sc.Cases) Walk(c.Statements);
                            break;
                        case CallStmt cs:
                            foreach (var a in cs.Arguments) WalkExpr(a);
                            break;
                        case GraphicsStmt g:
                            if (g.X1 != null) WalkExpr(g.X1);
                            if (g.Y1 != null) WalkExpr(g.Y1);
                            if (g.X2 != null) WalkExpr(g.X2);
                            if (g.Y2 != null) WalkExpr(g.Y2);
                            if (g.Radius != null) WalkExpr(g.Radius);
                            if (g.ColorExpr != null) WalkExpr(g.ColorExpr);
                            break;
                        case GetGraphicsStmt gg:
                            WalkExpr(gg.X1); WalkExpr(gg.Y1); WalkExpr(gg.X2); WalkExpr(gg.Y2);
                            break;
                        case PutGraphicsStmt pg:
                            WalkExpr(pg.X); WalkExpr(pg.Y);
                            break;
                        case PokeStmt pk:
                            WalkExpr(pk.AddressExpr); WalkExpr(pk.ValueExpr);
                            break;
                        case OutStmt o:
                            WalkExpr(o.PortExpr); WalkExpr(o.ValueExpr);
                            break;
                        case RunProgramStmt rp:
                            if (rp.TargetProgram != null) WalkExpr(rp.TargetProgram);
                            break;
                        case MidAssignStmt ma:
                            if (ma.Target?.ArrayIndices != null) foreach (var idx in ma.Target.ArrayIndices) WalkExpr(idx);
                            if (ma.StartExpr != null) WalkExpr(ma.StartExpr);
                            if (ma.LengthExpr != null) WalkExpr(ma.LengthExpr);
                            if (ma.ValueExpr != null) WalkExpr(ma.ValueExpr);
                            break;
                        case GetFileStmt gf:
                            if (gf.FileHandle != null) WalkExpr(gf.FileHandle);
                            if (gf.RecordPosition != null) WalkExpr(gf.RecordPosition);
                            if (gf.Target?.ArrayIndices != null) foreach (var idx in gf.Target.ArrayIndices) WalkExpr(idx);
                            break;
                        case PutFileStmt pf:
                            if (pf.FileHandle != null) WalkExpr(pf.FileHandle);
                            if (pf.RecordPosition != null) WalkExpr(pf.RecordPosition);
                            if (pf.Target?.ArrayIndices != null) foreach (var idx in pf.Target.ArrayIndices) WalkExpr(idx);
                            break;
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
                if (s is WhileStmt w && ContainsGosub(w.Body)) return true;
                if (s is DoLoopStmt d && ContainsGosub(d.Body)) return true;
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
                    else if (s is WhileStmt w) Walk(w.Body);
                    else if (s is DoLoopStmt d) Walk(d.Body);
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
            core = Regex.Replace(core, @"[^A-Za-z0-9_]", "_").ToUpperInvariant();
            if (string.IsNullOrEmpty(core) || char.IsDigit(core[0])) core = "V_" + core;
            string full = core + suffix;
            return CSharpReserved.Contains(full) ? "@" + full : full;
        }

        private static string SanitizeIdentifier(string name)
        {
            string core = Regex.Replace(name.TrimEnd('$', '%', '&', '#', '!'), @"[^A-Za-z0-9_]", "_").ToUpperInvariant();
            if (string.IsNullOrEmpty(core) || char.IsDigit(core[0])) core = "P_" + core;
            return CSharpReserved.Contains(core) ? "QB_" + core : core;
        }

        private static string SanitizeLabel(string label)
        {
            string core = Regex.Replace(label ?? "LBL", @"[^A-Za-z0-9_]", "_").ToUpperInvariant();
            return "LBL_" + core;
        }

        private static string SanitizeBuiltIn(string fn) => fn.ToUpperInvariant().Replace("$", "_STR");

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
