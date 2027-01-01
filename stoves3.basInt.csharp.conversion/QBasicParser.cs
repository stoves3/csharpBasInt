using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using stoves3.basInt.csharp.basFuncs;

namespace stoves3.basInt.csharp.conversion
{
    /// <summary>
    /// Infinite-loop-proof recursive-descent parser for QBasic / QuickBasic 4.5 source code.
    /// Supports TYPE...END TYPE, UDT member access (bees(i).x, queen.x), DEFINT/DEFSNG/DEFSTR,
    /// GET/PUT graphics sprites, BSAVE/BLOAD/DEF SEG/VARSEG/VARPTR, PAINT, ON ERROR/RESUME,
    /// RUN/CHAIN, SHELL, and exact source line tracking.
    /// </summary>
    public class QBasicParser
    {
        private readonly List<QBasicToken> _tokens;
        private readonly string[] _sourceLines;
        private readonly QBasicProgram _program;
        private int _pos;
        private int _pendingNextCount;
        private readonly Dictionary<char, QBasicDataType> _currentDefaultLetterTypes = new();
        private BasProcedure _activeProcedure;
        private bool _seenFirstProcedure;
        private readonly HashSet<string> _referencedLabelTargets = new(StringComparer.OrdinalIgnoreCase);

        private QBasicParser(string sourceText, string programName)
        {
            _sourceLines = (sourceText ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            _tokens = QBasicLexer.Tokenize(sourceText ?? string.Empty)
                .Where(t => t.Kind != QBasicTokenKind.Comment)
                .ToList();
            _program = new QBasicProgram
            {
                Name = string.IsNullOrWhiteSpace(programName) ? "PROGRAM.BAS" : programName,
                SourceText = sourceText ?? string.Empty,
                SourceLines = _sourceLines
            };
        }

        public static QBasicProgram Parse(string sourceText, string programName = "PROGRAM.BAS")
            => Parse(sourceText, programName, null);

        /// <summary>
        /// Parses a QuickBASIC program. When a <paramref name="resolver"/> is supplied, <c>'$INCLUDE:</c> files and sibling modules
        /// (QuickBASIC multi-module programs) are linked into the program.
        /// </summary>
        public static QBasicProgram Parse(string sourceText, string programName, IBasSourceResolver resolver)
        {
            string name = string.IsNullOrWhiteSpace(programName) ? "PROGRAM.BAS" : programName;
            var modules = new List<ProgramModuleInfo>();
            string combined = QBasicModuleLinker.Link(sourceText, name, resolver, modules);
            var parser = new QBasicParser(combined, name);
            parser._program.Modules.AddRange(modules);
            parser.ParseProgram();
            parser.FinalizeModules();
            parser._program.BuildLabelReferenceIndex();
            return parser._program;
        }

        /// <summary>
        /// After parsing a linked program: module-level executable statements of secondary modules/includes never run
        /// (only the main module has a program entry point), while their CONST/DIM/COMMON declarations are hoisted ahead of main;
        /// also records each module's first DATA item (QuickBASIC keeps a separate READ/RESTORE pointer per module).
        /// </summary>
        private void FinalizeModules()
        {
            var mods = _program.Modules;
            if (mods.Count <= 1)
            {
                if (_program.DataItems.Count > 0) _program.ModuleDataStart[0] = 0;
                return;
            }

            var hoisted = new List<BasStatement>();
            var kept = new List<BasStatement>();
            foreach (var st in _program.MainStatements)
            {
                int mi = _program.ModuleIndexForLine(st.SourceLine);
                if (mi == 0) { kept.Add(st); continue; }
                if (st is ConstStmt || st is DimStmt || st is SharedStmt) hoisted.Add(st);
                else if (st is DataStmt || st is LabelStmt || st is NoOpStmt) kept.Add(st);
                // everything else belongs to a library module's (never executed) module-level code
            }
            _program.MainStatements.Clear();
            _program.MainStatements.AddRange(hoisted);
            _program.MainStatements.AddRange(kept);

            foreach (var ds in _program.MainStatements.OfType<DataStmt>().OrderBy(d => d.StartOffset))
            {
                int mi = _program.ModuleIndexForLine(ds.SourceLine);
                if (!_program.ModuleDataStart.ContainsKey(mi)) _program.ModuleDataStart[mi] = ds.StartOffset;
            }
        }

        private QBasicToken Current => _pos < _tokens.Count ? _tokens[_pos] : _tokens[^1];
        private QBasicToken Peek(int offset = 1) => (_pos + offset) < _tokens.Count ? _tokens[_pos + offset] : _tokens[^1];
        private bool IsAtEnd => Current.Kind == QBasicTokenKind.EndOfFile;
        private bool IsStatementBoundary => Current.Kind == QBasicTokenKind.NewLine || Current.Kind == QBasicTokenKind.Colon || Current.Kind == QBasicTokenKind.EndOfFile;
        private bool IsLineEnd => Current.Kind == QBasicTokenKind.NewLine || Current.Kind == QBasicTokenKind.EndOfFile;

        private QBasicToken Advance()
        {
            var tok = Current;
            if (!IsAtEnd) _pos++;
            return tok;
        }

        private bool MatchKeyword(string kw)
        {
            if (Current.Kind == QBasicTokenKind.Keyword && Current.UpperText == kw)
            {
                Advance();
                return true;
            }
            return false;
        }

        private bool CheckKeyword(string kw) => Current.Kind == QBasicTokenKind.Keyword && Current.UpperText == kw;

        private bool MatchKind(QBasicTokenKind kind)
        {
            if (Current.Kind == kind)
            {
                Advance();
                return true;
            }
            return false;
        }

        private string LinePreview(int lineNum)
        {
            if (lineNum >= 1 && lineNum <= _sourceLines.Length)
                return _sourceLines[lineNum - 1].Trim();
            return string.Empty;
        }

        private void SkipEmptyLinesAndColons()
        {
            while (Current.Kind == QBasicTokenKind.NewLine || Current.Kind == QBasicTokenKind.Colon)
                Advance();
        }

        private void SkipToEndOfLine()
        {
            while (!IsLineEnd) Advance();
            if (Current.Kind == QBasicTokenKind.NewLine) Advance();
        }

        private void RegisterDeclaredProcedure(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            string upper = name.ToUpperInvariant();
            if (!_program.DeclaredProcedures.Contains(upper, StringComparer.OrdinalIgnoreCase))
                _program.DeclaredProcedures.Add(upper);

            char last = upper[^1];
            if (last is '$' or '%' or '&' or '!' or '#')
            {
                string stripped = upper.Substring(0, upper.Length - 1);
                if (!string.IsNullOrEmpty(stripped) &&
                    !_program.DeclaredProcedures.Contains(stripped, StringComparer.OrdinalIgnoreCase))
                    _program.DeclaredProcedures.Add(stripped);
            }
        }

        /// <summary>
        /// Pre-scans the entire token stream before parsing so SUB, FUNCTION, and DEF FN names
        /// are recognized case-insensitively regardless of whether they are declared/defined
        /// above or below their call sites (and with or without DECLARE statements).
        /// </summary>
        private void PreScanProcedures()
        {
            for (int i = 0; i < _tokens.Count - 1; i++)
            {
                var tok = _tokens[i];
                if (tok.Kind != QBasicTokenKind.Keyword) continue;

                string kw = tok.UpperText;
                string prevKw = i > 0 && _tokens[i - 1].Kind == QBasicTokenKind.Keyword ? _tokens[i - 1].UpperText : null;

                if (kw == "DECLARE")
                {
                    int j = i + 1;
                    if (j < _tokens.Count && (_tokens[j].UpperText == "SUB" || _tokens[j].UpperText == "FUNCTION")) j++;
                    if (j < _tokens.Count && (_tokens[j].Kind == QBasicTokenKind.Identifier || _tokens[j].Kind == QBasicTokenKind.Keyword))
                        RegisterDeclaredProcedure(_tokens[j].UpperText);
                }
                else if ((kw == "SUB" || kw == "FUNCTION") && prevKw != "END" && prevKw != "EXIT" && prevKw != "DECLARE")
                {
                    var next = _tokens[i + 1];
                    if (next.Kind == QBasicTokenKind.Identifier || next.Kind == QBasicTokenKind.Keyword || next.Kind == QBasicTokenKind.BuiltInFunction)
                        RegisterDeclaredProcedure(next.UpperText);
                }
                else if (kw == "DEF" && prevKw != "END" && prevKw != "EXIT")
                {
                    var next = _tokens[i + 1];
                    if (next.UpperText != "SEG" && (next.Kind == QBasicTokenKind.Identifier || next.Kind == QBasicTokenKind.Keyword))
                        RegisterDeclaredProcedure(next.UpperText);
                }
            }
        }

        /// <summary>
        /// Pre-scans jump/branch statements (GOTO, GOSUB, RESTORE, RESUME, RETURN &lt;label&gt;, ON ... GOTO/GOSUB)
        /// so a label sharing a name with a declared SUB/FUNCTION is still parsed as a LabelStmt.
        /// </summary>
        private void PreScanLabelTargets()
        {
            static bool IsValidTargetToken(QBasicToken tok)
            {
                if (tok == null) return false;
                if (tok.Kind == QBasicTokenKind.Identifier)
                {
                    char last = tok.Text[^1];
                    return last != '$' && last != '%' && last != '&' && last != '!' && last != '#';
                }
                return false;
            }

            for (int i = 0; i < _tokens.Count - 1; i++)
            {
                var tok = _tokens[i];
                if (tok.Kind != QBasicTokenKind.Keyword) continue;

                string kw = tok.UpperText;
                if (kw is "GOTO" or "GOSUB" or "RESTORE" or "RESUME" or "RETURN")
                {
                    int j = i + 1;
                    if (j < _tokens.Count && IsValidTargetToken(_tokens[j]))
                    {
                        _referencedLabelTargets.Add(_tokens[j].UpperText);
                        if (kw is "GOTO" or "GOSUB")
                        {
                            j++;
                            while (j + 1 < _tokens.Count && _tokens[j].Kind == QBasicTokenKind.Comma)
                            {
                                if (IsValidTargetToken(_tokens[j + 1]))
                                    _referencedLabelTargets.Add(_tokens[j + 1].UpperText);
                                j += 2;
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Scans source comments for QuickBASIC '$INCLUDE: '...' metacommands (such as QB.BI)
        /// and injects standard QuickBASIC 4.5 QB.BI types (RegType, RegTypeX) and assembly routines
        /// (INTERRUPT, INTERRUPTX, ABSOLUTE, INT86OLD, INT86XOLD) so linked QuickBASIC programs parse seamlessly.
        /// </summary>
        private void ProcessIncludeMetacommands()
        {
            bool needsQbBi = false;
            bool dynamicMode = false;
            for (int li = 0; li < _sourceLines.Length; li++)
            {
                string rawLine = _sourceLines[li];
                string trimmed = rawLine.Trim();
                if (trimmed.Length > 1 && (trimmed[0] == '\'' || trimmed.StartsWith("REM", StringComparison.OrdinalIgnoreCase)))
                {
                    var meta = System.Text.RegularExpressions.Regex.Match(trimmed, @"^(?:'|REM\b)\s*\$(?<d>DYNAMIC|STATIC)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (meta.Success)
                    {
                        string d = meta.Groups["d"].Value.ToUpperInvariant();
                        dynamicMode = d == "DYNAMIC";
                        _program.MetaCommands.Add(new MetaCommandInfo { Line = li + 1, Directive = d, Resolved = true });
                    }
                }
                int incIdx = trimmed.IndexOf("$INCLUDE", StringComparison.OrdinalIgnoreCase);
                if (incIdx >= 0 && (trimmed.StartsWith("'") || trimmed.StartsWith("REM", StringComparison.OrdinalIgnoreCase)))
                {
                    int firstQuote = trimmed.IndexOf('\'', incIdx);
                    int lastQuote = firstQuote >= 0 ? trimmed.IndexOf('\'', firstQuote + 1) : -1;
                    if (firstQuote >= 0 && lastQuote > firstQuote)
                    {
                        string incFile = trimmed.Substring(firstQuote + 1, lastQuote - firstQuote - 1).Trim();
                        _program.IncludedFiles.Add(incFile);
                        string incBare = incFile.Replace('/', '\\');
                        incBare = incBare.Substring(incBare.LastIndexOf('\\') + 1);
                        bool builtIn = incFile.EndsWith("QB.BI", StringComparison.OrdinalIgnoreCase) || incFile.EndsWith("QBX.BI", StringComparison.OrdinalIgnoreCase);
                        _program.MetaCommands.Add(new MetaCommandInfo
                        {
                            Line = li + 1, Directive = "INCLUDE", Argument = incFile,
                            Resolved = builtIn || _program.Modules.Any(m => m.Kind == "include" && m.Name.Equals(incBare, StringComparison.OrdinalIgnoreCase))
                        });
                        if (incFile.EndsWith("QB.BI", StringComparison.OrdinalIgnoreCase) ||
                            incFile.EndsWith("QBX.BI", StringComparison.OrdinalIgnoreCase))
                        {
                            needsQbBi = true;
                        }
                    }
                }
            }

            _program.DynamicArraysDefault = dynamicMode;

            if (!needsQbBi)
            {
                // Also auto-enable QB.BI definitions if the program directly references RegType/RegTypeX or QB.BI routines
                foreach (var t in _tokens)
                {
                    if (t.UpperText is "REGTYPE" or "REGTYPEX" or "INTERRUPT" or "INTERRUPTX" or "INT86OLD" or "INT86XOLD" or "ABSOLUTE")
                    {
                        needsQbBi = true;
                        break;
                    }
                }
            }

            if (needsQbBi)
            {
                InjectQbBiDefinitions();
            }
        }

        private void InjectQbBiDefinitions()
        {
            if (!_program.UserTypes.ContainsKey("REGTYPE"))
            {
                var regType = new UserTypeDefinition { Name = "REGTYPE", StartLine = 0, EndLine = 0 };
                foreach (var f in new[] { "AX", "BX", "CX", "DX", "BP", "SI", "DI", "FLAGS" })
                    regType.Fields.Add(new UserTypeField { Name = f, TypeName = "INTEGER" });
                _program.UserTypes["REGTYPE"] = regType;
            }

            if (!_program.UserTypes.ContainsKey("REGTYPEX"))
            {
                var regTypeX = new UserTypeDefinition { Name = "REGTYPEX", StartLine = 0, EndLine = 0 };
                foreach (var f in new[] { "AX", "BX", "CX", "DX", "BP", "SI", "DI", "FLAGS", "DS", "ES" })
                    regTypeX.Fields.Add(new UserTypeField { Name = f, TypeName = "INTEGER" });
                _program.UserTypes["REGTYPEX"] = regTypeX;
            }

            foreach (var routine in new[] { "INTERRUPT", "INTERRUPTX", "ABSOLUTE", "INT86OLD", "INT86XOLD" })
            {
                RegisterDeclaredProcedure(routine);
            }
        }

        private bool IsProcedureStart()
        {
            return (CheckKeyword("SUB") || CheckKeyword("FUNCTION")) &&
                   (Peek().Kind == QBasicTokenKind.Identifier || Peek().Kind == QBasicTokenKind.Keyword || Peek().Kind == QBasicTokenKind.BuiltInFunction);
        }

        private void ParseProgram()
        {
            ProcessIncludeMetacommands();
            PreScanProcedures();
            PreScanLabelTargets();

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd) break;

                int beforePos = _pos;

                if (CheckKeyword("DECLARE"))
                {
                    ParseDeclare();
                    continue;
                }

                if (CheckKeyword("TYPE"))
                {
                    ParseTypeDefinition();
                    continue;
                }

                if (CheckKeyword("SUB") || CheckKeyword("FUNCTION"))
                {
                    var proc = ParseProcedure();
                    if (proc != null)
                    {
                        _program.Procedures[proc.Name] = proc;
                        RegisterDeclaredProcedure(proc.Name);
                    }
                    continue;
                }

                ParseLineStatements(_program.MainStatements);

                // Hard forward-progress guarantee so unexpected block terminators can NEVER infinite-loop!
                if (_pos == beforePos && !IsAtEnd)
                {
                    var stuck = Advance();
                    _program.ParseWarnings.Add($"Line {stuck.Line}: skipped stray token '{stuck.Text}' at module level.");
                }
            }
        }

        private void ParseTypeDefinition()
        {
            int startLine = Current.Line;
            Advance(); // TYPE
            if (IsLineEnd) { SkipToEndOfLine(); return; }

            string typeName = Advance().UpperText;
            var def = new UserTypeDefinition { Name = typeName, StartLine = startLine };
            SkipToEndOfLine();

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd) break;

                int beforePos = _pos;
                if (CheckKeyword("END") && Peek().UpperText == "TYPE")
                {
                    def.EndLine = Current.Line;
                    Advance(); // END
                    Advance(); // TYPE
                    SkipToEndOfLine();
                    break;
                }

                if (IsProcedureStart()) break;

                if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                {
                    string fieldName = Advance().UpperText;
                    string fieldType = "SINGLE";
                    int fixedLen = 0;

                    if (MatchKeyword("AS"))
                    {
                        if (!IsLineEnd)
                        {
                            fieldType = Advance().UpperText;
                            if (Current.Text == "*")
                            {
                                Advance();
                                if (Current.Kind == QBasicTokenKind.Number)
                                    fixedLen = (int)ParseNumber(Advance().Text);
                                else if (!IsLineEnd)
                                    Advance();
                            }
                        }
                    }

                    def.Fields.Add(new UserTypeField
                    {
                        Name = fieldName,
                        TypeName = fieldType,
                        FixedStringLength = fixedLen
                    });
                }

                SkipToEndOfLine();
                if (_pos == beforePos && !IsAtEnd) Advance();
            }

            if (def.EndLine == 0) def.EndLine = Current.Line;
            _program.UserTypes[def.Name] = def;
        }

        private void ParseDeclare()
        {
            Advance(); // DECLARE
            if (CheckKeyword("SUB") || CheckKeyword("FUNCTION")) Advance();
            if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword || Current.Kind == QBasicTokenKind.BuiltInFunction)
            {
                RegisterDeclaredProcedure(Advance().UpperText);
            }
            SkipToEndOfLine();
        }

        private BasProcedure ParseProcedure()
        {
            int startLine = Current.Line;
            bool isFunc = Current.UpperText == "FUNCTION";
            Advance(); // SUB or FUNCTION

            if (IsLineEnd) { SkipToEndOfLine(); return null; }

            string name = Advance().UpperText;
            RegisterDeclaredProcedure(name);
            _seenFirstProcedure = true;
            var proc = new BasProcedure
            {
                Name = name,
                IsFunction = isFunc,
                StartLine = startLine
            };
            foreach (var kv in _currentDefaultLetterTypes)
                proc.DefaultLetterTypes[kv.Key] = kv.Value;

            if (MatchKind(QBasicTokenKind.LParen))
            {
                while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen)
                {
                    int pBefore = _pos;
                    if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                    {
                        string paramName = Advance().UpperText;
                        proc.Parameters.Add(paramName);
                        if (MatchKind(QBasicTokenKind.LParen))
                        {
                            while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen) Advance();
                            MatchKind(QBasicTokenKind.RParen);
                        }
                        if (MatchKeyword("AS") && !IsLineEnd)
                        {
                            string pType = Advance().UpperText;
                            proc.ParameterTypes[paramName] = pType;
                        }
                    }
                    else
                    {
                        Advance();
                    }
                    MatchKind(QBasicTokenKind.Comma);
                    if (_pos == pBefore) Advance();
                }
                MatchKind(QBasicTokenKind.RParen);
            }

            proc.IsStatic = MatchKeyword("STATIC");
            SkipToEndOfLine();

            var prevActiveProc = _activeProcedure;
            _activeProcedure = proc;
            try
            {
                while (!IsAtEnd)
                {
                    SkipEmptyLinesAndColons();
                    if (IsAtEnd) break;

                    int beforePos = _pos;
                    if (CheckKeyword("END") && (Peek().UpperText == "SUB" || Peek().UpperText == "FUNCTION"))
                    {
                        proc.EndLine = Current.Line;
                        Advance(); // END
                        Advance(); // SUB/FUNCTION
                        SkipToEndOfLine();
                        break;
                    }

                    // Guard: if a new SUB/FUNCTION starts without END SUB on the previous one, terminate cleanly!
                    if (IsProcedureStart())
                    {
                        proc.EndLine = Current.Line;
                        break;
                    }

                    ParseLineStatements(proc.Body);

                    if (_pos == beforePos && !IsAtEnd)
                    {
                        var stuck = Advance();
                        _program.ParseWarnings.Add($"Line {stuck.Line}: skipped unexpected token '{stuck.Text}' in {proc.Name}.");
                    }
                }
            }
            finally
            {
                _activeProcedure = prevActiveProc;
            }

            if (proc.EndLine == 0) proc.EndLine = Current.Line;
            return proc;
        }

        private void ParseLineStatements(List<BasStatement> target)
        {
            if (IsLineEnd)
            {
                if (Current.Kind == QBasicTokenKind.NewLine) Advance();
                return;
            }

            // Optional numeric line label at start of line (e.g., 10 PRINT "HI" or 8 IF REGION$ = ...)
            if (Current.Kind == QBasicTokenKind.Number && IsFirstTokenOnLine(Current))
            {
                int lblLine = Current.Line;
                string label = Advance().Text;
                _program.DataLabelOffsets[label] = _program.DataItems.Count;
                _program.RecordLabelLine(label, lblLine);
                target.Add(new LabelStmt { LabelName = label, SourceLine = lblLine, SourcePreview = LinePreview(lblLine) });
            }

            while (!IsLineEnd)
            {
                while (Current.Kind == QBasicTokenKind.Colon) Advance();
                if (IsLineEnd) break;

                if (IsBlockTerminator()) return;

                int beforePos = _pos;
                var stmt = ParseSingleStatement(inlineMode: false);
                if (stmt != null)
                {
                    target.Add(stmt);
                }

                if (_pendingNextCount > 0) return;

                if (_pos == beforePos && !IsLineEnd)
                {
                    Advance();
                }
            }

            if (Current.Kind == QBasicTokenKind.NewLine) Advance();
        }

        private bool IsBlockTerminator()
        {
            if (CheckKeyword("ELSE") || CheckKeyword("ELSEIF") || CheckKeyword("NEXT") ||
                CheckKeyword("WEND") || CheckKeyword("LOOP") || CheckKeyword("CASE"))
                return true;

            if (IsProcedureStart())
                return true;

            if (CheckKeyword("END"))
            {
                string next = Peek().UpperText;
                if (next == "IF" || next == "SELECT" || next == "SUB" || next == "FUNCTION" || next == "TYPE" || next == "DEF")
                    return true;
            }

            return false;
        }

        private static readonly HashSet<string> ShadowableKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CLEAR", "DRAW", "WAIT", "NAME", "OUT", "SEEK", "PLAY", "SOUND", "BEEP",
            "FILES", "KILL", "CHDIR", "MKDIR", "RMDIR", "ERASE", "SWAP", "SHELL", "WINDOW"
        };

