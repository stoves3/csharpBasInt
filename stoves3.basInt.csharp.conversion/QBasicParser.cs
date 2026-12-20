using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using stoves3.basInt.csharp.basFuncs;

namespace stoves3.basInt.csharp.conversion
{
    /// <summary>
    /// Recursive-descent parser for QBasic / QuickBasic 4.5 source code.
    /// Produces a structured AST with exact source line numbers for live debugging and C# transpilation.
    /// </summary>
    public class QBasicParser
    {
        private readonly List<QBasicToken> _tokens;
        private readonly string[] _sourceLines;
        private readonly QBasicProgram _program;
        private int _pos;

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
        {
            var parser = new QBasicParser(sourceText, programName);
            parser.ParseProgram();
            return parser._program;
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

        private void ParseProgram()
        {
            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd) break;

                if (CheckKeyword("DECLARE"))
                {
                    ParseDeclare();
                    continue;
                }

                if (CheckKeyword("SUB") || CheckKeyword("FUNCTION"))
                {
                    var proc = ParseProcedure();
                    if (proc != null)
                    {
                        _program.Procedures[proc.Name] = proc;
                    }
                    continue;
                }

                ParseLineStatements(_program.MainStatements);
            }
        }

        private void ParseDeclare()
        {
            Advance(); // DECLARE
            if (CheckKeyword("SUB") || CheckKeyword("FUNCTION")) Advance();
            if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword)
            {
                string name = Advance().UpperText;
                if (!_program.DeclaredProcedures.Contains(name, StringComparer.OrdinalIgnoreCase))
                    _program.DeclaredProcedures.Add(name);
            }
            SkipToEndOfLine();
        }

        private BasProcedure ParseProcedure()
        {
            int startLine = Current.Line;
            bool isFunc = Current.UpperText == "FUNCTION";
            Advance(); // SUB or FUNCTION

            string name = Advance().UpperText;
            var proc = new BasProcedure
            {
                Name = name,
                IsFunction = isFunc,
                StartLine = startLine
            };

            if (MatchKind(QBasicTokenKind.LParen))
            {
                while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen)
                {
                    if (Current.Kind == QBasicTokenKind.Identifier)
                    {
                        proc.Parameters.Add(Advance().UpperText);
                        // Optional () for array parameter or AS TYPE
                        if (MatchKind(QBasicTokenKind.LParen))
                        {
                            while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen) Advance();
                            MatchKind(QBasicTokenKind.RParen);
                        }
                        if (MatchKeyword("AS"))
                        {
                            if (!IsLineEnd) Advance();
                        }
                    }
                    else
                    {
                        Advance();
                    }
                    MatchKind(QBasicTokenKind.Comma);
                }
                MatchKind(QBasicTokenKind.RParen);
            }

            // Optional STATIC
            MatchKeyword("STATIC");
            SkipToEndOfLine();

            while (!IsAtEnd)
            {
                SkipEmptyLinesAndColons();
                if (IsAtEnd) break;

                if (CheckKeyword("END") && (Peek().UpperText == "SUB" || Peek().UpperText == "FUNCTION"))
                {
                    proc.EndLine = Current.Line;
                    Advance(); // END
                    Advance(); // SUB/FUNCTION
                    SkipToEndOfLine();
                    break;
                }

                ParseLineStatements(proc.Body);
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

            // Optional numeric line label at start of line (e.g., 10 PRINT "HI")
            if (Current.Kind == QBasicTokenKind.Number && Current.Column == 1)
            {
                string label = Advance().Text;
                target.Add(new LabelStmt { LabelName = label, SourceLine = Current.Line, SourcePreview = LinePreview(Current.Line) });
            }

            while (!IsLineEnd)
            {
                while (Current.Kind == QBasicTokenKind.Colon) Advance();
                if (IsLineEnd) break;

                // Stop if we hit block terminators inside a line
                if (IsBlockTerminator()) return;

                var stmt = ParseSingleStatement(inlineMode: false);
                if (stmt != null)
                {
                    target.Add(stmt);
                }
            }

            if (Current.Kind == QBasicTokenKind.NewLine) Advance();
        }

        private bool IsBlockTerminator()
        {
            if (CheckKeyword("ELSE") || CheckKeyword("ELSEIF") || CheckKeyword("NEXT") ||
                CheckKeyword("WEND") || CheckKeyword("LOOP") || CheckKeyword("CASE"))
                return true;

            if (CheckKeyword("END"))
            {
                string next = Peek().UpperText;
                if (next == "IF" || next == "SELECT" || next == "SUB" || next == "FUNCTION" || next == "TYPE")
                    return true;
            }

            return false;
        }

        private BasStatement ParseSingleStatement(bool inlineMode)
        {
            int line = Current.Line;
            string preview = LinePreview(line);

            // Check for label: IDENTIFIER followed immediately by ':'
            // Note: A bare SUB call followed by ':' like "WARNING: GOTO GAME" is NOT a label when inlineMode is true,
            // OR when the identifier is a known declared SUB or appears after another statement on the same line!
            // In QBasic, labels only appear at the beginning of a line (Column == 1 or first token on line)
            // and are NOT declared SUB names!
            if (!inlineMode &&
                (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.Keyword) &&
                Peek().Kind == QBasicTokenKind.Colon &&
                IsLikelyLabel(Current))
            {
                string lbl = Advance().UpperText;
                Advance(); // consume ':'
                return new LabelStmt { LabelName = lbl, SourceLine = line, SourcePreview = preview };
            }

            if (Current.Kind == QBasicTokenKind.Keyword)
            {
                switch (Current.UpperText)
                {
                    case "CLS":
                        Advance();
                        BasExpr clsMode = !IsStatementBoundary ? ParseExpression() : null;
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
                        BasExpr secs = !IsStatementBoundary ? ParseExpression() : null;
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
                        string retLbl = !IsStatementBoundary ? ReadLabelTarget() : null;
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
                        string kind = !IsStatementBoundary ? Advance().UpperText : "SUB";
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
                        return ParseDimStmt(line, preview);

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
                        BasExpr seed = !IsStatementBoundary ? ParseExpression() : null;
                        return new RandomizeStmt { Seed = seed, SourceLine = line, SourcePreview = preview };

                    case "SWAP":
                        Advance();
                        string varA = Advance().UpperText;
                        MatchKind(QBasicTokenKind.Comma);
                        string varB = Advance().UpperText;
                        return new SwapStmt { VarA = varA, VarB = varB, SourceLine = line, SourcePreview = preview };

                    case "DATA":
                        ParseDataStmt();
                        return new NoOpStmt { Note = "DATA", SourceLine = line, SourcePreview = preview };

                    case "READ":
                        return ParseReadStmt(line, preview);

                    case "RESTORE":
                        Advance();
                        string resLbl = !IsStatementBoundary ? ReadLabelTarget() : null;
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

                    case "FILES":
                        Advance();
                        BasExpr pat = !IsStatementBoundary ? ParseExpression() : null;
                        return new FilesListStmt { Pattern = pat, SourceLine = line, SourcePreview = preview };

                    case "PSET":
                    case "PRESET":
                        return ParsePsetStmt(line, preview);

                    case "CIRCLE":
                        return ParseCircleStmt(line, preview);

                    case "DEFINT":
                    case "DEFLNG":
                    case "DEFSNG":
                    case "DEFDBL":
                    case "DEFSTR":
                    case "OPTION":
                    case "CLEAR":
                    case "PALETTE":
                    case "PCOPY":
                    case "WINDOW":
                    case "ERASE":
                    case "ON":
                        // Consume gracefully so future BAS programs parse cleanly
                        string ignored = Advance().UpperText;
                        while (!IsStatementBoundary) Advance();
                        return new NoOpStmt { Note = ignored, SourceLine = line, SourcePreview = preview };
                }
            }

            // Question mark shorthand for PRINT
            if (Current.Text == "?")
            {
                return ParsePrintStmt(line, preview);
            }

            // Assignment or implicit SUB call
            if (Current.Kind == QBasicTokenKind.Identifier || Current.Kind == QBasicTokenKind.BuiltInFunction)
            {
                return ParseAssignmentOrCall(line, preview);
            }

            // Recovery: skip unexpected token
            string bad = Advance().Text;
            _program.ParseWarnings.Add($"Line {line}: skipped unexpected token '{bad}'.");
            return null;
        }

        private bool IsLikelyLabel(QBasicToken tok)
        {
            // Must be first token on its line (only leading whitespace before it)
            string lineText = tok.Line >= 1 && tok.Line <= _sourceLines.Length ? _sourceLines[tok.Line - 1] : "";
            int leading = 0;
            while (leading < lineText.Length && (lineText[leading] == ' ' || lineText[leading] == '\t')) leading++;
            if (tok.Column - 1 != leading) return false;

            // Cannot be a QBasic statement keyword (like PRINT : PRINT)
            if (tok.Kind == QBasicTokenKind.Keyword) return false;

            // Cannot be a declared SUB name (e.g. "MAINMENU:" or "SPACEBAR:")
            if (_program.DeclaredProcedures.Contains(tok.UpperText, StringComparer.OrdinalIgnoreCase)) return false;

            // Labels don't have type suffix $, %, &, !, #
            char last = tok.Text[^1];
            if (last == '$' || last == '%' || last == '&' || last == '!' || last == '#') return false;

            return true;
        }

        private string ReadLabelTarget()
        {
            if (IsStatementBoundary) return string.Empty;
            return Advance().UpperText;
        }

        private BasStatement ParseScreenStmt(int line, string preview)
        {
            Advance(); // SCREEN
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
            Advance(); // COLOR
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
            Advance(); // LOCATE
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
            Advance(); // WIDTH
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
                if (!IsStatementBoundary)
                {
                    top = ParseExpression();
                    if (MatchKeyword("TO")) bottom = ParseExpression();
                }
                return new ViewPrintStmt { TopRow = top, BottomRow = bottom, SourceLine = line, SourcePreview = preview };
            }
            while (!IsStatementBoundary) Advance();
            return new NoOpStmt { Note = "VIEW", SourceLine = line, SourcePreview = preview };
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
            Advance(); // PRINT / ?
            BasExpr fileHandle = null;

            if (MatchKind(QBasicTokenKind.Hash))
            {
                fileHandle = ParseExpression();
                MatchKind(QBasicTokenKind.Comma);
            }

            var stmt = new PrintStmt
            {
                FileHandle = fileHandle,
                SourceLine = line,
                SourcePreview = preview
            };

            if (IsStatementBoundary || CheckKeyword("ELSE"))
            {
                return stmt;
            }

            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                if (Current.Kind == QBasicTokenKind.Comma)
                {
                    Advance();
                    stmt.Items.Add(new PrintItem { Expression = null, Separator = "," });
                    if (IsStatementBoundary || CheckKeyword("ELSE"))
                    {
                        stmt.SuppressNewLine = true;
                        break;
                    }
                    continue;
                }

                if (Current.Kind == QBasicTokenKind.Semicolon)
                {
                    Advance();
                    stmt.Items.Add(new PrintItem { Expression = null, Separator = ";" });
                    if (IsStatementBoundary || CheckKeyword("ELSE"))
                    {
                        stmt.SuppressNewLine = true;
                        break;
                    }
                    continue;
                }

                // Handle TAB(n) and SPC(n)
                if (Current.UpperText == "TAB" && Peek().Kind == QBasicTokenKind.LParen)
                {
                    Advance();
                    Advance(); // (
                    var tabExpr = ParseExpression();
                    MatchKind(QBasicTokenKind.RParen);
                    string sep = ReadPrintSeparator();
                    stmt.Items.Add(new PrintItem { Expression = tabExpr, Separator = sep, IsTabCall = true });
                    if ((IsStatementBoundary || CheckKeyword("ELSE")) && sep != null) stmt.SuppressNewLine = true;
                    continue;
                }

                if (Current.UpperText == "SPC" && Peek().Kind == QBasicTokenKind.LParen)
                {
                    Advance();
                    Advance(); // (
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
            }

            return stmt;
        }

        private string ReadPrintSeparator()
        {
            if (Current.Kind == QBasicTokenKind.Comma) { Advance(); return ","; }
            if (Current.Kind == QBasicTokenKind.Semicolon) { Advance(); return ";"; }
            return null;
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

            // Optional leading semicolon (suppress newline)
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
                if (Current.Kind == QBasicTokenKind.Identifier)
                {
                    stmt.TargetVariables.Add(Advance().UpperText);
                }
                else
                {
                    Advance();
                }
                MatchKind(QBasicTokenKind.Comma);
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

            // Single-line IF: tokens exist on the same line after THEN
            if (!IsLineEnd)
            {
                // Special case: IF cond THEN 100 (implicit GOTO line number)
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
                        var s = ParseSingleStatement(inlineMode: true);
                        if (s != null) mainBranch.Statements.Add(s);
                    }
                }

                if (MatchKeyword("ELSE"))
                {
                    var elseBranch = new IfBranch { Condition = null, SourceLine = Current.Line };
                    ifStmt.Branches.Add(elseBranch);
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
                            var s = ParseSingleStatement(inlineMode: true);
                            if (s != null) elseBranch.Statements.Add(s);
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
                if (IsAtEnd) break;

                if (CheckKeyword("END") && Peek().UpperText == "IF")
                {
                    Advance();
                    Advance();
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
                    SkipToEndOfLine();
                    continue;
                }

                ParseLineStatements(activeBranch.Statements);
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
                if (IsAtEnd) break;

                if (CheckKeyword("END") && Peek().UpperText == "SELECT")
                {
                    Advance();
                    Advance();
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
                        }
                    }

                    // Inline statements after CASE on same line via ':'
                    if (Current.Kind == QBasicTokenKind.Colon)
                    {
                        ParseLineStatements(currentClause.Statements);
                    }
                    else
                    {
                        SkipToEndOfLine();
                    }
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
                SkipEmptyLinesAndColons();
                if (IsAtEnd) break;

                if (CheckKeyword("NEXT"))
                {
                    Advance(); // NEXT
                    if (!IsStatementBoundary && Current.Kind == QBasicTokenKind.Identifier)
                        Advance(); // optional loop variable name
                    break;
                }

                ParseLineStatements(forStmt.Body);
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
                if (IsAtEnd) break;
                if (CheckKeyword("WEND"))
                {
                    Advance();
                    break;
                }
                ParseLineStatements(whileStmt.Body);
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
                if (IsAtEnd) break;
                if (CheckKeyword("LOOP"))
                {
                    Advance();
                    if (MatchKeyword("WHILE")) { postCond = ParseExpression(); postUntil = false; }
                    else if (MatchKeyword("UNTIL")) { postCond = ParseExpression(); postUntil = true; }
                    break;
                }
                ParseLineStatements(body);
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
            while (!IsStatementBoundary)
            {
                if (Current.Kind == QBasicTokenKind.Identifier)
                {
                    stmt.VariableNames.Add(Advance().UpperText);
                    if (MatchKind(QBasicTokenKind.LParen))
                    {
                        while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen) Advance();
                        MatchKind(QBasicTokenKind.RParen);
                    }
                    if (MatchKeyword("AS") && !IsStatementBoundary) Advance();
                }
                else
                {
                    Advance();
                }
                MatchKind(QBasicTokenKind.Comma);
            }
            return stmt;
        }

        private BasStatement ParseDimStmt(int line, string preview)
        {
            string kw = Advance().UpperText; // DIM / REDIM / COMMON
            bool isShared = kw == "COMMON";
            if (MatchKeyword("SHARED")) isShared = true;

            var stmt = new DimStmt
            {
                IsShared = isShared,
                IsRedim = kw == "REDIM",
                SourceLine = line,
                SourcePreview = preview
            };

            while (!IsStatementBoundary)
            {
                if (Current.Kind == QBasicTokenKind.Identifier)
                {
                    string name = Advance().UpperText;
                    var dims = new List<BasExpr>();
                    if (MatchKind(QBasicTokenKind.LParen))
                    {
                        while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                        {
                            var expr = ParseExpression();
                            if (MatchKeyword("TO")) expr = ParseExpression(); // store upper bound
                            dims.Add(expr);
                            if (!MatchKind(QBasicTokenKind.Comma)) break;
                        }
                        MatchKind(QBasicTokenKind.RParen);
                    }
                    string explicitType = null;
                    if (MatchKeyword("AS") && !IsStatementBoundary)
                    {
                        explicitType = Advance().UpperText;
                    }
                    var decl = new DimDeclaration { Name = name, ExplicitType = explicitType };
                    decl.Dimensions.AddRange(dims);
                    stmt.Declarations.Add(decl);
                }
                else
                {
                    Advance();
                }
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }

            return stmt;
        }

        private BasStatement ParseConstStmt(int line, string preview)
        {
            Advance(); // CONST
            string name = Advance().UpperText;
            if (Current.Text == "=") Advance();
            var val = ParseExpression();
            return new ConstStmt { Name = name, Value = val, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseExplicitCall(int line, string preview)
        {
            string name = Advance().UpperText;
            var call = new CallStmt { ProcedureName = name, SourceLine = line, SourcePreview = preview };
            if (MatchKind(QBasicTokenKind.LParen))
            {
                while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    call.Arguments.Add(ParseExpression());
                    if (!MatchKind(QBasicTokenKind.Comma)) break;
                }
                MatchKind(QBasicTokenKind.RParen);
            }
            return call;
        }

        private BasStatement ParseAssignmentOrCall(int line, string preview)
        {
            string name = Advance().UpperText;

            // Scalar assignment: X = expr
            if (Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
            {
                Advance();
                var val = ParseExpression();
                return new AssignStmt { VariableName = name, Value = val, SourceLine = line, SourcePreview = preview };
            }

            // Array assignment: A(i, j) = expr
            if (Current.Kind == QBasicTokenKind.LParen)
            {
                int saved = _pos;
                Advance(); // (
                var indices = new List<BasExpr>();
                while (!IsStatementBoundary && Current.Kind != QBasicTokenKind.RParen)
                {
                    indices.Add(ParseExpression());
                    if (!MatchKind(QBasicTokenKind.Comma)) break;
                }
                if (MatchKind(QBasicTokenKind.RParen) && Current.Kind == QBasicTokenKind.Operator && Current.Text == "=")
                {
                    Advance(); // =
                    var val = ParseExpression();
                    return new AssignStmt { VariableName = name, ArrayIndices = indices, Value = val, SourceLine = line, SourcePreview = preview };
                }
                // Not an assignment; restore and treat as SUB call with parenthesized argument(s)
                _pos = saved;
            }

            // Implicit SUB call (e.g. MAINMENU, SPACEBAR, MySub arg1, arg2)
            var call = new CallStmt { ProcedureName = name, SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary && !CheckKeyword("ELSE"))
            {
                call.Arguments.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }
            return call;
        }

        private void ParseDataStmt()
        {
            Advance(); // DATA
            while (!IsStatementBoundary)
            {
                if (Current.Kind == QBasicTokenKind.StringLiteral)
                {
                    _program.DataItems.Add(Unquote(Advance().Text));
                }
                else if (Current.Kind == QBasicTokenKind.Number)
                {
                    _program.DataItems.Add(ParseNumber(Advance().Text));
                }
                else if (Current.Text == "-" && Peek().Kind == QBasicTokenKind.Number)
                {
                    Advance();
                    _program.DataItems.Add(-ParseNumber(Advance().Text));
                }
                else if (Current.Kind != QBasicTokenKind.Comma)
                {
                    _program.DataItems.Add(Advance().Text);
                }
                MatchKind(QBasicTokenKind.Comma);
            }
        }

        private BasStatement ParseReadStmt(int line, string preview)
        {
            Advance(); // READ
            var stmt = new ReadStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary)
            {
                if (Current.Kind == QBasicTokenKind.Identifier)
                    stmt.TargetVariables.Add(Advance().UpperText);
                else
                    Advance();
                MatchKind(QBasicTokenKind.Comma);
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
            while (!IsStatementBoundary) Advance(); // optional LEN = ...
            return new OpenStmt { FileName = fileName, Mode = mode, Handle = handle, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseCloseStmt(int line, string preview)
        {
            Advance(); // CLOSE
            var stmt = new CloseStmt { SourceLine = line, SourcePreview = preview };
            while (!IsStatementBoundary)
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
            while (!IsStatementBoundary)
            {
                stmt.Values.Add(ParseExpression());
                if (!MatchKind(QBasicTokenKind.Comma)) break;
            }
            return stmt;
        }

        private BasStatement ParsePsetStmt(int line, string preview)
        {
            string cmd = Advance().UpperText;
            MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            BasExpr col = null;
            if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary) col = ParseExpression();
            return new GraphicsStmt { Command = cmd, X1 = x, Y1 = y, ColorExpr = col, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseGraphicsLineStmt(int line, string preview)
        {
            Advance(); // LINE
            MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x1 = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y1 = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            if (Current.Text == "-") Advance();
            MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x2 = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y2 = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            BasExpr col = null;
            string boxFlag = null;
            if (MatchKind(QBasicTokenKind.Comma))
            {
                if (Current.Kind != QBasicTokenKind.Comma && !IsStatementBoundary)
                    col = ParseExpression();
                if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary)
                    boxFlag = Advance().UpperText;
            }
            return new GraphicsStmt { Command = "LINE", X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, ColorExpr = col, BoxFlag = boxFlag, SourceLine = line, SourcePreview = preview };
        }

        private BasStatement ParseCircleStmt(int line, string preview)
        {
            Advance(); // CIRCLE
            MatchKeyword("STEP");
            MatchKind(QBasicTokenKind.LParen);
            var x = ParseExpression();
            MatchKind(QBasicTokenKind.Comma);
            var y = ParseExpression();
            MatchKind(QBasicTokenKind.RParen);
            MatchKind(QBasicTokenKind.Comma);
            var r = ParseExpression();
            BasExpr col = null;
            if (MatchKind(QBasicTokenKind.Comma) && !IsStatementBoundary) col = ParseExpression();
            while (!IsStatementBoundary) Advance();
            return new GraphicsStmt { Command = "CIRCLE", X1 = x, Y1 = y, Radius = r, ColorExpr = col, SourceLine = line, SourcePreview = preview };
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
            if (Current.Kind == QBasicTokenKind.Number)
            {
                var tok = Advance();
                return new NumberLiteralExpr { Value = ParseNumber(tok.Text), RawText = tok.Text };
            }

            if (Current.Kind == QBasicTokenKind.StringLiteral)
            {
                return new StringLiteralExpr { Value = Unquote(Advance().Text) };
            }

            if (MatchKind(QBasicTokenKind.LParen))
            {
                var inner = ParseExpression();
                MatchKind(QBasicTokenKind.RParen);
                return inner;
            }

            // Built-in function or variable or array access
            if (Current.Kind == QBasicTokenKind.BuiltInFunction || Current.Kind == QBasicTokenKind.Identifier || Current.UpperText == "SCREEN")
            {
                string name = Advance().UpperText;
                if (MatchKind(QBasicTokenKind.LParen))
                {
                    var call = new CallOrArrayExpr { Name = name };
                    while (!IsLineEnd && Current.Kind != QBasicTokenKind.RParen)
                    {
                        call.Arguments.Add(ParseExpression());
                        if (!MatchKind(QBasicTokenKind.Comma)) break;
                    }
                    MatchKind(QBasicTokenKind.RParen);
                    return call;
                }

                // Zero-arg built-in functions like INKEY$, TIMER, RND, CSRLIN, DATE$, TIME$, FREEFILE
                if (QBasicLibrary.IsBuiltInFunction(name))
                {
                    return new CallOrArrayExpr { Name = name };
                }

                return new VariableExpr { Name = name };
            }

            // Fallback numeric 0 if expression incomplete
            return new NumberLiteralExpr { Value = 0, RawText = "0" };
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
