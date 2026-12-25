using System;
using System.Collections.Generic;
using System.Linq;

namespace stoves3.basInt.csharp.conversion
{
    public sealed record QuickKeyBinding(
        string Id,
        string Label,
        string KeyValue,
        string Title,
        string Group // "char", "arrow", "nav", "action"
    );

    /// <summary>
    /// Walks a parsed <see cref="QBasicProgram"/> AST to detect every <c>INKEY$</c> keystroke
    /// checked by the program (direct string checks, <c>UCASE$/LCASE$</c>, <c>SELECT CASE</c>,
    /// <c>CHR$(...)</c>, <c>CHR$(0)+...</c> extended scan codes, <c>VAL(k$)</c>, <c>ASC(k$)</c>,
    /// and <c>INSTR</c>) so the studio quick-keys bar exposes every supported key automatically.
    /// </summary>
    public static class InkeyInputAnalyzer
    {
        public static IReadOnlyList<QuickKeyBinding> DefaultQuickKeys { get; } = BuildDefaultQuickKeys();

        private static List<QuickKeyBinding> BuildDefaultQuickKeys()
        {
            var list = new List<QuickKeyBinding>();
            for (int i = 1; i <= 6; i++)
                list.Add(CreateCharKey((char)('0' + i)));
            list.Add(CreateExtendedKey('H'));
            list.Add(CreateExtendedKey('P'));
            list.Add(CreateExtendedKey('K'));
            list.Add(CreateExtendedKey('M'));
            list.Add(CreateCharKey('Y'));
            list.Add(CreateCharKey('N'));
            list.Add(CreateSpecialKey("Enter"));
            list.Add(CreateSpecialKey("Space"));
            list.Add(CreateSpecialKey("Escape"));
            return list;
        }