        private BasStatement ParseSingleStatement(bool inlineMode)
        {
            int line = Current.Line;
            string preview = LinePreview(line);

            // Label: IDENTIFIER followed immediately by ':' at start of line
            if (!inlineMode &&
                (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword) &&
                Peek().Kind == QBasicTokenKind.Colon &&
                IsLikelyLabel(Current, Peek(2)))
            {
                string lbl = Advance().UpperText;
                Advance(); // ':'
                _program.DataLabelOffsets[lbl] = _program.DataItems.Count;
                _program.RecordLabelLine(lbl, line);
                return new LabelStmt { LabelName = lbl, SourceLine = line, SourcePreview = preview };
            }

            if (Current.Kind == QBasicTokenKind.Keyword &&
                ShadowableKeywords.Contains(Current.UpperText) &&
                _program.DeclaredProcedures.Contains(Current.UpperText, StringComparer.OrdinalIgnoreCase))
            {
                return ParseAssignmentOrCall(line, preview);
            }

            if (Current.Kind == QBasicTokenKind.Keyword)
            {
                switch (Current.UpperText)
                {
                    case "SUB":
                    case "FUNCTION":
                    {
                        var proc = ParseProcedure();
                        if (proc != null)
                        {
                            _program.Procedures[proc.Name] = proc;
                            RegisterDeclaredProcedure(proc.Name);
                        }
                        return null;
                    }

                    case "CLS":
                        Advance();
                        BasExpr clsMode = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new ClsStmt { Mode = clsMode, SourceLine = line, SourcePreview = preview };

                    case "SCREEN":
                        return ParseScreenStmt(line, preview);

                    case "COLOR":
                        return ParseColorStmt(line, preview);

                    case "LOCATE":
                        return ParseLocateStmt(line, preview);

                    case "WIDTH":
                        return ParseWidthStmt(line, preview);

                    case "VIEW":
                        return ParseViewStmt(line, preview);

                    case "PRINT":
                    case "LPRINT":
                        return ParsePrintStmt(line, preview);

                    case "INPUT":
                        return ParseInputStmt(line, preview, isLineInput: false);

                    case "LINE":
                        if (Peek().UpperText == "INPUT")
                        {
                            Advance(); // LINE
                            return ParseInputStmt(line, preview, isLineInput: true);
                        }
                        return ParseGraphicsLineStmt(line, preview);

                    case "SLEEP":
                        Advance();
                        BasExpr secs = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new SleepStmt { Seconds = secs, SourceLine = line, SourcePreview = preview };

                    case "PLAY":
                        Advance();
                        return new PlayStmt { MusicString = ParseExpression(), SourceLine = line, SourcePreview = preview };

                    case "SOUND":
                        Advance();
                        var freq = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var dur = ParseExpression();
                        return new SoundStmt { Frequency = freq, DurationTicks = dur, SourceLine = line, SourcePreview = preview };

                    case "BEEP":
                        Advance();
                        return new BeepStmt { SourceLine = line, SourcePreview = preview };

                    case "GOTO":
                        Advance();
                        return new GotoStmt { TargetLabel = ReadLabelTarget(), SourceLine = line, SourcePreview = preview };

                    case "GOSUB":
                        Advance();
                        return new GosubStmt { TargetLabel = ReadLabelTarget(), SourceLine = line, SourcePreview = preview };

                    case "RETURN":
                        Advance();
                        string retLbl = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ReadLabelTarget() : null;
                        return new ReturnStmt { TargetLabel = retLbl, SourceLine = line, SourcePreview = preview };

                    case "IF":
                        return ParseIfStmt(line, preview, inlineMode);

                    case "SELECT":
                        return ParseSelectCaseStmt(line, preview);

                    case "FOR":
                        return ParseForStmt(line, preview);

                    case "WHILE":
                        return ParseWhileStmt(line, preview);

                    case "DO":
                        return ParseDoLoopStmt(line, preview);

                    case "EXIT":
                        Advance();
                        string kind = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? Advance().UpperText : "SUB";
                        return new ExitStmt { TargetKind = kind, SourceLine = line, SourcePreview = preview };

                    case "END":
                    case "SYSTEM":
                    case "STOP":
                        Advance();
                        return new EndProgramStmt { SourceLine = line, SourcePreview = preview };

                    case "SHARED":
                        return ParseSharedStmt(line, preview);

                    case "DIM":
                    case "REDIM":
                    case "COMMON":
                    case "STATIC":
                        return ParseDimStmt(line, preview);

                    case "ERASE":
                        return ParseEraseStmt(line, preview);

                    case "CONST":
                        return ParseConstStmt(line, preview);

                    case "LET":
                        Advance();
                        return ParseAssignmentOrCall(line, preview);

                    case "CALL":
                        Advance();
                        return ParseExplicitCall(line, preview);

                    case "RANDOMIZE":
                        Advance();
                        BasExpr seed = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new RandomizeStmt { Seed = seed, SourceLine = line, SourcePreview = preview };

                    case "SWAP":
                    {
                        Advance();
                        var leftT = ParseAssignTarget();
                        MatchKind(QBasicTokenKind.Comma);
                        var rightT = ParseAssignTarget();
                        return new SwapStmt
                        {
                            Left = leftT,
                            Right = rightT,
                            VarA = leftT.VariableName,
                            VarB = rightT.VariableName,
                            SourceLine = line,
                            SourcePreview = preview
                        };
                    }

                    case "DATA":
                        return ParseDataStmt(line, preview);

                    case "READ":
                        return ParseReadStmt(line, preview);

                    case "RESTORE":
                        Advance();
                        string resLbl = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ReadLabelTarget() : null;
                        return new RestoreStmt { TargetLabel = resLbl, SourceLine = line, SourcePreview = preview };

                    case "OPEN":
                        return ParseOpenStmt(line, preview);

                    case "CLOSE":
                        return ParseCloseStmt(line, preview);

                    case "WRITE":
                        return ParseWriteFileStmt(line, preview);

                    case "KILL":
                        Advance();
                        return new KillStmt { FileName = ParseExpression(), SourceLine = line, SourcePreview = preview };

                    case "CHDIR":
                        Advance();
                        return new ChDirStmt { Path = ParseExpression(), SourceLine = line, SourcePreview = preview };

                    case "MKDIR":
                        Advance();
                        return new MkDirStmt { Path = ParseExpression(), SourceLine = line, SourcePreview = preview };

                    case "FILES":
                        Advance();
                        BasExpr pat = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new FilesListStmt { Pattern = pat, SourceLine = line, SourcePreview = preview };

                    case "PSET":
                    case "PRESET":
                        return ParsePsetStmt(line, preview);

                    case "CIRCLE":
                        return ParseCircleStmt(line, preview);

                    case "PAINT":
                        return ParsePaintStmt(line, preview);

                    case "GET":
                        return ParseGetStmt(line, preview);

                    case "PUT":
                        return ParsePutStmt(line, preview);

                    case "PCOPY":
                    {
                        Advance(); // PCOPY
                        var srcPage = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var dstPage = ParseExpression();
                        return new PcopyStmt { SourcePage = srcPage, DestPage = dstPage, SourceLine = line, SourcePreview = preview };
                    }

                    case "DEF":
                        if (Peek().UpperText == "SEG")
                        {
                            Advance(); // DEF
                            Advance(); // SEG
                            BasExpr segExpr = null;
                            if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
                            {
                                Advance();
                                segExpr = ParseExpression();
                            }
                            return new DefSegStmt { SegmentExpr = segExpr, SourceLine = line, SourcePreview = preview };
                        }
                        ParseDefFnStmt(line, preview);
                        return new NoOpStmt { Note = "DEF FN", SourceLine = line, SourcePreview = preview };

                    case "BSAVE":
                    {
                        Advance(); // BSAVE
                        var fExpr = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var offExpr = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var lenExpr = ParseExpression();
                        return new BsaveStmt { FileName = fExpr, OffsetExpr = offExpr, LengthExpr = lenExpr, SourceLine = line, SourcePreview = preview };
                    }

                    case "BLOAD":
                    {
                        Advance(); // BLOAD
                        var fExpr = ParseExpression();
                        BasExpr offExpr = null;
                        if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary)
                            offExpr = ParseExpression();
                        return new BloadStmt { FileName = fExpr, OffsetExpr = offExpr, SourceLine = line, SourcePreview = preview };
                    }

                    case "POKE":
                    {
                        Advance();
                        var addr = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var val = ParseExpression();
                        return new PokeStmt { AddressExpr = addr, ValueExpr = val, SourceLine = line, SourcePreview = preview };
                    }

                    case "PALETTE":
                    {
                        Advance();
                        BasExpr attr = null, col = null;
                        if (!IsStatementBoundary && !CheckKeyword("ELSE") && !CheckKeyword("USING"))
                        {
                            attr = ParseExpression();
                            if (MatchKind(QBasicTokenKind.Comma)) col = ParseExpression();
                        }
                        while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                        return new PaletteStmt { AttributeExpr = attr, ColorExpr = col, SourceLine = line, SourcePreview = preview };
                    }

                    case "RUN":
                    case "CHAIN":
                    {
                        bool isChain = Current.UpperText == "CHAIN";
                        Advance();
                        BasExpr target = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new RunProgramStmt { TargetProgram = target, IsChain = isChain, SourceLine = line, SourcePreview = preview };
                    }

                    case "SHELL":
                    {
                        Advance();
                        BasExpr cmd = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
                        return new ShellStmt { CommandExpr = cmd, SourceLine = line, SourcePreview = preview };
                    }

                    case "ON":
                        return ParseOnStmt(line, preview);

                    case "RESUME":
                    {
                        Advance();
                        if (MatchKeyword("NEXT"))
                            return new ResumeStmt { IsNext = true, SourceLine = line, SourcePreview = preview };
                        string rLbl = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ReadLabelTarget() : null;
                        return new ResumeStmt { TargetLabel = rLbl, SourceLine = line, SourcePreview = preview };
                    }

                    case "DEFINT":
                    case "DEFLNG":
                    case "DEFSNG":
                    case "DEFDBL":
                    case "DEFSTR":
                        ParseDefTypeStmt();
                        return new NoOpStmt { Note = "DEFTYPE", SourceLine = line, SourcePreview = preview };

                    case "TYPE":
                        ParseTypeDefinition();
                        return new NoOpStmt { Note = "TYPE", SourceLine = line, SourcePreview = preview };

                    case "OPTION":
                    {
                        Advance(); // OPTION
                        if (!IsStatementBoundary && Current.UpperText == "BASE")
                        {
                            Advance(); // BASE
                            if (Current.Kind == QBasicTokenKind.Number)
                            {
                                int b = (int)ParseNumber(Advance().Text);
                                _program.OptionBase = b == 1 ? 1 : 0;
                            }
                        }
                        while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                        return new NoOpStmt { Note = "OPTION", SourceLine = line, SourcePreview = preview };
                    }

                    case "OUT":
                    {
                        Advance(); // OUT
                        var port = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var val = ParseExpression();
                        return new OutStmt { PortExpr = port, ValueExpr = val, SourceLine = line, SourcePreview = preview };
                    }

                    case "SEEK":
                    {
                        Advance(); // SEEK
                        MatchKind(QBasicTokenKind.Hash);
                        var handle = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var posExpr = ParseExpression();
                        return new SeekStmt { FileHandle = handle, PositionExpr = posExpr, SourceLine = line, SourcePreview = preview };
                    }

                    case "WAIT":
                    {
                        Advance(); // WAIT
                        var port = ParseExpression();
                        MatchKind(QBasicTokenKind.Comma);
                        var andMask = ParseExpression();
                        BasExpr xorMask = MatchKind(QBasicTokenKind.Comma) ? ParseExpression() : null;
                        return new WaitStmt { PortExpr = port, AndMaskExpr = andMask, XorMaskExpr = xorMask, SourceLine = line, SourcePreview = preview };
                    }

                    case "DRAW":
                    {
                        Advance(); // DRAW
                        var cmdExpr = ParseExpression();
                        return new DrawStmt { CommandExpr = cmdExpr, SourceLine = line, SourcePreview = preview };
                    }

                    case "WINDOW":
                        return ParseWindowStmt(line, preview);

                    case "CLEAR":
                    case "NAME":
                    case "RMDIR":
                    {
                        string ignored = Advance().UpperText;
                        while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                        return new NoOpStmt { Note = ignored, SourceLine = line, SourcePreview = preview };
                    }
                }
            }

