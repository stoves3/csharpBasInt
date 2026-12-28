using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.web.Services
{
    public enum VfsPreviewKind
    {
        None,
        Image,
        Text
    }

    public sealed class VfsImagePreview
    {
        public string FileName { get; init; } = string.Empty;
        public string FullDosPath { get; init; } = string.Empty;
        public string FormatLabel { get; init; } = string.Empty;
        public int Width { get; init; }
        public int Height { get; init; }
        public int ByteLength { get; init; }
        public string DataUrl { get; init; } = string.Empty;
        public bool IsRetroDecoded { get; init; }
    }

    public sealed class VfsTextPreview
    {
        public string FileName { get; init; } = string.Empty;
        public string FullDosPath { get; init; } = string.Empty;
        public string EncodingLabel { get; init; } = "CP437";
        public int ByteLength { get; init; }
        public int TotalLineCount { get; init; }
        public bool IsTruncated { get; init; }
        public string FullText { get; init; } = string.Empty;
        public string[] Lines { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// Classifies virtual DOS files for preview and generates cached-ready image data URLs
    /// (browser-native images plus QBasic BSAVE/Mode 13h assets) and CP437 text previews.
    /// </summary>
    public static class VfsFilePreviewHelper
    {
        public const int MaxInlineImageBytes = 10 * 1024 * 1024;
        public const int MaxTextPreviewBytes = 256 * 1024;

        private static readonly Dictionary<string, (string Mime, string Label)> NativeImageTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = ("image/png", "PNG image"),
            [".gif"] = ("image/gif", "GIF image"),
            [".jpg"] = ("image/jpeg", "JPEG image"),
            [".jpeg"] = ("image/jpeg", "JPEG image"),
            [".bmp"] = ("image/bmp", "BMP bitmap"),
            [".svg"] = ("image/svg+xml", "SVG vector"),
            [".webp"] = ("image/webp", "WebP image"),
            [".ico"] = ("image/x-icon", "ICO icon"),
            [".tif"] = ("image/tiff", "TIFF image"),
            [".tiff"] = ("image/tiff", "TIFF image")
        };

        private static readonly HashSet<string> RetroImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".ssh", ".spr"
        };

        private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".bas", ".bi", ".txt", ".md", ".cfg", ".ini", ".bat", ".pal",
            ".csv", ".log", ".json", ".xml", ".qlb", ".tmp", ".nfo", ".diz", ".doc"
        };

        private static readonly HashSet<string> KnownBinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".zip", ".gz", ".tgz", ".mid", ".wav", ".voc",
            ".mod", ".s3m", ".raw", ".pcm", ".wwd", ".qbv", ".obj", ".lib", ".dll"
        };

        public static VfsPreviewKind Classify(VirtualFileEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.FileName))
                return VfsPreviewKind.None;

            byte[] content = entry.Content ?? Array.Empty<byte>();
            string ext = Path.GetExtension(entry.FileName);

            if (!string.IsNullOrEmpty(ext))
            {
                if (NativeImageTypes.ContainsKey(ext))
                    return content.Length <= MaxInlineImageBytes ? VfsPreviewKind.Image : VfsPreviewKind.None;

                if (RetroImageExtensions.Contains(ext) && LooksLikeRetroImage(content))
                    return VfsPreviewKind.Image;

                if (TextExtensions.Contains(ext))
                    return VfsPreviewKind.Text;

                if (KnownBinaryExtensions.Contains(ext))
                    return VfsPreviewKind.None;

                if ((ext.Equals(".dat", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bin", StringComparison.OrdinalIgnoreCase))
                    && LooksLikeRetroImage(content))
                {
                    return VfsPreviewKind.Image;
                }
            }

            if (content.Length > 0 && LooksLikeTextBytes(content))
                return VfsPreviewKind.Text;

            return VfsPreviewKind.None;
        }

        public static bool IsNativeImage(VirtualFileEntry entry)
        {
            if (entry == null) return false;
            string ext = Path.GetExtension(entry.FileName ?? string.Empty);
            return !string.IsNullOrEmpty(ext) && NativeImageTypes.ContainsKey(ext);
        }

        public static bool TryBuildImagePreview(
            VirtualFileEntry entry,
            int screenMode,
            int bitDepthBpp,
            bool isFourPlane,
            byte[] paletteRgb,
            out VfsImagePreview preview)
        {
            preview = null;
            if (entry?.Content == null || entry.Content.Length == 0) return false;

            string ext = Path.GetExtension(entry.FileName ?? string.Empty);
            if (!string.IsNullOrEmpty(ext) && NativeImageTypes.TryGetValue(ext, out var imgType))
            {
                if (entry.Content.Length > MaxInlineImageBytes) return false;
                string b64 = Convert.ToBase64String(entry.Content);
                preview = new VfsImagePreview
                {
                    FileName = entry.FileName,
                    FullDosPath = entry.FullDosPath,
                    FormatLabel = imgType.Label,
                    ByteLength = entry.Content.Length,
                    DataUrl = $"data:{imgType.Mime};base64,{b64}",
                    IsRetroDecoded = false
                };
                return true;
            }

            if (paletteRgb != null &&
                QBasicImageEncoder.TryDecodeSprite(
                    entry.Content,
                    screenMode,
                    bitDepthBpp,
                    isFourPlane,
                    out int w,
                    out int h,
                    out string fmtLabel,
                    out byte[] indexedPixels))
            {
                string dataUrl = QBasicImageEncoder.EncodeIndexedBmpDataUrl(indexedPixels, w, h, paletteRgb);
                preview = new VfsImagePreview
                {
                    FileName = entry.FileName,
                    FullDosPath = entry.FullDosPath,
                    FormatLabel = fmtLabel,
                    Width = w,
                    Height = h,
                    ByteLength = entry.Content.Length,
                    DataUrl = dataUrl,
                    IsRetroDecoded = true
                };
                return true;
            }

            return false;
        }

        public static VfsTextPreview BuildTextPreview(VirtualFileEntry entry, int maxBytes = MaxTextPreviewBytes)
        {
            byte[] raw = entry?.Content ?? Array.Empty<byte>();
            bool truncated = raw.Length > maxBytes;
            byte[] slice = truncated ? raw.AsSpan(0, maxBytes).ToArray() : raw;
            string decoded = Cp437.DecodeBasBytes(slice);

            string normalized = decoded.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = string.IsNullOrEmpty(normalized)
                ? Array.Empty<string>()
                : normalized.Split('\n');

            // Avoid counting a phantom trailing empty line if the file simply ended with a newline.
            if (lines.Length > 1 && lines[^1].Length == 0 && normalized.EndsWith('\n'))
            {
                Array.Resize(ref lines, lines.Length - 1);
            }

            return new VfsTextPreview
            {
                FileName = entry?.FileName ?? string.Empty,
                FullDosPath = entry?.FullDosPath ?? string.Empty,
                EncodingLabel = "CP437",
                ByteLength = raw.Length,
                TotalLineCount = lines.Length,
                IsTruncated = truncated,
                FullText = decoded,
                Lines = lines
            };
        }

        private static bool LooksLikeRetroImage(byte[] data)
        {
            if (data == null || data.Length < 4) return false;
            // Mode 13h full-screen raw or BSAVE-headed capture (63,999..65,543 bytes)
            if (data.Length >= 63999 && data.Length <= 65543) return true;
            // MS-DOS BSAVE header byte 0xFD
            if (data.Length >= 11 && data[0] == 0xFD) return true;
            return QBasicImageEncoder.TryDecodeSprite(data, 13, 8, false, out _, out _, out _, out _);
        }

        private static bool LooksLikeTextBytes(byte[] data)
        {
            int sampleLen = Math.Min(data.Length, 4096);
            int controlCount = 0;
            for (int i = 0; i < sampleLen; i++)
            {
                byte b = data[i];
                if (b == 0) return false;
                if (b < 32 && b != 9 && b != 10 && b != 13 && b != 26)
                {
                    controlCount++;
                }
            }
            return controlCount * 20 <= sampleLen; // <= 5% unexpected control chars
        }
    }
}
