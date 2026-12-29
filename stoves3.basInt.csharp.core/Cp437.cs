using System;
using System.Collections.Generic;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// IBM PC Code Page 437 (OEM-US / DOS) glyph lookup and BAS source decoder.
    /// Supports both raw DOS CP437 byte streams and CP437-as-Latin1 UTF-8 files (such as CRAZYKNT.BAS).
    /// </summary>
    public static class Cp437
    {
        public static readonly char[] Table = new char[256]
        {
            '\u0000', '\u263A', '\u263B', '\u2665', '\u2666', '\u2663', '\u2660', '\u2022',
            '\u25D8', '\u25CB', '\u25D9', '\u2642', '\u2640', '\u266A', '\u266B', '\u263C',
            '\u25BA', '\u25C4', '\u2195', '\u203C', '\u00B6', '\u00A7', '\u25AC', '\u21A8',
            '\u2191', '\u2193', '\u2192', '\u2190', '\u221F', '\u2194', '\u25B2', '\u25BC',
            ' ', '!', '"', '#', '$', '%', '&', '\'', '(', ')', '*', '+', ',', '-', '.', '/',
            '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ':', ';', '<', '=', '>', '?',
            '@', 'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L', 'M', 'N', 'O',
            'P', 'Q', 'R', 'S', 'T', 'U', 'V', 'W', 'X', 'Y', 'Z', '[', '\\', ']', '^', '_',
            '`', 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o',
            'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z', '{', '|', '}', '~', '\u2302',
            '\u00C7', '\u00FC', '\u00E9', '\u00E2', '\u00E4', '\u00E0', '\u00E5', '\u00E7',
            '\u00EA', '\u00EB', '\u00E8', '\u00EF', '\u00EE', '\u00EC', '\u00C4', '\u00C5',
            '\u00C9', '\u00E6', '\u00C6', '\u00F4', '\u00F6', '\u00F2', '\u00FB', '\u00F9',
            '\u00FF', '\u00D6', '\u00DC', '\u00A2', '\u00A3', '\u00A5', '\u20A7', '\u0192',
            '\u00E1', '\u00ED', '\u00F3', '\u00FA', '\u00F1', '\u00D1', '\u00AA', '\u00BA',
            '\u00BF', '\u2310', '\u00AC', '\u00BD', '\u00BC', '\u00A1', '\u00AB', '\u00BB',
            '\u2591', '\u2592', '\u2593', '\u2502', '\u2524', '\u2561', '\u2562', '\u2556',
            '\u2555', '\u2563', '\u2551', '\u2557', '\u255D', '\u255C', '\u255B', '\u2510',
            '\u2514', '\u2534', '\u252C', '\u251C', '\u2500', '\u253C', '\u255E', '\u255F',
            '\u255A', '\u2554', '\u2569', '\u2566', '\u2560', '\u2550', '\u256C', '\u2567',
            '\u2568', '\u2564', '\u2565', '\u2559', '\u2558', '\u2552', '\u2553', '\u256B',
            '\u256A', '\u2518', '\u250C', '\u2588', '\u2584', '\u258C', '\u2590', '\u2580',
            '\u03B1', '\u00DF', '\u0393', '\u03C0', '\u03A3', '\u03C3', '\u00B5', '\u03C4',
            '\u03A6', '\u0398', '\u03A9', '\u03B4', '\u221E', '\u03C6', '\u03B5', '\u2229',
            '\u2261', '\u00B1', '\u2265', '\u2264', '\u2320', '\u2321', '\u00F7', '\u2248',
            '\u00B0', '\u2219', '\u00B7', '\u221A', '\u207F', '\u00B2', '\u25A0', '\u00A0'
        };

        private static readonly Dictionary<char, byte> ReverseMap = BuildReverseMap();

        private static Dictionary<char, byte> BuildReverseMap()
        {
            var map = new Dictionary<char, byte>();
            for (int i = 0; i < 256; i++)
            {
                if (!map.ContainsKey(Table[i]))
                {
                    map[Table[i]] = (byte)i;
                }
            }
            return map;
        }

        /// <summary>
        /// Converts a CP437 byte (0..255) to its Unicode glyph.
        /// </summary>
        public static char ByteToUnicode(byte b) => Table[b];

        /// <summary>
        /// Converts a single character from a BAS string (possibly Latin-1 re-encoded CP437 or control char)
        /// into its visible CP437 Unicode glyph.
        /// </summary>
        public static char MapDisplayChar(char c)
        {
            if (c == '\r' || c == '\n' || c == '\t') return c;
            int code = c;
            if (code >= 0 && code <= 255)
            {
                // Keep printable ASCII as-is; map control glyphs (1..31) and Latin-1 128..255 via CP437
                if (code >= 32 && code <= 126) return c;
                if (code == 0) return ' ';
                return Table[code];
            }
            // Already a Unicode glyph (e.g. box drawing from decoded source)
            return c;
        }

        /// <summary>
        /// Converts an entire string of BAS text into displayable Unicode CP437 glyphs.
        /// </summary>
        public static string ToDisplayUnicode(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                sb.Append(MapDisplayChar(c));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Gets the CP437 byte code (0..255) for a Unicode character (used by ASC()).
        /// </summary>
        public static int UnicodeToCp437Byte(char c)
        {
            if (c <= 127) return c;
            if (ReverseMap.TryGetValue(c, out byte b)) return b;
            if (c <= 255) return c;
            return (byte)'?';
        }

        /// <summary>
        /// Decodes uploaded or disk .BAS bytes cleanly into normalized Unicode source text.
        /// Automatically detects and decodes compressed binary token formats (QuickBASIC 4.0/4.5,
        /// BASIC 7.0/7.1 PDS, and GW-BASIC/BASICA tokenized or protected files) as well as plain-text
        /// UTF-8 and CP437 files with box-drawing characters preserved.
        /// </summary>
        public static string DecodeBasBytes(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0) return string.Empty;

            if (BinaryBasDecoder.TryDecodeBinary(rawBytes, out var binaryResult))
                return binaryResult.Text;

            return DecodePlainTextBasBytes(rawBytes);
        }

        internal static string DecodePlainTextBasBytes(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0) return string.Empty;

            // Check if valid UTF-8 (with or without BOM)
            bool hasUtf8Bom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            int offset = hasUtf8Bom ? 3 : 0;

            try
            {
                var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                string decoded = strictUtf8.GetString(rawBytes, offset, rawBytes.Length - offset);

                // Check whether the UTF-8 file actually contains Latin-1 code points (0x80..0xFF)
                // that came from saving a DOS CP437 file through Windows-1252/Latin-1 (like CRAZYKNT.BAS).
                int latin1Extended = 0;
                int unicodeBoxDrawing = 0;
                foreach (char ch in decoded)
                {
                    if (ch >= 0x80 && ch <= 0xFF) latin1Extended++;
                    else if (ch >= 0x2500 && ch <= 0x259F) unicodeBoxDrawing++;
                }

                if (latin1Extended > 0 && unicodeBoxDrawing == 0)
                {
                    return ToDisplayUnicode(decoded);
                }

                return decoded;
            }
            catch (DecoderFallbackException)
            {
                // Not valid UTF-8 => genuine raw DOS CP437 file!
                var sb = new StringBuilder(rawBytes.Length);
                for (int i = 0; i < rawBytes.Length; i++)
                {
                    byte b = rawBytes[i];
                    if (b == 0x0D || b == 0x0A || b == 0x09)
                        sb.Append((char)b);
                    else
                        sb.Append(Table[b]);
                }
                return sb.ToString();
            }
        }
    }
}
