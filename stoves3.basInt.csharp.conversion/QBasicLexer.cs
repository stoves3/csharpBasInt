using System;
using System.Collections.Generic;

namespace stoves3.basInt.csharp.conversion
{
    public enum QBasicTokenKind
    {
        Keyword,
        BuiltInFunction,
        Identifier,
        Number,
        StringLiteral,
        Operator,
        Punctuation,
        Colon,
        Comma,
        Semicolon,
        Hash,
        LParen,
        RParen,
        Comment,
        NewLine,
        EndOfFile
    }

    public class QBasicToken
    {
        public QBasicTokenKind Kind { get; init; }
        public string Text { get; init; }
        public string UpperText { get; init; }
        public int Line { get; init; }     // 1-based
        public int Column { get; init; }   // 1-based
        public int Length { get; init; }

        public override string ToString() => $"{Kind}({Text})@{Line}:{Column}";
    }

    public static class QBasicLexer
    {
        public static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AND", "ANY", "APPEND", "AS", "BEEP", "BINARY", "BLOAD", "BSAVE", "CALL", "CASE",
            "CHAIN", "CHDIR", "CIRCLE", "CLEAR", "CLOSE", "CLS", "COLOR", "COMMON", "CONST",
            "DATA", "DECLARE", "DEF", "DEFDBL", "DEFINT", "DEFLNG", "DEFSNG", "DEFSTR", "DIM",
            "DO", "DOUBLE", "DRAW", "ELSE", "ELSEIF", "END", "ERASE", "ERROR", "EXIT", "FILES",
            "FOR", "FUNCTION", "GET", "GOSUB", "GOTO", "IF", "INPUT", "INTEGER", "IS", "KILL",
            "LET", "LINE", "LOCATE", "LONG", "LOOP", "LPRINT", "MKDIR", "MOD", "NAME", "NEXT",
            "NOT", "ON", "OPEN", "OPTION", "OR", "OUT", "OUTPUT", "PAINT", "PALETTE", "PCOPY",
            "PLAY", "POKE", "PRESET", "PRINT", "PSET", "PUT", "RANDOM", "RANDOMIZE", "READ",
            "REDIM", "REM", "RESTORE", "RESUME", "RETURN", "RMDIR", "RUN", "SCREEN", "SEEK",
            "SEG", "SELECT", "SHARED", "SHELL", "SINGLE", "SLEEP", "SOUND", "STATIC", "STEP",
            "STOP", "STRING", "SUB", "SWAP", "SYSTEM", "THEN", "TO", "TYPE", "UNTIL", "USING",
            "VIEW", "WAIT", "WEND", "WHILE", "WIDTH", "WINDOW", "WRITE", "XOR", "EQV", "IMP"
        };

