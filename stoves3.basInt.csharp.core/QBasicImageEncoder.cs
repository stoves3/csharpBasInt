using System;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// Decodes QBasic binary sprite/VRAM image buffers (GET/PUT sprites, BSAVE/BLOAD payloads,
    /// and raw 320x200 VGA Mode 13h buffers) into compact 8-bit paletted BMP data URLs using
    /// the live virtual VGA/EGA/CGA palette. Zero external dependencies.
    /// </summary>
    public static class QBasicImageEncoder
    {
        public static bool TryDecodeSprite(
            byte[] data,
            int screenMode,
            int bitDepthBpp,
            bool isFourPlane,
            out int width,
            out int height,
            out string formatLabel,
            out byte[] indexedPixels)
        {
            width = 0;
            height = 0;
            formatLabel = "Raw binary";
            indexedPixels = null;

            if (data == null || data.Length < 4) return false;

            // Raw 320x200 Mode 13h screen capture or full 64 KB sprite sheet (BLOAD/BSAVE to &HA000 or EMS page, with optional 7-byte BSAVE header).
            // Also accepts 63,999-byte payloads produced by the common QBasic off-by-one idiom: BSAVE file$, 0, 319 + (199 * 320).
            // Do NOT swallow in-memory GET/PUT buffers (e.g. REDIM Buffer(32001) = 64,004 B with 4-byte header 2560x187 = 320x187).
            if (data.Length >= 63999 && data.Length <= 65543)
            {
                bool hasBsaveHeader = data.Length >= 7 && data[0] == 0xFD;
                int off = hasBsaveHeader ? 7 : 0;
                int availPageBytes = data.Length - off;
                bool looksLikeMode13GetHeader = false;
                if (!hasBsaveHeader && data.Length != 64000 && data.Length != 63999 && (screenMode == 13 || bitDepthBpp >= 8))
                {
                    int hdrRawW = data[0] | (data[1] << 8);
                    int hdrH = data[2] | (data[3] << 8);
                    if (hdrRawW >= 8 && (hdrRawW % 8 == 0))
                    {
                        int hdrW = hdrRawW / 8;
                        looksLikeMode13GetHeader = hdrW > 0 && hdrW <= 512 && hdrH > 0 && hdrH < 200 && (4 + (long)hdrW * hdrH) <= data.Length;
                    }
                }
                if (!looksLikeMode13GetHeader && availPageBytes >= 63999)
                {
                    width = 320;
                    height = 200;
                    formatLabel = availPageBytes == 63999 ? "320×200 8bpp VGA Page (63,999 B)" : "320×200 8bpp VGA Page";
                    indexedPixels = new byte[64000];
                    System.Buffer.BlockCopy(data, off, indexedPixels, 0, Math.Min(64000, availPageBytes));
                    return true;
                }
            }

            // Strip optional 7-byte MS-DOS BSAVE header if present
            int start = 0;
            if (data.Length >= 11 && data[0] == 0xFD)
            {
                int declaredLen = data[5] | (data[6] << 8);
                if (declaredLen > 0 && declaredLen <= data.Length - 7)
                    start = 7;
            }

            int avail = data.Length - start;
            if (avail < 4) return false;

            int rawW = data[start] | (data[start + 1] << 8);
            int h = data[start + 2] | (data[start + 3] << 8);
            if (rawW <= 0 || h <= 0 || rawW > 4096 || h > 512) return false;

            int payloadLen = avail - 4;
            int payloadStart = start + 4;

            // 1) Try 8bpp packed (SCREEN 13 stores width in bits = w * 8, some tools store plain w)
            if (screenMode == 13 || bitDepthBpp >= 8)
            {
                int w = (screenMode == 13 && rawW >= 8 && (rawW % 8 == 0)) ? rawW / 8 : rawW;
                if (w > 0 && w <= 512 && h <= 512 && (long)w * h <= payloadLen && (long)w * h > 0)
                {
                    width = w;
                    height = h;
                    formatLabel = "8bpp packed (SCR 13)";
                    indexedPixels = new byte[w * h];
                    System.Buffer.BlockCopy(data, payloadStart, indexedPixels, 0, w * h);
                    return true;
                }
            }

            // 2) Try 4-plane EGA/VGA planar (SCREEN 7/8/9/12)
            if (isFourPlane || bitDepthBpp == 4)
            {
                int w = rawW;
                int planeBytes = (w + 7) / 8;
                int rowStride = planeBytes * 4;
                if (w > 0 && w <= 640 && h <= 480 && (long)h * rowStride <= payloadLen && (long)h * rowStride > 0)
                {
                    width = w;
                    height = h;
                    formatLabel = "4-plane EGA/VGA (4bpp)";
                    indexedPixels = new byte[w * h];
                    for (int y = 0; y < h; y++)
                    {
                        int rowSrc = payloadStart + y * rowStride;
                        int rowDst = y * w;
                        for (int x = 0; x < w; x++)
                        {
                            int byteOff = x >> 3;
                            int bitMask = 0x80 >> (x & 7);
                            byte c = 0;
                            if ((data[rowSrc + byteOff] & bitMask) != 0) c |= 1;
                            if ((data[rowSrc + planeBytes + byteOff] & bitMask) != 0) c |= 2;
                            if ((data[rowSrc + 2 * planeBytes + byteOff] & bitMask) != 0) c |= 4;
                            if ((data[rowSrc + 3 * planeBytes + byteOff] & bitMask) != 0) c |= 8;
                            indexedPixels[rowDst + x] = c;
                        }
                    }
                    return true;
                }
            }

            // 3) Try 2bpp CGA (SCREEN 1)
            if (bitDepthBpp == 2)
            {
                int w = (rawW >= 2 && (rawW % 2 == 0)) ? rawW / 2 : rawW;
                int rowBytes = (w * 2 + 7) / 8;
                if (w > 0 && w <= 320 && h <= 200 && (long)h * rowBytes <= payloadLen && (long)h * rowBytes > 0)
                {
                    width = w;
                    height = h;
                    formatLabel = "2bpp CGA (SCR 1)";
                    indexedPixels = new byte[w * h];
                    for (int y = 0; y < h; y++)
                    {
                        int rowSrc = payloadStart + y * rowBytes;
                        int rowDst = y * w;
                        for (int x = 0; x < w; x++)
                        {
                            int shift = 6 - ((x & 3) * 2);
                            indexedPixels[rowDst + x] = (byte)((data[rowSrc + (x >> 2)] >> shift) & 0x03);
                        }
                    }
                    return true;
                }
            }

            // 4) Try 1bpp monochrome
            if (bitDepthBpp == 1)
            {
                int w = rawW;
                int rowBytes = (w + 7) / 8;
                if (w > 0 && w <= 640 && h <= 480 && (long)h * rowBytes <= payloadLen && (long)h * rowBytes > 0)
                {
                    width = w;
                    height = h;
                    formatLabel = "1bpp mono";
                    indexedPixels = new byte[w * h];
                    for (int y = 0; y < h; y++)
                    {
                        int rowSrc = payloadStart + y * rowBytes;
                        int rowDst = y * w;
                        for (int x = 0; x < w; x++)
                        {
                            indexedPixels[rowDst + x] = (byte)((data[rowSrc + (x >> 3)] & (0x80 >> (x & 7))) != 0 ? 15 : 0);
                        }
                    }
                    return true;
                }
            }

            // Fallback: if payload matches 8bpp packed even while currently in text mode (e.g. BLOAD before SCREEN 13)
            int fallbackW = (rawW >= 8 && (rawW % 8 == 0)) ? rawW / 8 : rawW;
            if (fallbackW > 0 && fallbackW <= 320 && h <= 200 && (long)fallbackW * h == payloadLen)
            {
                width = fallbackW;
                height = h;
                formatLabel = "8bpp packed (inferred)";
                indexedPixels = new byte[fallbackW * h];
                System.Buffer.BlockCopy(data, payloadStart, indexedPixels, 0, fallbackW * h);
                return true;
            }

            // Generic square/tile raw byte visualization for non-headered binary image files (e.g., .BIN/.DAT tile dumps)
            return false;
        }

        public static string EncodeIndexedBmpDataUrl(byte[] indexedPixels, int width, int height, byte[] paletteRgb)
        {
            if (indexedPixels == null || width <= 0 || height <= 0 || paletteRgb == null || paletteRgb.Length < 768)
                return null;

            // 8-bit uncompressed top-down BMP (negative height) with 256-entry BGRA palette
            int stride = (width + 3) & ~3;
            int pixelDataSize = stride * height;
            const int headerSize = 54;
            const int paletteBytes = 256 * 4;
            int fileSize = headerSize + paletteBytes + pixelDataSize;

            byte[] bmp = new byte[fileSize];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            WriteInt32(bmp, 2, fileSize);
            WriteInt32(bmp, 10, headerSize + paletteBytes);

            // BITMAPINFOHEADER (40 bytes)
            WriteInt32(bmp, 14, 40);
            WriteInt32(bmp, 18, width);
            WriteInt32(bmp, 22, -height); // top-down
            bmp[26] = 1; // planes
            bmp[28] = 8; // bpp
            WriteInt32(bmp, 34, pixelDataSize);
            WriteInt32(bmp, 46, 256); // colors used

            // Palette (BGRA)
            int pDst = headerSize;
            for (int i = 0; i < 256; i++)
            {
                int pSrc = i * 3;
                bmp[pDst++] = paletteRgb[pSrc + 2]; // B
                bmp[pDst++] = paletteRgb[pSrc + 1]; // G
                bmp[pDst++] = paletteRgb[pSrc];     // R
                bmp[pDst++] = 0;
            }

            // Pixels
            int dstBase = headerSize + paletteBytes;
            for (int y = 0; y < height; y++)
            {
                int srcOff = y * width;
                int dstOff = dstBase + y * stride;
                int copy = Math.Min(width, indexedPixels.Length - srcOff);
                if (copy > 0)
                    System.Buffer.BlockCopy(indexedPixels, srcOff, bmp, dstOff, copy);
            }

            return "data:image/bmp;base64," + Convert.ToBase64String(bmp);
        }

        private static void WriteInt32(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }
    }
}