        public static IReadOnlyList<QuickKeyBinding> Analyze(QBasicProgram program)
        {
            if (program == null) return DefaultQuickKeys;

            var inkeyVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var valInkeyVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ascInkeyVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasAnyInkey = false;

            // Pass 1: discover variables derived from INKEY$, VAL(INKEY$), ASC(INKEY$)
            void ScanDecls(IEnumerable<BasStatement> stmts)
            {
                foreach (var st in stmts)
                {
                    switch (st)
                    {
                        case AssignStmt a when string.IsNullOrEmpty(a.MemberField) && a.ArrayIndices == null:
                            if (ContainsInkey(a.Value))
                            {
                                hasAnyInkey = true;
                                inkeyVars.Add(StripSuffix(a.VariableName));
                            }
                            else if (ContainsValOf(a.Value, inkeyVars))
                            {
                                hasAnyInkey = true;
                                valInkeyVars.Add(StripSuffix(a.VariableName));
                            }
                            else if (ContainsAscOf(a.Value, inkeyVars))
                            {
                                hasAnyInkey = true;
                                ascInkeyVars.Add(StripSuffix(a.VariableName));
                            }
                            else if (ReferencesAnyVar(a.Value, inkeyVars))
                            {
                                inkeyVars.Add(StripSuffix(a.VariableName));
                            }
                            break;
                        case IfStmt ifs:
                            foreach (var br in ifs.Branches) ScanDecls(br.Statements);
                            break;
                        case SelectCaseStmt sel:
                            foreach (var cl in sel.Cases) ScanDecls(cl.Statements);
                            break;
                        case ForStmt f: ScanDecls(f.Body); break;
                        case WhileStmt w: ScanDecls(w.Body); break;
                        case DoLoopStmt d: ScanDecls(d.Body); break;
                    }
                }
            }

            ScanDecls(program.MainStatements);
            foreach (var p in program.Procedures.Values) ScanDecls(p.Body);
            // Second pass catches single-hop aliasing like B$ = UCASE$(A$)
            ScanDecls(program.MainStatements);
            foreach (var p in program.Procedures.Values) ScanDecls(p.Body);

            var found = new Dictionary<string, QuickKeyBinding>(StringComparer.OrdinalIgnoreCase);

            void AddBinding(QuickKeyBinding b)
            {
                if (b != null && !found.ContainsKey(b.KeyValue))
                    found[b.KeyValue] = b;
            }

            void AddFromStringKey(string s, bool foldCase = true)
            {
                if (string.IsNullOrEmpty(s)) return;
                if (s.Length == 2 && s[0] == '\0')
                {
                    AddBinding(CreateExtendedKey(s[1]));
                    return;
                }
                if (s.Length == 1)
                {
                    char ch = s[0];
                    switch (ch)
                    {
                        case '\r': AddBinding(CreateSpecialKey("Enter")); return;
                        case ' ': AddBinding(CreateSpecialKey("Space")); return;
                        case '\x1B': AddBinding(CreateSpecialKey("Escape")); return;
                        case '\b': AddBinding(CreateSpecialKey("Backspace")); return;
                        case '\t': AddBinding(CreateSpecialKey("Tab")); return;
                        default:
                            if (ch >= 33 && ch <= 126)
                                AddBinding(CreateCharKey(foldCase && char.IsLetter(ch) ? char.ToUpperInvariant(ch) : ch));
                            return;
                    }
                }
            }

            void AddFromAsciiCode(int code)
            {
                if (code == 13) AddBinding(CreateSpecialKey("Enter"));
                else if (code == 27) AddBinding(CreateSpecialKey("Escape"));
                else if (code == 32) AddBinding(CreateSpecialKey("Space"));
                else if (code == 8) AddBinding(CreateSpecialKey("Backspace"));
                else if (code == 9) AddBinding(CreateSpecialKey("Tab"));
                else if (code >= 33 && code <= 126) AddBinding(CreateCharKey(char.IsLetter((char)code) ? char.ToUpperInvariant((char)code) : (char)code));
            }

            void InspectExpr(BasExpr expr)
            {
                if (expr == null) return;
                if (ContainsInkey(expr)) hasAnyInkey = true;

                switch (expr)
                {
                    case BinaryExpr b:
                        if (b.Operator is "=" or "<>")
                        {
                            CheckComparison(b.Left, b.Right);
                            CheckComparison(b.Right, b.Left);
                        }
                        else
                        {
                            InspectExpr(b.Left);
                            InspectExpr(b.Right);
                        }
                        break;

                    case CallOrArrayExpr c:
                        if (c.Name.Equals("INSTR", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 2)
                        {
                            int aIdx = c.Arguments.Count >= 3 ? 1 : 0;
                            BasExpr haystack = c.Arguments[aIdx];
                            BasExpr needle = c.Arguments[aIdx + 1];
                            if (IsInkeyTarget(needle, inkeyVars) && TryEvalConstString(haystack, out string chars))
                            {
                                foreach (char ch in chars) AddFromStringKey(ch.ToString(), UsesCaseFold(needle));
                            }
                            else if (IsInkeyTarget(haystack, inkeyVars) && TryEvalConstString(needle, out string chars2))
                            {
                                foreach (char ch in chars2) AddFromStringKey(ch.ToString(), UsesCaseFold(haystack));
                            }
                        }
                        foreach (var arg in c.Arguments) InspectExpr(arg);
                        break;

                    case UnaryExpr u:
                        InspectExpr(u.Operand);
                        break;
                }
            }

            void CheckComparison(BasExpr candidate, BasExpr against)
            {
                if (IsInkeyTarget(candidate, inkeyVars))
                {
                    if (TryEvalConstString(against, out string s)) AddFromStringKey(s, UsesCaseFold(candidate));
                }
                else if (IsValTarget(candidate, inkeyVars, valInkeyVars))
                {
                    if (TryEvalConstInt(against, out int n) && n >= 0 && n <= 9)
                        AddBinding(CreateCharKey((char)('0' + n)));
                }
                else if (IsAscTarget(candidate, inkeyVars, ascInkeyVars))
                {
                    if (TryEvalConstInt(against, out int code))
                    {
                        if (IsTailByteOfInkey(candidate, inkeyVars))
                            AddBinding(CreateExtendedKey((char)code));
                        else
                            AddFromAsciiCode(code);
                    }
                }
                else if (IsTailSliceOfInkey(candidate, inkeyVars))
                {
                    if (TryEvalConstString(against, out string s) && s.Length == 1)
                        AddBinding(CreateExtendedKey(s[0]));
                }
            }

            void ScanStmts(IEnumerable<BasStatement> stmts)
            {
                foreach (var st in stmts)
                {
                    switch (st)
                    {
                        case AssignStmt a:
                            InspectExpr(a.Value);
                            break;
                        case IfStmt ifs:
                            foreach (var br in ifs.Branches)
                            {
                                InspectExpr(br.Condition);
                                ScanStmts(br.Statements);
                            }
                            break;
                        case SelectCaseStmt sel:
                            InspectExpr(sel.TestExpression);
                            bool isStr = IsInkeyTarget(sel.TestExpression, inkeyVars);
                            bool isVal = IsValTarget(sel.TestExpression, inkeyVars, valInkeyVars);
                            bool isAsc = IsAscTarget(sel.TestExpression, inkeyVars, ascInkeyVars);
                            bool isTailAsc = isAsc && IsTailByteOfInkey(sel.TestExpression, inkeyVars);
                            bool isTailStr = !isStr && IsTailSliceOfInkey(sel.TestExpression, inkeyVars);

                            if (isStr || isVal || isAsc || isTailStr)
                            {
                                foreach (var cl in sel.Cases)
                                {
                                    foreach (var m in cl.Matches)
                                    {
                                        if (isStr)
                                        {
                                            if (TryEvalConstString(m.Value, out string s1))
                                            {
                                                if (m.RangeEnd != null && TryEvalConstString(m.RangeEnd, out string s2) &&
                                                    s1.Length == 1 && s2.Length == 1 && s2[0] >= s1[0] && (s2[0] - s1[0]) <= 12)
                                                {
                                                    for (char c = s1[0]; c <= s2[0]; c++) AddFromStringKey(c.ToString());
                                                }
                                                else
                                                {
                                                    AddFromStringKey(s1, UsesCaseFold(sel.TestExpression));
                                                }
                                            }
                                        }
                                        else if (isVal)
                                        {
                                            if (TryEvalConstInt(m.Value, out int n1))
                                            {
                                                int n2 = (m.RangeEnd != null && TryEvalConstInt(m.RangeEnd, out int r)) ? r : n1;
                                                if (n2 >= n1 && (n2 - n1) <= 9)
                                                    for (int n = Math.Max(0, n1); n <= Math.Min(9, n2); n++)
                                                        AddBinding(CreateCharKey((char)('0' + n)));
                                            }
                                        }
                                        else if (isTailAsc)
                                        {
                                            if (TryEvalConstInt(m.Value, out int sc))
                                                AddBinding(CreateExtendedKey((char)sc));
                                        }
                                        else if (isAsc)
                                        {
                                            if (TryEvalConstInt(m.Value, out int code))
                                            {
                                                int c2 = (m.RangeEnd != null && TryEvalConstInt(m.RangeEnd, out int r)) ? r : code;
                                                if (c2 >= code && (c2 - code) <= 12)
                                                    for (int c = code; c <= c2; c++) AddFromAsciiCode(c);
                                                else
                                                    AddFromAsciiCode(code);
                                            }
                                        }
                                        else if (isTailStr)
                                        {
                                            if (TryEvalConstString(m.Value, out string ts) && ts.Length == 1)
                                                AddBinding(CreateExtendedKey(ts[0]));
                                        }
                                    }
                                    ScanStmts(cl.Statements);
                                }
                            }
                            else
                            {
                                foreach (var cl in sel.Cases) ScanStmts(cl.Statements);
                            }
                            break;
                        case WhileStmt w:
                            InspectExpr(w.Condition);
                            ScanStmts(w.Body);
                            break;
                        case DoLoopStmt d:
                            InspectExpr(d.PreCondition);
                            InspectExpr(d.PostCondition);
                            ScanStmts(d.Body);
                            break;
                        case ForStmt f:
                            ScanStmts(f.Body);
                            break;
                        case PrintStmt pr:
                            foreach (var item in pr.Items) InspectExpr(item.Expression);
                            break;
                    }
                }
            }

            ScanStmts(program.MainStatements);
            foreach (var p in program.Procedures.Values) ScanStmts(p.Body);

            if (found.Count == 0)
            {
                return DefaultQuickKeys;
            }

            if (hasAnyInkey)
            {
                // Ensure common confirm/exit keys are always handy when INKEY$ is used
                AddBinding(CreateSpecialKey("Enter"));
                AddBinding(CreateSpecialKey("Space"));
                AddBinding(CreateSpecialKey("Escape"));
            }

            int GroupOrder(string g) => g switch
            {
                "char" => 0,
                "arrow" => 1,
                "nav" => 2,
                _ => 3
            };

            return found.Values
                .OrderBy(k => GroupOrder(k.Group))
                .ThenBy(k => k.Group == "char" ? k.Label : string.Empty, StringComparer.Ordinal)
                .ToList();
        }

        private static string StripSuffix(string name)
        {
            // Keep '$' distinct from numeric variables (e.g. A$ vs A in A$ = INKEY$: A = VAL(A$))
            if (string.IsNullOrEmpty(name)) return name;
            char last = name[^1];
            return last is '%' or '&' or '!' or '#' ? name[..^1] : name;
        }

        private static bool ContainsInkey(BasExpr expr) => expr switch
        {
            CallOrArrayExpr c when c.Name.Equals("INKEY$", StringComparison.OrdinalIgnoreCase) => true,
            VariableExpr v when v.Name.Equals("INKEY$", StringComparison.OrdinalIgnoreCase) => true,
            CallOrArrayExpr c => c.Arguments.Any(ContainsInkey),
            BinaryExpr b => ContainsInkey(b.Left) || ContainsInkey(b.Right),
            UnaryExpr u => ContainsInkey(u.Operand),
            _ => false
        };

        private static bool ReferencesAnyVar(BasExpr expr, HashSet<string> vars) => expr switch
        {
            VariableExpr v => vars.Contains(StripSuffix(v.Name)),
            CallOrArrayExpr c when c.Name.ToUpperInvariant() is "UCASE$" or "LCASE$" or "TRIM$" or "LTRIM$" or "RTRIM$"
                => c.Arguments.Any(a => ReferencesAnyVar(a, vars)),
            _ => false
        };

        private static bool ContainsValOf(BasExpr expr, HashSet<string> inkeyVars)
        {
            if (expr is CallOrArrayExpr c && c.Name.Equals("VAL", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 1)
                return IsInkeyTarget(c.Arguments[0], inkeyVars);
            return false;
        }

        private static bool ContainsAscOf(BasExpr expr, HashSet<string> inkeyVars)
        {
            if (expr is CallOrArrayExpr c && c.Name.Equals("ASC", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 1)
                return IsInkeyTarget(c.Arguments[0], inkeyVars) || IsTailSliceOfInkey(c.Arguments[0], inkeyVars);
            return false;
        }

        private static bool UsesCaseFold(BasExpr expr) => expr is CallOrArrayExpr c &&
            c.Name.ToUpperInvariant() is "UCASE$" or "LCASE$";

        private static bool IsInkeyTarget(BasExpr expr, HashSet<string> inkeyVars) => expr switch
        {
            CallOrArrayExpr c when c.Name.Equals("INKEY$", StringComparison.OrdinalIgnoreCase) => true,
            VariableExpr v when v.Name.Equals("INKEY$", StringComparison.OrdinalIgnoreCase) || inkeyVars.Contains(StripSuffix(v.Name)) => true,
            CallOrArrayExpr c when c.Name.ToUpperInvariant() is "UCASE$" or "LCASE$" or "TRIM$" or "LTRIM$" or "RTRIM$" && c.Arguments.Count == 1
                => IsInkeyTarget(c.Arguments[0], inkeyVars),
            _ => false
        };

        private static bool IsTailSliceOfInkey(BasExpr expr, HashSet<string> inkeyVars)
        {
            if (expr is CallOrArrayExpr c && c.Arguments.Count >= 1)
            {
                string u = c.Name.ToUpperInvariant();
                if ((u is "RIGHT$" or "MID$" or "UCASE$" or "LCASE$") &&
                    (IsInkeyTarget(c.Arguments[0], inkeyVars) || IsTailSliceOfInkey(c.Arguments[0], inkeyVars)))
                    return true;
            }
            return false;
        }

        private static bool IsValTarget(BasExpr expr, HashSet<string> inkeyVars, HashSet<string> valVars) => expr switch
        {
            VariableExpr v when valVars.Contains(StripSuffix(v.Name)) => true,
            CallOrArrayExpr c when c.Name.Equals("VAL", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 1
                => IsInkeyTarget(c.Arguments[0], inkeyVars),
            _ => false
        };

        private static bool IsAscTarget(BasExpr expr, HashSet<string> inkeyVars, HashSet<string> ascVars) => expr switch
        {
            VariableExpr v when ascVars.Contains(StripSuffix(v.Name)) => true,
            CallOrArrayExpr c when c.Name.Equals("ASC", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 1
                => IsInkeyTarget(c.Arguments[0], inkeyVars) || IsTailSliceOfInkey(c.Arguments[0], inkeyVars),
            _ => false
        };

        private static bool IsTailByteOfInkey(BasExpr expr, HashSet<string> inkeyVars)
        {
            if (expr is CallOrArrayExpr c && c.Name.Equals("ASC", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count >= 1)
                return IsTailSliceOfInkey(c.Arguments[0], inkeyVars);
            return false;
        }

        private static bool TryEvalConstInt(BasExpr expr, out int value)
        {
            switch (expr)
            {
                case NumberLiteralExpr n:
                    value = (int)Math.Round(n.Value);
                    return true;
                case UnaryExpr u when u.Operator == "-" && TryEvalConstInt(u.Operand, out int inner):
                    value = -inner;
                    return true;
                case UnaryExpr u when u.Operator == "+" && TryEvalConstInt(u.Operand, out int inner):
                    value = inner;
                    return true;
                default:
                    value = 0;
                    return false;
            }
        }

        private static bool TryEvalConstString(BasExpr expr, out string value)
        {
            switch (expr)
            {
                case StringLiteralExpr s:
                    value = s.Value ?? string.Empty;
                    return true;
                case CallOrArrayExpr c when c.Name.Equals("CHR$", StringComparison.OrdinalIgnoreCase) && c.Arguments.Count == 1 && TryEvalConstInt(c.Arguments[0], out int code):
                    value = ((char)(code & 0xFF)).ToString();
                    return true;
                case BinaryExpr b when b.Operator == "+" && TryEvalConstString(b.Left, out string l) && TryEvalConstString(b.Right, out string r):
                    value = l + r;
                    return true;
                default:
                    value = null;
                    return false;
            }
        }

        private static QuickKeyBinding CreateCharKey(char ch)
        {
            string idSuffix = char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch).ToString() : ch switch
            {
                '+' => "plus",
                '-' => "minus",
                '*' => "star",
                '/' => "slash",
                '\\' => "bslash",
                '.' => "dot",
                ',' => "comma",
                '?' => "qmark",
                _ => ((int)ch).ToString()
            };
            return new QuickKeyBinding($"qkey-{idSuffix}", ch.ToString(), ch.ToString(), $"Key '{ch}' (ASCII {(int)ch})", "char");
        }

        private static QuickKeyBinding CreateSpecialKey(string name) => name switch
        {
            "Enter" => new("qkey-enter", "ENTER", "Enter", "Enter (CHR$(13))", "action"),
            "Space" => new("qkey-space", "SPACE", " ", "Space (CHR$(32))", "action"),
            "Escape" => new("qkey-esc", "ESC", "Escape", "Escape (CHR$(27))", "action"),
            "Backspace" => new("qkey-back", "BACK", "Backspace", "Backspace (CHR$(8))", "nav"),
            "Tab" => new("qkey-tab", "TAB", "Tab", "Tab (CHR$(9))", "nav"),
            _ => null
        };

        private static QuickKeyBinding CreateExtendedKey(char code) => code switch
        {
            'H' => new("qkey-up", "↑", "ArrowUp", "Arrow Up (CHR$(0)+'H')", "arrow"),
            'P' => new("qkey-down", "↓", "ArrowDown", "Arrow Down (CHR$(0)+'P')", "arrow"),
            'K' => new("qkey-left", "←", "ArrowLeft", "Arrow Left (CHR$(0)+'K')", "arrow"),
            'M' => new("qkey-right", "→", "ArrowRight", "Arrow Right (CHR$(0)+'M')", "arrow"),
            'G' => new("qkey-home", "HOME", "Home", "Home (CHR$(0)+'G')", "nav"),
            'O' => new("qkey-end", "END", "End", "End (CHR$(0)+'O')", "nav"),
            'I' => new("qkey-pgup", "PGUP", "PageUp", "Page Up (CHR$(0)+'I')", "nav"),
            'Q' => new("qkey-pgdn", "PGDN", "PageDown", "Page Down (CHR$(0)+'Q')", "nav"),
            'R' => new("qkey-ins", "INS", "Insert", "Insert (CHR$(0)+'R')", "nav"),
            'S' => new("qkey-del", "DEL", "Delete", "Delete (CHR$(0)+'S')", "nav"),
            ';' => new("qkey-f1", "F1", "F1", "F1 (CHR$(0)+';')", "nav"),
            '<' => new("qkey-f2", "F2", "F2", "F2 (CHR$(0)+'<')", "nav"),
            '=' => new("qkey-f3", "F3", "F3", "F3 (CHR$(0)+'=')", "nav"),
            '>' => new("qkey-f4", "F4", "F4", "F4 (CHR$(0)+'>')", "nav"),
            '?' => new("qkey-f5", "F5", "F5", "F5 (CHR$(0)+'?')", "nav"),
            '@' => new("qkey-f6", "F6", "F6", "F6 (CHR$(0)+'@')", "nav"),
            'A' => new("qkey-f7", "F7", "F7", "F7 (CHR$(0)+'A')", "nav"),
            'B' => new("qkey-f8", "F8", "F8", "F8 (CHR$(0)+'B')", "nav"),
            'C' => new("qkey-f9", "F9", "F9", "F9 (CHR$(0)+'C')", "nav"),
            'D' => new("qkey-f10", "F10", "F10", "F10 (CHR$(0)+'D')", "nav"),
            '\x10' => new("qkey-altq", "Alt+Q", "AltQ", "Alt+Q (CHR$(0)+CHR$(16))", "nav"),
            _ => null
        };
    }
}