        public static readonly HashSet<string> BuiltInFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "INKEY$", "CSRLIN", "POS", "UCASE$", "LCASE$", "LEN", "LEFT$", "RIGHT$", "MID$",
            "INSTR", "CHR$", "ASC", "STR$", "VAL", "LTRIM$", "RTRIM$", "SPACE$", "STRING$",
            "HEX$", "OCT$", "SPC", "TAB", "ABS", "INT", "FIX", "CINT", "CLNG", "CSNG", "CDBL",
            "SGN", "SQR", "SIN", "COS", "TAN", "ATN", "LOG", "EXP", "RND", "TIMER", "DATE$",
            "TIME$", "EOF", "LOF", "LOC", "FREEFILE", "INPUT$", "ENVIRON$", "UBOUND", "LBOUND",
            "POINT", "PMAP", "PEEK", "VARSEG", "VARPTR", "VARPTR$", "SADD", "SSEG", "SETMEM",
            "CVI", "CVL", "CVS", "CVD", "MKI$", "MKL$", "MKS$", "MKD$",
            "ERR", "ERL", "INP", "FRE", "COMMAND$"
        };

        public static List<QBasicToken> Tokenize(string source)
        {
            var tokens = new List<QBasicToken>();
            if (string.IsNullOrEmpty(source))
            {
                tokens.Add(new QBasicToken { Kind = QBasicTokenKind.EndOfFile, Text = "", UpperText = "", Line = 1, Column = 1, Length = 0 });
                return tokens;
            }

            string[] lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var lineTokens = TokenizeLine(lines[i], i + 1);
                bool continued = false;
                if (i + 1 < lines.Length &&
                    lineTokens.Count > 0 &&
                    lineTokens[^1].Kind == QBasicTokenKind.Identifier &&
                    lineTokens[^1].Text == "_")
                {
                    lineTokens.RemoveAt(lineTokens.Count - 1);
                    continued = true;
                }
                tokens.AddRange(lineTokens);
                if (!continued)
                {
                    tokens.Add(new QBasicToken
                    {
                        Kind = QBasicTokenKind.NewLine,
                        Text = "\n",
                        UpperText = "\n",
                        Line = i + 1,
                        Column = lines[i].Length + 1,
                        Length = 1
                    });
                }
            }

            tokens.Add(new QBasicToken
            {
                Kind = QBasicTokenKind.EndOfFile,
                Text = "",
                UpperText = "",
                Line = lines.Length + 1,
                Column = 1,
                Length = 0
            });
            return tokens;
        }

        /// <summary>
        /// Tokenizes a single QBasic source line with exact column spans (used by both parser and interactive web viewer).
        /// </summary>
        public static List<QBasicToken> TokenizeLine(string line, int lineNumber)
        {
            var tokens = new List<QBasicToken>();
            int i = 0;
            int len = line.Length;

            while (i < len)
            {
                char c = line[i];

                // Whitespace
                if (c == ' ' || c == '\t')
                {
                    i++;
                    continue;
                }

                // Single-quote comment
                if (c == '\'')
                {
                    string comment = line.Substring(i);
                    tokens.Add(new QBasicToken
                    {
                        Kind = QBasicTokenKind.Comment,
                        Text = comment,
                        UpperText = comment.ToUpperInvariant(),
                        Line = lineNumber,
                        Column = i + 1,
                        Length = comment.Length
                    });
                    break;
                }

                // String literal
                if (c == '"')
                {
                    int start = i;
                    i++;
                    while (i < len && line[i] != '"') i++;
                    if (i < len && line[i] == '"') i++;
                    string text = line.Substring(start, i - start);
                    tokens.Add(new QBasicToken
                    {
                        Kind = QBasicTokenKind.StringLiteral,
                        Text = text,
                        UpperText = text.ToUpperInvariant(),
                        Line = lineNumber,
                        Column = start + 1,
                        Length = text.Length
                    });
                    continue;
                }

                // Hex (&H...) or Octal (&O...) literals
                if (c == '&' && i + 1 < len && (line[i + 1] == 'H' || line[i + 1] == 'h' || line[i + 1] == 'O' || line[i + 1] == 'o'))
                {
                    int start = i;
                    i += 2;
                    while (i < len && Uri.IsHexDigit(line[i])) i++;
                    if (i < len && (line[i] == '&' || line[i] == '%')) i++;
                    string text = line.Substring(start, i - start);
                    tokens.Add(new QBasicToken
                    {
                        Kind = QBasicTokenKind.Number,
                        Text = text,
                        UpperText = text.ToUpperInvariant(),
                        Line = lineNumber,
                        Column = start + 1,
                        Length = text.Length
                    });
                    continue;
                }

                // Numbers
                if (char.IsDigit(c) || (c == '.' && i + 1 < len && char.IsDigit(line[i + 1])))
                {
                    int start = i;
                    bool hasDot = c == '.';
                    i++;
                    while (i < len)
                    {
                        if (char.IsDigit(line[i])) { i++; }
                        else if (line[i] == '.' && !hasDot) { hasDot = true; i++; }
                        else if ((line[i] == 'E' || line[i] == 'e' || line[i] == 'D' || line[i] == 'd')
                                 && i + 1 < len && (char.IsDigit(line[i + 1]) || line[i + 1] == '+' || line[i + 1] == '-'))
                        {
                            i++;
                            if (line[i] == '+' || line[i] == '-') i++;
                        }
                        else break;
                    }
                    if (i < len && (line[i] == '%' || line[i] == '&' || line[i] == '!' || line[i] == '#')) i++;
                    string text = line.Substring(start, i - start);
                    tokens.Add(new QBasicToken
                    {
                        Kind = QBasicTokenKind.Number,
                        Text = text,
                        UpperText = text.ToUpperInvariant(),
                        Line = lineNumber,
                        Column = start + 1,
                        Length = text.Length
                    });
                    continue;
                }

                // Identifiers / Keywords / BuiltInFunctions
                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    i++;
                    while (i < len && (char.IsLetterOrDigit(line[i]) || line[i] == '_' || line[i] == '.'))
                    {
                        i++;
                    }
                    if (i < len && (line[i] == '$' || line[i] == '%' || line[i] == '&' || line[i] == '!' || line[i] == '#'))
                    {
                        i++;
                    }

                    string text = line.Substring(start, i - start);
                    string upper = text.ToUpperInvariant();

                    // Handle REM comments (including REM**** without a space, as used in EASTSIDE.BAS!)
                    if (upper == "REM" && (i >= len || !char.IsLetterOrDigit(line[i])))
                    {
                        string rest = line.Substring(start);
                        tokens.Add(new QBasicToken
                        {
                            Kind = QBasicTokenKind.Comment,
                            Text = rest,
                            UpperText = rest.ToUpperInvariant(),
                            Line = lineNumber,
                            Column = start + 1,
                            Length = rest.Length
                        });
                        break;
                    }

                    QBasicTokenKind kind;
                    if (BuiltInFunctions.Contains(upper))
                        kind = QBasicTokenKind.BuiltInFunction;
                    else if (Keywords.Contains(upper))
                        kind = QBasicTokenKind.Keyword;
                    else
                        kind = QBasicTokenKind.Identifier;

                    tokens.Add(new QBasicToken
                    {
                        Kind = kind,
                        Text = text,
                        UpperText = upper,
                        Line = lineNumber,
                        Column = start + 1,
                        Length = text.Length
                    });
                    continue;
                }

                // Multi-character operators: <>, <=, >=
                if (i + 1 < len)
                {
                    string two = line.Substring(i, 2);
                    if (two == "<>" || two == "<=" || two == ">=" || two == "=<" || two == "=>")
                    {
                        string norm = two == "=<" ? "<=" : (two == "=>" ? ">=" : two);
                        tokens.Add(new QBasicToken
                        {
                            Kind = QBasicTokenKind.Operator,
                            Text = norm,
                            UpperText = norm,
                            Line = lineNumber,
                            Column = i + 1,
                            Length = 2
                        });
                        i += 2;
                        continue;
                    }
                }

                // Single-char operators & punctuation
                QBasicTokenKind singleKind = c switch
                {
                    ':' => QBasicTokenKind.Colon,
                    ',' => QBasicTokenKind.Comma,
                    ';' => QBasicTokenKind.Semicolon,
                    '#' => QBasicTokenKind.Hash,
                    '(' => QBasicTokenKind.LParen,
                    ')' => QBasicTokenKind.RParen,
                    '+' or '-' or '*' or '/' or '\\' or '^' or '=' or '<' or '>' => QBasicTokenKind.Operator,
                    _ => QBasicTokenKind.Punctuation
                };

                tokens.Add(new QBasicToken
                {
                    Kind = singleKind,
                    Text = c.ToString(),
                    UpperText = c.ToString().ToUpperInvariant(),
                    Line = lineNumber,
                    Column = i + 1,
                    Length = 1
                });
                i++;
            }

            return tokens;
        }
    }
}
