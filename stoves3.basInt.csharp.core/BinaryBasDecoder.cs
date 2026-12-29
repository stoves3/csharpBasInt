using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    public sealed class BasDecodeResult
    {
        public string Text { get; set; } = string.Empty;
        public bool WasDecodedFromBinary { get; init; }
        public string FormatLabel { get; init; } = string.Empty;
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Detects and decodes compressed/tokenized binary .BAS formats into readable QuickBASIC/QBasic source text:
    /// - QuickBASIC 4.5 Fast Load &amp; Save (0xFC 0x00)
    /// - BASIC 7.0 / 7.1 PDS Fast Load &amp; Save (0xFC 0x01 / 0xFC 0x02)
    /// - QuickBASIC 4.0 Fast Load &amp; Save (0xFC 0x13)
    /// - GW-BASIC / BASICA / MSX-BASIC Tokenized Binary (0xFF)
    /// - GW-BASIC / BASICA Protected Binary (0xFE, Kocher 13/11 XOR decryption)
    /// Plain-text UTF-8 / CP437 files pass through unchanged.
    /// </summary>
    public static class BinaryBasDecoder
    {
        private readonly record struct QbLayout(
            string Label,
            ushort VersionStamp,
            int RefBase,
            int BucketsOff,
            int FreeRefOff,
            int NamesOff,
            int CodeRefOff,
            int HeaderSize,
            int ParamLen,
            bool HasCurrency,
            bool IsQb40);

        private static readonly QbLayout Qb40Layout = new("QuickBASIC 4.0 Fast Load Binary", 0x0013, 0x0E, 0x0E, 0x0E, 0x0E, 0x0C, 0x0E, 6, false, true);
        private static readonly QbLayout Qb45Layout = new("QuickBASIC 4.5 Fast Load Binary", 0x0100, 0x1C, 0x1C, 0x6E, 0x72, 0x1A, 0x1C, 6, false, false);
        private static readonly QbLayout Qb70Layout = new("BASIC 7.0 PDS Fast Load Binary", 0x0101, 0x1D, 0x1D, 0x6F, 0x73, 0x1B, 0x1D, 6, true, false);
        private static readonly QbLayout Qb71Layout = new("BASIC 7.1 PDS Fast Load Binary", 0x0102, 0x1D, 0x1D, 0x6F, 0x73, 0x1B, 0x1D, 8, true, false);

        private static readonly byte[] GwKey1 = { 0xA9, 0x84, 0x8D, 0xCD, 0x75, 0x83, 0x43, 0x63, 0x24, 0x83, 0x19, 0xF7, 0x9A };
        private static readonly byte[] GwKey2 = { 0x1E, 0x1D, 0xC4, 0x77, 0x26, 0x97, 0xE0, 0x74, 0x59, 0x88, 0x7C };

        public static string DetectBinaryFormatLabel(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length < 4) return null;

            byte first = rawBytes[0];
            if (first == 0xFC)
            {
                if (TryMatchQbLayout(rawBytes, out var layout))
                    return layout.Label;
                return null;
            }

            if (first == 0xFF && LooksLikeGwBasicTokenized(rawBytes))
                return "GW-BASIC / BASICA Tokenized Binary";

            if (first == 0xFE && TryUnprotectGwBasic(rawBytes, out var unprotected) && LooksLikeGwBasicTokenized(unprotected))
                return "GW-BASIC / BASICA Protected Binary";

            return null;
        }

        public static BasDecodeResult DecodeBas(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0)
            {
                return new BasDecodeResult { Text = string.Empty, WasDecodedFromBinary = false };
            }

            if (TryDecodeBinary(rawBytes, out var binaryResult))
                return binaryResult;

            return new BasDecodeResult
            {
                Text = Cp437.DecodePlainTextBasBytes(rawBytes),
                WasDecodedFromBinary = false,
                FormatLabel = string.Empty
            };
        }

        public static bool TryDecodeBinary(byte[] rawBytes, out BasDecodeResult result)
        {
            result = null;
            if (rawBytes == null || rawBytes.Length < 4) return false;

            byte first = rawBytes[0];
            if (first == 0xFC && TryMatchQbLayout(rawBytes, out var layout))
            {
                result = QuickBasicBinaryDecoder.Decode(rawBytes, layout);
                return true;
            }

            if (first == 0xFF && LooksLikeGwBasicTokenized(rawBytes))
            {
                result = GwBasicBinaryDecoder.Decode(rawBytes, "GW-BASIC / BASICA Tokenized Binary");
                return true;
            }

            if (first == 0xFE && TryUnprotectGwBasic(rawBytes, out var unprotected) && LooksLikeGwBasicTokenized(unprotected))
            {
                result = GwBasicBinaryDecoder.Decode(unprotected, "GW-BASIC / BASICA Protected Binary");
                return true;
            }

            return false;
        }

        private static bool TryMatchQbLayout(byte[] data, out QbLayout layout)
        {
            layout = default;
            if (data.Length < 14 || data[0] != 0xFC) return false;

            ushort stamp = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(1, 2));
            QbLayout candidate = stamp switch
            {
                0x0013 => Qb40Layout,
                0x0100 => Qb45Layout,
                0x0101 => Qb70Layout,
                0x0102 => Qb71Layout,
                _ => default
            };
            if (candidate.VersionStamp == 0) return false;
            if (data.Length < candidate.NamesOff + 2) return false;

            int codeRef = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(candidate.CodeRefOff, 2));
            int codeOff = candidate.RefBase + codeRef;
            if (codeOff < candidate.NamesOff || codeOff + 2 > data.Length) return false;

            if (!candidate.IsQb40)
            {
                int freeRef = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(candidate.FreeRefOff, 2));
                int namesEnd = candidate.RefBase + freeRef;
                if (namesEnd < candidate.NamesOff || namesEnd > data.Length) return false;
            }

            layout = candidate;
            return true;
        }

        private static bool TryUnprotectGwBasic(byte[] data, out byte[] unprotected)
        {
            unprotected = null;
            if (data.Length < 6 || data[0] != 0xFE) return false;

            // Kocher's algorithm for GW-BASIC SAVE ,P files.
            // Drop trailing 0x1A EOF byte if present.
            int bodyEnd = data.Length;
            if (bodyEnd > 1 && data[bodyEnd - 1] == 0x1A)
                bodyEnd--;

            var outBytes = new byte[bodyEnd];
            outBytes[0] = 0xFF;
            int idx = 0;
            for (int i = 1; i < bodyEnd; i++)
            {
                int c = data[i];
                c -= 11 - (idx % 11);
                c ^= GwKey1[idx % 13];
                c ^= GwKey2[idx % 11];
                c += 13 - (idx % 13);
                outBytes[i] = (byte)(c & 0xFF);
                idx = (idx + 1) % 143;
            }

            unprotected = outBytes;
            return true;
        }

        private static bool LooksLikeGwBasicTokenized(byte[] data)
        {
            if (data.Length < 6 || data[0] != 0xFF) return false;

            int pos = 1;
            int lineCount = 0;
            bool sawEof = false;

            while (pos + 1 < data.Length)
            {
                ushort nextAddr = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
                if (nextAddr == 0)
                {
                    sawEof = true;
                    break;
                }
                if (pos + 4 >= data.Length) return false;
                pos += 4; // skip nextAddr + lineNum

                bool inQuotes = false;
                bool inRem = false;
                bool foundTerminator = false;
                while (pos < data.Length)
                {
                    byte b = data[pos];
                    if (b == 0x00)
                    {
                        foundTerminator = true;
                        pos++;
                        break;
                    }
                    if (!inRem && b == 0x22)
                    {
                        inQuotes = !inQuotes;
                        pos++;
                        continue;
                    }
                    if (!inQuotes && !inRem)
                    {
                        if (b == 0x3A && pos + 2 < data.Length && data[pos + 1] == 0x8F && data[pos + 2] == 0xD9)
                        {
                            inRem = true;
                            pos += 3;
                            continue;
                        }
                        if (b == 0x8F)
                        {
                            inRem = true;
                            pos++;
                            continue;
                        }
                        if (b == 0x0B || b == 0x0C || b == 0x0E || b == 0x1C)
                        {
                            if (pos + 2 >= data.Length) return false;
                            pos += 3;
                            continue;
                        }
                        if (b == 0x0F)
                        {
                            if (pos + 1 >= data.Length) return false;
                            pos += 2;
                            continue;
                        }
                        if (b == 0x1D)
                        {
                            if (pos + 4 >= data.Length) return false;
                            pos += 5;
                            continue;
                        }
                        if (b == 0x1F)
                        {
                            if (pos + 8 >= data.Length) return false;
                            pos += 9;
                            continue;
                        }
                        if (b == 0x0D || b == 0x10 || b == 0x1E || (b < 0x09) || (b >= 0x0A && b < 0x0B))
                        {
                            return false;
                        }
                        if (b >= 0xFD)
                        {
                            if (pos + 1 >= data.Length) return false;
                            ushort ext = (ushort)((b << 8) | data[pos + 1]);
                            if (!GwBasicBinaryDecoder.TwoByteTokens.ContainsKey(ext)) return false;
                            pos += 2;
                            continue;
                        }
                        if (b >= 0x81 && !GwBasicBinaryDecoder.OneByteTokens.ContainsKey(b))
                        {
                            return false;
                        }
                    }
                    pos++;
                }

                if (!foundTerminator) return false;
                lineCount++;
                if (lineCount > 20000) return false;
            }

            if (lineCount == 0 || !sawEof) return false;
            // Allow only EOF padding (0x00 / 0x1A) after terminator
            int tailPos = pos + 2;
            if (data.Length - tailPos > 4)
            {
                for (int i = tailPos; i < data.Length; i++)
                {
                    if (data[i] != 0x00 && data[i] != 0x1A) return false;
                }
            }
            return true;
        }

        private static string DecodeCp437Bytes(ReadOnlySpan<byte> bytes)
        {
            var sb = new StringBuilder(bytes.Length);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(Cp437.ByteToUnicode(bytes[i]));
            }
            return sb.ToString();
        }

        private static string FormatFloatNumber(double value, bool isSingle)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return "0";

            int limit = isSingle ? 9 : 17;
            string best = null;

            for (int digits = 1; digits <= limit; digits++)
            {
                string fmt = $"G{digits}";
                string candidate = value.ToString(fmt, CultureInfo.InvariantCulture);
                if (!double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out double back))
                    continue;
                bool same = isSingle ? (float)back == (float)value : back == value;
                if (!same) continue;

                int eIdx = candidate.IndexOfAny(new[] { 'e', 'E' });
                if (eIdx >= 0 && int.TryParse(candidate.AsSpan(eIdx + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int exp))
                {
                    if (exp > -5 && exp < 16)
                    {
                        int frac = Math.Max(0, digits - 1 - exp);
                        string fixedStr = value.ToString($"F{frac}", CultureInfo.InvariantCulture);
                        if (double.TryParse(fixedStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double fback) &&
                            (isSingle ? (float)fback == (float)value : fback == value))
                        {
                            best = fixedStr;
                            break;
                        }
                    }
                }
                best = candidate;
                break;
            }

            string text = (best ?? value.ToString(isSingle ? "G7" : "G15", CultureInfo.InvariantCulture)).ToUpperInvariant();
            if (text.Contains('E'))
            {
                text = text.Replace("E+0", "E+").Replace("E-0", "E-");
                if (!isSingle) text = text.Replace('E', 'D');
                return text;
            }

            if (text.Contains('.'))
                text = text.TrimEnd('0').TrimEnd('.');
            if (text.StartsWith("0.", StringComparison.Ordinal))
                text = text.Substring(1);
            else if (text.StartsWith("-0.", StringComparison.Ordinal))
                text = "-" + text.Substring(2);
            if (string.IsNullOrEmpty(text) || text == "-")
                text = "0";

            if (isSingle)
            {
                if (!text.Contains('.') && !text.Contains('E'))
                    text += "!";
            }
            else
            {
                if (!text.Contains('D'))
                    text += "#";
            }
            return text;
        }

        // =====================================================================
        // GW-BASIC / BASICA / MSX-BASIC Tokenized Binary Decoder (0xFF / 0xFE)
        // =====================================================================
        private static class GwBasicBinaryDecoder
        {
            public static readonly Dictionary<byte, string> OneByteTokens = new()
            {
                [0x81] = "END", [0x82] = "FOR", [0x83] = "NEXT", [0x84] = "DATA",
                [0x85] = "INPUT", [0x86] = "DIM", [0x87] = "READ", [0x88] = "LET",
                [0x89] = "GOTO", [0x8A] = "RUN", [0x8B] = "IF", [0x8C] = "RESTORE",
                [0x8D] = "GOSUB", [0x8E] = "RETURN", [0x8F] = "REM", [0x90] = "STOP",
                [0x91] = "PRINT", [0x92] = "CLEAR", [0x93] = "LIST", [0x94] = "NEW",
                [0x95] = "ON", [0x96] = "WAIT", [0x97] = "DEF", [0x98] = "POKE",
                [0x99] = "CONT", [0x9C] = "OUT", [0x9D] = "LPRINT", [0x9E] = "LLIST",
                [0xA0] = "WIDTH", [0xA1] = "ELSE", [0xA2] = "TRON", [0xA3] = "TROFF",
                [0xA4] = "SWAP", [0xA5] = "ERASE", [0xA6] = "EDIT", [0xA7] = "ERROR",
                [0xA8] = "RESUME", [0xA9] = "DELETE", [0xAA] = "AUTO", [0xAB] = "RENUM",
                [0xAC] = "DEFSTR", [0xAD] = "DEFINT", [0xAE] = "DEFSNG", [0xAF] = "DEFDBL",
                [0xB0] = "LINE", [0xB1] = "WHILE", [0xB2] = "WEND", [0xB3] = "CALL",
                [0xB7] = "WRITE", [0xB8] = "OPTION", [0xB9] = "RANDOMIZE", [0xBA] = "OPEN",
                [0xBB] = "CLOSE", [0xBC] = "LOAD", [0xBD] = "MERGE", [0xBE] = "SAVE",
                [0xBF] = "COLOR", [0xC0] = "CLS", [0xC1] = "MOTOR", [0xC2] = "BSAVE",
                [0xC3] = "BLOAD", [0xC4] = "SOUND", [0xC5] = "BEEP", [0xC6] = "PSET",
                [0xC7] = "PRESET", [0xC8] = "SCREEN", [0xC9] = "KEY", [0xCA] = "LOCATE",
                [0xCC] = "TO", [0xCD] = "THEN", [0xCE] = "TAB(", [0xCF] = "STEP",
                [0xD0] = "USR", [0xD1] = "FN", [0xD2] = "SPC(", [0xD3] = "NOT",
                [0xD4] = "ERL", [0xD5] = "ERR", [0xD6] = "STRING$", [0xD7] = "USING",
                [0xD8] = "INSTR", [0xD9] = "'", [0xDA] = "VARPTR", [0xDB] = "CSRLIN",
                [0xDC] = "POINT", [0xDD] = "OFF", [0xDE] = "INKEY$",
                [0xE6] = ">", [0xE7] = "=", [0xE8] = "<", [0xE9] = "+",
                [0xEA] = "-", [0xEB] = "*", [0xEC] = "/", [0xED] = "^",
                [0xEE] = "AND", [0xEF] = "OR", [0xF0] = "XOR", [0xF1] = "EQV",
                [0xF2] = "IMP", [0xF3] = "MOD", [0xF4] = "\\"
            };

            public static readonly Dictionary<ushort, string> TwoByteTokens = new()
            {
                [0xFD81] = "CVI", [0xFD82] = "CVS", [0xFD83] = "CVD", [0xFD84] = "MKI$",
                [0xFD85] = "MKS$", [0xFD86] = "MKD$", [0xFD8B] = "EXTERR",
                [0xFE81] = "FILES", [0xFE82] = "FIELD", [0xFE83] = "SYSTEM", [0xFE84] = "NAME",
                [0xFE85] = "LSET", [0xFE86] = "RSET", [0xFE87] = "KILL", [0xFE88] = "PUT",
                [0xFE89] = "GET", [0xFE8A] = "RESET", [0xFE8B] = "COMMON", [0xFE8C] = "CHAIN",
                [0xFE8D] = "DATE$", [0xFE8E] = "TIME$", [0xFE8F] = "PAINT", [0xFE90] = "COM",
                [0xFE91] = "CIRCLE", [0xFE92] = "DRAW", [0xFE93] = "PLAY", [0xFE94] = "TIMER",
                [0xFE95] = "ERDEV", [0xFE96] = "IOCTL", [0xFE97] = "CHDIR", [0xFE98] = "MKDIR",
                [0xFE99] = "RMDIR", [0xFE9A] = "SHELL", [0xFE9B] = "ENVIRON", [0xFE9C] = "VIEW",
                [0xFE9D] = "WINDOW", [0xFE9E] = "PMAP", [0xFE9F] = "PALETTE", [0xFEA0] = "LCOPY",
                [0xFEA1] = "CALLS", [0xFEA4] = "NOISE", [0xFEA5] = "PCOPY", [0xFEA6] = "TERM",
                [0xFEA7] = "LOCK", [0xFEA8] = "UNLOCK",
                [0xFF81] = "LEFT$", [0xFF82] = "RIGHT$", [0xFF83] = "MID$", [0xFF84] = "SGN",
                [0xFF85] = "INT", [0xFF86] = "ABS", [0xFF87] = "SQR", [0xFF88] = "RND",
                [0xFF89] = "SIN", [0xFF8A] = "LOG", [0xFF8B] = "EXP", [0xFF8C] = "COS",
                [0xFF8D] = "TAN", [0xFF8E] = "ATN", [0xFF8F] = "FRE", [0xFF90] = "INP",
                [0xFF91] = "POS", [0xFF92] = "LEN", [0xFF93] = "STR$", [0xFF94] = "VAL",
                [0xFF95] = "ASC", [0xFF96] = "CHR$", [0xFF97] = "PEEK", [0xFF98] = "SPACE$",
                [0xFF99] = "OCT$", [0xFF9A] = "HEX$", [0xFF9B] = "LPOS", [0xFF9C] = "CINT",
                [0xFF9D] = "CSNG", [0xFF9E] = "CDBL", [0xFF9F] = "FIX", [0xFFA0] = "PEN",
                [0xFFA1] = "STICK", [0xFFA2] = "STRIG", [0xFFA3] = "EOF", [0xFFA4] = "LOC",
                [0xFFA5] = "LOF"
            };

            public static BasDecodeResult Decode(byte[] data, string formatLabel)
            {
                var result = new BasDecodeResult
                {
                    WasDecodedFromBinary = true,
                    FormatLabel = formatLabel
                };

                var lines = new List<string>();
                int pos = 1;

                while (pos + 1 < data.Length)
                {
                    ushort nextAddr = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
                    if (nextAddr == 0) break;
                    pos += 2;
                    if (pos + 2 > data.Length)
                    {
                        result.Warnings.Add($"Unexpected EOF reading line header at offset 0x{pos:X}.");
                        break;
                    }

                    ushort lineNum = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
                    pos += 2;

                    var sb = new StringBuilder();
                    sb.Append(lineNum).Append(' ');
                    bool inQuotes = false;
                    bool inRem = false;

                    while (pos < data.Length && data[pos] != 0x00)
                    {
                        byte code = data[pos];

                        if (!inRem && code == 0x22)
                        {
                            inQuotes = !inQuotes;
                            sb.Append('"');
                            pos++;
                        }
                        else if (!inQuotes && !inRem && code == 0x3A && pos + 2 < data.Length &&
                                 data[pos + 1] == 0x8F && data[pos + 2] == 0xD9)
                        {
                            inRem = true;
                            sb.Append('\'');
                            pos += 3;
                        }
                        else if (!inQuotes && !inRem && code == 0x3A && pos + 1 < data.Length &&
                                 data[pos + 1] == 0xA1)
                        {
                            // GW-BASIC encodes ELSE as ":ELSE" (0x3A 0xA1)
                            sb.Append("ELSE");
                            pos += 2;
                        }
                        else if (!inQuotes && !inRem && code == 0xB1 && pos + 1 < data.Length &&
                                 data[pos + 1] == 0xE9)
                        {
                            // GW-BASIC encodes WHILE as "WHILE+" (0xB1 0xE9)
                            sb.Append("WHILE");
                            pos += 2;
                        }
                        else if (inQuotes || inRem || (code >= 0x20 && code <= 0x7E) || code == 0x09)
                        {
                            sb.Append(Cp437.ByteToUnicode(code));
                            pos++;
                        }
                        else if (code == 0x8F)
                        {
                            inRem = true;
                            sb.Append("REM");
                            pos++;
                        }
                        else if (code == 0x0B && pos + 2 < data.Length)
                        {
                            ushort val = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 1, 2));
                            sb.Append("&O").Append(Convert.ToString(val, 8));
                            pos += 3;
                        }
                        else if (code == 0x0C && pos + 2 < data.Length)
                        {
                            ushort val = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 1, 2));
                            sb.Append("&H").Append(val.ToString("X"));
                            pos += 3;
                        }
                        else if (code == 0x0E && pos + 2 < data.Length)
                        {
                            ushort val = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 1, 2));
                            sb.Append(val);
                            pos += 3;
                        }
                        else if (code == 0x0F && pos + 1 < data.Length)
                        {
                            sb.Append(data[pos + 1]);
                            pos += 2;
                        }
                        else if (code >= 0x11 && code <= 0x1B)
                        {
                            sb.Append(code - 0x11);
                            pos++;
                        }
                        else if (code == 0x1C && pos + 2 < data.Length)
                        {
                            short val = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(pos + 1, 2));
                            sb.Append(val);
                            pos += 3;
                        }
                        else if (code == 0x1D && pos + 4 < data.Length)
                        {
                            sb.Append(DecodeMbfSingle(data.AsSpan(pos + 1, 4)));
                            pos += 5;
                        }
                        else if (code == 0x1F && pos + 8 < data.Length)
                        {
                            sb.Append(DecodeMbfDouble(data.AsSpan(pos + 1, 8)));
                            pos += 9;
                        }
                        else if (OneByteTokens.TryGetValue(code, out var tok1))
                        {
                            sb.Append(tok1);
                            pos++;
                        }
                        else if (code >= 0xFD && pos + 1 < data.Length &&
                                 TwoByteTokens.TryGetValue((ushort)((code << 8) | data[pos + 1]), out var tok2))
                        {
                            sb.Append(tok2);
                            pos += 2;
                        }
                        else
                        {
                            result.Warnings.Add($"Unknown GW-BASIC token 0x{code:X2} on line {lineNum}.");
                            pos++;
                        }
                    }

                    if (pos < data.Length && data[pos] == 0x00)
                        pos++;
                    lines.Add(sb.ToString());
                }

                result.Text = string.Join("\r\n", lines);
                return result;
            }

            private static string DecodeMbfSingle(ReadOnlySpan<byte> b)
            {
                if (b[3] == 0) return "0";
                int exp = b[3] - 152;
                ulong mantissa = ((ulong)(b[2] | 0x80) << 16) | ((ulong)b[1] << 8) | b[0];
                double val = Math.ScaleB(mantissa, exp);
                if ((b[2] & 0x80) != 0) val = -val;
                return FormatFloatNumber(val, isSingle: true);
            }

            private static string DecodeMbfDouble(ReadOnlySpan<byte> b)
            {
                if (b[7] == 0) return "0";
                int exp = b[7] - 184;
                ulong mantissa = ((ulong)(b[6] | 0x80) << 48)
                               | ((ulong)b[5] << 40)
                               | ((ulong)b[4] << 32)
                               | ((ulong)b[3] << 24)
                               | ((ulong)b[2] << 16)
                               | ((ulong)b[1] << 8)
                               | b[0];
                double val = Math.ScaleB(mantissa, exp);
                if ((b[6] & 0x80) != 0) val = -val;
                return FormatFloatNumber(val, isSingle: false);
            }
        }

        // =====================================================================
        // QuickBASIC 4.0 / 4.5 / BASIC 7.0 & 7.1 PDS Fast Load Decoder (0xFC)
        // Ported from the verified format specifications in qb45detok (Apache 2.0)
        // and msbasic-savefile-re (QB 4.0 opcode mapping).
        // =====================================================================
        private static class QuickBasicBinaryDecoder
        {
            private const int TrailerLen = 16;
            private const int ProcPreambleLen = 5;
            private const int FlagsOff = 0x13;
            private const ushort LineHasIndent = 0x0001;
            private const ushort LineHasLabel = 0x0004;
            private const ushort LineHeaderMask = 0x03FF;

            private sealed class NameEntry
            {
                public int Ref { get; init; }
                public byte Flags { get; init; }
                public byte[] Raw { get; init; }
                public bool IsNumericLabel => Flags == 0x02 || Flags == 0x06;
                public bool IsLabel => Flags == 0x04 || IsNumericLabel;
                public bool IsText => Flags == 0x00 || Flags == 0x08 || Flags == 0x04 || Flags == 0x40;

                public string AsName()
                {
                    if (IsNumericLabel && Raw.Length >= 2)
                        return BinaryPrimitives.ReadUInt16LittleEndian(Raw).ToString(CultureInfo.InvariantCulture);
                    if (IsText)
                        return DecodeCp437Bytes(Raw);
                    return $"<{Ref:X4}>";
                }

                public string AsLabel()
                {
                    if (IsNumericLabel && Raw.Length >= 2)
                        return BinaryPrimitives.ReadUInt16LittleEndian(Raw).ToString(CultureInfo.InvariantCulture);
                    if (Flags == 0x04)
                        return DecodeCp437Bytes(Raw);
                    return $"<{Ref:X4}>";
                }
            }

            private sealed class Section
            {
                public string Name { get; init; }
                public bool IsModule => Name == null;
                public byte[] Body { get; init; }
                public byte KindByte { get; init; }
                public byte ProcKind { get; init; }
                public bool IsStatic => (KindByte & 0x80) != 0;
            }

            private sealed class DecodedInstr
            {
                public ushort RawCode { get; init; }
                public ushort Code { get; init; }
                public int Param { get; init; }
                public OpDef Op { get; init; }
                public List<ushort> Operands { get; } = new List<ushort>();
                public byte[] Payload { get; set; }
            }

            private sealed class DecodedLine
            {
                public ushort Header { get; init; }
                public int Offset { get; init; }
                public ushort? LabelRef { get; set; }
                public ushort? WideIndent { get; set; }
                public bool Included { get; set; }
                public List<DecodedInstr> Instrs { get; } = new List<DecodedInstr>();

                public int Indent => WideIndent.HasValue
                    ? ((WideIndent.Value & LineHeaderMask) == 0 ? WideIndent.Value >> 10 : WideIndent.Value)
                    : (Header >> 10);
            }

            private enum OpForm { Stmt, Func, Infix, Prefix, Paren, Literal, Var }

            private sealed record OpDef(string Mnemonic, string[] Operands, string Text, OpForm Form);

            private static readonly Dictionary<ushort, OpDef> BaseOps = BuildBaseOps();
            private static readonly Dictionary<ushort, OpDef> PdsOps = BuildPdsOps();
            private static readonly Dictionary<int, int> IncludedHeaders = new()
            {
                [0x0002] = 1, [0x0003] = 2, [0x0034] = 2, [0x0035] = 3
            };

            private static readonly Dictionary<int, string> Qb45Types = new() { [1] = "INTEGER", [2] = "LONG", [3] = "SINGLE", [4] = "DOUBLE", [5] = "STRING" };
            private static readonly Dictionary<int, string> PdsTypes = new() { [1] = "INTEGER", [2] = "LONG", [3] = "SINGLE", [4] = "DOUBLE", [5] = "CURRENCY", [6] = "STRING" };
            private static readonly Dictionary<int, string> Qb45Suffix = new() { [1] = "%", [2] = "&", [3] = "!", [4] = "#", [5] = "$" };
            private static readonly Dictionary<int, string> PdsSuffix = new() { [1] = "%", [2] = "&", [3] = "!", [4] = "#", [5] = "@", [6] = "$" };
            private static readonly Dictionary<int, string> Qb45DefType = new() { [1] = "DEFINT", [2] = "DEFLNG", [3] = "DEFSNG", [4] = "DEFDBL", [5] = "DEFSTR" };
            private static readonly Dictionary<int, string> PdsDefType = new() { [1] = "DEFINT", [2] = "DEFLNG", [3] = "DEFSNG", [4] = "DEFDBL", [5] = "DEFCUR", [6] = "DEFSTR" };
            private static readonly Dictionary<int, string> Qb45HighByte = new() { [0x00] = "", [0x04] = "%", [0x08] = "&", [0x0C] = "!", [0x10] = "#", [0x14] = "$" };
            private static readonly Dictionary<int, string> PdsHighByte = new() { [0x00] = "", [0x04] = "%", [0x08] = "&", [0x0C] = "!", [0x10] = "#", [0x14] = "@", [0x18] = "$" };

            private static readonly string[] PutActions = { "OR", "AND", "PRESET", "PSET", "XOR" };
            private static readonly string[] LineShapes = { "", "B", "BF" };
            private static readonly string[] KeyModes = { "OFF", "ON", "LIST" };
            private static readonly Dictionary<int, string> ConvertNames = new() { [1] = "CINT", [2] = "CLNG", [3] = "CSNG", [4] = "CDBL", [5] = "CCUR" };
            private static readonly Dictionary<int, string> IsamMoves = new() { [0] = "MOVEFIRST", [4] = "MOVELAST", [8] = "MOVENEXT", [12] = "MOVEPREVIOUS" };
            private static readonly Dictionary<int, string> IsamSeeks = new() { [0] = "SEEKEQ", [4] = "SEEKGE", [8] = "SEEKGT" };

            private static readonly HashSet<string> DeclHeads = new(StringComparer.Ordinal)
            {
                "DIM", "REDIM", "SHARED", "SHARED_TYPED", "STATIC", "COMMON", "TYPE_MEMBER"
            };

            public static BasDecodeResult Decode(byte[] data, QbLayout layout)
            {
                var result = new BasDecodeResult
                {
                    WasDecodedFromBinary = true,
                    FormatLabel = layout.Label
                };

                var names = new Dictionary<int, NameEntry>();
                if (!layout.IsQb40)
                {
                    int freeRef = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(layout.FreeRefOff, 2));
                    int namesEnd = Math.Min(data.Length, layout.RefBase + freeRef);
                    int off = layout.NamesOff;
                    while (off + 4 <= namesEnd)
                    {
                        byte flags = data[off + 2];
                        byte len = data[off + 3];
                        if (off + 4 + len > namesEnd) break;
                        int refId = off - layout.RefBase;
                        var raw = new byte[len];
                        Array.Copy(data, off + 4, raw, 0, len);
                        names[refId] = new NameEntry { Ref = refId, Flags = flags, Raw = raw };
                        off += 4 + len;
                    }
                }

                NameEntry ResolveSymbol(int refId)
                {
                    if (names.TryGetValue(refId, out var found))
                        return found;
                    // On-demand read (needed for QB 4.0 and safe fallback)
                    int absOff = layout.RefBase + refId;
                    if (absOff >= layout.NamesOff && absOff + 4 <= data.Length)
                    {
                        byte flags = data[absOff + 2];
                        byte len = data[absOff + 3];
                        if (absOff + 4 + len <= data.Length)
                        {
                            var raw = new byte[len];
                            Array.Copy(data, absOff + 4, raw, 0, len);
                            var entry = new NameEntry { Ref = refId, Flags = flags, Raw = raw };
                            names[refId] = entry;
                            return entry;
                        }
                    }
                    return null;
                }

                var sections = new List<Section>();
                int cursor = layout.RefBase + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(layout.CodeRefOff, 2));
                if (cursor < layout.NamesOff || cursor + 2 > data.Length)
                {
                    result.Warnings.Add($"Invalid code section offset 0x{cursor:X}.");
                    return result;
                }

                while (cursor + 2 <= data.Length)
                {
                    Section sec;
                    if (sections.Count == 0)
                    {
                        int declared = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(cursor, 2));
                        int bodyStart = cursor + 2;
                        if (bodyStart + declared > data.Length)
                        {
                            result.Warnings.Add($"Module section truncated at offset 0x{cursor:X}.");
                            break;
                        }
                        var body = new byte[declared];
                        Array.Copy(data, bodyStart, body, 0, declared);
                        sec = new Section { Name = null, Body = body };
                        cursor = bodyStart + declared + TrailerLen;
                    }
                    else
                    {
                        if (cursor + 3 > data.Length) break;
                        int nameLen = data[cursor + 1];
                        int nameEnd = cursor + 3 + nameLen;
                        if (nameEnd + ProcPreambleLen > data.Length) break;
                        string procName = DecodeCp437Bytes(data.AsSpan(cursor + 3, nameLen));
                        byte procKind = data[nameEnd];
                        byte kindByte = data[nameEnd + 2];
                        int declared = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(nameEnd + 3, 2));
                        int bodyStart = nameEnd + ProcPreambleLen;
                        if (bodyStart + declared > data.Length)
                        {
                            result.Warnings.Add($"Procedure '{procName}' section truncated at offset 0x{cursor:X}.");
                            break;
                        }
                        var body = new byte[declared];
                        Array.Copy(data, bodyStart, body, 0, declared);
                        sec = new Section { Name = procName, Body = body, ProcKind = procKind, KindByte = kindByte };
                        cursor = bodyStart + declared + TrailerLen;
                    }
                    sections.Add(sec);
                }

                bool usesTabs = !layout.IsQb40 && data.Length > FlagsOff && (data[FlagsOff] & 0x80) != 0;
                var typeNames = layout.HasCurrency ? PdsTypes : Qb45Types;
                var suffixMap = layout.HasCurrency ? PdsSuffix : Qb45Suffix;
                var defTypeMap = layout.HasCurrency ? PdsDefType : Qb45DefType;
                var highByteMap = layout.HasCurrency ? PdsHighByte : Qb45HighByte;

                var allOutputLines = new List<string>();
                int[] prevDefType = null;
                bool hasProcs = sections.Count > 1;

                for (int sIdx = 0; sIdx < sections.Count; sIdx++)
                {
                    var sec = sections[sIdx];
                    var decodedLines = DecodeSection(sec.Body, layout, highByteMap, result.Warnings, sec.Name ?? "<module>");
                    int[] currDefType = ExtractDefTypeState(decodedLines, sec.IsModule);
                    bool isFunc = sec.ProcKind == 2 || decodedLines.Any(l => l.Instrs.Any(ins => ins.Op?.Mnemonic == "FUNCTION"));

                    if (!sec.IsModule && prevDefType != null && currDefType != null)
                    {
                        var deltas = ComputeDefTypeDelta(prevDefType, currDefType, defTypeMap);
                        if (deltas.Count > 0)
                        {
                            allOutputLines.AddRange(deltas);
                            allOutputLines.Add(string.Empty);
                        }
                    }

                    // Skip the hidden copied DEFTYPE line at the start of a procedure section.
                    int startIdx = (!sec.IsModule && decodedLines.Count > 0 && decodedLines[0].Instrs.Count > 0 &&
                                    decodedLines[0].Instrs[0].Op?.Mnemonic == "DEFTYPE") ? 1 : 0;

                    var secLines = new List<string>();
                    for (int li = startIdx; li < decodedLines.Count; li++)
                    {
                        var dl = decodedLines[li];
                        if (dl.Included) continue; // Match QuickBASIC Save As Text (keeps $INCLUDE metacommand)
                        secLines.Add(RenderLine(dl, sec, isFunc, usesTabs, layout, typeNames, suffixMap, defTypeMap, ResolveSymbol, result.Warnings));
                    }

                    if (sec.IsModule && hasProcs && decodedLines.Any(l => l.Instrs.Any(ins => ins.Op?.Mnemonic == "REM_META")))
                    {
                        while (secLines.Count > 0 && string.IsNullOrWhiteSpace(secLines[^1]))
                            secLines.RemoveAt(secLines.Count - 1);
                        secLines.Add(string.Empty);
                        secLines.Add("REM $STATIC");
                        allOutputLines.AddRange(secLines);
                    }
                    else
                    {
                        allOutputLines.AddRange(secLines);
                        if (sIdx + 1 < sections.Count && allOutputLines.Count > 0 && !string.IsNullOrWhiteSpace(allOutputLines[^1]))
                            allOutputLines.Add(string.Empty);
                    }

                    if (currDefType != null) prevDefType = currDefType;
                }

                // Trim excessive trailing blank lines while preserving clean output
                while (allOutputLines.Count > 0 && string.IsNullOrWhiteSpace(allOutputLines[^1]))
                    allOutputLines.RemoveAt(allOutputLines.Count - 1);

                result.Text = string.Join("\r\n", allOutputLines);
                return result;
            }

            private static List<DecodedLine> DecodeSection(
                byte[] body,
                QbLayout layout,
                Dictionary<int, string> highByteMap,
                List<string> warnings,
                string sectionLabel)
            {
                int wordCount = body.Length / 2;
                var words = new ushort[wordCount];
                for (int k = 0; k < wordCount; k++)
                    words[k] = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(k * 2, 2));

                var rawLines = new List<DecodedLine>();
                int i = 0;

                while (i < wordCount)
                {
                    ushort hdr = words[i];
                    if (hdr == 0x0009 && i + 1 < wordCount && words[i + 1] == 0x0008)
                        break;

                    var line = new DecodedLine { Header = hdr, Offset = i * 2 };
                    i++;

                    if (layout.IsQb40)
                    {
                        int op40 = hdr & 0x01FF;
                        int param40 = hdr >> 9;
                        if (op40 == 0x0004 || op40 == 0x0005)
                        {
                            if (i + 1 < wordCount)
                            {
                                line.LabelRef = words[i + 1];
                                i += 2;
                            }
                            if (op40 == 0x0005 && i < wordCount)
                            {
                                line.WideIndent = words[i];
                                i++;
                            }
                        }
                        else if (op40 == 0x0002 || op40 == 0x0003 || op40 == 0x0034 || op40 == 0x0035)
                        {
                            line.Included = true;
                            int skip = IncludedHeaders.TryGetValue(op40, out int s) ? s : 1;
                            i = Math.Min(wordCount, i + skip);
                        }
                        else
                        {
                            line = new DecodedLine { Header = (ushort)(param40 << 10), Offset = line.Offset };
                        }
                    }
                    else if (IncludedHeaders.TryGetValue(hdr, out int incWords))
                    {
                        if (i + incWords > wordCount) { rawLines.Add(line); break; }
                        line.Included = true;
                        if (hdr == 0x0034 || hdr == 0x0035)
                        {
                            line.LabelRef = words[i + 1];
                            i += 2;
                            if (hdr == 0x0035) { line.WideIndent = words[i]; i++; }
                        }
                        else
                        {
                            i += 1;
                            if (hdr == 0x0003) { line.WideIndent = words[i]; i++; }
                        }
                    }
                    else
                    {
                        if ((hdr & LineHasLabel) != 0)
                        {
                            if (i + 1 >= wordCount) { rawLines.Add(line); break; }
                            line.LabelRef = words[i + 1];
                            i += 2;
                        }
                        if ((hdr & LineHasIndent) != 0)
                        {
                            if (i >= wordCount) { rawLines.Add(line); break; }
                            line.WideIndent = words[i];
                            i++;
                        }
                    }

                    while (i < wordCount)
                    {
                        ushort rawCode = words[i];
                        if (rawCode == 0x0009 && i + 1 < wordCount && words[i + 1] == 0x0008)
                            break;

                        if (IsLineHeader(rawCode, layout.IsQb40))
                            break;

                        ushort code = rawCode;
                        int param = 0;
                        if (layout.IsQb40)
                        {
                            code = RemapQb40Opcode(rawCode, out param);
                        }

                        OpDef op = LookupOp(code, layout.HasCurrency, highByteMap);
                        var instr = new DecodedInstr { RawCode = rawCode, Code = code, Param = param, Op = op };
                        i++;

                        if (op == null)
                        {
                            warnings.Add($"Unknown QuickBASIC opcode 0x{rawCode:X4} in {sectionLabel} at offset 0x{line.Offset:X}.");
                            line.Instrs.Add(instr);
                            continue;
                        }

                        bool truncated = false;
                        foreach (string kind in op.Operands)
                        {
                            if (kind == "u32" || kind == "f32")
                            {
                                if (i + 2 > wordCount) { truncated = true; break; }
                                instr.Operands.Add(words[i]);
                                instr.Operands.Add(words[i + 1]);
                                i += 2;
                            }
                            else if (kind == "f64")
                            {
                                if (i + 4 > wordCount) { truncated = true; break; }
                                for (int q = 0; q < 4; q++) instr.Operands.Add(words[i + q]);
                                i += 4;
                            }
                            else if (kind == "str")
                            {
                                if (i >= wordCount) { truncated = true; break; }
                                int byteLen = words[i];
                                i++;
                                int start = i * 2;
                                int avail = Math.Max(0, Math.Min(byteLen, body.Length - start));
                                var payload = new byte[avail];
                                if (avail > 0) Array.Copy(body, start, payload, 0, avail);
                                instr.Payload = payload;
                                i += (byteLen + 1) / 2;
                            }
                            else
                            {
                                if (i >= wordCount) { truncated = true; break; }
                                instr.Operands.Add(words[i]);
                                i++;
                            }
                        }

                        line.Instrs.Add(instr);
                        if (truncated) break;
                    }

                    rawLines.Add(line);
                }

                // Fold away empty 0x0002 wrapper lines preceding labelled included lines (0x0034 / 0x0035)
                var kept = new List<DecodedLine>(rawLines.Count);
                for (int j = 0; j < rawLines.Count; j++)
                {
                    var cur = rawLines[j];
                    var next = j + 1 < rawLines.Count ? rawLines[j + 1] : null;
                    if (cur.Included && cur.Instrs.Count == 0 && !cur.LabelRef.HasValue &&
                        next != null && (next.Header == 0x0034 || next.Header == 0x0035))
                        continue;
                    kept.Add(cur);
                }
                return kept;
            }

            private static bool IsLineHeader(ushort word, bool isQb40)
            {
                if (isQb40)
                {
                    int op = word & 0x01FF;
                    return op == 0x0000 || op == 0x0004 || op == 0x0005 || op == 0x0002 || op == 0x0003 || op == 0x0034 || op == 0x0035;
                }
                if (IncludedHeaders.ContainsKey(word)) return true;
                return (word & LineHeaderMask & ~(LineHasIndent | LineHasLabel)) == 0;
            }

            private static ushort RemapQb40Opcode(ushort raw, out int param)
            {
                param = raw >> 9;
                int op = raw & 0x01FF;
                if (op <= 0x000A) return (ushort)op;
                if (op >= 0x000B && op <= 0x0010) return (ushort)(((op - 0x000B) << 10) | 0x000B);
                if (op >= 0x0011 && op <= 0x0016) return (ushort)(((op - 0x0011) << 10) | 0x000C);
                if (op >= 0x0017 && op <= 0x001C) return (ushort)(((op - 0x0017) << 10) | 0x000D);
                if (op >= 0x001D && op <= 0x0022) return (ushort)(((op - 0x001D) << 10) | 0x000E);
                if (op >= 0x0023 && op <= 0x0028) return (ushort)(((op - 0x0023) << 10) | 0x000F);
                if (op >= 0x0029 && op <= 0x002E) return (ushort)(((op - 0x0029) << 10) | 0x0010);
                if (op >= 0x002F && op <= 0x0034) return (ushort)(((op - 0x002F) << 10) | 0x0011);
                if (op >= 0x0035 && op <= 0x003A) return (ushort)(((op - 0x0035) << 10) | 0x0012);
                if (op >= 0x003B && op <= 0x0041) return (ushort)(op - 0x003B + 0x0015);
                if (op == 0x0042) return 0x017D; // DIM
                if (op >= 0x0045 && op <= 0x0130) return (ushort)(op - 0x0045 + 0x001C);
                if (op == 0x0131) return 0x1108; // CDBL
                if (op == 0x0132) return 0x0109; // CHR$
                if (op == 0x0133) return 0x0508; // CINT
                if (op == 0x0134) return 0x0908; // CLNG
                if (op == 0x0135) return 0x010A; // COMMAND$
                if (op == 0x0136) return 0x010B; // COS
                if (op == 0x0137) return 0x0D08; // CSNG
                if (op >= 0x0138 && op <= 0x018F) return (ushort)(op - 0x0138 + 0x010C);
                if (op >= 0x0190 && op <= 0x019A) return (ushort)(((op - 0x0190) << 10) | 0x0164);
                if (op >= 0x019B && op <= 0x01AF) return (ushort)(op - 0x019B + 0x0165);
                return raw;
            }

            private static OpDef LookupOp(ushort code, bool isPds, Dictionary<int, string> highByteMap)
            {
                if (isPds && PdsOps.TryGetValue(code, out var pdsOp))
                    return pdsOp;
                if (BaseOps.TryGetValue(code, out var baseOp))
                    return baseOp;

                int high = code >> 8;
                int low = code & 0xFF;

                if (highByteMap.TryGetValue(high, out var suffix))
                {
                    return low switch
                    {
                        0x0B => new OpDef($"LOAD{suffix}", new[] { "ref" }, null, OpForm.Var),
                        0x0C => new OpDef($"STORE{suffix}", new[] { "ref" }, null, OpForm.Var),
                        0x0D => new OpDef($"DECL{suffix}", new[] { "ref" }, null, OpForm.Var),
                        0x0E => new OpDef($"ARRAY{suffix}", new[] { "u16", "ref" }, null, OpForm.Var),
                        0x0F => new OpDef($"ARRSET{suffix}", new[] { "u16", "ref" }, null, OpForm.Var),
                        0x10 => new OpDef($"ARRDECL{suffix}", new[] { "u16", "ref" }, null, OpForm.Var),
                        _ => null
                    };
                }

                if (low == 0x65 && high % 4 == 1)
                    return new OpDef("PUSH_INT", new[] { "u16" }, null, OpForm.Literal);

                if (low == 0x64 && high % 4 == 1)
                {
                    int val = (high - 1) >> 2;
                    return new OpDef($"PUSH_{val}", Array.Empty<string>(), val.ToString(CultureInfo.InvariantCulture), OpForm.Literal);
                }

                if (low == 0x08 && high % 4 == 1)
                {
                    int convIdx = (high - 1) >> 2;
                    if (ConvertNames.TryGetValue(convIdx, out var convName))
                        return new OpDef(convName, Array.Empty<string>(), convName, OpForm.Func);
                }

                return null;
            }

            private static string ExpandRuns(byte[] payload)
            {
                if (payload == null || payload.Length == 0) return string.Empty;
                var sb = new StringBuilder(payload.Length);
                int i = 0;
                while (i < payload.Length)
                {
                    if (payload[i] == 0x0D && i + 2 < payload.Length)
                    {
                        char ch = Cp437.ByteToUnicode(payload[i + 2]);
                        int count = payload[i + 1];
                        sb.Append(ch, count);
                        i += 3;
                    }
                    else
                    {
                        sb.Append(Cp437.ByteToUnicode(payload[i]));
                        i++;
                    }
                }
                return sb.ToString();
            }

            private static string ExtractPayloadText(DecodedInstr ins, out int? commentColumn)
            {
                commentColumn = null;
                byte[] p = ins.Payload;
                if (p == null || p.Length == 0) return string.Empty;

                if (ins.Code == 0x00E3 || ins.Code == 0x0099)
                {
                    // Raw text ops (REM_META, META_INCLUDE)
                    int end = p.Length;
                    while (end > 0 && p[end - 1] == 0) end--;
                    return ExpandRuns(p.AsSpan(0, end).ToArray());
                }

                if (ins.Code == 0x0097 || ins.Code == 0x000A || ins.Code == 0x00A6)
                {
                    if (p.Length < 2) return null;
                    commentColumn = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(0, 2));
                    int end = p.Length;
                    while (end > 2 && p[end - 1] == 0) end--;
                    for (int k = 2; k < end; k++)
                    {
                        if (p[k] == 0) return null; // binary payload on DIM AS line
                    }
                    string txt = ExpandRuns(p.AsSpan(2, end - 2).ToArray());
                    if (ins.Code == 0x0097 && txt.EndsWith(" ", StringComparison.Ordinal))
                        txt = txt.Substring(0, txt.Length - 1);
                    return txt;
                }

                return ExpandRuns(p);
            }

            private static string FormatSingle(ushort w0, ushort w1)
            {
                Span<byte> b = stackalloc byte[4];
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(0, 2), w0);
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(2, 2), w1);
                float val = BitConverter.ToSingle(b);
                return FormatFloatNumber(val, isSingle: true);
            }

            private static string FormatDouble(ushort w0, ushort w1, ushort w2, ushort w3)
            {
                Span<byte> b = stackalloc byte[8];
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(0, 2), w0);
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(2, 2), w1);
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(4, 2), w2);
                BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(6, 2), w3);
                double val = BitConverter.ToDouble(b);
                return FormatFloatNumber(val, isSingle: false);
            }

            private static string FormatLongBase(ushort w0, ushort w1, int toBase, string prefix)
            {
                uint uval = (uint)(w0 | (w1 << 16));
                string txt = toBase == 16 ? prefix + uval.ToString("X") : prefix + Convert.ToString(uval, 8);
                return uval <= 0xFFFF ? txt + "&" : txt;
            }

            private static int[] ExtractDefTypeState(List<DecodedLine> lines, bool isModule)
            {
                var state = new int[26];
                for (int idx = 0; idx < 26; idx++) state[idx] = 3; // QuickBASIC default: DEFSNG A-Z

                foreach (var dl in lines)
                {
                    // For procedure sections, only line 0 holds the hidden section DEFTYPE state.
                    if (!isModule)
                    {
                        if (dl.Instrs.Count > 0 && dl.Instrs[0].Op?.Mnemonic == "DEFTYPE" && dl.Instrs[0].Operands.Count >= 3)
                        {
                            ApplyDefType(state, dl.Instrs[0].Operands[1], dl.Instrs[0].Operands[2]);
                        }
                        break;
                    }

                    foreach (var ins in dl.Instrs)
                    {
                        if (ins.Op?.Mnemonic == "DEFTYPE" && ins.Operands.Count >= 3)
                        {
                            ApplyDefType(state, ins.Operands[1], ins.Operands[2]);
                        }
                    }
                }
                return state;
            }

            private static void ApplyDefType(int[] state, ushort tail, ushort head)
            {
                int code = tail & 0x3F;
                for (int idx = 0; idx < 26; idx++)
                {
                    bool isSet = idx < 16
                        ? ((head >> (15 - idx)) & 1) != 0
                        : ((tail >> (15 - (idx - 16))) & 1) != 0;
                    if (isSet) state[idx] = code;
                }
            }

            private static List<string> ComputeDefTypeDelta(int[] before, int[] after, Dictionary<int, string> defTypeMap)
            {
                var outLines = new List<string>();
                var byCode = new SortedDictionary<int, List<int>>();
                for (int idx = 0; idx < 26; idx++)
                {
                    if (before[idx] == after[idx]) continue;
                    if (!byCode.TryGetValue(after[idx], out var list))
                        byCode[after[idx]] = list = new List<int>();
                    list.Add(idx);
                }
                foreach (var kv in byCode)
                {
                    string kw = defTypeMap.TryGetValue(kv.Key, out var k) ? k : "DEFSNG";
                    outLines.Add($"{kw} {FormatLetterRanges(kv.Value)}");
                }
                return outLines;
            }

            private static string FormatLetterRanges(List<int> indices)
            {
                var parts = new List<string>();
                int start = -1, prev = -1;
                foreach (int idx in indices.OrderBy(x => x))
                {
                    if (start < 0) { start = prev = idx; }
                    else if (idx == prev + 1) { prev = idx; }
                    else
                    {
                        parts.Add(start == prev ? $"{(char)('A' + start)}" : $"{(char)('A' + start)}-{(char)('A' + prev)}");
                        start = prev = idx;
                    }
                }
                if (start >= 0)
                    parts.Add(start == prev ? $"{(char)('A' + start)}" : $"{(char)('A' + start)}-{(char)('A' + prev)}");
                return string.Join(", ", parts);
            }

            private static string FormatSignature(DecodedInstr ins, QbLayout layout, Dictionary<int, string> typeNames, Dictionary<int, string> suffixMap, Func<int, NameEntry> resolveSymbol)
            {
                byte[] p = ins.Payload;
                if (p == null || p.Length < 6) return string.Empty;

                ushort nameRef = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(0, 2));
                ushort kind = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2, 2));
                ushort count = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(4, 2));

                string procName = resolveSymbol(nameRef)?.AsName() ?? $"<{nameRef:X4}>";
                int low = kind & 0xFF;
                if ((low & 0x80) != 0 && suffixMap.TryGetValue(low & 0x7F, out var retSfx))
                    procName += retSfx;

                bool cdecl = (kind & 0x8000) != 0;
                int aliasLen = (kind >> 10) & 0x1F;
                bool isFunc = ((kind >> 8) & 0x03) == 2;
                string headKw = ins.Code == 0x0044
                    ? $"DECLARE {(isFunc ? "FUNCTION" : "SUB")} {procName}"
                    : $"{(isFunc ? "FUNCTION" : "SUB")} {procName}";

                if (cdecl) headKw += " CDECL";

                int aliasOff = count == 0xFFFF ? 6 : 6 + layout.ParamLen * count;
                if (aliasLen > 0 && p.Length >= aliasOff + aliasLen)
                {
                    string aliasStr = DecodeCp437Bytes(p.AsSpan(aliasOff, aliasLen));
                    headKw += $" ALIAS \"{aliasStr}\"";
                }

                if (count == 0xFFFF) return headKw;

                var paramTexts = new List<string>(count);
                for (int k = 0; k < count; k++)
                {
                    int po = 6 + layout.ParamLen * k;
                    if (po + 6 > p.Length) break;
                    ushort pRef = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po, 2));
                    ushort pMode = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po + 2, 2));
                    ushort pType = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po + 4, 2));

                    string pName = resolveSymbol(pRef)?.AsName() ?? $"<{pRef:X4}>";
                    if ((pMode & 0x0200) != 0 && suffixMap.TryGetValue(pType, out var psfx))
                        pName += psfx;
                    if ((pMode & 0x0400) != 0)
                        pName += "()";

                    var sb = new StringBuilder();
                    if ((pMode & 0x1000) != 0) sb.Append("BYVAL ");
                    if ((pMode & 0x0800) != 0) sb.Append("SEG ");
                    sb.Append(pName);

                    if ((pMode & 0x2000) != 0)
                    {
                        string tStr;
                        if (pType == 0) tStr = "ANY";
                        else if (typeNames.TryGetValue(pType, out var tn)) tStr = tn;
                        else if ((pType & 0x8000) != 0) tStr = $"STRING * {pType & 0x7FFF}";
                        else tStr = resolveSymbol(pType)?.AsName() ?? $"<{pType:X4}>";
                        sb.Append(" AS ").Append(tStr);
                    }
                    paramTexts.Add(sb.ToString());
                }

                if (paramTexts.Count > 0 || ins.Code == 0x0044)
                    return $"{headKw} ({string.Join(", ", paramTexts)})";
                return headKw;
            }

            private static string RenderLine(
                DecodedLine dl,
                Section sec,
                bool sectionIsFunc,
                bool usesTabs,
                QbLayout layout,
                Dictionary<int, string> typeNames,
                Dictionary<int, string> suffixMap,
                Dictionary<int, string> defTypeMap,
                Func<int, NameEntry> resolveSymbol,
                List<string> warnings)
            {
                var stack = new List<string>();
                var parts = new List<string>();
                var seps = new List<string>();
                var printItems = new List<string>();
                string usingExpr = null;
                string printKw = "PRINT";
                string channel = null;
                string fieldChannel = null;
                var fieldAssocs = new List<string>();
                string inputPrompt = null;
                byte inputFlags = 0;
                var declHeads = new List<string>();
                string commonBlock = null;
                string declaredType = null;
                int? declaredCol = null;
                int? padCol = null;
                int declaredSoFar = 0;
                var dimMarks = new HashSet<int>();
                var argMarks = new List<bool>();
                string defaultSep = ": ";
                bool trailingColon = false;
                string pendingPrefix = null;
                int? commentCol = null;
                bool commentColon = false;
                int? readAt = null;
                string coordFrom = null;
                string coordTo = null;
                string circleStart = null;
                string circleEnd = null;
                string circleAspect = null;
                bool declaringLine = dl.Instrs.Any(x => x.Op != null && DeclHeads.Contains(x.Op.Mnemonic));
                bool hasDefFn = false;

                string Pop()
                {
                    if (stack.Count == 0) return "?";
                    string v = stack[^1];
                    stack.RemoveAt(stack.Count - 1);
                    return v;
                }

                List<string> PopMany(int n)
                {
                    var list = new List<string>(Math.Max(0, n));
                    int take = Math.Min(n, stack.Count);
                    int start = stack.Count - take;
                    for (int k = 0; k < take; k++) list.Add(stack[start + k]);
                    stack.RemoveRange(start, take);
                    return list;
                }

                void Emit(string text, string sep = null)
                {
                    if (pendingPrefix != null)
                    {
                        text = $"{pendingPrefix} {text}";
                        pendingPrefix = null;
                    }
                    parts.Add(text);
                    seps.Add(sep ?? defaultSep);
                }

                List<string> TakeMarkedArgs()
                {
                    int wanted = Math.Min(argMarks.Count(m => m), stack.Count);
                    var vals = PopMany(wanted);
                    var outList = new List<string>(argMarks.Count);
                    int vi = 0;
                    foreach (bool supplied in argMarks)
                    {
                        if (supplied && vi < vals.Count) outList.Add(vals[vi++]);
                        else outList.Add(string.Empty);
                    }
                    argMarks.Clear();
                    return outList;
                }

                string FormatPrint(List<string> items, string usingText, string kw, string ch)
                {
                    string head = usingText == null ? kw : $"{kw} USING {usingText};";
                    if (ch != null)
                        head = usingText == null ? $"{kw} {ch}," : $"{kw} {ch}, USING {usingText};";
                    return (head + " " + string.Join(" ", items)).TrimEnd();
                }

                void FlushPrintIfPending()
                {
                    if (printItems.Count == 0 && usingExpr == null) return;
                    Emit(FormatPrint(printItems, usingExpr, printKw, channel));
                    printItems.Clear();
                    usingExpr = null;
                    printKw = "PRINT";
                    channel = null;
                }

                void FlushDecl()
                {
                    if (declHeads.Count == 0 || stack.Count == 0) return;
                    string tail = null;
                    string tailSep = null;
                    if (parts.Count > 0 && parts[^1].StartsWith("'", StringComparison.Ordinal) && commentCol.HasValue)
                    {
                        tail = parts[^1];
                        tailSep = seps[^1];
                        parts.RemoveAt(parts.Count - 1);
                        seps.RemoveAt(seps.Count - 1);
                    }
                    var items = PopMany(stack.Count);
                    if (declaredType != null)
                    {
                        items[^1] += $" AS {declaredType}";
                        if (!padCol.HasValue) padCol = declaredCol;
                        declaredType = null;
                        declaredCol = null;
                    }
                    var heads = new List<string>(declHeads);
                    if (commonBlock != null)
                        heads.Add($"/{commonBlock}/");
                    string body = $"{string.Join(" ", heads)} {string.Join(", ", items)}".Trim();
                    if (items.Count == 1 && padCol.HasValue && padCol.Value > 0 && body.Contains(" AS ", StringComparison.Ordinal))
                    {
                        int asIdx = body.IndexOf(" AS ", StringComparison.Ordinal);
                        string head = body.Substring(0, asIdx);
                        string rest = body.Substring(asIdx + 4);
                        int width = padCol.Value - dl.Indent;
                        int targetWidth = Math.Max(width, head.Length + 1);
                        body = head.PadRight(targetWidth) + "AS " + rest;
                    }
                    Emit(body);
                    if (tail != null)
                    {
                        parts.Add(tail);
                        seps.Add(tailSep);
                    }
                    declHeads.Clear();
                    commonBlock = null;
                    declaredSoFar = 0;
                    padCol = null;
                }

                void FlushField()
                {
                    if (fieldChannel == null) return;
                    Emit($"FIELD {fieldChannel}, {string.Join(", ", fieldAssocs)}");
                    fieldChannel = null;
                    fieldAssocs.Clear();
                }

                List<string> PopBounds(int countWord)
                {
                    var dims = new List<string>();
                    int dimCount = countWord / 2;
                    for (int d = 0; d < dimCount; d++)
                    {
                        if (stack.Count <= declaredSoFar) break;
                        int topIdx = stack.Count - 1;
                        if (dimMarks.Contains(topIdx) || topIdx <= declaredSoFar)
                        {
                            dims.Insert(0, Pop());
                        }
                        else
                        {
                            string hi = Pop();
                            string lo = Pop();
                            dims.Insert(0, $"{lo} TO {hi}");
                        }
                    }
                    return dims;
                }

                string ResolveTypeRef(ushort typeRef)
                {
                    if (typeRef == 0) return "ANY";
                    if (typeNames.TryGetValue(typeRef, out var tn)) return tn;
                    if ((typeRef & 0x8000) != 0) return $"STRING * {typeRef & 0x7FFF}";
                    return resolveSymbol(typeRef)?.AsName() ?? $"<{typeRef:X4}>";
                }

                string GetSuffixForOp(string mn, int prefixLen) => mn.Length > prefixLen ? mn.Substring(prefixLen) : string.Empty;

                bool HasFollowingColon(int curIdx)
                {
                    for (int k = curIdx + 1; k < dl.Instrs.Count; k++)
                        if (dl.Instrs[k].Op?.Mnemonic == "COLON") return true;
                    return false;
                }

                for (int idx = 0; idx < dl.Instrs.Count; idx++)
                {
                    var ins = dl.Instrs[idx];
                    if (ins.Op == null)
                    {
                        Emit($"' [unknown opcode 0x{ins.RawCode:X4}]");
                        continue;
                    }

                    string mn = ins.Op.Mnemonic;

                    // --- Literals ---
                    if (mn == "PUSH_INT")
                    {
                        stack.Add(ins.Operands.Count > 0 ? ins.Operands[0].ToString(CultureInfo.InvariantCulture) : "0");
                    }
                    else if (mn.StartsWith("PUSH_", StringComparison.Ordinal) && ins.Op.Form == OpForm.Literal && ins.Op.Text != null)
                    {
                        stack.Add(ins.Op.Text);
                    }
                    else if (mn == "PUSH_LONG" && ins.Operands.Count >= 2)
                    {
                        int lv = ins.Operands[0] | (ins.Operands[1] << 16);
                        string txt = lv.ToString(CultureInfo.InvariantCulture);
                        if (lv >= -32768 && lv <= 32767) txt += "&";
                        stack.Add(txt);
                    }
                    else if (mn == "PUSH_HEX" && ins.Operands.Count >= 1)
                        stack.Add($"&H{ins.Operands[0]:X}");
                    else if (mn == "PUSH_HEX_LONG" && ins.Operands.Count >= 2)
                        stack.Add(FormatLongBase(ins.Operands[0], ins.Operands[1], 16, "&H"));
                    else if (mn == "PUSH_OCT" && ins.Operands.Count >= 1)
                        stack.Add($"&O{Convert.ToString(ins.Operands[0], 8)}");
                    else if (mn == "PUSH_OCT_LONG" && ins.Operands.Count >= 2)
                        stack.Add(FormatLongBase(ins.Operands[0], ins.Operands[1], 8, "&O"));
                    else if (mn == "PUSH_SINGLE" && ins.Operands.Count >= 2)
                        stack.Add(FormatSingle(ins.Operands[0], ins.Operands[1]));
                    else if (mn == "PUSH_DOUBLE" && ins.Operands.Count >= 4)
                        stack.Add(FormatDouble(ins.Operands[0], ins.Operands[1], ins.Operands[2], ins.Operands[3]));
                    else if (mn == "PUSH_STR")
                        stack.Add($"\"{ExpandRuns(ins.Payload)}\"");

                    // --- SPC / TAB inline print items ---
                    else if ((mn == "SPC" || mn == "TAB") &&
                             !(idx + 1 < dl.Instrs.Count && dl.Instrs[idx + 1].Op?.Mnemonic is "PRINT_FUNC_SEMI" or "PRINT_FUNC_COMMA"))
                    {
                        printItems.Add($"{mn}({Pop()});");
                    }

                    // --- Variables & arrays ---
                    else if (mn.StartsWith("DECL", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        string v = (resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>") + GetSuffixForOp(mn, 4);
                        if (declaredType != null)
                        {
                            v += $" AS {declaredType}";
                            if (!padCol.HasValue) padCol = declaredCol;
                            declaredType = null;
                            declaredCol = null;
                        }
                        stack.Add(v);
                        declaredSoFar = stack.Count;
                    }
                    else if (mn.StartsWith("ARRDECL", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        string baseName = (resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>") + GetSuffixForOp(mn, 7);
                        var dims = PopBounds(ins.Operands[0]);
                        string v = dims.Count > 0 ? $"{baseName}({string.Join(", ", dims)})" : $"{baseName}()";
                        if (declaredType != null)
                        {
                            v += $" AS {declaredType}";
                            if (!padCol.HasValue) padCol = declaredCol;
                            declaredType = null;
                            declaredCol = null;
                        }
                        stack.Add(v);
                        declaredSoFar = stack.Count;
                    }
                    else if (mn.StartsWith("ARRAY", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var && (declaringLine || declaredType != null))
                    {
                        string baseName = (resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>") + GetSuffixForOp(mn, 5);
                        var dims = PopBounds(ins.Operands[0]);
                        string v = $"{baseName}({string.Join(", ", dims)})";
                        if (declaredType != null)
                        {
                            v += $" AS {declaredType}";
                            if (!padCol.HasValue) padCol = declaredCol;
                            declaredType = null;
                            declaredCol = null;
                        }
                        stack.Add(v);
                        declaredSoFar = stack.Count;
                    }
                    else if (mn.StartsWith("LOAD", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        string v = (resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>") + GetSuffixForOp(mn, 4);
                        stack.Add(v);
                    }
                    else if (mn.StartsWith("ARRAY", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        int argc = ins.Operands[0];
                        string v = (resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>") + GetSuffixForOp(mn, 5);
                        if (argc == 0x8000) stack.Add(v);
                        else if (argc == 0) stack.Add(v + "()");
                        else stack.Add($"{v}({string.Join(", ", PopMany(argc))})");
                    }
                    else if (mn.StartsWith("STORE", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        string v = (resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>") + GetSuffixForOp(mn, 5);
                        string val = Pop();
                        Emit($"{v} = {val}");
                    }
                    else if (mn.StartsWith("ARRSET", StringComparison.Ordinal) && ins.Op.Form == OpForm.Var)
                    {
                        int argc = ins.Operands[0];
                        string v = (resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>") + GetSuffixForOp(mn, 6);
                        string target = argc == 0x8000 ? v : (argc == 0 ? v + "()" : $"{v}({string.Join(", ", PopMany(argc))})");
                        string val = Pop();
                        Emit($"{target} = {val}");
                    }
                    else if (mn == "FIELD")
                    {
                        string fld = resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>";
                        string obj = Pop();
                        stack.Add($"{obj}.{fld}");
                    }
                    else if (mn == "FIELD_SET")
                    {
                        string fld = resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>";
                        string obj = Pop();
                        string val = Pop();
                        Emit($"{obj}.{fld} = {val}");
                    }
                    else if (mn == "DIM_ARRAY")
                    {
                        dimMarks.Add(stack.Count);
                    }

                    // --- Operators ---
                    else if (ins.Op.Form == OpForm.Infix)
                    {
                        string r = Pop();
                        string l = Pop();
                        stack.Add($"{l} {ins.Op.Text} {r}");
                    }
                    else if (ins.Op.Form == OpForm.Prefix)
                    {
                        string a = Pop();
                        stack.Add(ins.Op.Text == "-" ? $"-{a}" : $"{ins.Op.Text} {a}");
                    }
                    else if (mn == "PAREN")
                    {
                        stack.Add($"({Pop()})");
                    }

                    // --- Punctuation / metadata ---
                    else if (mn == "COLON")
                    {
                        bool hadTrailingSemi = printItems.Count > 0 && printItems[^1].EndsWith(";", StringComparison.Ordinal);
                        FlushPrintIfPending();
                        if (hadTrailingSemi && parts.Count > 0 && parts[^1].EndsWith(";", StringComparison.Ordinal))
                            seps[^1] = " : ";
                        FlushField();
                        readAt = null;
                        var rest = dl.Instrs.Skip(idx + 1).Where(x => x.Op?.Mnemonic != "DOTTED_NAME").ToList();
                        if (rest.Count == 0) trailingColon = true;
                        else if (rest.All(x => x.Op?.Mnemonic == "REM")) commentColon = true;
                    }
                    else if (mn == "ARG_OMITTED") argMarks.Add(false);
                    else if (mn == "ARG") argMarks.Add(true);
                    else if (mn is "DOTTED_NAME" or "ELSE_MARK" or "STOP_MARK" or "MARK_24" or "MARK_7B" or "MARK_7C"
                             or "MARK_8B" or "MARK_8C" or "MARK_8D" or "MARK_8E" or "TO_RANGE" or "CHDRIVE_PDS")
                    {
                        // Silent marker opcodes
                    }
                    else if (mn == "LET") pendingPrefix = "LET";
                    else if (mn == "BYVAL_ARG") { if (stack.Count > 0) stack[^1] = "BYVAL " + stack[^1]; }
                    else if (mn == "SEG_ARG") { if (stack.Count > 0) stack[^1] = "SEG " + stack[^1]; }

                    // --- Declarations & types ---
                    else if (mn == "CONST")
                    {
                        pendingPrefix = "CONST";
                        defaultSep = ", ";
                    }
                    else if (mn is "DIM" or "REDIM" or "SHARED" or "SHARED_TYPED" or "STATIC" or "COMMON")
                    {
                        string headKw = mn == "SHARED_TYPED" ? "SHARED" : mn;
                        if (!declHeads.Contains(headKw))
                            declHeads.Insert(0, headKw);
                        if (mn == "COMMON" && ins.Operands.Count >= 2 && ins.Operands[1] != 0xFFFF)
                            commonBlock = resolveSymbol(ins.Operands[1])?.AsName();
                    }
                    else if (mn == "AS_TYPE" && ins.Operands.Count >= 2)
                    {
                        declaredType = typeNames.TryGetValue(ins.Operands[0], out var tn) ? tn : "ANY";
                        declaredCol = ins.Operands[1];
                    }
                    else if (mn == "AS_USER_TYPE" && ins.Operands.Count >= 2)
                    {
                        declaredType = ResolveTypeRef(ins.Operands[0]);
                        declaredCol = ins.Operands[1];
                    }
                    else if (mn == "FIXED_STRING" && ins.Operands.Count >= 3)
                    {
                        declaredType = $"STRING * {ins.Operands[1]}";
                        declaredCol = ins.Operands[2];
                    }
                    else if (mn == "TYPE" && ins.Operands.Count >= 2)
                    {
                        Emit($"TYPE {resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>"}");
                    }
                    else if (mn == "TYPE_MEMBER" && ins.Operands.Count >= 1)
                    {
                        declHeads = new List<string> { string.Empty };
                        stack.Add(resolveSymbol(ins.Operands[0])?.AsName() ?? $"<{ins.Operands[0]:X4}>");
                    }
                    else if (mn == "END_TYPE") Emit("END TYPE");
                    else if (mn == "DEFTYPE" && ins.Operands.Count >= 3)
                    {
                        ushort tail = ins.Operands[1];
                        ushort head = ins.Operands[2];
                        int code = tail & 0x3F;
                        var letters = new List<int>();
                        for (int li = 0; li < 26; li++)
                        {
                            bool set = li < 16 ? ((head >> (15 - li)) & 1) != 0 : ((tail >> (15 - (li - 16))) & 1) != 0;
                            if (set) letters.Add(li);
                        }
                        string kw = defTypeMap.TryGetValue(code, out var dk) ? dk : "DEFSNG";
                        Emit($"{kw} {FormatLetterRanges(letters)}");
                    }

                    // --- Procedures ---
                    else if (mn == "DECLARE" || mn == "SUB" || mn == "FUNCTION")
                    {
                        string sig = FormatSignature(ins, layout, typeNames, suffixMap, resolveSymbol);
                        if (mn != "DECLARE" && sec.IsStatic)
                            sig += " STATIC";
                        Emit(sig);
                    }
                    else if (mn == "END_SUB")
                        Emit(sectionIsFunc ? "END FUNCTION" : "END SUB");
                    else if (mn == "EXIT_SUB")
                        Emit(sec.IsModule ? "EXIT DEF" : (sectionIsFunc ? "EXIT FUNCTION" : "EXIT SUB"));
                    else if (mn == "DEF_FN")
                    {
                        hasDefFn = true;
                        byte[] p = ins.Payload;
                        // DEF FN payload starts with a 2-byte lead word before the signature.
                        if (p != null && p.Length >= 8)
                        {
                            int sigBase = 2;
                            ushort fnRef = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(sigBase, 2));
                            ushort fnFlags = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(sigBase + 2, 2));
                            ushort argc = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(sigBase + 4, 2));
                            string fnName = resolveSymbol(fnRef)?.AsName() ?? $"<{fnRef:X4}>";
                            if ((fnFlags & 0x80) != 0 && suffixMap.TryGetValue(fnFlags & 0x0F, out var fsfx))
                                fnName += fsfx;
                            var args = new List<string>();
                            if (argc != 0xFFFF)
                            {
                                for (int k = 0; k < argc; k++)
                                {
                                    int po = sigBase + 6 + layout.ParamLen * k;
                                    if (po + 6 > p.Length) break;
                                    ushort ar = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po, 2));
                                    ushort am = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po + 2, 2));
                                    ushort at = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(po + 4, 2));
                                    string an = resolveSymbol(ar)?.AsName() ?? $"<{ar:X4}>";
                                    if ((am & 0x2000) != 0 && typeNames.TryGetValue(at, out var atn)) an += $" AS {atn}";
                                    else if ((am & 0x0200) != 0 && suffixMap.TryGetValue(at, out var asfx)) an += asfx;
                                    args.Add(an);
                                }
                            }
                            Emit(args.Count > 0 ? $"DEF {fnName} ({string.Join(", ", args)})" : $"DEF {fnName}");
                        }
                    }
                    else if (mn == "DEF_FN_END_LINE")
                    {
                        if (hasDefFn && parts.Count > 0 && stack.Count > 0)
                        {
                            parts[^1] += $" = {Pop()}";
                            hasDefFn = false;
                        }
                    }
                    else if (mn == "END_DEF") Emit("END DEF");

                    // --- Comments, DATA & Metacommands ---
                    else if (mn == "REM")
                    {
                        string t = ExtractPayloadText(ins, out int? col);
                        if (t != null)
                        {
                            commentCol = col;
                            Emit("'" + t);
                        }
                    }
                    else if (mn == "REM_META")
                        Emit("REM" + (ExtractPayloadText(ins, out _) ?? string.Empty));
                    else if (mn == "META_INCLUDE")
                    {
                        if (parts.Count > 0)
                            parts[^1] += $"$INCLUDE: '{ExtractPayloadText(ins, out _) ?? string.Empty}";
                    }
                    else if (mn == "META_STATIC" || mn == "META_DYNAMIC")
                    {
                        string meta = mn == "META_STATIC" ? "$STATIC" : "$DYNAMIC";
                        if (parts.Count > 0)
                        {
                            string gap = "";
                            if (idx > 0 && dl.Instrs[idx - 1].Payload is { Length: > 0 } prevP &&
                                prevP[^1] == (byte)' ' && !parts[^1].EndsWith(" ", StringComparison.Ordinal))
                            {
                                gap = " ";
                            }
                            parts[^1] += gap + meta;
                        }
                    }
                    else if (mn == "DATA")
                        Emit("DATA" + (ExtractPayloadText(ins, out _) ?? string.Empty));
                    else if (mn == "TEXT_LINE")
                        Emit(ExtractPayloadText(ins, out _) ?? string.Empty);

                    // --- Control Flow ---
                    else if (mn == "DO") Emit("DO");
                    else if (mn == "DO_UNTIL") Emit($"DO UNTIL {Pop()}");
                    else if (mn == "DO_WHILE") Emit($"DO WHILE {Pop()}");
                    else if (mn == "LOOP") Emit("LOOP");
                    else if (mn == "LOOP_UNTIL") Emit($"LOOP UNTIL {Pop()}");
                    else if (mn == "LOOP_WHILE") Emit($"LOOP WHILE {Pop()}");
                    else if (mn == "WHILE") Emit($"WHILE {Pop()}");
                    else if (mn == "WEND") Emit("WEND");
                    else if (mn == "EXIT_DO") Emit("EXIT DO");
                    else if (mn == "EXIT_FOR") Emit("EXIT FOR");
                    else if (mn == "FOR")
                    {
                        var a = PopMany(3);
                        Emit($"FOR {a[0]} = {a[1]} TO {a[2]}");
                    }
                    else if (mn == "FOR_STEP")
                    {
                        var a = PopMany(4);
                        Emit($"FOR {a[0]} = {a[1]} TO {a[2]} STEP {a[3]}");
                    }
                    else if (mn == "NEXT_BARE") Emit("NEXT");
                    else if (mn == "NEXT") Emit($"NEXT {Pop()}");
                    else if (mn == "IF_THEN_BLOCK")
                    {
                        string cond = Pop();
                        Emit($"IF {cond} THEN");
                    }
                    else if (mn == "IF_THEN_LINE" || mn == "IF_THEN_ALT")
                        Emit($"IF {Pop()} THEN", " ");
                    else if (mn == "IF_THEN_GOTO")
                        Emit($"IF {Pop()} THEN {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}", " ");
                    else if (mn == "IF_GOTO")
                        Emit($"IF {Pop()} GOTO {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}", " ");
                    else if (mn == "ELSE")
                    {
                        if (parts.Count > 0) seps[^1] = " ";
                        Emit("ELSE", " ");
                    }
                    else if (mn == "ELSE_AFTER_LINE")
                    {
                        if (parts.Count > 0) seps[^1] = " ";
                        Emit("ELSE", " ");
                    }
                    else if (mn == "ELSE_LINE")
                    {
                        if (parts.Count > 0) seps[^1] = " ";
                        Emit(resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>", " ");
                    }
                    else if (mn == "ELSEIF")
                    {
                        string cond = Pop();
                        bool inline = dl.Instrs.Skip(idx + 1).Any(x => x.Op?.Mnemonic is not ("DOTTED_NAME" or "REM"));
                        Emit($"ELSEIF {cond} THEN", inline ? " " : null);
                    }
                    else if (mn == "END_IF") Emit("END IF");
                    else if (mn == "SELECT_CASE") Emit($"SELECT CASE {Pop()}");
                    else if (mn == "CASE")
                    {
                        string val = Pop();
                        if (parts.Count > 0 && parts[^1].StartsWith("CASE ", StringComparison.Ordinal) && !parts[^1].StartsWith("CASE ELSE", StringComparison.Ordinal))
                            parts[^1] += $", {val}";
                        else
                            Emit($"CASE {val}");
                    }
                    else if (mn == "CASE_RANGE")
                    {
                        var a = PopMany(2);
                        if (parts.Count > 0 && parts[^1].StartsWith("CASE ", StringComparison.Ordinal) && !parts[^1].StartsWith("CASE ELSE", StringComparison.Ordinal))
                            parts[^1] += $", {a[0]} TO {a[1]}";
                        else
                            Emit($"CASE {a[0]} TO {a[1]}");
                    }
                    else if (mn is "CASE_IS_EQ" or "CASE_IS_LT" or "CASE_IS_GT" or "CASE_IS_LE" or "CASE_IS_GE" or "CASE_IS_NE")
                    {
                        string opStr = mn switch
                        {
                            "CASE_IS_EQ" => "=",
                            "CASE_IS_LT" => "<",
                            "CASE_IS_GT" => ">",
                            "CASE_IS_LE" => "<=",
                            "CASE_IS_GE" => ">=",
                            _ => "<>"
                        };
                        string val = Pop();
                        if (parts.Count > 0 && parts[^1].StartsWith("CASE ", StringComparison.Ordinal) && !parts[^1].StartsWith("CASE ELSE", StringComparison.Ordinal))
                            parts[^1] += $", IS {opStr} {val}";
                        else
                            Emit($"CASE IS {opStr} {val}");
                    }
                    else if (mn == "CASE_ELSE") Emit("CASE ELSE");
                    else if (mn == "CASE_END") Emit("END SELECT");
                    else if (mn == "GOTO" || mn == "GOTO_ALT") Emit($"GOTO {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}");
                    else if (mn == "GOSUB" || mn == "GOSUB_ALT") Emit($"GOSUB {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}");
                    else if (mn == "ON_GOTO" || mn == "ON_GOSUB")
                    {
                        string cond = Pop();
                        var targets = new List<string>();
                        if (ins.Payload != null)
                        {
                            for (int po = 0; po + 1 < ins.Payload.Length; po += 2)
                            {
                                ushort tref = BinaryPrimitives.ReadUInt16LittleEndian(ins.Payload.AsSpan(po, 2));
                                targets.Add(resolveSymbol(tref)?.AsLabel() ?? $"<{tref:X4}>");
                            }
                        }
                        Emit($"ON {cond} {(mn == "ON_GOTO" ? "GOTO" : "GOSUB")} {string.Join(", ", targets)}");
                    }
                    else if (mn == "ON_ERROR")
                    {
                        ushort tref = ins.Operands[0];
                        string target = tref == 0xFFFF ? "0" : (tref == 0xFFFE ? null : (resolveSymbol(tref)?.AsLabel() ?? $"<{tref:X4}>"));
                        Emit(target == null ? "ON ERROR RESUME NEXT" : $"ON ERROR GOTO {target}");
                    }
                    else if (mn == "RESUME") Emit("RESUME");
                    else if (mn == "RESUME_NEXT") Emit("RESUME NEXT");
                    else if (mn == "RESUME_LABEL")
                    {
                        ushort tref = ins.Operands[0];
                        Emit($"RESUME {(tref == 0xFFFF ? "0" : (resolveSymbol(tref)?.AsLabel() ?? $"<{tref:X4}>"))}");
                    }
                    else if (mn == "RETURN") Emit("RETURN");
                    else if (mn == "RETURN_LABEL") Emit($"RETURN {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}");
                    else if (mn == "RUN_BARE") Emit("RUN");
                    else if (mn == "RUN_FILE") Emit($"RUN {Pop()}");
                    else if (mn == "RUN_LINE") Emit($"RUN {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}");
                    else if (mn == "CHAIN") Emit($"CHAIN {Pop()}");
                    else if (mn == "END") Emit("END");
                    else if (mn == "STOP") Emit("STOP");
                    else if (mn == "SYSTEM") Emit("SYSTEM");
                    else if (mn == "CALL" || mn == "CALLS" || mn == "CALL_IMPLICIT")
                    {
                        int argc = ins.Operands[0];
                        string name = resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>";
                        var args = PopMany(argc);
                        if (mn == "CALL" || mn == "CALLS")
                            Emit(args.Count > 0 ? $"{mn} {name}({string.Join(", ", args)})" : $"{mn} {name}");
                        else
                            Emit(args.Count > 0 ? $"{name} {string.Join(", ", args)}" : name);
                    }

                    // --- Events ---
                    else if (mn is "KEY_EVENT" or "STRIG_EVENT" or "TIMER_SELECT" or "COM_EVENT" or "PLAY_EVENT_N" or "SIGNAL_EVENT")
                    {
                        string evName = mn switch
                        {
                            "KEY_EVENT" => "KEY",
                            "STRIG_EVENT" => "STRIG",
                            "TIMER_SELECT" => "TIMER",
                            "COM_EVENT" => "COM",
                            "PLAY_EVENT_N" => "PLAY",
                            _ => "SIGNAL"
                        };
                        stack.Add($"{evName}({Pop()})");
                    }
                    else if (mn is "PEN_EVENT" or "PLAY_EVENT" or "TIMER_EVENT" or "UEVENT")
                    {
                        stack.Add(mn switch { "PEN_EVENT" => "PEN", "PLAY_EVENT" => "PLAY", "TIMER_EVENT" => "TIMER", _ => "UEVENT" });
                    }
                    else if (mn is "EVENT_ON" or "EVENT_OFF" or "EVENT_STOP")
                    {
                        string state = mn == "EVENT_ON" ? "ON" : (mn == "EVENT_OFF" ? "OFF" : "STOP");
                        Emit($"{Pop()} {state}");
                    }
                    else if (mn == "ON_EVENT_GOSUB")
                    {
                        string ev = Pop();
                        string tgt = resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>";
                        Emit($"ON {ev} GOSUB {tgt}");
                    }

                    // --- Print / Write / Input / File I/O ---
                    else if (mn == "FILE_NUMBER") stack.Add($"#{Pop()}");
                    else if (mn == "PRINT_FILE") channel = Pop();
                    else if (mn == "LPRINT") printKw = "LPRINT";
                    else if (mn == "WRITE_FILE") printKw = "WRITE";
                    else if (mn == "PRINT_USING") usingExpr = Pop();
                    else if (mn == "PRINT_ITEM")
                    {
                        printItems.Add(Pop());
                        Emit(FormatPrint(printItems, usingExpr, printKw, channel));
                        printItems.Clear();
                        usingExpr = null;
                        channel = null;
                        printKw = "PRINT";
                    }
                    else if (mn == "PRINT_FUNC_SEMI" || mn == "PRINT_FUNC_COMMA")
                    {
                        if (stack.Count > 0)
                            printItems.Add(Pop() + ";");
                        if (mn == "PRINT_FUNC_COMMA")
                            printItems.Add(",");
                        else if (printItems.Count == 0)
                            printItems.Add(";");
                    }
                    else if (mn == "PRINT_SEMI")
                    {
                        if (stack.Count > 0) printItems.Add(Pop() + ";");
                        else if (printItems.Count == 0 || !printItems[^1].EndsWith(";", StringComparison.Ordinal))
                            printItems.Add(";");
                    }
                    else if (mn == "PRINT_COMMA")
                    {
                        if (stack.Count > 0) printItems.Add(Pop() + ",");
                        else printItems.Add(",");
                    }
                    else if (mn == "PRINT_NEWLINE")
                    {
                        string outText = FormatPrint(printItems, usingExpr, printKw, channel);
                        if ((printItems.Count == 0 || printItems[^1].EndsWith(";", StringComparison.Ordinal)) && HasFollowingColon(idx))
                            outText += " ";
                        Emit(outText);
                        printItems.Clear();
                        usingExpr = null;
                        channel = null;
                        printKw = "PRINT";
                    }
                    else if (mn == "SPC" || mn == "TAB")
                    {
                        stack.Add($"{mn}({Pop()})");
                    }
                    else if (mn == "FIELD_STMT") { FlushField(); fieldChannel = Pop(); }
                    else if (mn == "FIELD_ITEM") { var a = PopMany(2); fieldAssocs.Add($"{a[0]} AS {a[1]}"); }
                    else if (mn == "INPUT_PROMPT")
                    {
                        inputFlags = (ins.Payload != null && ins.Payload.Length > 0) ? ins.Payload[0] : (byte)0;
                        inputPrompt = (inputFlags & 0x04) != 0 ? Pop() : null;
                    }
                    else if (mn == "INPUT_VARS") { /* collected on stack */ }
                    else if (mn == "INPUT_VARS_END")
                    {
                        ushort flags = ins.Operands.Count > 0 ? ins.Operands[0] : (ushort)0;
                        string varExpr = Pop();
                        string chPrefix = channel != null ? $"{channel}, " : string.Empty;
                        channel = null;
                        string pr = (flags & 0x04) != 0 ? Pop() + ((flags & 0x01) != 0 ? ", " : "; ") : string.Empty;
                        string leadSemi = (flags & 0x02) != 0 ? ";" : string.Empty;
                        Emit($"LINE INPUT {chPrefix}{leadSemi}{pr}{varExpr}");
                    }
                    else if (mn == "INPUT_CHANNEL") channel = Pop();
                    else if (mn == "INPUT")
                    {
                        var argv = PopMany(stack.Count);
                        if (channel != null)
                        {
                            Emit($"INPUT {channel}, {string.Join(", ", argv)}");
                            channel = null;
                        }
                        else
                        {
                            string leadSemi = (inputFlags & 0x02) != 0 ? ";" : string.Empty;
                            string pr = inputPrompt != null ? $"{inputPrompt}{((inputFlags & 0x01) != 0 ? ", " : "; ")}" : string.Empty;
                            Emit($"INPUT {leadSemi}{pr}{string.Join(", ", argv)}");
                            inputPrompt = null;
                            inputFlags = 0;
                        }
                    }
                    else if (mn == "OPEN" || mn == "OPEN_RANDOM")
                    {
                        ushort flags = ins.Operands.Count > 0 ? ins.Operands[0] : (ushort)0;
                        string lenExpr = mn == "OPEN_RANDOM" ? Pop() : null;
                        var pair = PopMany(2);
                        string mode = (flags & 0x01) != 0 ? "INPUT" :
                                      (flags & 0x02) != 0 ? "OUTPUT" :
                                      (flags & 0x04) != 0 ? "RANDOM" :
                                      (flags & 0x08) != 0 ? "APPEND" :
                                      (flags & 0x20) != 0 ? "BINARY" : "RANDOM";
                        string access = (flags & 0x0300) switch { 0x0100 => " ACCESS READ", 0x0200 => " ACCESS WRITE", 0x0300 => " ACCESS READ WRITE", _ => "" };
                        string lockStr = (flags & 0x7000) switch { 0x1000 => " LOCK READ WRITE", 0x2000 => " LOCK WRITE", 0x3000 => " LOCK READ", 0x4000 => " SHARED", _ => "" };
                        Emit($"OPEN {pair[0]} FOR {mode}{access}{lockStr} AS {pair[1]}{(lenExpr != null ? " LEN = " + lenExpr : "")}");
                    }
                    else if (mn == "OPEN_MODE_PLAIN" || mn == "OPEN_MODE_STRING")
                    {
                        var args = PopMany(mn == "OPEN_MODE_STRING" ? 4 : 3);
                        Emit($"OPEN {string.Join(", ", args)}");
                    }
                    else if (mn == "CLOSE")
                    {
                        var args = PopMany(stack.Count);
                        string text = args.Count > 0 ? $"CLOSE {string.Join(", ", args)}" : "CLOSE";
                        if (args.Count == 0 && HasFollowingColon(idx)) text += " ";
                        Emit(text);
                    }
                    else if (mn == "LOCK" || mn == "UNLOCK")
                    {
                        ushort flags = ins.Operands.Count > 0 ? ins.Operands[0] : (ushort)0;
                        string endR = (flags & 0x8002) == 0x0002 ? Pop() : null;
                        string startR = (flags & 0x0002) == 0x0002 ? Pop() : null;
                        if ((flags & 0x4000) != 0) startR = null;
                        string fh = Pop();
                        string range = startR == null && endR == null ? "" :
                            $", {(startR ?? "")}{(startR != null && endR != null ? " " : "")}{(endR != null ? "TO " + endR : "")}";
                        Emit($"{mn} {fh}{range}");
                    }
                    else if (mn == "NAME") { var a = PopMany(2); Emit($"NAME {a[0]} AS {a[1]}"); }
                    else if (mn == "LSET" || mn == "RSET") { var a = PopMany(2); Emit($"{mn} {a[1]} = {a[0]}"); }
                    else if (mn == "MID_ASSIGN2") { var a = PopMany(3); Emit($"MID$({a[2]}, {a[0]}) = {a[1]}"); }
                    else if (mn == "MID_ASSIGN3") { var a = PopMany(4); Emit($"MID$({a[3]}, {a[0]}, {a[1]}) = {a[2]}"); }
                    else if (mn == "DATE$_SET") Emit($"DATE$ = {Pop()}");
                    else if (mn == "TIME$_SET") Emit($"TIME$ = {Pop()}");
                    else if (mn == "DEF_SEG") Emit("DEF SEG");
                    else if (mn == "DEF_SEG_TO") Emit($"DEF SEG = {Pop()}");
                    else if (mn == "READ")
                    {
                        string v = Pop();
                        if (readAt.HasValue && readAt.Value < parts.Count) parts[readAt.Value] += ", " + v;
                        else { readAt = parts.Count; Emit("READ " + v); }
                    }
                    else if (mn == "RESTORE") Emit("RESTORE");
                    else if (mn == "RESTORE_LABEL") Emit($"RESTORE {resolveSymbol(ins.Operands[0])?.AsLabel() ?? $"<{ins.Operands[0]:X4}>"}");
                    else if (mn == "KEY_MODE") Emit($"KEY {KeyModes[Math.Clamp((int)ins.Operands[0], 0, 2)]}");
                    else if (mn == "GET_FILE_NOREC") { var a = PopMany(2); Emit($"GET {a[0]}, , {a[1]}"); }
                    else if (mn == "PUT_FILE_NOREC") { var a = PopMany(2); Emit($"PUT {a[0]}, , {a[1]}"); }
                    else if (mn == "GET_FILE_BARE") Emit($"GET {Pop()}");
                    else if (mn == "PUT_ALT") Emit($"PUT {Pop()}");

                    // --- Coordinates & Graphics ---
                    else if (mn == "COORD" || mn == "COORD_STEP")
                    {
                        var a = PopMany(2);
                        coordFrom = $"{(mn == "COORD_STEP" ? "STEP" : "")}({a[0]}, {a[1]})";
                    }
                    else if (mn == "COORD_TO" || mn == "COORD_TO_STEP")
                    {
                        var a = PopMany(2);
                        coordTo = $"{(mn == "COORD_TO_STEP" ? "STEP" : "")}({a[0]}, {a[1]})";
                    }
                    else if (mn == "CIRCLE_START") circleStart = Pop();
                    else if (mn == "CIRCLE_END") circleEnd = Pop();
                    else if (mn == "CIRCLE_ASPECT") circleAspect = Pop();
                    else if (mn == "CIRCLE" || mn == "CIRCLE_COLOR")
                    {
                        string color = mn == "CIRCLE_COLOR" ? Pop() : null;
                        string radius = Pop();
                        var opt = new List<string> { color, circleStart, circleEnd, circleAspect };
                        while (opt.Count > 0 && opt[^1] == null) opt.RemoveAt(opt.Count - 1);
                        string tail = opt.Count > 0 ? ", " + string.Join(", ", opt.Select(x => x ?? "")) : "";
                        Emit($"CIRCLE {coordFrom ?? "(0, 0)"}, {radius}{tail}");
                        coordFrom = circleStart = circleEnd = circleAspect = null;
                    }
                    else if (mn is "LINE" or "LINE_NOCOLOR" or "LINE_STYLE" or "LINE_STYLE_NOCOLOR")
                    {
                        int mode = ins.Operands.Count > 0 ? ins.Operands[0] : 0;
                        string shape = mode >= 0 && mode < LineShapes.Length ? LineShapes[mode] : "";
                        string style = (mn == "LINE_STYLE" || mn == "LINE_STYLE_NOCOLOR") ? Pop() : null;
                        string color = (mn == "LINE" || mn == "LINE_STYLE") ? Pop() : null;
                        var opt = new List<string> { color, string.IsNullOrEmpty(shape) ? null : shape, style };
                        while (opt.Count > 0 && opt[^1] == null) opt.RemoveAt(opt.Count - 1);
                        string tail = opt.Count > 0 ? ", " + string.Join(", ", opt.Select(x => x ?? "")) : "";
                        Emit($"LINE {coordFrom ?? ""}-{coordTo ?? "(0, 0)"}{tail}");
                        coordFrom = coordTo = null;
                    }
                    else if (mn == "GET_GRAPHICS")
                    {
                        string arr = Pop();
                        Emit($"GET {coordFrom ?? "(0, 0)"}-{coordTo ?? "(0, 0)"}, {arr}");
                        coordFrom = coordTo = null;
                    }
                    else if (mn == "PUT_GRAPHICS")
                    {
                        int method = ins.Operands.Count > 0 ? ins.Operands[0] : 0xFFFF;
                        string arr = Pop();
                        string act = method != 0xFFFF && method < PutActions.Length ? $", {PutActions[method]}" : "";
                        Emit($"PUT {coordFrom ?? "(0, 0)"}, {arr}{act}");
                        coordFrom = null;
                    }
                    else if (mn == "PAINT" || mn == "PAINT_ALT")
                    {
                        var args = PopMany(mn == "PAINT_ALT" ? 3 : 2);
                        while (args.Count > 0 && args[^1] == string.Empty) args.RemoveAt(args.Count - 1);
                        Emit($"PAINT {coordFrom ?? "(0, 0)"}{(args.Count > 0 ? ", " + string.Join(", ", args) : "")}");
                        coordFrom = null;
                    }
                    else if (mn is "PSET" or "PSET_NOCOLOR" or "PRESET" or "PRESET_NOCOLOR")
                    {
                        string kw = mn.StartsWith("PRESET", StringComparison.Ordinal) ? "PRESET" : "PSET";
                        string color = mn.EndsWith("NOCOLOR", StringComparison.Ordinal) ? null : Pop();
                        Emit($"{kw} {coordFrom ?? "(0, 0)"}{(color != null ? ", " + color : "")}");
                        coordFrom = null;
                    }
                    else if (mn == "VIEW" || mn == "VIEW_SCREEN")
                    {
                        var a = PopMany(6);
                        var opt = new List<string> { a[4], a[5] };
                        while (opt.Count > 0 && opt[^1] == "") opt.RemoveAt(opt.Count - 1);
                        Emit($"{(mn == "VIEW_SCREEN" ? "VIEW SCREEN" : "VIEW")} ({a[0]}, {a[1]})-({a[2]}, {a[3]}){(opt.Count > 0 ? ", " + string.Join(", ", opt) : "")}");
                    }
                    else if (mn == "VIEW_BARE") Emit("VIEW");
                    else if (mn == "VIEW_PRINT_BARE") Emit("VIEW PRINT");
                    else if (mn == "VIEW_PRINT") { var a = PopMany(2); Emit($"VIEW PRINT {a[0]} TO {a[1]}"); }
                    else if (mn == "WINDOW_BARE") Emit("WINDOW");
                    else if (mn == "WINDOW" || mn == "WINDOW_SCREEN")
                    {
                        var a = PopMany(4);
                        Emit($"{(mn == "WINDOW_SCREEN" ? "WINDOW SCREEN" : "WINDOW")} ({a[0]}, {a[1]})-({a[2]}, {a[3]})");
                    }
                    else if (mn == "CLS")
                    {
                        var args = TakeMarkedArgs();
                        string text = args.Count > 0 && !string.IsNullOrEmpty(args[0]) ? $"CLS {args[0]}" : "CLS";
                        if (args.Count == 0 || string.IsNullOrEmpty(args[0]))
                        {
                            if (HasFollowingColon(idx)) text += " ";
                        }
                        Emit(text);
                    }
                    else if (mn is "COLOR" or "LOCATE" or "SCREEN" or "CLEAR")
                    {
                        var args = TakeMarkedArgs();
                        while (args.Count > 0 && string.IsNullOrEmpty(args[^1])) args.RemoveAt(args.Count - 1);
                        string text = args.Count > 0 ? $"{mn} {string.Join(", ", args)}" : mn;
                        if (args.Count == 0 && HasFollowingColon(idx)) text += " ";
                        Emit(text);
                    }
                    else if (mn == "OPTION_BASE_0") Emit("OPTION BASE 0");
                    else if (mn == "OPTION_BASE") Emit("OPTION BASE 1");
                    else if (mn == "ISAM_MOVE" && ins.Operands.Count >= 1)
                        Emit($"{(IsamMoves.TryGetValue(ins.Operands[0], out var im) ? im : "MOVEFIRST")} {Pop()}");
                    else if (mn == "ISAM_SEEK" && ins.Operands.Count >= 2)
                        Emit($"{(IsamSeeks.TryGetValue(ins.Operands[0], out var isk) ? isk : "SEEKEQ")} {string.Join(", ", PopMany(ins.Operands[1]))}");
                    else if (mn == "OPEN_ISAM" && ins.Operands.Count >= 2)
                    {
                        var a = PopMany(3);
                        string tn = resolveSymbol(ins.Operands[1])?.AsName() ?? $"<{ins.Operands[1]:X4}>";
                        Emit($"OPEN {a[0]} FOR ISAM {tn} {a[1]} AS {a[2]}");
                    }

                    // --- Built-in functions ---
                    else if (ins.Op.Form == OpForm.Func)
                    {
                        int argc = mn switch
                        {
                            "COMMAND$" or "CSRLIN" or "DATE$" or "ERDEV" or "ERDEV$" or "ERL" or "ERR"
                                or "FREEFILE" or "INKEY$" or "RND" or "TIME$" or "TIMER"
                                or "CURDIR$" or "SAVEPOINT" => 0,
                            "LEFT$" or "RIGHT$" or "MID$_REST" or "INSTR" or "INPUT$" or "STRING$"
                                or "FILEATTR" or "LBOUND_DIM" or "UBOUND_DIM" or "PMAP" or "POINT"
                                or "SCREEN_FUNC" => 2,
                            "MID$" or "INSTR_FROM" or "SCREEN_FUNC3" => 3,
                            _ => 1
                        };
                        var args = PopMany(argc);
                        if (argc == 0) stack.Add(ins.Op.Text);
                        else stack.Add($"{ins.Op.Text}({string.Join(", ", args)})");
                    }

                    // --- Generic built-in statements ---
                    else if (ins.Op.Text != null)
                    {
                        int argc = mn switch
                        {
                            "BEEP" or "PALETTE_BARE" or "RANDOMIZE_BARE" or "RESET" or "SHELL_BARE"
                                or "SLEEP_BARE" or "TROFF" or "TRON" or "FILES_BARE"
                                or "BEGINTRANS" or "CHECKPOINT" or "COMMITTRANS" or "ROLLBACK" or "ROLLBACK_ALL" => 0,
                            "BLOAD_ONE" or "CHDIR" or "DRAW" or "ENVIRON" or "ERROR" or "FILES" or "KILL"
                                or "MKDIR" or "PALETTE_USING" or "PLAY" or "RANDOMIZE" or "RMDIR" or "SHELL"
                                or "SLEEP" or "WIDTH_LPRINT" or "CHDRIVE" or "DELETE" or "ROLLBACK_TO" => 1,
                            "BLOAD" or "GET_FILE" or "PUT_FILE" or "IOCTL" or "KEY" or "OUT" or "PALETTE"
                                or "PCOPY" or "POKE" or "SEEK_STMT" or "SOUND" or "SWAP" or "WAIT" or "WIDTH"
                                or "WIDTH_FILE" or "SETINDEX" or "DELETEINDEX" or "DELETETABLE" or "INSERT"
                                or "RETRIEVE" or "UPDATE" => 2,
                            "BSAVE" or "GET_FILE_VAR" or "PUT_FILE_VAR" or "WAIT_XOR" => 3,
                            "ERASE" => stack.Count,
                            _ => stack.Count
                        };
                        var args = PopMany(argc);
                        while (args.Count > 0 && string.IsNullOrEmpty(args[^1])) args.RemoveAt(args.Count - 1);
                        Emit(args.Count > 0 ? $"{ins.Op.Text} {string.Join(", ", args)}" : ins.Op.Text);
                    }
                    else
                    {
                        warnings.Add($"Unhandled QuickBASIC opcode mnemonic '{mn}' (0x{ins.RawCode:X4}).");
                    }
                }

                FlushField();
                FlushPrintIfPending();
                FlushDecl();

                int indent = dl.Indent;
                string prefix = usesTabs
                    ? new string('\t', indent / 8) + new string(' ', indent % 8)
                    : new string(' ', indent);
                string lead = string.Empty;
                if (dl.LabelRef.HasValue)
                {
                    prefix = string.Empty;
                    var lblEntry = resolveSymbol(dl.LabelRef.Value);
                    string marker = lblEntry?.AsLabel() ?? $"<{dl.LabelRef.Value:X4}>";
                    if (lblEntry != null && !lblEntry.IsNumericLabel && !marker.All(char.IsDigit))
                        marker += ":";
                    lead = marker + new string(' ', Math.Max(indent, 1));
                }

                var textSb = new StringBuilder();
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    if (commentCol.HasValue && pi == parts.Count - 1 && parts[pi].StartsWith("'", StringComparison.Ordinal))
                    {
                        int gap = 0;
                        if (commentColon)
                        {
                            textSb.Append(':');
                            gap = 1;
                        }
                        int baseCol = dl.LabelRef.HasValue ? lead.Length : indent;
                        int width = commentCol.Value - baseCol;
                        int targetLen = Math.Max(width, textSb.Length + gap);
                        if (textSb.Length < targetLen)
                            textSb.Append(' ', targetLen - textSb.Length);
                        textSb.Append(parts[pi]);
                    }
                    else if (pi == 0)
                    {
                        textSb.Append(parts[pi]);
                    }
                    else
                    {
                        textSb.Append(seps[pi - 1]).Append(parts[pi]);
                    }
                }

                if (trailingColon) textSb.Append(':');
                string finalText = textSb.ToString();
                if (dl.LabelRef.HasValue)
                {
                    return finalText.Length == 0 ? prefix + lead.TrimEnd() : prefix + lead + finalText;
                }
                if (finalText.EndsWith("CLS ", StringComparison.Ordinal))
                    finalText = finalText.Substring(0, finalText.Length - 1);
                return prefix + finalText;
            }

            private static Dictionary<ushort, OpDef> BuildBaseOps()
            {
                var ops = new List<(ushort code, string mn, string[] ops, string text, OpForm form)>
                {
                    (0x0006, "COLON", Array.Empty<string>(), ":", OpForm.Stmt),
                    (0x000A, "TEXT_LINE", new[] { "str" }, null, OpForm.Stmt),
                    (0x0011, "FIELD", new[] { "ref" }, ".", OpForm.Infix),
                    (0x0012, "FIELD_SET", new[] { "ref" }, ".", OpForm.Infix),
                    (0x0015, "AS_USER_TYPE", new[] { "ref", "u16" }, "AS", OpForm.Stmt),
                    (0x0016, "AS_TYPE", new[] { "u16", "u16" }, "AS", OpForm.Stmt),
                    (0x0017, "DOTTED_NAME", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0018, "DIM_ARRAY", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0019, "TYPE_MEMBER", new[] { "ref" }, null, OpForm.Stmt),
                    (0x001A, "SHARED", Array.Empty<string>(), "SHARED", OpForm.Stmt),
                    (0x001B, "DEFTYPE", new[] { "u16", "u16", "u16" }, "DEFINT", OpForm.Stmt),
                    (0x001C, "REDIM", Array.Empty<string>(), "REDIM", OpForm.Stmt),
                    (0x001D, "END_TYPE", new[] { "u16" }, "END TYPE", OpForm.Stmt),
                    (0x001E, "SHARED_TYPED", new[] { "u16" }, "SHARED", OpForm.Stmt),
                    (0x001F, "STATIC", new[] { "u16" }, "STATIC", OpForm.Stmt),
                    (0x0020, "TYPE", new[] { "u16", "ref" }, "TYPE", OpForm.Stmt),
                    (0x0021, "META_STATIC", new[] { "u16" }, "$STATIC", OpForm.Stmt),
                    (0x0022, "META_DYNAMIC", new[] { "u16" }, "$DYNAMIC", OpForm.Stmt),
                    (0x0023, "CONST", Array.Empty<string>(), "CONST", OpForm.Stmt),
                    (0x0024, "MARK_24", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0025, "BYVAL_ARG", Array.Empty<string>(), "BYVAL", OpForm.Stmt),
                    (0x0026, "DEF_FN_END_LINE", new[] { "u16", "u16" }, null, OpForm.Stmt),
                    (0x0027, "COM_EVENT", Array.Empty<string>(), "COM", OpForm.Stmt),
                    (0x0028, "ON_EVENT_GOSUB", new[] { "ref" }, "ON", OpForm.Stmt),
                    (0x0029, "KEY_EVENT", Array.Empty<string>(), "KEY", OpForm.Stmt),
                    (0x002A, "EVENT_OFF", Array.Empty<string>(), "OFF", OpForm.Stmt),
                    (0x002B, "EVENT_ON", Array.Empty<string>(), "ON", OpForm.Stmt),
                    (0x002C, "EVENT_STOP", Array.Empty<string>(), "STOP", OpForm.Stmt),
                    (0x002D, "PEN_EVENT", Array.Empty<string>(), "PEN", OpForm.Stmt),
                    (0x002E, "PLAY_EVENT", Array.Empty<string>(), "PLAY", OpForm.Stmt),
                    (0x002F, "PLAY_EVENT_N", Array.Empty<string>(), "PLAY", OpForm.Stmt),
                    (0x0030, "SIGNAL_EVENT", Array.Empty<string>(), "SIGNAL", OpForm.Stmt),
                    (0x0031, "STRIG_EVENT", Array.Empty<string>(), "STRIG", OpForm.Stmt),
                    (0x0032, "TIMER_EVENT", Array.Empty<string>(), "TIMER", OpForm.Stmt),
                    (0x0033, "TIMER_SELECT", Array.Empty<string>(), "TIMER", OpForm.Stmt),
                    (0x0036, "SEG_ARG", Array.Empty<string>(), "SEG", OpForm.Stmt),
                    (0x0037, "CALL", new[] { "argc", "ref" }, "CALL", OpForm.Stmt),
                    (0x0038, "CALL_IMPLICIT", new[] { "argc", "ref" }, null, OpForm.Stmt),
                    (0x0039, "CALLS", new[] { "argc", "ref" }, "CALLS", OpForm.Stmt),
                    (0x003A, "CASE_ELSE", Array.Empty<string>(), "CASE ELSE", OpForm.Stmt),
                    (0x003B, "CASE", Array.Empty<string>(), "CASE", OpForm.Stmt),
                    (0x003C, "CASE_RANGE", Array.Empty<string>(), "CASE", OpForm.Stmt),
                    (0x003D, "CASE_IS_EQ", Array.Empty<string>(), "CASE IS =", OpForm.Stmt),
                    (0x003E, "CASE_IS_LT", Array.Empty<string>(), "CASE IS <", OpForm.Stmt),
                    (0x003F, "CASE_IS_GT", Array.Empty<string>(), "CASE IS >", OpForm.Stmt),
                    (0x0040, "CASE_IS_LE", Array.Empty<string>(), "CASE IS <=", OpForm.Stmt),
                    (0x0041, "CASE_IS_GE", Array.Empty<string>(), "CASE IS >=", OpForm.Stmt),
                    (0x0042, "CASE_IS_NE", Array.Empty<string>(), "CASE IS <>", OpForm.Stmt),
                    (0x0043, "CHAIN", Array.Empty<string>(), "CHAIN", OpForm.Stmt),
                    (0x0044, "DECLARE", new[] { "str" }, "DECLARE", OpForm.Stmt),
                    (0x0045, "DEF_FN", new[] { "str" }, "DEF", OpForm.Stmt),
                    (0x0046, "DO", Array.Empty<string>(), "DO", OpForm.Stmt),
                    (0x0047, "DO_UNTIL", new[] { "u16" }, "DO UNTIL", OpForm.Stmt),
                    (0x0048, "DO_WHILE", new[] { "u16" }, "DO WHILE", OpForm.Stmt),
                    (0x0049, "ELSE", new[] { "u16" }, "ELSE", OpForm.Stmt),
                    (0x004A, "ELSE_LINE", new[] { "ref" }, null, OpForm.Stmt),
                    (0x004B, "ELSE_MARK", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x004C, "ELSE_AFTER_LINE", Array.Empty<string>(), "ELSE", OpForm.Stmt),
                    (0x004D, "ELSEIF", new[] { "u16" }, "ELSEIF", OpForm.Stmt),
                    (0x004E, "END", Array.Empty<string>(), "END", OpForm.Stmt),
                    (0x004F, "END_DEF", new[] { "u16", "u16" }, "END DEF", OpForm.Stmt),
                    (0x0050, "END_IF", Array.Empty<string>(), "END IF", OpForm.Stmt),
                    (0x0051, "END_SUB", Array.Empty<string>(), "END SUB", OpForm.Stmt),
                    (0x0052, "CASE_END", Array.Empty<string>(), "END SELECT", OpForm.Stmt),
                    (0x0053, "EXIT_DO", new[] { "u16" }, "EXIT DO", OpForm.Stmt),
                    (0x0054, "EXIT_FOR", new[] { "u16" }, "EXIT FOR", OpForm.Stmt),
                    (0x0055, "EXIT_SUB", new[] { "u16" }, "EXIT SUB", OpForm.Stmt),
                    (0x0056, "FOR", new[] { "u16", "u16" }, "FOR", OpForm.Stmt),
                    (0x0057, "FOR_STEP", new[] { "u16", "u16" }, "FOR", OpForm.Stmt),
                    (0x0058, "FUNCTION", new[] { "str" }, "FUNCTION", OpForm.Stmt),
                    (0x0059, "GOSUB", new[] { "ref" }, "GOSUB", OpForm.Stmt),
                    (0x005A, "GOSUB_ALT", new[] { "ref" }, "GOSUB", OpForm.Stmt),
                    (0x005B, "GOTO", new[] { "ref" }, "GOTO", OpForm.Stmt),
                    (0x005C, "GOTO_ALT", new[] { "ref" }, "GOTO", OpForm.Stmt),
                    (0x005D, "IF_THEN_LINE", new[] { "u16" }, "IF", OpForm.Stmt),
                    (0x005E, "IF_THEN_GOTO", new[] { "ref" }, "IF", OpForm.Stmt),
                    (0x005F, "IF_THEN_ALT", new[] { "u16" }, "IF", OpForm.Stmt),
                    (0x0060, "IF_GOTO", new[] { "ref" }, "IF", OpForm.Stmt),
                    (0x0061, "IF_THEN_BLOCK", new[] { "u16" }, "IF", OpForm.Stmt),
                    (0x0062, "LOOP", new[] { "u16" }, "LOOP", OpForm.Stmt),
                    (0x0063, "LOOP_UNTIL", new[] { "u16" }, "LOOP UNTIL", OpForm.Stmt),
                    (0x0064, "LOOP_WHILE", new[] { "u16" }, "LOOP WHILE", OpForm.Stmt),
                    (0x0065, "NEXT_BARE", new[] { "u16", "u16" }, "NEXT", OpForm.Stmt),
                    (0x0066, "NEXT", new[] { "u16", "u16" }, "NEXT", OpForm.Stmt),
                    (0x0067, "ON_ERROR", new[] { "ref" }, "ON ERROR GOTO", OpForm.Stmt),
                    (0x0068, "ON_GOSUB", new[] { "str" }, "ON", OpForm.Stmt),
                    (0x0069, "ON_GOTO", new[] { "str" }, "ON", OpForm.Stmt),
                    (0x006A, "RESTORE", Array.Empty<string>(), "RESTORE", OpForm.Stmt),
                    (0x006B, "RESTORE_LABEL", new[] { "ref" }, "RESTORE", OpForm.Stmt),
                    (0x006C, "RESUME", Array.Empty<string>(), "RESUME", OpForm.Stmt),
                    (0x006D, "RESUME_LABEL", new[] { "ref" }, "RESUME", OpForm.Stmt),
                    (0x006E, "RESUME_NEXT", Array.Empty<string>(), "RESUME NEXT", OpForm.Stmt),
                    (0x006F, "RETURN", Array.Empty<string>(), "RETURN", OpForm.Stmt),
                    (0x0070, "RETURN_LABEL", new[] { "ref" }, "RETURN", OpForm.Stmt),
                    (0x0071, "RUN_FILE", Array.Empty<string>(), "RUN", OpForm.Stmt),
                    (0x0072, "RUN_LINE", new[] { "ref" }, "RUN", OpForm.Stmt),
                    (0x0073, "RUN_BARE", Array.Empty<string>(), "RUN", OpForm.Stmt),
                    (0x0074, "SELECT_CASE", new[] { "u16" }, "SELECT CASE", OpForm.Stmt),
                    (0x0075, "STOP", new[] { "u16" }, "STOP", OpForm.Stmt),
                    (0x0076, "SUB", new[] { "str" }, "SUB", OpForm.Stmt),
                    (0x0077, "WAIT", Array.Empty<string>(), "WAIT", OpForm.Stmt),
                    (0x0078, "WAIT_XOR", Array.Empty<string>(), "WAIT", OpForm.Stmt),
                    (0x0079, "WEND", new[] { "u16" }, "WEND", OpForm.Stmt),
                    (0x007A, "WHILE", new[] { "u16" }, "WHILE", OpForm.Stmt),
                    (0x007B, "MARK_7B", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x007C, "MARK_7C", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x007D, "PRINT_FILE", Array.Empty<string>(), "PRINT #", OpForm.Stmt),
                    (0x007E, "CIRCLE_ASPECT", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x007F, "CIRCLE_END", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0080, "CIRCLE_START", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0081, "COORD", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0082, "COORD_STEP", Array.Empty<string>(), "STEP", OpForm.Stmt),
                    (0x0083, "COORD_TO", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0084, "COORD_TO_STEP", Array.Empty<string>(), "-STEP", OpForm.Stmt),
                    (0x0085, "FIELD_STMT", Array.Empty<string>(), "FIELD", OpForm.Stmt),
                    (0x0086, "FIELD_ITEM", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0087, "INPUT_CHANNEL", Array.Empty<string>(), "LINE INPUT #", OpForm.Stmt),
                    (0x0088, "INPUT", Array.Empty<string>(), "INPUT", OpForm.Stmt),
                    (0x0089, "INPUT_PROMPT", new[] { "str" }, null, OpForm.Stmt),
                    (0x008A, "FILE_NUMBER", Array.Empty<string>(), "#", OpForm.Stmt),
                    (0x008B, "MARK_8B", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x008C, "MARK_8C", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x008D, "MARK_8D", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x008E, "MARK_8E", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x008F, "SPC", Array.Empty<string>(), "SPC", OpForm.Func),
                    (0x0090, "TAB", Array.Empty<string>(), "TAB", OpForm.Func),
                    (0x0091, "PRINT_FUNC_COMMA", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0092, "PRINT_FUNC_SEMI", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0093, "PRINT_NEWLINE", Array.Empty<string>(), "PRINT", OpForm.Stmt),
                    (0x0094, "PRINT_COMMA", Array.Empty<string>(), ",", OpForm.Stmt),
                    (0x0095, "PRINT_SEMI", Array.Empty<string>(), ";", OpForm.Stmt),
                    (0x0096, "PRINT_ITEM", Array.Empty<string>(), "PRINT", OpForm.Stmt),
                    (0x0097, "REM", new[] { "str" }, "'", OpForm.Stmt),
                    (0x0098, "STOP_MARK", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0099, "META_INCLUDE", new[] { "str" }, null, OpForm.Stmt),
                    (0x009A, "BEEP", Array.Empty<string>(), "BEEP", OpForm.Stmt),
                    (0x009B, "BLOAD_ONE", Array.Empty<string>(), "BLOAD", OpForm.Stmt),
                    (0x009C, "BLOAD", Array.Empty<string>(), "BLOAD", OpForm.Stmt),
                    (0x009D, "BSAVE", Array.Empty<string>(), "BSAVE", OpForm.Stmt),
                    (0x009E, "CHDIR", Array.Empty<string>(), "CHDIR", OpForm.Stmt),
                    (0x009F, "CIRCLE", Array.Empty<string>(), "CIRCLE", OpForm.Stmt),
                    (0x00A0, "CIRCLE_COLOR", Array.Empty<string>(), "CIRCLE", OpForm.Stmt),
                    (0x00A1, "CLEAR", new[] { "u16" }, "CLEAR", OpForm.Stmt),
                    (0x00A2, "CLOSE", new[] { "u16" }, "CLOSE", OpForm.Stmt),
                    (0x00A3, "CLS", Array.Empty<string>(), "CLS", OpForm.Stmt),
                    (0x00A4, "COLOR", new[] { "u16" }, "COLOR", OpForm.Stmt),
                    (0x00A5, "COMMON", new[] { "u16", "u16" }, "COMMON", OpForm.Stmt),
                    (0x00A6, "DATA", new[] { "str" }, "DATA", OpForm.Stmt),
                    (0x00A7, "DATE$_SET", Array.Empty<string>(), "DATE$", OpForm.Stmt),
                    (0x00A8, "DEF_SEG", Array.Empty<string>(), "DEF SEG", OpForm.Stmt),
                    (0x00A9, "DEF_SEG_TO", Array.Empty<string>(), "DEF SEG", OpForm.Stmt),
                    (0x00AA, "DRAW", Array.Empty<string>(), "DRAW", OpForm.Stmt),
                    (0x00AB, "ENVIRON", Array.Empty<string>(), "ENVIRON", OpForm.Stmt),
                    (0x00AC, "ERASE", new[] { "u16" }, "ERASE", OpForm.Stmt),
                    (0x00AD, "ERROR", Array.Empty<string>(), "ERROR", OpForm.Stmt),
                    (0x00AE, "FILES_BARE", Array.Empty<string>(), "FILES", OpForm.Stmt),
                    (0x00AF, "FILES", Array.Empty<string>(), "FILES", OpForm.Stmt),
                    (0x00B0, "GET_FILE_BARE", Array.Empty<string>(), "GET", OpForm.Stmt),
                    (0x00B1, "GET_FILE", Array.Empty<string>(), "GET", OpForm.Stmt),
                    (0x00B2, "GET_FILE_NOREC", new[] { "u16" }, "GET", OpForm.Stmt),
                    (0x00B3, "GET_FILE_VAR", new[] { "u16" }, "GET", OpForm.Stmt),
                    (0x00B4, "GET_GRAPHICS", Array.Empty<string>(), "GET", OpForm.Stmt),
                    (0x00B5, "PUT_GRAPHICS", new[] { "u16" }, "PUT", OpForm.Stmt),
                    (0x00B6, "INPUT_VARS", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x00B7, "IOCTL", Array.Empty<string>(), "IOCTL", OpForm.Stmt),
                    (0x00B8, "KEY_MODE", new[] { "u16" }, "KEY", OpForm.Stmt),
                    (0x00B9, "KEY", Array.Empty<string>(), "KEY", OpForm.Stmt),
                    (0x00BA, "KILL", Array.Empty<string>(), "KILL", OpForm.Stmt),
                    (0x00BB, "LINE_NOCOLOR", new[] { "u16" }, "LINE", OpForm.Stmt),
                    (0x00BC, "LINE", new[] { "u16" }, "LINE", OpForm.Stmt),
                    (0x00BD, "LINE_STYLE_NOCOLOR", new[] { "u16" }, "LINE", OpForm.Stmt),
                    (0x00BE, "LINE_STYLE", new[] { "u16" }, "LINE", OpForm.Stmt),
                    (0x00BF, "LET", Array.Empty<string>(), "LET", OpForm.Stmt),
                    (0x00C0, "INPUT_VARS_END", new[] { "u16" }, null, OpForm.Stmt),
                    (0x00C1, "LOCATE", new[] { "u16" }, "LOCATE", OpForm.Stmt),
                    (0x00C2, "LOCK", new[] { "u16" }, "LOCK", OpForm.Stmt),
                    (0x00C3, "LPRINT", Array.Empty<string>(), "LPRINT", OpForm.Stmt),
                    (0x00C4, "LSET", Array.Empty<string>(), "LSET", OpForm.Stmt),
                    (0x00C5, "MID_ASSIGN2", Array.Empty<string>(), "MID$", OpForm.Stmt),
                    (0x00C6, "MID_ASSIGN3", Array.Empty<string>(), "MID$", OpForm.Stmt),
                    (0x00C7, "MKDIR", Array.Empty<string>(), "MKDIR", OpForm.Stmt),
                    (0x00C8, "NAME", Array.Empty<string>(), "NAME", OpForm.Stmt),
                    (0x00C9, "OPEN", new[] { "u16" }, "OPEN", OpForm.Stmt),
                    (0x00CA, "OPEN_RANDOM", new[] { "u16" }, "OPEN", OpForm.Stmt),
                    (0x00CB, "OPEN_MODE_PLAIN", Array.Empty<string>(), "OPEN", OpForm.Stmt),
                    (0x00CC, "OPEN_MODE_STRING", Array.Empty<string>(), "OPEN", OpForm.Stmt),
                    (0x00CD, "OPTION_BASE_0", Array.Empty<string>(), "OPTION BASE 0", OpForm.Stmt),
                    (0x00CE, "OPTION_BASE", Array.Empty<string>(), "OPTION BASE 1", OpForm.Stmt),
                    (0x00CF, "OUT", Array.Empty<string>(), "OUT", OpForm.Stmt),
                    (0x00D0, "PAINT", Array.Empty<string>(), "PAINT", OpForm.Stmt),
                    (0x00D1, "PAINT_ALT", Array.Empty<string>(), "PAINT", OpForm.Stmt),
                    (0x00D2, "PALETTE_BARE", Array.Empty<string>(), "PALETTE", OpForm.Stmt),
                    (0x00D3, "PALETTE", Array.Empty<string>(), "PALETTE", OpForm.Stmt),
                    (0x00D4, "PALETTE_USING", Array.Empty<string>(), "PALETTE USING", OpForm.Stmt),
                    (0x00D5, "PCOPY", Array.Empty<string>(), "PCOPY", OpForm.Stmt),
                    (0x00D6, "PLAY", Array.Empty<string>(), "PLAY", OpForm.Stmt),
                    (0x00D7, "POKE", Array.Empty<string>(), "POKE", OpForm.Stmt),
                    (0x00D8, "PRESET_NOCOLOR", Array.Empty<string>(), "PRESET", OpForm.Stmt),
                    (0x00D9, "PRESET", Array.Empty<string>(), "PRESET", OpForm.Stmt),
                    (0x00DA, "PSET_NOCOLOR", Array.Empty<string>(), "PSET", OpForm.Stmt),
                    (0x00DB, "PSET", Array.Empty<string>(), "PSET", OpForm.Stmt),
                    (0x00DC, "PUT_ALT", Array.Empty<string>(), "PUT", OpForm.Stmt),
                    (0x00DD, "PUT_FILE", Array.Empty<string>(), "PUT", OpForm.Stmt),
                    (0x00DE, "PUT_FILE_NOREC", new[] { "u16" }, "PUT", OpForm.Stmt),
                    (0x00DF, "PUT_FILE_VAR", new[] { "u16" }, "PUT", OpForm.Stmt),
                    (0x00E0, "RANDOMIZE_BARE", Array.Empty<string>(), "RANDOMIZE", OpForm.Stmt),
                    (0x00E1, "RANDOMIZE", Array.Empty<string>(), "RANDOMIZE", OpForm.Stmt),
                    (0x00E2, "READ", Array.Empty<string>(), "READ", OpForm.Stmt),
                    (0x00E3, "REM_META", new[] { "str" }, "REM", OpForm.Stmt),
                    (0x00E4, "RESET", Array.Empty<string>(), "RESET", OpForm.Stmt),
                    (0x00E5, "RMDIR", Array.Empty<string>(), "RMDIR", OpForm.Stmt),
                    (0x00E6, "RSET", Array.Empty<string>(), "RSET", OpForm.Stmt),
                    (0x00E7, "SCREEN", new[] { "u16" }, "SCREEN", OpForm.Stmt),
                    (0x00E8, "SEEK_STMT", Array.Empty<string>(), "SEEK", OpForm.Stmt),
                    (0x00E9, "SHELL_BARE", Array.Empty<string>(), "SHELL", OpForm.Stmt),
                    (0x00EA, "SHELL", Array.Empty<string>(), "SHELL", OpForm.Stmt),
                    (0x00EB, "SLEEP_BARE", Array.Empty<string>(), "SLEEP", OpForm.Stmt),
                    (0x00EC, "SOUND", Array.Empty<string>(), "SOUND", OpForm.Stmt),
                    (0x00ED, "SWAP", new[] { "u16" }, "SWAP", OpForm.Stmt),
                    (0x00EE, "SYSTEM", Array.Empty<string>(), "SYSTEM", OpForm.Stmt),
                    (0x00EF, "TIME$_SET", Array.Empty<string>(), "TIME$", OpForm.Stmt),
                    (0x00F0, "TROFF", Array.Empty<string>(), "TROFF", OpForm.Stmt),
                    (0x00F1, "TRON", Array.Empty<string>(), "TRON", OpForm.Stmt),
                    (0x00F2, "UNLOCK", new[] { "u16" }, "UNLOCK", OpForm.Stmt),
                    (0x00F3, "VIEW", Array.Empty<string>(), "VIEW", OpForm.Stmt),
                    (0x00F4, "VIEW_BARE", Array.Empty<string>(), "VIEW", OpForm.Stmt),
                    (0x00F5, "VIEW_PRINT_BARE", Array.Empty<string>(), "VIEW PRINT", OpForm.Stmt),
                    (0x00F6, "VIEW_PRINT", Array.Empty<string>(), "VIEW PRINT", OpForm.Stmt),
                    (0x00F7, "VIEW_SCREEN", Array.Empty<string>(), "VIEW SCREEN", OpForm.Stmt),
                    (0x00F8, "WIDTH", Array.Empty<string>(), "WIDTH", OpForm.Stmt),
                    (0x00F9, "WIDTH_LPRINT", Array.Empty<string>(), "WIDTH LPRINT", OpForm.Stmt),
                    (0x00FA, "WIDTH_FILE", Array.Empty<string>(), "WIDTH", OpForm.Stmt),
                    (0x00FB, "WINDOW", Array.Empty<string>(), "WINDOW", OpForm.Stmt),
                    (0x00FC, "WINDOW_BARE", Array.Empty<string>(), "WINDOW", OpForm.Stmt),
                    (0x00FD, "WINDOW_SCREEN", Array.Empty<string>(), "WINDOW SCREEN", OpForm.Stmt),
                    (0x00FE, "WRITE_FILE", Array.Empty<string>(), "WRITE #", OpForm.Stmt),
                    (0x00FF, "PRINT_USING", Array.Empty<string>(), "PRINT USING", OpForm.Stmt),

                    // Operators
                    (0x0100, "ADD", Array.Empty<string>(), "+", OpForm.Infix),
                    (0x0101, "AND", Array.Empty<string>(), "AND", OpForm.Infix),
                    (0x0102, "DIVIDE", Array.Empty<string>(), "/", OpForm.Infix),
                    (0x0103, "EQ", Array.Empty<string>(), "=", OpForm.Infix),
                    (0x0104, "EQV", Array.Empty<string>(), "EQV", OpForm.Infix),
                    (0x015E, "GE", Array.Empty<string>(), ">=", OpForm.Infix),
                    (0x015F, "GT", Array.Empty<string>(), ">", OpForm.Infix),
                    (0x0160, "IDIVIDE", Array.Empty<string>(), "\\", OpForm.Infix),
                    (0x0161, "IMP", Array.Empty<string>(), "IMP", OpForm.Infix),
                    (0x0162, "LE", Array.Empty<string>(), "<=", OpForm.Infix),
                    (0x0163, "LT", Array.Empty<string>(), "<", OpForm.Infix),
                    (0x0166, "PUSH_LONG", new[] { "u32" }, null, OpForm.Literal),
                    (0x0167, "PUSH_HEX", new[] { "u16" }, null, OpForm.Literal),
                    (0x0168, "PUSH_HEX_LONG", new[] { "u32" }, null, OpForm.Literal),
                    (0x0169, "PUSH_OCT", new[] { "u16" }, null, OpForm.Literal),
                    (0x016A, "PUSH_OCT_LONG", new[] { "u32" }, null, OpForm.Literal),
                    (0x016B, "PUSH_SINGLE", new[] { "f32" }, null, OpForm.Literal),
                    (0x016C, "PUSH_DOUBLE", new[] { "f64" }, null, OpForm.Literal),
                    (0x016D, "PUSH_STR", new[] { "str" }, null, OpForm.Literal),
                    (0x016E, "PAREN", Array.Empty<string>(), null, OpForm.Paren),
                    (0x016F, "MOD", Array.Empty<string>(), "MOD", OpForm.Infix),
                    (0x0170, "MULTIPLY", Array.Empty<string>(), "*", OpForm.Infix),
                    (0x0171, "NE", Array.Empty<string>(), "<>", OpForm.Infix),
                    (0x0172, "ARG_OMITTED", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0173, "ARG", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x0174, "NOT", Array.Empty<string>(), "NOT", OpForm.Prefix),
                    (0x0175, "OR", Array.Empty<string>(), "OR", OpForm.Infix),
                    (0x0176, "POWER", Array.Empty<string>(), "^", OpForm.Infix),
                    (0x0177, "SUBTRACT", Array.Empty<string>(), "-", OpForm.Infix),
                    (0x0178, "NEGATE", Array.Empty<string>(), "-", OpForm.Prefix),
                    (0x0179, "XOR", Array.Empty<string>(), "XOR", OpForm.Infix),
                    (0x017A, "UEVENT", Array.Empty<string>(), "UEVENT", OpForm.Stmt),
                    (0x017B, "SLEEP", Array.Empty<string>(), "SLEEP", OpForm.Stmt),
                    (0x017C, "FIXED_STRING", new[] { "u16", "u16", "u16" }, "AS STRING *", OpForm.Stmt),
                    (0x017D, "DIM", new[] { "u16" }, "DIM", OpForm.Stmt),
                    (0x017E, "TO_RANGE", Array.Empty<string>(), null, OpForm.Stmt),
                    (0x017F, "CHDRIVE_PDS", Array.Empty<string>(), null, OpForm.Stmt),

                    // Functions
                    (0x0105, "ABS", Array.Empty<string>(), "ABS", OpForm.Func),
                    (0x0106, "ASC", Array.Empty<string>(), "ASC", OpForm.Func),
                    (0x0107, "ATN", Array.Empty<string>(), "ATN", OpForm.Func),
                    (0x0109, "CHR$", Array.Empty<string>(), "CHR$", OpForm.Func),
                    (0x010A, "COMMAND$", Array.Empty<string>(), "COMMAND$", OpForm.Func),
                    (0x010B, "COS", Array.Empty<string>(), "COS", OpForm.Func),
                    (0x010C, "CSRLIN", Array.Empty<string>(), "CSRLIN", OpForm.Func),
                    (0x010D, "CVD", Array.Empty<string>(), "CVD", OpForm.Func),
                    (0x010E, "CVDMBF", Array.Empty<string>(), "CVDMBF", OpForm.Func),
                    (0x010F, "CVI", Array.Empty<string>(), "CVI", OpForm.Func),
                    (0x0110, "CVL", Array.Empty<string>(), "CVL", OpForm.Func),
                    (0x0111, "CVS", Array.Empty<string>(), "CVS", OpForm.Func),
                    (0x0112, "CVSMBF", Array.Empty<string>(), "CVSMBF", OpForm.Func),
                    (0x0113, "DATE$", Array.Empty<string>(), "DATE$", OpForm.Func),
                    (0x0114, "ENVIRON$", Array.Empty<string>(), "ENVIRON$", OpForm.Func),
                    (0x0115, "EOF", Array.Empty<string>(), "EOF", OpForm.Func),
                    (0x0116, "ERDEV", Array.Empty<string>(), "ERDEV", OpForm.Func),
                    (0x0117, "ERDEV$", Array.Empty<string>(), "ERDEV$", OpForm.Func),
                    (0x0118, "ERL", Array.Empty<string>(), "ERL", OpForm.Func),
                    (0x0119, "ERR", Array.Empty<string>(), "ERR", OpForm.Func),
                    (0x011A, "EXP", Array.Empty<string>(), "EXP", OpForm.Func),
                    (0x011B, "FILEATTR", Array.Empty<string>(), "FILEATTR", OpForm.Func),
                    (0x011C, "FIX", Array.Empty<string>(), "FIX", OpForm.Func),
                    (0x011D, "FRE", Array.Empty<string>(), "FRE", OpForm.Func),
                    (0x011E, "FREEFILE", Array.Empty<string>(), "FREEFILE", OpForm.Func),
                    (0x011F, "HEX$", Array.Empty<string>(), "HEX$", OpForm.Func),
                    (0x0120, "INKEY$", Array.Empty<string>(), "INKEY$", OpForm.Func),
                    (0x0121, "INP", Array.Empty<string>(), "INP", OpForm.Func),
                    (0x0122, "INPUT$_ONE", Array.Empty<string>(), "INPUT$", OpForm.Func),
                    (0x0123, "INPUT$", Array.Empty<string>(), "INPUT$", OpForm.Func),
                    (0x0124, "INSTR", Array.Empty<string>(), "INSTR", OpForm.Func),
                    (0x0125, "INSTR_FROM", Array.Empty<string>(), "INSTR", OpForm.Func),
                    (0x0126, "INT", Array.Empty<string>(), "INT", OpForm.Func),
                    (0x0127, "IOCTL$", Array.Empty<string>(), "IOCTL$", OpForm.Func),
                    (0x0128, "LBOUND", Array.Empty<string>(), "LBOUND", OpForm.Func),
                    (0x0129, "LBOUND_DIM", Array.Empty<string>(), "LBOUND", OpForm.Func),
                    (0x012A, "LCASE$", Array.Empty<string>(), "LCASE$", OpForm.Func),
                    (0x012B, "LTRIM$", Array.Empty<string>(), "LTRIM$", OpForm.Func),
                    (0x012C, "LEFT$", Array.Empty<string>(), "LEFT$", OpForm.Func),
                    (0x012D, "LEN", new[] { "u16" }, "LEN", OpForm.Func),
                    (0x012E, "LOC", Array.Empty<string>(), "LOC", OpForm.Func),
                    (0x012F, "LOF", Array.Empty<string>(), "LOF", OpForm.Func),
                    (0x0130, "LOG", Array.Empty<string>(), "LOG", OpForm.Func),
                    (0x0131, "LPOS", Array.Empty<string>(), "LPOS", OpForm.Func),
                    (0x0132, "MID$_REST", Array.Empty<string>(), "MID$", OpForm.Func),
                    (0x0133, "MID$", Array.Empty<string>(), "MID$", OpForm.Func),
                    (0x0134, "MKD$", Array.Empty<string>(), "MKD$", OpForm.Func),
                    (0x0135, "MKDMBF$", Array.Empty<string>(), "MKDMBF$", OpForm.Func),
                    (0x0136, "MKI$", Array.Empty<string>(), "MKI$", OpForm.Func),
                    (0x0137, "MKL$", Array.Empty<string>(), "MKL$", OpForm.Func),
                    (0x0138, "MKS$", Array.Empty<string>(), "MKS$", OpForm.Func),
                    (0x0139, "MKSMBF$", Array.Empty<string>(), "MKSMBF$", OpForm.Func),
                    (0x013A, "OCT$", Array.Empty<string>(), "OCT$", OpForm.Func),
                    (0x013B, "PEEK", Array.Empty<string>(), "PEEK", OpForm.Func),
                    (0x013C, "PEN_FUNC", Array.Empty<string>(), "PEN", OpForm.Func),
                    (0x013D, "PLAY_FUNC", Array.Empty<string>(), "PLAY", OpForm.Func),
                    (0x013E, "PMAP", Array.Empty<string>(), "PMAP", OpForm.Func),
                    (0x013F, "POINT_ONE", Array.Empty<string>(), "POINT", OpForm.Func),
                    (0x0140, "POINT", Array.Empty<string>(), "POINT", OpForm.Func),
                    (0x0141, "POS", Array.Empty<string>(), "POS", OpForm.Func),
                    (0x0142, "RIGHT$", Array.Empty<string>(), "RIGHT$", OpForm.Func),
                    (0x0143, "RND", Array.Empty<string>(), "RND", OpForm.Func),
                    (0x0144, "RND_SEED", Array.Empty<string>(), "RND", OpForm.Func),
                    (0x0145, "RTRIM$", Array.Empty<string>(), "RTRIM$", OpForm.Func),
                    (0x0146, "SADD", Array.Empty<string>(), "SADD", OpForm.Func),
                    (0x0147, "SCREEN_FUNC", Array.Empty<string>(), "SCREEN", OpForm.Func),
                    (0x0148, "SCREEN_FUNC3", Array.Empty<string>(), "SCREEN", OpForm.Func),
                    (0x0149, "SEEK", Array.Empty<string>(), "SEEK", OpForm.Func),
                    (0x014A, "SETMEM", Array.Empty<string>(), "SETMEM", OpForm.Func),
                    (0x014B, "SGN", Array.Empty<string>(), "SGN", OpForm.Func),
                    (0x014C, "SHELL_FUNC", Array.Empty<string>(), "SHELL", OpForm.Func),
                    (0x014D, "SIN", Array.Empty<string>(), "SIN", OpForm.Func),
                    (0x014E, "SPACE$", Array.Empty<string>(), "SPACE$", OpForm.Func),
                    (0x014F, "SQR", Array.Empty<string>(), "SQR", OpForm.Func),
                    (0x0150, "STICK", Array.Empty<string>(), "STICK", OpForm.Func),
                    (0x0151, "STR$", Array.Empty<string>(), "STR$", OpForm.Func),
                    (0x0152, "STRIG_FUNC", Array.Empty<string>(), "STRIG", OpForm.Func),
                    (0x0153, "STRING$", Array.Empty<string>(), "STRING$", OpForm.Func),
                    (0x0154, "TAN", Array.Empty<string>(), "TAN", OpForm.Func),
                    (0x0155, "TIME$", Array.Empty<string>(), "TIME$", OpForm.Func),
                    (0x0156, "TIMER", Array.Empty<string>(), "TIMER", OpForm.Func),
                    (0x0157, "UBOUND", Array.Empty<string>(), "UBOUND", OpForm.Func),
                    (0x0158, "UBOUND_DIM", Array.Empty<string>(), "UBOUND", OpForm.Func),
                    (0x0159, "UCASE$", Array.Empty<string>(), "UCASE$", OpForm.Func),
                    (0x015A, "VAL", Array.Empty<string>(), "VAL", OpForm.Func),
                    (0x015B, "VARPTR", Array.Empty<string>(), "VARPTR", OpForm.Func),
                    (0x015C, "VARPTR$", new[] { "u16" }, "VARPTR$", OpForm.Func),
                    (0x015D, "VARSEG", Array.Empty<string>(), "VARSEG", OpForm.Func)
                };

                var dict = new Dictionary<ushort, OpDef>(ops.Count);
                foreach (var o in ops)
                    dict[o.code] = new OpDef(o.mn, o.ops, o.text, o.form);
                return dict;
            }

            private static Dictionary<ushort, OpDef> BuildPdsOps()
            {
                return new Dictionary<ushort, OpDef>
                {
                    [0x017F] = new("CHDRIVE", Array.Empty<string>(), "CHDRIVE", OpForm.Stmt),
                    [0x0181] = new("CURDIR$", Array.Empty<string>(), "CURDIR$", OpForm.Func),
                    [0x0184] = new("DIR$", Array.Empty<string>(), "DIR$", OpForm.Func),
                    [0x0186] = new("BOF", Array.Empty<string>(), "BOF", OpForm.Func),
                    [0x0187] = new("CVC", Array.Empty<string>(), "CVC", OpForm.Func),
                    [0x0188] = new("GETINDEX$", Array.Empty<string>(), "GETINDEX$", OpForm.Func),
                    [0x0189] = new("MKC$", Array.Empty<string>(), "MKC$", OpForm.Func),
                    [0x018A] = new("SAVEPOINT", Array.Empty<string>(), "SAVEPOINT", OpForm.Func),
                    [0x018B] = new("SSEG", Array.Empty<string>(), "SSEG", OpForm.Func),
                    [0x018C] = new("SSEGADD", Array.Empty<string>(), "SSEGADD", OpForm.Func),
                    [0x018E] = new("BEGINTRANS", Array.Empty<string>(), "BEGINTRANS", OpForm.Stmt),
                    [0x018F] = new("CHECKPOINT", Array.Empty<string>(), "CHECKPOINT", OpForm.Stmt),
                    [0x0190] = new("COMMITTRANS", Array.Empty<string>(), "COMMITTRANS", OpForm.Stmt),
                    [0x0191] = new("CREATEINDEX", new[] { "u16" }, "CREATEINDEX", OpForm.Stmt),
                    [0x0192] = new("DELETE", Array.Empty<string>(), "DELETE", OpForm.Stmt),
                    [0x0193] = new("DELETEINDEX", Array.Empty<string>(), "DELETEINDEX", OpForm.Stmt),
                    [0x0194] = new("DELETETABLE", Array.Empty<string>(), "DELETETABLE", OpForm.Stmt),
                    [0x0197] = new("INSERT", Array.Empty<string>(), "INSERT", OpForm.Stmt),
                    [0x0198] = new("ISAM_MOVE", new[] { "u16" }, null, OpForm.Stmt),
                    [0x019A] = new("OPEN_ISAM", new[] { "u16", "ref" }, "OPEN", OpForm.Stmt),
                    [0x019B] = new("RETRIEVE", Array.Empty<string>(), "RETRIEVE", OpForm.Stmt),
                    [0x019C] = new("ROLLBACK", Array.Empty<string>(), "ROLLBACK", OpForm.Stmt),
                    [0x019D] = new("ROLLBACK_TO", Array.Empty<string>(), "ROLLBACK", OpForm.Stmt),
                    [0x019E] = new("ROLLBACK_ALL", Array.Empty<string>(), "ROLLBACK ALL", OpForm.Stmt),
                    [0x019F] = new("ISAM_SEEK", new[] { "u16", "u16" }, null, OpForm.Stmt),
                    [0x01A1] = new("SETINDEX", Array.Empty<string>(), "SETINDEX", OpForm.Stmt),
                    [0x01A6] = new("UPDATE", Array.Empty<string>(), "UPDATE", OpForm.Stmt),
                    [0x1508] = new("CCUR", Array.Empty<string>(), "CCUR", OpForm.Func)
                };
            }
        }
    }
}
