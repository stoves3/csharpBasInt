using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.basFuncs
{
    /// <summary>
    /// Comprehensive QBasic / QuickBasic standard library functions (string, math, conversion, time/date, RNG).
    /// Designed to expand cleanly as new .BAS programs require additional built-ins.
    /// </summary>
    public class QBasicLibrary
    {
        private Random _rng = new Random();
        private double _lastRnd = 0.5;

        public QBasicValue InvokeFunction(string name, IReadOnlyList<QBasicValue> args, IQBasicHost host, QBasicFileManager fileManager)
        {
            string upper = name.ToUpperInvariant();
            switch (upper)
            {
                // Keyboard & Screen queries
                case "INKEY$":
                    return QBasicValue.FromString(host.PollKey());
                case "CSRLIN":
                    return QBasicValue.FromInt(host.Screen.CursorRow);
                case "POS":
                    return QBasicValue.FromInt(host.Screen.CursorCol);
                case "SCREEN":
                    if (args.Count >= 2)
                    {
                        var cells = host.Screen.SnapshotCells();
                        int r = Math.Clamp(args[0].AsInt(), 1, host.Screen.Rows) - 1;
                        int c = Math.Clamp(args[1].AsInt(), 1, host.Screen.Columns) - 1;
                        bool colorFlag = args.Count >= 3 && args[2].AsInt() != 0;
                        if (colorFlag)
                            return QBasicValue.FromInt((cells[r, c].Background << 4) | cells[r, c].Foreground);
                        return QBasicValue.FromInt(Cp437.UnicodeToCp437Byte(cells[r, c].Character));
                    }
                    return QBasicValue.FromInt(0);

                // String functions
                case "UCASE$":
                    return QBasicValue.FromString(GetStr(args, 0).ToUpperInvariant());
                case "LCASE$":
                    return QBasicValue.FromString(GetStr(args, 0).ToLowerInvariant());
                case "LEN":
                    return QBasicValue.FromInt(GetStr(args, 0).Length);
                case "LEFT$":
                {
                    string s = GetStr(args, 0);
                    int n = Math.Clamp(GetInt(args, 1), 0, s.Length);
                    return QBasicValue.FromString(s.Substring(0, n));
                }
                case "RIGHT$":
                {
                    string s = GetStr(args, 0);
                    int n = Math.Clamp(GetInt(args, 1), 0, s.Length);
                    return QBasicValue.FromString(s.Substring(s.Length - n, n));
                }
                case "MID$":
                {
                    string s = GetStr(args, 0);
                    int start = Math.Max(1, GetInt(args, 1)) - 1;
                    if (start >= s.Length) return QBasicValue.FromString(string.Empty);
                    if (args.Count >= 3)
                    {
                        int len = Math.Clamp(GetInt(args, 2), 0, s.Length - start);
                        return QBasicValue.FromString(s.Substring(start, len));
                    }
                    return QBasicValue.FromString(s.Substring(start));
                }
                case "INSTR":
                {
                    int start = 1;
                    string haystack, needle;
                    if (args.Count >= 3)
                    {
                        start = Math.Max(1, GetInt(args, 0));
                        haystack = GetStr(args, 1);
                        needle = GetStr(args, 2);
                    }
                    else
                    {
                        haystack = GetStr(args, 0);
                        needle = GetStr(args, 1);
                    }
                    if (string.IsNullOrEmpty(needle)) return QBasicValue.FromInt(start <= haystack.Length ? start : 0);
                    if (start > haystack.Length) return QBasicValue.FromInt(0);
                    int idx = haystack.IndexOf(needle, start - 1, StringComparison.Ordinal);
                    return QBasicValue.FromInt(idx >= 0 ? idx + 1 : 0);
                }
                case "CHR$":
                {
                    int code = ((GetInt(args, 0) % 256) + 256) % 256;
                    // ASCII 0..127 (including CR=13, ESC=27, BS=8, TAB=9, NUL=0) must remain exact
                    // character codes so INKEY$ comparisons like CASE CHR$(13) / CHR$(27) / CHR$(0)+"H" work!
                    // VirtualScreenBuffer.WriteText maps printable control glyphs (e.g. CHR$(16)) to CP437 on display.
                    char ch = code < 128 ? (char)code : Cp437.ByteToUnicode((byte)code);
                    return QBasicValue.FromString(ch.ToString());
                }
                case "ASC":
                {
                    string s = GetStr(args, 0);
                    return QBasicValue.FromInt(s.Length == 0 ? 0 : Cp437.UnicodeToCp437Byte(s[0]));
                }
                case "STR$":
                {
                    double num = GetDouble(args, 0);
                    string raw = Math.Abs(num - Math.Truncate(num)) < 1e-10
                        ? ((long)Math.Truncate(num)).ToString(CultureInfo.InvariantCulture)
                        : num.ToString("G7", CultureInfo.InvariantCulture);
                    return QBasicValue.FromString(num >= 0 ? " " + raw : raw);
                }
                case "VAL":
                    return QBasicValue.FromNumber(Val(GetStr(args, 0)), QBasicDataType.Double);
                case "LTRIM$":
                    return QBasicValue.FromString(GetStr(args, 0).TrimStart(' '));
                case "RTRIM$":
                    return QBasicValue.FromString(GetStr(args, 0).TrimEnd(' '));
                case "SPACE$":
                    return QBasicValue.FromString(new string(' ', Math.Clamp(GetInt(args, 0), 0, 32767)));
                case "STRING$":
                {
                    int count = Math.Clamp(GetInt(args, 0), 0, 32767);
                    char ch = ' ';
                    if (args.Count >= 2)
                    {
                        if (args[1].IsString)
                        {
                            string s = args[1].AsString();
                            ch = s.Length > 0 ? s[0] : ' ';
                        }
                        else
                        {
                            int code = ((args[1].AsInt() % 256) + 256) % 256;
                            ch = code < 128 ? (char)code : Cp437.ByteToUnicode((byte)code);
                        }
                    }
                    return QBasicValue.FromString(new string(ch, count));
                }
                case "HEX$":
                {
                    if (args.Count == 0) return QBasicValue.FromString("0");
                    long v = GetLong(args, 0);
                    bool isShort = args[0].DataType == QBasicDataType.Integer || (v < 0 && v >= short.MinValue);
                    string hex = isShort
                        ? unchecked((ushort)v).ToString("X", CultureInfo.InvariantCulture)
                        : unchecked((uint)v).ToString("X", CultureInfo.InvariantCulture);
                    return QBasicValue.FromString(hex);
                }
                case "OCT$":
                {
                    if (args.Count == 0) return QBasicValue.FromString("0");
                    long v = GetLong(args, 0);
                    bool isShort = args[0].DataType == QBasicDataType.Integer || (v < 0 && v >= short.MinValue);
                    string oct = isShort
                        ? Convert.ToString(unchecked((ushort)v), 8)
                        : Convert.ToString(unchecked((uint)v), 8);
                    return QBasicValue.FromString(oct);
                }
                case "SPC":
                    return QBasicValue.FromString(new string(' ', Math.Clamp(GetInt(args, 0), 0, 255)));

                // Math functions
                case "ABS":
                    return QBasicValue.FromNumber(Math.Abs(GetDouble(args, 0)));
                case "INT":
                    return QBasicValue.FromNumber(Math.Floor(GetDouble(args, 0)));
                case "FIX":
                    return QBasicValue.FromNumber(Math.Truncate(GetDouble(args, 0)));
                case "CINT":
                    return QBasicValue.FromInt((int)Math.Round(GetDouble(args, 0), MidpointRounding.ToEven));
                case "CLNG":
                    return QBasicValue.FromNumber((long)Math.Round(GetDouble(args, 0), MidpointRounding.ToEven), QBasicDataType.Long);
                case "CSNG":
                    return QBasicValue.FromNumber((float)GetDouble(args, 0), QBasicDataType.Single);
                case "CDBL":
                    return QBasicValue.FromNumber(GetDouble(args, 0), QBasicDataType.Double);
                case "SGN":
                    return QBasicValue.FromInt(Math.Sign(GetDouble(args, 0)));
                case "SQR":
                    return QBasicValue.FromNumber(Math.Sqrt(Math.Max(0, GetDouble(args, 0))));
                case "SIN":
                    return QBasicValue.FromNumber(Math.Sin(GetDouble(args, 0)));
                case "COS":
                    return QBasicValue.FromNumber(Math.Cos(GetDouble(args, 0)));
                case "TAN":
                    return QBasicValue.FromNumber(Math.Tan(GetDouble(args, 0)));
                case "ATN":
                    return QBasicValue.FromNumber(Math.Atan(GetDouble(args, 0)));
                case "LOG":
                    return QBasicValue.FromNumber(Math.Log(Math.Max(1e-300, GetDouble(args, 0))));
                case "EXP":
                    return QBasicValue.FromNumber(Math.Exp(GetDouble(args, 0)));
                case "RND":
                {
                    double arg = args.Count > 0 ? args[0].AsDouble() : 1.0;
                    if (arg < 0)
                    {
                        _rng = new Random(BitConverter.SingleToInt32Bits((float)arg));
                        _lastRnd = _rng.NextDouble();
                    }
                    else if (arg > 0)
                    {
                        _lastRnd = _rng.NextDouble();
                    }
                    return QBasicValue.FromNumber(_lastRnd, QBasicDataType.Single);
                }

                // Time & Date
                case "TIMER":
                {
                    var now = DateTime.Now;
                    return QBasicValue.FromNumber(now.TimeOfDay.TotalSeconds, QBasicDataType.Single);
                }
                case "DATE$":
                    return QBasicValue.FromString(DateTime.Now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture));
                case "TIME$":
                    return QBasicValue.FromString(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture));

                // File I/O functions
                case "EOF":
                    return QBasicValue.FromInt(fileManager.IsEof(GetInt(args, 0)) ? -1 : 0);
                case "LOF":
                    return QBasicValue.FromNumber(fileManager.GetLength(GetInt(args, 0)), QBasicDataType.Long);
                case "FREEFILE":
                    return QBasicValue.FromInt(fileManager.FreeFile());
                case "INPUT$":
                {
                    int n = GetInt(args, 0);
                    if (args.Count >= 2)
                        return QBasicValue.FromString(fileManager.ReadChars(GetInt(args, 1), n));
                    return QBasicValue.FromString(string.Empty);
                }
                case "ENVIRON$":
                {
                    string key = GetStr(args, 0);
                    if (key.Equals("BLASTER", StringComparison.OrdinalIgnoreCase))
                        return QBasicValue.FromString("A220 I5 D1 H5 P330 T6");
                    return QBasicValue.FromString(Environment.GetEnvironmentVariable(key) ?? string.Empty);
                }

                case "COMMAND$":
                    return QBasicValue.FromString(string.Empty);

                case "POINT":
                    if (args.Count >= 2)
                    {
                        double x = GetDouble(args, 0);
                        double y = GetDouble(args, 1);
                        if (host.Screen.HasLogicalWindow)
                        {
                            var (px, py) = host.Screen.MapLogicalPoint(x, y);
                            return QBasicValue.FromInt(host.Screen.GetPixelColor(px, py));
                        }
                        return QBasicValue.FromInt(host.Screen.GetPixelColor((int)Math.Round(x), (int)Math.Round(y)));
                    }
                    if (args.Count == 1)
                    {
                        int mode = GetInt(args, 0);
                        switch (mode)
                        {
                            case 0: return QBasicValue.FromInt(host.Screen.LastGfxX);
                            case 1: return QBasicValue.FromInt(host.Screen.LastGfxY);
                            case 2:
                                host.Screen.GetLastLogicalPoint(out double lx, out _);
                                return QBasicValue.FromNumber(lx, QBasicDataType.Single);
                            case 3:
                                host.Screen.GetLastLogicalPoint(out _, out double ly);
                                return QBasicValue.FromNumber(ly, QBasicDataType.Single);
                            default:
                                return QBasicValue.FromInt(-1);
                        }
                    }
                    return QBasicValue.FromInt(-1);

                case "PMAP":
                {
                    double coord = GetDouble(args, 0);
                    int func = GetInt(args, 1);
                    return QBasicValue.FromNumber(host.Screen.PMap(coord, func), QBasicDataType.Single);
                }

                case "PEEK":
                {
                    int addr = GetInt(args, 0);
                    if (host?.Memory != null) return QBasicValue.FromInt(host.Memory.ReadByte(0, addr, host));
                    if (addr == 0x0417) return QBasicValue.FromInt(host.KeyboardShiftStatus);
                    return QBasicValue.FromInt(0);
                }

                case "LOC":
                    return QBasicValue.FromNumber(args.Count >= 1 ? fileManager.GetPosition(GetInt(args, 0)) : 0, QBasicDataType.Long);

                case "INP":
                    return QBasicValue.FromInt(host?.Memory != null ? host.Memory.HandleInPort(GetInt(args, 0), host) : 0);

                case "FRE":
                {
                    if (args.Count >= 1 && !args[0].IsString && args[0].AsInt() == -1)
                        return QBasicValue.FromNumber(327680, QBasicDataType.Long);
                    return QBasicValue.FromNumber(49152, QBasicDataType.Long);
                }

                case "SETMEM":
                    return QBasicValue.FromNumber(327680, QBasicDataType.Long);

                // Binary string <-> numeric conversion functions (QuickBASIC CVI/CVL/CVS/CVD & MKI$/MKL$/MKS$/MKD$)
                case "CVI":
                {
                    byte[] b = StringToFixedBytes(GetStr(args, 0), 2);
                    return QBasicValue.FromInt(BitConverter.ToInt16(b, 0));
                }
                case "CVL":
                {
                    byte[] b = StringToFixedBytes(GetStr(args, 0), 4);
                    return QBasicValue.FromNumber(BitConverter.ToInt32(b, 0), QBasicDataType.Long);
                }
                case "CVS":
                {
                    byte[] b = StringToFixedBytes(GetStr(args, 0), 4);
                    return QBasicValue.FromNumber(BitConverter.ToSingle(b, 0), QBasicDataType.Single);
                }
                case "CVD":
                {
                    byte[] b = StringToFixedBytes(GetStr(args, 0), 8);
                    return QBasicValue.FromNumber(BitConverter.ToDouble(b, 0), QBasicDataType.Double);
                }
                case "MKI$":
                    return QBasicValue.FromString(BytesToQBasicString(BitConverter.GetBytes((short)GetInt(args, 0))));
                case "MKL$":
                    return QBasicValue.FromString(BytesToQBasicString(BitConverter.GetBytes((int)GetLong(args, 0))));
                case "MKS$":
                    return QBasicValue.FromString(BytesToQBasicString(BitConverter.GetBytes((float)GetDouble(args, 0))));
                case "MKD$":
                    return QBasicValue.FromString(BytesToQBasicString(BitConverter.GetBytes(GetDouble(args, 0))));

                default:
                    throw new InvalidOperationException($"Unknown QBasic built-in function: {name}");
            }
        }

        public static byte[] StringToFixedBytes(string s, int length)
        {
            byte[] buf = new byte[length];
            if (string.IsNullOrEmpty(s)) return buf;
            int n = Math.Min(length, s.Length);
            for (int i = 0; i < n; i++)
            {
                char ch = s[i];
                buf[i] = ch < 128 ? (byte)ch : (byte)Cp437.UnicodeToCp437Byte(ch);
            }
            return buf;
        }

        public static string BytesToQBasicString(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return string.Empty;
            var chars = new char[bytes.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i] = b < 128 ? (char)b : Cp437.ByteToUnicode(b);
            }
            return new string(chars);
        }

        public void Randomize(double? seed)
        {
            if (seed.HasValue)
            {
                // Preserve fractional seconds (critical for repeated RANDOMIZE TIMER inside loops)
                // and mix with current RNG state like QuickBASIC instead of resetting identically
                // every frame within the same integer second.
                uint floatBits = BitConverter.SingleToUInt32Bits((float)seed.Value);
                uint rawBits = (uint)(BitConverter.DoubleToInt64Bits(seed.Value) & 0xFFFFFFFFL);
                uint currentMix = ((uint)_rng.Next() << 1) ^ (uint)(Environment.TickCount64 & 0xFFFFFFFFL);
                int mixedSeed = unchecked((int)(floatBits ^ (rawBits * 0x9E3779B9u) ^ currentMix));
                _rng = new Random(mixedSeed);
            }
            else
            {
                _rng = new Random();
            }
        }

        public static bool IsBuiltInFunction(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return BuiltInFunctionNames.Contains(name.ToUpperInvariant());
        }

        private static readonly HashSet<string> BuiltInFunctionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "INKEY$", "CSRLIN", "POS", "SCREEN",
            "UCASE$", "LCASE$", "LEN", "LEFT$", "RIGHT$", "MID$", "INSTR", "CHR$", "ASC",
            "STR$", "VAL", "LTRIM$", "RTRIM$", "SPACE$", "STRING$", "HEX$", "OCT$", "SPC", "TAB",
            "ABS", "INT", "FIX", "CINT", "CLNG", "CSNG", "CDBL", "SGN", "SQR",
            "SIN", "COS", "TAN", "ATN", "LOG", "EXP", "RND",
            "TIMER", "DATE$", "TIME$",
            "EOF", "LOF", "LOC", "FREEFILE", "INPUT$", "ENVIRON$", "COMMAND$", "UBOUND", "LBOUND",
            "POINT", "PMAP", "PEEK", "VARSEG", "VARPTR", "VARPTR$", "SADD", "SSEG", "SETMEM",
            "CVI", "CVL", "CVS", "CVD", "MKI$", "MKL$", "MKS$", "MKD$",
            "ERR", "ERL", "INP", "FRE"
        };

        /// <summary>
        /// Authentic QBasic VAL() parsing: strips leading whitespace, parses longest valid numeric prefix
        /// (including &amp;H hex / &amp;O octal), returns 0 for empty or non-numeric strings without throwing.
        /// </summary>
        public static double Val(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0.0;
            string s = text.TrimStart();
            if (s.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
            {
                var hex = new StringBuilder();
                for (int i = 2; i < s.Length && Uri.IsHexDigit(s[i]); i++) hex.Append(s[i]);
                return hex.Length > 0 && long.TryParse(hex.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long h) ? h : 0.0;
            }
            if (s.StartsWith("&O", StringComparison.OrdinalIgnoreCase))
            {
                var oct = new StringBuilder();
                for (int i = 2; i < s.Length && s[i] >= '0' && s[i] <= '7'; i++) oct.Append(s[i]);
                return oct.Length > 0 ? Convert.ToInt64(oct.ToString(), 8) : 0.0;
            }

            var sb = new StringBuilder();
            bool hasDot = false;
            bool hasExp = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsDigit(c)) sb.Append(c);
                else if ((c == '+' || c == '-') && (i == 0 || (sb.Length > 0 && (sb[^1] == 'E' || sb[^1] == 'e')))) sb.Append(c);
                else if (c == '.' && !hasDot && !hasExp) { hasDot = true; sb.Append(c); }
                else if ((c == 'E' || c == 'e' || c == 'D' || c == 'd') && !hasExp && sb.Length > 0) { hasExp = true; sb.Append('E'); }
                else break;
            }

            if (sb.Length == 0) return 0.0;
            return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) ? result : 0.0;
        }

        private static string GetStr(IReadOnlyList<QBasicValue> args, int idx) => idx < args.Count ? args[idx].AsString() : string.Empty;
        private static int GetInt(IReadOnlyList<QBasicValue> args, int idx) => idx < args.Count ? args[idx].AsInt() : 0;
        private static long GetLong(IReadOnlyList<QBasicValue> args, int idx) => idx < args.Count ? args[idx].AsLong() : 0;
        private static double GetDouble(IReadOnlyList<QBasicValue> args, int idx) => idx < args.Count ? args[idx].AsDouble() : 0.0;
    }
}