            if (Current.Text == "?")
            {
                return ParsePrintStmt(line, preview);
            }

            // Handle MID$(var$, start [, len]) = expr$ in-place string mutation statement
            if (Current.UpperText == "MID$" && Peek().Kind == QBasicTokenKind.LParen)
            {
                return ParseMidAssignStmt(line, preview);
            }

            // Handle event-trapping commands like TIMER ON / TIMER OFF / TIMER STOP (e.g., WETSPOT.BAS)
            if (Current.UpperText == "TIMER" && Peek().UpperText is "ON" or "OFF" or "STOP")
            {
                Advance();
                Advance();
                return new NoOpStmt { Note = "TIMER", SourceLine = line, SourcePreview = preview };
            }

            // Handle KEY OFF/ON/LIST, KEY(n) ON/OFF/STOP, and KEY n, str$ (without reserving KEY as a keyword)
            if (Current.UpperText == "KEY" && Peek().Kind != QBasicTokenKind.Operator)
            {
                var nextTok = Peek();
                if (nextTok.UpperText is "OFF" or "ON" or "LIST" ||
                    nextTok.Kind == QBasicTokenKind.LParen ||
                    nextTok.Kind == QBasicTokenKind.Number)
                {
                    return ParseKeyStmt(line, preview);
                }
            }

            if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.BuiltInFunction)
            {
                return ParseAssignmentOrCall(line, preview);
            }

            string bad = Advance().Text;
            _program.ParseWarnings.Add($"Line {line}: skipped unexpected token '{bad}'.");
            return null;
        }

        private void ParseDefFnStmt(int line, string preview)
        {
            Advance(); // DEF
            if (IsStatementBoundary) return;

            string fnName = Advance().UpperText;
            RegisterDeclaredProcedure(fnName);

            var proc = new BasProcedure
            {
                Name = fnName,
                IsFunction = true,
                StartLine = line
            };

            if (MatchKind(QBasicTokenKind.LParen))
            {
                while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen)
                {
                    int pb = _pos;
                    if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                    {
                        string pName = Advance().UpperText;
                        proc.Parameters.Add(pName);
                        if (MatchKeyword("AS") && !IsLineEnd) proc.ParameterTypes[pName] = Advance().UpperText;
                    }
                    else
                    {
                        Advance();
                    }
                    MatchKind(QBasicTokenKind.Comma);
                    if (_pos == pb) Advance();
                }
                MatchKind(QBasicTokenKind.RParen);
            }

            if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
            {
                Advance(); // '='
                var expr = ParseExpression();
                proc.Body.Add(new AssignStmt
                {
                    VariableName = fnName,
                    Value = expr,
                    SourceLine = line,
                    SourcePreview = preview
                });
                proc.EndLine = line;
            }
            else
            {
                // Multi-line DEF FN ... END DEF
                SkipToEndOfLine();
                while (!IsAtEnd)
                {
                    SkipEmptyLinesAndColons();
                    if (IsAtEnd) break;
                    int b = _pos;
                    if (CheckKeyword("END") && Peek().UpperText == "DEF")
                    {
                        proc.EndLine = Current.Line;
                        Advance(); Advance();
                        SkipToEndOfLine();
                        break;
                    }
                    if (IsProcedureStart()) break;
                    ParseLineStatements(proc.Body);
                    if (_pos == b && !IsAtEnd) Advance();
                }
                if (proc.EndLine == 0) proc.EndLine = Current.Line;
            }

            _program.Procedures[proc.Name] = proc;
        }

        private void ParseDefTypeStmt()
        {
            string kw = Advance().UpperText;
            QBasicDataType dt = kw switch
            {
                "DEFINT" => QBasicDataType.Integer,
                "DEFLNG" => QBasicDataType.Long,
                "DEFDBL" => QBasicDataType.Double,
                "DEFSTR" => QBasicDataType.String,
                _ => QBasicDataType.Single
            };

            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                if (Current.Kind == QBasicTokenKind.Identifier)
                {
                    char start = char.ToUpperInvariant(Advance().Text[0]);
                    char end = start;
                    if (Current.Text == "-")
                    {
                        Advance();
                        if (Current.Kind == QBasicTokenKind.Identifier)
                            end = char.ToUpperInvariant(Advance().Text[0]);
                    }
                    for (char c = start; c <= end && c <= 'Z'; c++)
                    {
                        _currentDefaultLetterTypes[c] = dt;
                        if (_activeProcedure != null)
                        {
                            _activeProcedure.DefaultLetterTypes[c] = dt;
                        }
                        else if (!_seenFirstProcedure)
                        {
                            _program.DefaultLetterTypes[c] = dt;
                        }
                    }
                }
                else
                {
                    Advance();
                }
                MatchKind(QBasicTokenKind.Comma);
            }
        }

        private BasStatement ParseKeyStmt(int line, string preview)
        {
            Advance(); // KEY
            if (Current.UpperText is "OFF" or "ON" or "LIST")
            {
                string mode = Advance().UpperText;
                return new KeyStmt { Action = mode, SourceLine = line, SourcePreview = preview };
            }
            if (MatchKind(QBasicTokenKind.LParen))
            {
                var keyExpr = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
                string action = Current.UpperText switch
                {
                    "ON" => "TRAP_ON",
                    "OFF" => "TRAP_OFF",
                    "STOP" => "TRAP_STOP",
                    _ => "TRAP_OFF"
                };
                if (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                return new KeyStmt { Action = action, KeyNumber = keyExpr, SourceLine = line, SourcePreview = preview };
            }
            var numExpr = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            BasExpr valExpr = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? ParseExpression() : null;
            return new KeyStmt { Action = "DEFINE", KeyNumber = numExpr, ValueExpr = valExpr, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseOnStmt(int line, string preview)
        {
            Advance(); // ON
            if (MatchKeyword("ERROR"))
            {
                if (MatchKeyword("RESUME") && MatchKeyword("NEXT"))
                    return new OnErrorStmt { TargetLabel = "__RESUME_NEXT__", SourceLine = line, SourcePreview = preview };
                MatchKeyword("GOTO");
                string target = !IsStatementBoundary ? ReadLabelTarget() : "0";
                return new OnErrorStmt { TargetLabel = target, SourceLine = line, SourcePreview = preview };
            }

            if (Current.UpperText == "KEY" && Peek().Kind == QBasicTokenKind.LParen)
            {
                Advance(); // KEY
                Advance(); // (
                var keyExpr = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
                if (MatchKeyword("GOSUB"))
                {
                    string target = !IsStatementBoundary ? ReadLabelTarget() : "0";
                    return new OnKeyStmt { KeyNumber = keyExpr, TargetLabel = target, SourceLine = line, SourcePreview = preview };
                }
                while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                return new NoOpStmt { Note = "ON KEY", SourceLine = line, SourcePreview = preview };
            }

            // ON expr GOTO label1, label2, ...  /  ON expr GOSUB label1, label2, ...
            if (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int saved = _pos;
                var idxExpr = ParseExpression();
                if (CheckKeyword("GOTO") || CheckKeyword("GOSUB"))
                {
                    bool isGosub = MatchKeyword("GOSUB");
                    if (!isGosub) Advance(); // GOTO
                    var branch = new OnBranchStmt
                    {
                        IndexExpr = idxExpr,
                        IsGosub = isGosub,
                        SourceLine = line,
                        SourcePreview = preview
                    };
                    while (!IsStatementBoundary && !CheckKeyword("ELSE"))
                    {
                        string lbl = ReadLabelTarget();
                        if (!string.IsNullOrEmpty(lbl)) branch.Targets.Add(lbl);
                        if (!MatchKind(QBasicTokenKind.Comma)) break;
                    }
                    return branch;
                }
                _pos = saved;
            }

            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
            return new NoOpStmt { Note = "ON", SourceLine = line, SourcePreview = preview };
        }

        private bool IsGraphicsGetOrPut()
        {
            if (CheckKeyword("STEP"))
                return true;

            if (Current.Kind != QBasicTokenKind.LParen)
                return false;

            // Graphics GET/PUT coordinates always have a comma at depth 1: (x, y).
            // A parenthesized file handle like (1) or (h%) has no top-level comma.
            int depth = 0;
            for (int i = _pos; i < _tokens.Count; i++)
            {
                var tok = _tokens[i];
                if (tok.Kind == QBasicTokenKind.NewLine || tok.Kind == QBasicTokenKind.EndOfFile || tok.Kind == QBasicTokenKind.Colon)
                    break;
                if (tok.Kind == QBasicTokenKind.LParen)
                {
                    depth++;
                }
                else if (tok.Kind == QBasicTokenKind.Comma && depth == 1)
                {
                    return true;
                }
                else if (tok.Kind == QBasicTokenKind.RParen)
                {
                    depth--;
                    if (depth == 0)
                        return false;
                }
            }
            return false;
        }

        private BasStatement ParseGetStmt(int line, string preview)
        {
            Advance(); // GET
            if (MatchKind(QBasicTokenKind.Hash) || (!IsStatementBoundary && !CheckKeyword("ELSE") && !IsGraphicsGetOrPut()))
            {
                var handle = ParseExpression();
                BasExpr recPos = null;
                AssignTarget target = null;
                if (MatchKind(QBasicTokenKind.Comma))
                {
                    if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        recPos = ParseExpression();
                    if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        target = ParseAssignTarget();
                }
                while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                return new GetFileStmt { FileHandle = handle, RecordPosition = recPos, Target = target, SourceLine = line, SourcePreview = preview };
            }

            bool step1 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x1 = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y1 = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            if (Current.Text == "-") Advance();
            bool step2 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x2 = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y2 = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            MatchKind(QBasicTokenKind.Comma);
            string arrName = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? Advance().UpperText : "SPRITE";
            // Optional array index expression like PICTURE(1) or Crab&((2000 * i) + (100 * ii))
            BasExpr indexExpr = null;
            if (MatchKind(QBasicTokenKind.LParen))
            {
                if (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    indexExpr = ParseExpression();
                    // Consume any additional dimensions / balanced tokens before matching ')'
                    int depth = 1;
                    while (!IsStatementBoundary && depth > 0)
                    {
                        if (Current.Kind == QBasicTokenKind.LParen) { depth++; Advance(); }
                        else if (Current.Kind == QBasicTokenKind.RParen) { depth--; Advance(); }
                        else Advance();
                    }
                }
                else
                {
                    MatchKind(QBasicTokenKind.RParen);
                }
            }
            return new GetGraphicsStmt { Step1 = step1, Step2 = step2, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, ArrayName = arrName, IndexExpr = indexExpr, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParsePutStmt(int line, string preview)
        {
            Advance(); // PUT
            if (MatchKind(QBasicTokenKind.Hash) || (!IsStatementBoundary && !CheckKeyword("ELSE") && !IsGraphicsGetOrPut()))
            {
                var handle = ParseExpression();
                BasExpr recPos = null;
                AssignTarget target = null;
                if (MatchKind(QBasicTokenKind.Comma))
                {
                    if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        recPos = ParseExpression();
                    if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        target = ParseAssignTarget();
                }
                while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
                return new PutFileStmt { FileHandle = handle, RecordPosition = recPos, Target = target, SourceLine = line, SourcePreview = preview };
            }

            bool step1 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            MatchKind(QBasicTokenKind.Comma);
            string arrName = (!IsStatementBoundary && !CheckKeyword("ELSE")) ? Advance().UpperText : "SPRITE";
            BasExpr indexExpr = null;
            if (MatchKind(QBasicTokenKind.LParen))
            {
                if (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    indexExpr = ParseExpression();
                    int depth = 1;
                    while (!IsStatementBoundary && depth > 0)
                    {
                        if (Current.Kind == QBasicTokenKind.LParen) { depth++; Advance(); }
                        else if (Current.Kind == QBasicTokenKind.RParen) { depth--; Advance(); }
                        else Advance();
                    }
                }
                else
                {
                    MatchKind(QBasicTokenKind.RParen);
                }
            }
            string action = "XOR"; // QBasic default for PUT is XOR
            if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                action = Advance().UpperText;
            }
            return new PutGraphicsStmt { Step1 = step1, X = x, Y = y, ArrayName = arrName, IndexExpr = indexExpr, Action = action, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParsePaintStmt(int line, string preview)
        {
            Advance(); // PAINT
            bool step1 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            BasExpr fill = null, border = null;
            if (MatchKind(QBasicTokenKind.Comma))
            {
                if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary && !CheckKeyword("ELSE"))
                    fill = ParseExpression();
                if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                    border = ParseExpression();
            }
            return new GraphicsStmt
            {
                Command = "PAINT",
                Step1 = step1,
                X1 = x,
                Y1 = y,
                ColorExpr = fill,
                BorderColorExpr = border,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseEraseStmt(int line, string preview)
        {
            Advance(); // ERASE
            var stmt = new EraseStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                if (Current.Kind == QBasicTokenKind.Identifier)
                    stmt.ArrayNames.Add(Advance().UpperText);
                else
                    Advance();
                MatchKind(QBasicTokenKind.Comma);
            }
            return stmt;
        }

        private bool IsFirstTokenOnLine(QBasicToken tok)
        {
            string lineText = tok.Line >= 1 && tok.Line <= _sourceLines.Length ? _sourceLines[tok.Line - 1] : "";
            int leading = 0;
            while (leading < lineText.Length && (lineText[leading] == ' ' || lineText[leading] == '\t')) leading++;
            return tok.Column - 1 == leading;
        }

        private bool IsLikelyLabel(QBasicToken tok, QBasicToken tokenAfterColon)
        {
            if (!IsFirstTokenOnLine(tok)) return false;
            if (tok.Kind == QBasicTokenKind.Keyword) return false;
            char last = tok.Text[^1];
            if (last == '$' || last == '%' || last == '&' || last == '!' || last == '#') return false;
            if (_program.DeclaredProcedures.Contains(tok.UpperText, StringComparer.OrdinalIgnoreCase))
            {
                bool standaloneLabel = tokenAfterColon == null
                    || tokenAfterColon.Kind == QBasicTokenKind.NewLine
                    || tokenAfterColon.Kind == QBasicTokenKind.EndOfFile;
                return standaloneLabel || _referencedLabelTargets.Contains(tok.UpperText);
            }
            return true;
        }

        private string ReadLabelTarget()
        {
            if (IsStatementBoundary) return string.Empty;
            return Advance().UpperText;
        }

        private BasStatement ParseScreenStmt(int line, string preview)
        {
            Advance();
            var args = ParseOptionalCommaArgs(4);
            return new ScreenStmt
            {
                Mode = args.Count > 0 ? args[0] : null,
                ColorSwitch = args.Count > 1 ? args[1] : null,
                ActivePage = args.Count > 2 ? args[2] : null,
                VisualPage = args.Count > 3 ? args[3] : null,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseColorStmt(int line, string preview)
        {
            Advance();
            var args = ParseOptionalCommaArgs(3);
            return new ColorStmt
            {
                Foreground = args.Count > 0 ? args[0] : null,
                Background = args.Count > 1 ? args[1] : null,
                Border = args.Count > 2 ? args[2] : null,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseLocateStmt(int line, string preview)
        {
            Advance();
            var args = ParseOptionalCommaArgs(5);
            return new LocateStmt
            {
                Row = args.Count > 0 ? args[0] : null,
                Column = args.Count > 1 ? args[1] : null,
                Cursor = args.Count > 2 ? args[2] : null,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseWidthStmt(int line, string preview)
        {
            Advance();
            var args = ParseOptionalCommaArgs(2);
            return new WidthStmt
            {
                Columns = args.Count > 0 ? args[0] : null,
                Rows = args.Count > 1 ? args[1] : null,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseViewStmt(int line, string preview)
        {
            Advance(); // VIEW
            if (MatchKeyword("PRINT"))
            {
                BasExpr top = null, bottom = null;
                if (!IsStatementBoundary && !CheckKeyword("ELSE"))
                {
                    top = ParseExpression();
                    if (MatchKeyword("TO")) bottom = ParseExpression();
                }
                return new ViewPrintStmt { TopRow = top, BottomRow = bottom, SourceLine = line, SourcePreview = preview };
            }

            bool isScreen = MatchKeyword("SCREEN");
            if (IsStatementBoundary || CheckKeyword("ELSE"))
            {
                return new ViewGraphicsStmt { IsReset = true, IsScreenCoords = isScreen, SourceLine = line, SourcePreview = preview };
            }

            if (MatchKind(QBasicTokenKind.LParen))
            {
                var x1 = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
                var y1 = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
                if (Current.Text == "-") Advance();
                MatchKind(QBasicTokenKind.LParen);
                var x2 = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
                var y2 = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);

                BasExpr fill = null, border = null;
                if (MatchKind(QBasicTokenKind.Comma))
                {
                    if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        fill = ParseExpression();
                    if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        border = ParseExpression();
                }
                return new ViewGraphicsStmt
                {
                    IsReset = false,
                    IsScreenCoords = isScreen,
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    FillColor = fill,
                    BorderColor = border,
                    SourceLine = line,
                    SourcePreview = preview
                };
            }

            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
            return new NoOpStmt { Note = "VIEW", SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseWindowStmt(int line, string preview)
        {
            Advance(); // WINDOW
            bool isScreen = MatchKeyword("SCREEN");
            if (IsStatementBoundary || CheckKeyword("ELSE"))
            {
                return new WindowStmt { IsReset = true, IsScreenCoords = isScreen, SourceLine = line, SourcePreview = preview };
            }

            if (MatchKind(QBasicTokenKind.LParen))
            {
                var x1 = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
                var y1 = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
                if (Current.Text == "-") Advance();
                MatchKind(QBasicTokenKind.LParen);
                var x2 = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
                var y2 = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);

                return new WindowStmt
                {
                    IsReset = false,
                    IsScreenCoords = isScreen,
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    SourceLine = line,
                    SourcePreview = preview
                };
            }

            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
            return new NoOpStmt { Note = "WINDOW", SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseMidAssignStmt(int line, string preview)
        {
            Advance(); // MID$
            MatchKind(QBasicTokenKind.LParen);
            var target = ParseAssignTarget();
            MatchKind(QBasicTokenKind.Comma);
            var startExpr = ParseExpression();
            BasExpr lenExpr = null;
            if (MatchKind(QBasicTokenKind.Comma))
            {
                lenExpr = ParseExpression();
            }
            MatchKind(QBasicTokenKind.RParen);
            if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
                Advance();
            var valExpr = ParseExpression();
            return new MidAssignStmt
            {
                Target = target,
                StartExpr = startExpr,
                LengthExpr = lenExpr,
                ValueExpr = valExpr,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private List<BasExpr> ParseOptionalCommaArgs(int maxArgs)
        {
            var result = new List<BasExpr>();
            while (!IsStatementBoundary && !CheckKeyword("ELSE") && result.Count < maxArgs)
            {
                if (Current.Kind == QBasicTokenKind.Comma)
                {
                    result.Add(null);
                    Advance();
                    continue;
                }
                result.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }
            return result;
        }

        private BasStatement ParsePrintStmt(int line, string preview)
        {
            Advance();
            BasExpr fileHandle = null;

            if (MatchKind(QBasicTokenKind.Hash))
            {
                fileHandle = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
            }

            // Optional USING fmt$;
            BasExpr usingFormat = null;
            if (MatchKeyword("USING"))
            {
                if (!IsStatementBoundary) usingFormat = ParseExpression();
                MatchKind(QBasicTokenKind.Semicolon);
            }

            var stmt = new PrintStmt
            {
                FileHandle = fileHandle,
                UsingFormat = usingFormat,
                SourceLine = line,
                SourcePreview = preview
            };

            if (IsStatementBoundary || CheckKeyword("ELSE"))
                return stmt;

            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int before = _pos;
                if (Current.Kind == QBasicTokenKind.Comma)
                {
                    Advance();
                    stmt.Items.Add(new PrintItem { Expression = null, Separator = "," });
                    if (IsStatementBoundary || CheckKeyword("ELSE")) { stmt.SuppressNewLine = true; break; }
                    continue;
                }

                if (Current.Kind == QBasicTokenKind.Semicolon)
                {
                    Advance();
                    stmt.Items.Add(new PrintItem { Expression = null, Separator = ";" });
                    if (IsStatementBoundary || CheckKeyword("ELSE")) { stmt.SuppressNewLine = true; break; }
                    continue;
                }

                if (Current.UpperText == "TAB" && Peek().Kind == QBasicTokenKind.LParen)
                {
                    Advance(); Advance();
                    var tabExpr = ParseExpression();
                    MatchKind(QBasicTokenKind.RParen);
                    string sep = ReadPrintSeparator();
                    stmt.Items.Add(new PrintItem { Expression = tabExpr, Separator = sep, IsTabCall = true });
                    if ((IsStatementBoundary || CheckKeyword("ELSE")) && sep != null) stmt.SuppressNewLine = true;
                    continue;
                }

                if (Current.UpperText == "SPC" && Peek().Kind == QBasicTokenKind.LParen)
                {
                    Advance(); Advance();
                    var spcExpr = ParseExpression();
                    MatchKind(QBasicTokenKind.RParen);
                    string sep = ReadPrintSeparator();
                    stmt.Items.Add(new PrintItem { Expression = spcExpr, Separator = sep, IsSpcCall = true });
                    if ((IsStatementBoundary || CheckKeyword("ELSE")) && sep != null) stmt.SuppressNewLine = true;
                    continue;
                }

                var expr = ParseExpression();
                string afterSep = ReadPrintSeparator();
                stmt.Items.Add(new PrintItem { Expression = expr, Separator = afterSep });

                if ((IsStatementBoundary || CheckKeyword("ELSE")) && afterSep != null)
                {
                    stmt.SuppressNewLine = true;
                    break;
                }

                if (_pos == before) Advance();
            }

            return stmt;
        }

        private string ReadPrintSeparator()
        {
            if (Current.Kind == QBasicTokenKind.Comma) { Advance(); return ","; }
            if (Current.Kind == QBasicTokenKind.Semicolon) { Advance(); return ";"; }
            return null;
        }

        private AssignTarget ParseAssignTarget()
        {
            string name = Advance().UpperText;
            List<BasExpr> indices = null;
            string memberField = null;

            if (MatchKind(QBasicTokenKind.LParen))
            {
                indices = new List<BasExpr>();
                while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    int b = _pos;
                    indices.Add(ParseExpression());
                    if (!MatchKind(QBasicTokenKind.Comma)) break;
                    if (_pos == b) Advance();
                }
                MatchKind(QBasicTokenKind.RParen);

                if (Current.Text == "." && (Peek().Kind == QBasicTokenKind.Identifier || Peek().Kind == QBasicTokenKind.Keyword))
                {
                    Advance(); // '.'
                    memberField = Advance().UpperText;
                }
            }

            return new AssignTarget { VariableName = name, ArrayIndices = indices, MemberField = memberField };
        }

        private BasStatement ParseInputStmt(int line, string preview, bool isLineInput)
        {
            Advance(); // INPUT
            BasExpr fileHandle = null;
            if (MatchKind(QBasicTokenKind.Hash))
            {
                fileHandle = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
            }

            MatchKind(QBasicTokenKind.Semicolon);

            string prompt = null;
            bool showQuestionMark = !isLineInput;
            if (Current.Kind == QBasicTokenKind.StringLiteral)
            {
                prompt = Unquote(Advance().Text);
                if (MatchKind(QBasicTokenKind.Semicolon)) showQuestionMark = !isLineInput;
                else if (MatchKind(QBasicTokenKind.Comma)) showQuestionMark = false;
            }

            var stmt = new InputStmt
            {
                FileHandle = fileHandle,
                IsLineInput = isLineInput,
                Prompt = prompt,
                ShowQuestionMark = showQuestionMark,
                SourceLine = line,
                SourcePreview = preview
            };

            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                {
                    var t = ParseAssignTarget();
                    stmt.Targets.Add(t);
                    stmt.TargetVariables.Add(t.VariableName);
                }
                else
                {
                    Advance();
                }
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }

            return stmt;
        }

        private BasStatement ParseIfStmt(int line, string preview, bool inlineMode)
        {
            Advance(); // IF
            var cond = ParseExpression();
            MatchKeyword("THEN");

            var ifStmt = new IfStmt { SourceLine = line, SourcePreview = preview };
            var mainBranch = new IfBranch { Condition = cond, SourceLine = line };
            ifStmt.Branches.Add(mainBranch);

            if (!IsLineEnd)
            {
                if (Current.Kind == QBasicTokenKind.Number)
                {
                    mainBranch.Statements.Add(new GotoStmt { TargetLabel = Advance().Text, SourceLine = line, SourcePreview = preview });
                }
                else
                {
                    while (!IsLineEnd && !CheckKeyword("ELSE"))
                    {
                        while (Current.Kind == QBasicTokenKind.Colon) Advance();
                        if (IsLineEnd || CheckKeyword("ELSE")) break;
                        int b = _pos;
                        var s = ParseSingleStatement(inlineMode: true);
                        if (s != null) mainBranch.Statements.Add(s);
                        if (_pos == b && !IsLineEnd) Advance();
                    }
                }

                if (MatchKeyword("ELSE"))
                {
                    var elseBranch = new IfBranch { Condition = null, SourceLine = Current.Line };
                    ifStmt.Branches.Add(elseBranch);
                    while (Current.Kind == QBasicTokenKind.Colon) Advance();
                    if (Current.Kind == QBasicTokenKind.Number)
                    {
                        elseBranch.Statements.Add(new GotoStmt { TargetLabel = Advance().Text, SourceLine = line, SourcePreview = preview });
                    }
                    else
                    {
                        while (!IsLineEnd)
                        {
                            while (Current.Kind == QBasicTokenKind.Colon) Advance();
                            if (IsLineEnd) break;
                            int b = _pos;
                            var s = ParseSingleStatement(inlineMode: true);
                            if (s != null) elseBranch.Statements.Add(s);
                            if (_pos == b && !IsLineEnd) Advance();
                        }
                    }
                }

                return ifStmt;
            }

            // Multi-line block IF ... ELSEIF ... ELSE ... END IF
            Advance(); // newline
            var activeBranch = mainBranch;

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd || IsProcedureStart()) break;

                int b = _pos;
                if (CheckKeyword("END") && Peek().UpperText == "IF")
                {
                    Advance(); Advance();
                    break;
                }

                if (CheckKeyword("ELSEIF"))
                {
                    int bLine = Current.Line;
                    Advance();
                    var eCond = ParseExpression();
                    MatchKeyword("THEN");
                    activeBranch = new IfBranch { Condition = eCond, SourceLine = bLine };
                    ifStmt.Branches.Add(activeBranch);
                    SkipToEndOfLine();
                    continue;
                }

                if (CheckKeyword("ELSE"))
                {
                    int bLine = Current.Line;
                    Advance();
                    activeBranch = new IfBranch { Condition = null, SourceLine = bLine };
                    ifStmt.Branches.Add(activeBranch);
                    // Handle inline statements after ELSE on same line if any
                    if (!IsLineEnd) ParseLineStatements(activeBranch.Statements);
                    else SkipToEndOfLine();
                    continue;
                }

                ParseLineStatements(activeBranch.Statements);
                if (_pos == b && !IsAtEnd) Advance();
            }

            return ifStmt;
        }

        private BasStatement ParseSelectCaseStmt(int line, string preview)
        {
            Advance(); // SELECT
            MatchKeyword("CASE");
            var testExpr = ParseExpression();
            SkipToEndOfLine();

            var selectStmt = new SelectCaseStmt
            {
                TestExpression = testExpr,
                SourceLine = line,
                SourcePreview = preview
            };

            CaseClause currentClause = null;

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd || IsProcedureStart()) break;

                int b = _pos;
                if (CheckKeyword("END") && Peek().UpperText == "SELECT")
                {
                    Advance(); Advance();
                    break;
                }

                if (CheckKeyword("CASE"))
                {
                    int cLine = Current.Line;
                    Advance(); // CASE
                    if (MatchKeyword("ELSE"))
                    {
                        currentClause = new CaseClause { IsElse = true, SourceLine = cLine };
                        selectStmt.Cases.Add(currentClause);
                    }
                    else
                    {
                        currentClause = new CaseClause { IsElse = false, SourceLine = cLine };
                        selectStmt.Cases.Add(currentClause);
                        while (!IsLineEnd && Current.Kind != QBasicTokenKind.Colon)
                        {
                            int cb = _pos;
                            if (MatchKeyword("IS"))
                            {
                                string op = Current.Kind == QBasicTokenKind.Operator ? Advance().Text : "=";
                                var val = ParseExpression();
                                currentClause.Matches.Add(new CaseMatch { ComparisonOp = op, Value = val });
                            }
                            else
                            {
                                var val = ParseExpression();
                                if (MatchKeyword("TO"))
                                {
                                    var endVal = ParseExpression();
                                    currentClause.Matches.Add(new CaseMatch { Value = val, RangeEnd = endVal });
                                }
                                else
                                {
                                    currentClause.Matches.Add(new CaseMatch { Value = val });
                                }
                            }
                            if (!MatchKind(QBasicTokenKind.Comma)) break;
                            if (_pos == cb) Advance();
                        }
                    }

                    if (Current.Kind == QBasicTokenKind.Colon)
                        ParseLineStatements(currentClause.Statements);
                    else
                        SkipToEndOfLine();
                    continue;
                }

                if (currentClause != null)
                {
                    ParseLineStatements(currentClause.Statements);
                }
                else
                {
                    SkipToEndOfLine();
                }

                if (_pos == b && !IsAtEnd) Advance();
            }

            return selectStmt;
        }

        private BasStatement ParseForStmt(int line, string preview)
        {
            Advance(); // FOR
            string loopVar = Advance().UpperText;
            if (Current.Text == "=") Advance();
            var startExpr = ParseExpression();
            MatchKeyword("TO");
            var endExpr = ParseExpression();
            BasExpr stepExpr = null;
            if (MatchKeyword("STEP")) stepExpr = ParseExpression();

            var forStmt = new ForStmt
            {
                LoopVar = loopVar,
                StartExpr = startExpr,
                EndExpr = endExpr,
                StepExpr = stepExpr,
                SourceLine = line,
                SourcePreview = preview
            };

            if (Current.Kind == QBasicTokenKind.NewLine) Advance();

            while (!IsAtEnd)
            {
                if (_pendingNextCount > 0)
                {
                    _pendingNextCount--;
                    break;
                }

                SkipEmptyLinesAndColons();
                if (IsAtEnd || IsProcedureStart()) break;

                int b = _pos;
                if (CheckKeyword("NEXT"))
                {
                    Advance();
                    int closedCount = 1;
                    if (!IsStatementBoundary && Current.Kind == QBasicTokenKind.Identifier)
                    {
                        Advance();
                        while (MatchKind(QBasicTokenKind.Comma))
                        {
                            closedCount++;
                            if (!IsStatementBoundary && Current.Kind == QBasicTokenKind.Identifier)
                                Advance();
                        }
                    }
                    if (closedCount > 1)
                    {
                        _pendingNextCount += closedCount - 1;
                    }
                    break;
                }

                ParseLineStatements(forStmt.Body);
                if (_pos == b && !IsAtEnd) Advance();
            }

            return forStmt;
        }

        private BasStatement ParseWhileStmt(int line, string preview)
        {
            Advance(); // WHILE
            var cond = ParseExpression();
            if (Current.Kind == QBasicTokenKind.NewLine) Advance();

            var whileStmt = new WhileStmt
            {
                Condition = cond,
                SourceLine = line,
                SourcePreview = preview
            };

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd || IsProcedureStart()) break;

                int b = _pos;
                if (CheckKeyword("WEND"))
                {
                    Advance();
                    break;
                }
                ParseLineStatements(whileStmt.Body);
                if (_pos == b && !IsAtEnd) Advance();
            }

            return whileStmt;
        }

        private BasStatement ParseDoLoopStmt(int line, string preview)
        {
            Advance(); // DO
            BasExpr preCond = null;
            bool preUntil = false;
            if (MatchKeyword("WHILE")) { preCond = ParseExpression(); preUntil = false; }
            else if (MatchKeyword("UNTIL")) { preCond = ParseExpression(); preUntil = true; }
            if (Current.Kind == QBasicTokenKind.NewLine) Advance();

            var body = new List<BasStatement>();
            BasExpr postCond = null;
            bool postUntil = false;

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd || IsProcedureStart()) break;

                int b = _pos;
                if (CheckKeyword("LOOP"))
                {
                    Advance();
                    if (MatchKeyword("WHILE")) { postCond = ParseExpression(); postUntil = false; }
                    else if (MatchKeyword("UNTIL")) { postCond = ParseExpression(); postUntil = true; }
                    break;
                }
                ParseLineStatements(body);
                if (_pos == b && !IsAtEnd) Advance();
            }

            var doStmt = new DoLoopStmt
            {
                PreCondition = preCond,
                PreIsUntil = preUntil,
                PostCondition = postCond,
                PostIsUntil = postUntil,
                SourceLine = line,
                SourcePreview = preview
            };
            doStmt.Body.AddRange(body);
            return doStmt;
        }

        private BasStatement ParseSharedStmt(int line, string preview)
        {
            Advance(); // SHARED
            var stmt = new SharedStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                {
                    stmt.VariableNames.Add(Advance().UpperText);
                    if (MatchKind(QBasicTokenKind.LParen))
                    {
                        while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen) Advance();
                        MatchKind(QBasicTokenKind.RParen);
                    }
                    if (MatchKeyword("AS") && !IsStatementBoundary)
                    {
                        Advance();
                        if (Current.Text == "*") { Advance(); if (!IsStatementBoundary) Advance(); }
                    }
                }
                else
                {
                    Advance();
                }
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }
            return stmt;
        }

        private BasStatement ParseDimStmt(int line, string preview)
        {
            string kw = Advance().UpperText; // DIM / REDIM / COMMON / STATIC
            bool isShared = kw == "COMMON";
            bool isStatic = kw == "STATIC";
            if (MatchKeyword("SHARED")) isShared = true;

            var stmt = new DimStmt
            {
                IsShared = isShared,
                IsRedim = kw == "REDIM",
                IsStatic = isStatic,
                SourceLine = line,
                SourcePreview = preview
            };

            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                {
                    string name = Advance().UpperText;
                    var lowers = new List<BasExpr>();
                    var uppers = new List<BasExpr>();

                    if (MatchKind(QBasicTokenKind.LParen))
                    {
                        while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                        {
                            int db = _pos;
                            var firstExpr = ParseExpression();
                            if (MatchKeyword("TO"))
                            {
                                lowers.Add(firstExpr);
                                uppers.Add(ParseExpression());
                            }
                            else
                            {
                                int baseIdx = _program.OptionBase;
                                lowers.Add(new NumberLiteralExpr { Value = baseIdx, RawText = baseIdx.ToString(CultureInfo.InvariantCulture) });
                                uppers.Add(firstExpr);
                            }
                            if (!MatchKind(QBasicTokenKind.Comma)) break;
                            if (_pos == db) Advance();
                        }
                        MatchKind(QBasicTokenKind.RParen);
                    }

                    string explicitType = null;
                    int fixedLen = 0;
                    if (MatchKeyword("AS") && !IsStatementBoundary)
                    {
                        explicitType = Advance().UpperText;
                        if (Current.Text == "*")
                        {
                            Advance();
                            if (Current.Kind == QBasicTokenKind.Number)
                                fixedLen = (int)ParseNumber(Advance().Text);
                            else if (!IsStatementBoundary)
                                Advance();
                        }
                    }

                    var decl = new DimDeclaration { Name = name, ExplicitType = explicitType, FixedStringLength = fixedLen };
                    decl.LowerBounds.AddRange(lowers);
                    decl.Dimensions.AddRange(uppers);
                    stmt.Declarations.Add(decl);
                }
                else
                {
                    Advance();
                }

                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }

            return stmt;
        }

        private BasStatement ParseConstStmt(int line, string preview)
        {
            Advance(); // CONST
            var defs = new List<(string Name, BasExpr Value)>();
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                string name = Advance().UpperText;
                if (Current.Text == "=") Advance();
                var val = ParseExpression();
                defs.Add((name, val));
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }
            var first = defs.Count > 0 ? defs[0] : ("CONST_VAL", new NumberLiteralExpr { Value = 0, RawText = "0" });
            var stmt = new ConstStmt { Name = first.Name, Value = first.Value, SourceLine = line, SourcePreview = preview };
            stmt.Definitions.AddRange(defs);
            return stmt;
        }

        private BasStatement ParseExplicitCall(int line, string preview)
        {
            string name = Advance().UpperText;
            var call = new CallStmt { ProcedureName = name, SourceLine = line, SourcePreview = preview };
            if (MatchKind(QBasicTokenKind.LParen))
            {
                while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    int b = _pos;
                    call.Arguments.Add(ParseExpression());
                    if (!MatchKind(QBasicTokenKind.Comma)) break;
                    if (_pos == b) Advance();
                }
                MatchKind(QBasicTokenKind.RParen);
            }
            return call;
        }

        private BasStatement ParseAssignmentOrCall(int line, string preview)
        {
            string name = Advance().UpperText;

            // Scalar or UDT field assignment: X = expr, queen.x = expr
            if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
            {
                Advance();
                var val = ParseExpression();
                return new AssignStmt { VariableName = name, Value = val, SourceLine = line, SourcePreview = preview };
            }

            // Array element or Array-of-UDT field assignment: A(i) = expr OR bees(i).x = expr
            // Also handles parenthesized SUB call style: MySub (a, b) when not followed by '='
            if (Current.Kind == QBasicTokenKind.LParen)
            {
                int saved = _pos;
                Advance(); // '('
                var indices = new List<BasExpr>();
                while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    int b = _pos;
                    indices.Add(ParseExpression());
                    if (!MatchKind(QBasicTokenKind.Comma)) break;
                    if (_pos == b) Advance();
                }
                if (MatchKind(QBasicTokenKind.RParen))
                {
                    string memberField = null;
                    if (Current.Text == "." && (Peek().Kind == QBasicTokenKind.Identifier || Peek().Kind == QBasicTokenKind.Keyword))
                    {
                        Advance(); // '.'
                        memberField = Advance().UpperText;
                    }

                    if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
                    {
                        Advance(); // '='
                        var val = ParseExpression();
                        return new AssignStmt
                        {
                            VariableName = name,
                            ArrayIndices = indices,
                            MemberField = memberField,
                            Value = val,
                            SourceLine = line,
                            SourcePreview = preview
                        };
                    }

                    // Parenthesized SUB call: e.g. MySub(a, b) when at statement end
                    if (memberField == null && (IsStatementBoundary || CheckKeyword("ELSE")))
                    {
                        var parenCall = new CallStmt { ProcedureName = name, SourceLine = line, SourcePreview = preview };
                        parenCall.Arguments.AddRange(indices);
                        return parenCall;
                    }
                }
                _pos = saved;
            }

            // Implicit SUB call (e.g., MAINMENU, movebee bees(i), queen)
            var call = new CallStmt { ProcedureName = name, SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                call.Arguments.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }
            return call;
        }

        private bool IsDataDelimiter(QBasicToken tok) =>
            tok.Kind == QBasicTokenKind.Comma ||
            tok.Kind == QBasicTokenKind.NewLine ||
            tok.Kind == QBasicTokenKind.Colon ||
            tok.Kind == QBasicTokenKind.EndOfFile;

        private DataStmt ParseDataStmt(int line, string preview)
        {
            Advance(); // DATA
            var stmt = new DataStmt
            {
                StartOffset = _program.DataItems.Count,
                SourceLine = line,
                SourcePreview = preview
            };
            bool trailingComma = false;
            while (!IsStatementBoundary)
            {
                trailingComma = false;
                object item;
                if (Current.Kind == QBasicTokenKind.StringLiteral)
                {
                    item = Unquote(Advance().Text);
                }
                else if (Current.Kind == QBasicTokenKind.Comma)
                {
                    item = "";
                }
                else if (Current.Kind == QBasicTokenKind.Number && IsDataDelimiter(Peek()))
                {
                    item = ParseNumber(Advance().Text);
                }
                else if (Current.Text == "-" && Peek().Kind == QBasicTokenKind.Number && IsDataDelimiter(Peek(2)))
                {
                    Advance();
                    item = -ParseNumber(Advance().Text);
                }
                else
                {
                    // Unquoted DATA text up to comma or EOL (keywords like THEN/ELSE/GOSUB and
                    // digit-prefixed hex bytes like 8B/5E/0C are literal data). Preserve source adjacency.
                    var sb = new System.Text.StringBuilder();
                    QBasicToken prev = null;
                    while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.Comma)
                    {
                        var tok = Advance();
                        if (prev != null && tok.Line == prev.Line && tok.Column > prev.Column + prev.Length)
                            sb.Append(' ');
                        sb.Append(tok.Text);
                        prev = tok;
                    }
                    item = sb.ToString();
                }
                _program.DataItems.Add(item);
                stmt.Items.Add(item);
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                trailingComma = true;
            }
            if (trailingComma)
            {
                _program.DataItems.Add("");
                stmt.Items.Add("");
            }
            return stmt;
        }

        private BasStatement ParseReadStmt(int line, string preview)
        {
            Advance(); // READ
            var stmt = new ReadStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                int b = _pos;
                if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
                {
                    var t = ParseAssignTarget();
                    stmt.Targets.Add(t);
                    stmt.TargetVariables.Add(t.VariableName);
                }
                else
                {
                    Advance();
                }
                if (!MatchKind(QBasicTokenKind.Comma)) break;
                if (_pos == b) Advance();
            }
            return stmt;
        }

        private BasStatement ParseOpenStmt(int line, string preview)
        {
            Advance(); // OPEN
            var fileName = ParseExpression();
            string mode = "RANDOM";
            if (MatchKeyword("FOR"))
            {
                if (!IsStatementBoundary) mode = Advance().UpperText;
            }
            MatchKeyword("AS");
            MatchKind(QBasicTokenKind.Hash);
            var handle = ParseExpression();
            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
            return new OpenStmt { FileName = fileName, Mode = mode, Handle = handle, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseCloseStmt(int line, string preview)
        {
            Advance(); // CLOSE
            var stmt = new CloseStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                MatchKind(QBasicTokenKind.Hash);
                stmt.Handles.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }
            return stmt;
        }

        private BasStatement ParseWriteFileStmt(int line, string preview)
        {
            Advance(); // WRITE
            BasExpr handle = null;
            if (MatchKind(QBasicTokenKind.Hash))
            {
                handle = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
            }
            var stmt = new WriteFileStmt { FileHandle = handle, SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                stmt.Values.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }
            return stmt;
        }

        private BasStatement ParsePsetStmt(int line, string preview)
        {
            string cmd = Advance().UpperText;
            bool step1 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            BasExpr col = null;
            if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                col = ParseExpression();
            return new GraphicsStmt { Command = cmd, Step1 = step1, X1 = x, Y1 = y, ColorExpr = col, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseGraphicsLineStmt(int line, string preview)
        {
            Advance(); // LINE
            bool step1 = false;
            BasExpr x1 = null, y1 = null;

            // Optional first point: LINE -(x2, y2) draws from last graphics point!
            if (Current.Text != "-")
            {
                step1 = MatchKeyword("STEP");
                MatchKind(QBasicTokenKind.LParen);
                x1 = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
                y1 = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
            }

            if (Current.Text == "-") Advance();
            bool step2 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x2 = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y2 = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);

            BasExpr col = null;
            string boxFlag = null;
            if (MatchKind(QBasicTokenKind.Comma))
            {
                if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary && !CheckKeyword("ELSE"))
                    col = ParseExpression();
                if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                    boxFlag = Advance().UpperText;
            }
            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance(); // optional style
            return new GraphicsStmt
            {
                Command = "LINE",
                Step1 = step1,
                Step2 = step2,
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                ColorExpr = col,
                BoxFlag = boxFlag,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        private BasStatement ParseCircleStmt(int line, string preview)
        {
            Advance(); // CIRCLE
            bool step1 = MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            MatchKind(QBasicTokenKind.Comma);
            var r = ParseExpression();
            BasExpr col = null, startAng = null, endAng = null, aspect = null;
            if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                if (Current.Kind != QBasicTokenKind.Comma) col = ParseExpression();
                if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                {
                    if (Current.Kind != QBasicTokenKind.Comma) startAng = ParseExpression();
                    if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                    {
                        if (Current.Kind != QBasicTokenKind.Comma) endAng = ParseExpression();
                        if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary && !CheckKeyword("ELSE"))
                        {
                            if (Current.Kind != QBasicTokenKind.Comma) aspect = ParseExpression();
                        }
                    }
                }
            }
            while (!IsStatementBoundary && !CheckKeyword("ELSE")) Advance();
            return new GraphicsStmt
            {
                Command = "CIRCLE",
                Step1 = step1,
                X1 = x,
                Y1 = y,
                Radius = r,
                ColorExpr = col,
                StartAngleExpr = startAng,
                EndAngleExpr = endAng,
                AspectExpr = aspect,
                SourceLine = line,
                SourcePreview = preview
            };
        }

        #region Expressions (QBasic Operator Precedence)

        private BasExpr ParseExpression() => ParseOr();

        private BasExpr ParseOr()
        {
            var left = ParseAnd();
            while (Current.Kind == QBasicTokenKind.Keyword && (Current.UpperText == "OR" || Current.UpperText == "XOR"))
            {
                string op = Advance().UpperText;
                left = new BinaryExpr { Operator = op, Left = left, Right = ParseAnd() };
            }
            return left;
        }

        private BasExpr ParseAnd()
        {
            var left = ParseNot();
            while (Current.Kind == QBasicTokenKind.Keyword && Current.UpperText == "AND")
            {
                Advance();
                left = new BinaryExpr { Operator = "AND", Left = left, Right = ParseNot() };
            }
            return left;
        }

        private BasExpr ParseNot()
        {
            if (Current.Kind == QBasicTokenKind.Keyword && Current.UpperText == "NOT")
            {
                Advance();
                return new UnaryExpr { Operator = "NOT", Operand = ParseNot() };
            }
            return ParseComparison();
        }

        private BasExpr ParseComparison()
        {
            var left = ParseAddSub();
            while (Current.Kind == QBasicTokenKind.Operator &&
                   (Current.Text == "=" || Current.Text == "<>" || Current.Text == "<" ||
                    Current.Text == "<=" || Current.Text == ">" || Current.Text == ">="))
            {
                string op = Advance().Text;
                left = new BinaryExpr { Operator = op, Left = left, Right = ParseAddSub() };
            }
            return left;
        }

        private BasExpr ParseAddSub()
        {
            var left = ParseMod();
            while (Current.Kind == QBasicTokenKind.Operator && (Current.Text == "+" || Current.Text == "-"))
            {
                string op = Advance().Text;
                left = new BinaryExpr { Operator = op, Left = left, Right = ParseMod() };
            }
            return left;
        }

        private BasExpr ParseMod()
        {
            var left = ParseIntDiv();
            while (Current.Kind == QBasicTokenKind.Keyword && Current.UpperText == "MOD")
            {
                Advance();
                left = new BinaryExpr { Operator = "MOD", Left = left, Right = ParseIntDiv() };
            }
            return left;
        }

        private BasExpr ParseIntDiv()
        {
            var left = ParseMulDiv();
            while (Current.Kind == QBasicTokenKind.Operator && Current.Text == "\\")
            {
                Advance();
                left = new BinaryExpr { Operator = "\\", Left = left, Right = ParseMulDiv() };
            }
            return left;
        }

        private BasExpr ParseMulDiv()
        {
            var left = ParseUnary();
            while (Current.Kind == QBasicTokenKind.Operator && (Current.Text == "*" || Current.Text == "/"))
            {
                string op = Advance().Text;
                left = new BinaryExpr { Operator = op, Left = left, Right = ParseUnary() };
            }
            return left;
        }

        private BasExpr ParseUnary()
        {
            if (Current.Kind == QBasicTokenKind.Operator && (Current.Text == "-" || Current.Text == "+"))
            {
                string op = Advance().Text;
                return new UnaryExpr { Operator = op, Operand = ParseUnary() };
            }
            return ParsePower();
        }

        private BasExpr ParsePower()
        {
            var left = ParsePrimary();
            while (Current.Kind == QBasicTokenKind.Operator && Current.Text == "^")
            {
                Advance();
                left = new BinaryExpr { Operator = "^", Left = left, Right = ParseUnary() };
            }
            return left;
        }

        private BasExpr ParsePrimary()
        {
            BasExpr expr;

            if (Current.UpperText == "BYVAL" && Current.Kind != QBasicTokenKind.StringLiteral)
            {
                Advance();
                return new ByValExpr { Inner = ParseUnary() };
            }

            if (Current.Kind == QBasicTokenKind.Number)
            {
                var tok = Advance();
                expr = new NumberLiteralExpr { Value = ParseNumber(tok.Text), RawText = tok.Text };
            }
            else if (Current.Kind == QBasicTokenKind.StringLiteral)
            {
                expr = new StringLiteralExpr { Value = Unquote(Advance().Text) };
            }
            else if (MatchKind(QBasicTokenKind.LParen))
            {
                expr = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
            }
            else if (Current.Kind == QBasicTokenKind.BuiltInFunction || Current.Kind == QBasicTokenKind.Identifier || Current.UpperText == "SCREEN")
            {
                string name = Advance().UpperText;
                if (MatchKind(QBasicTokenKind.LParen))
                {
                    var call = new CallOrArrayExpr { Name = name };
                    while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen)
                    {
                        int b = _pos;
                        MatchKind(QBasicTokenKind.Hash); // e.g. INPUT$(160, #iHandle)
                        call.Arguments.Add(ParseExpression());
                        if (!MatchKind(QBasicTokenKind.Comma)) break;
                        if (_pos == b) Advance();
                    }
                    MatchKind(QBasicTokenKind.RParen);
                    expr = call;
                }
                else if (QBasicLibrary.IsBuiltInFunction(name))
                {
                    expr = new CallOrArrayExpr { Name = name };
                }
                else
                {
                    expr = new VariableExpr { Name = name };
                }
            }
            else
            {
                return new NumberLiteralExpr { Value = 0, RawText = "0" };
            }

            // Postfix member access: bees(i).x, bees(i).xold
            while (Current.Text == "." && (Peek().Kind == QBasicTokenKind.Identifier || Peek().Kind == QBasicTokenKind.Keyword))
            {
                Advance(); // '.'
                string field = Advance().UpperText;
                expr = new MemberAccessExpr { Target = expr, FieldName = field };
            }

            return expr;
        }

        #endregion

        private static string Unquote(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            if (raw.StartsWith("\"") && raw.EndsWith("\"") && raw.Length >= 2)
                return raw.Substring(1, raw.Length - 2);
            if (raw.StartsWith("\"")) return raw.Substring(1);
            return raw;
        }

        private static double ParseNumber(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string s = raw.TrimEnd('%', '&', '!', '#');
            if (s.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
                return Convert.ToInt64(s.Substring(2), 16);
            if (s.StartsWith("&O", StringComparison.OrdinalIgnoreCase))
                return Convert.ToInt64(s.Substring(2), 8);
            s = s.Replace('D', 'E').Replace('d', 'E');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0.0;
        }
    }
}
