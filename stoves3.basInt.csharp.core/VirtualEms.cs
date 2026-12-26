using System;
using System.Collections.Generic;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// Expanded Memory Manager (LIM EMS 4.0) emulation: 16 KB logical pages, a 64 KB page frame at D000h made of
    /// four physical pages, and the INT 67h functions used by DOS-era games (status, frame segment, allocate, map, free).
    /// </summary>
    public sealed class VirtualEms
    {
        public const int FrameSegment = 0xD000;
        public const int PageSize = 16384;
        public const int TotalPages = 256; // 4 MB
        public const int DeviceSegment = 0xC700;

        private readonly object _lock = new();
        private readonly Dictionary<int, List<byte[]>> _handles = new();
        private readonly int[] _mappedHandle = { -1, -1, -1, -1 };
        private readonly int[] _mappedPage = { -1, -1, -1, -1 };
        private int _nextHandle = 1;

        public int FreePages { get { lock (_lock) { int used = 0; foreach (var h in _handles.Values) used += h.Count; return TotalPages - used; } } }

        public void Reset() { lock (_lock) { _handles.Clear(); for (int i = 0; i < 4; i++) { _mappedHandle[i] = -1; _mappedPage[i] = -1; } _nextHandle = 1; } }

        public static bool IsFrameAddress(int physical) => physical >= 0xD0000 && physical < 0xE0000;

        public byte Read(int physical)
        {
            int rel = physical - 0xD0000; int phys = rel >> 14; if (phys > 3) return 0;
            lock (_lock)
            {
                if (_mappedHandle[phys] < 0 || !_handles.TryGetValue(_mappedHandle[phys], out var pages)) return 0;
                int lp = _mappedPage[phys]; if (lp < 0 || lp >= pages.Count) return 0;
                return pages[lp][rel & (PageSize - 1)];
            }
        }

        public void Write(int physical, byte value)
        {
            int rel = physical - 0xD0000; int phys = rel >> 14; if (phys > 3) return;
            lock (_lock)
            {
                if (_mappedHandle[phys] < 0 || !_handles.TryGetValue(_mappedHandle[phys], out var pages)) return;
                int lp = _mappedPage[phys]; if (lp < 0 || lp >= pages.Count) return;
                pages[lp][rel & (PageSize - 1)] = value;
            }
        }

        public void ReadBlock(int physical, byte[] dst, int dstOffset, int length)
        {
            if (dst == null || length <= 0) return;
            int rel = physical - 0xD0000;
            int copied = 0;
            lock (_lock)
            {
                while (copied < length)
                {
                    int curRel = rel + copied;
                    if ((uint)curRel >= 0x10000) { Array.Clear(dst, dstOffset + copied, length - copied); return; }
                    int phys = curRel >> 14;
                    int pageOff = curRel & (PageSize - 1);
                    int chunk = Math.Min(length - copied, PageSize - pageOff);
                    if (_mappedHandle[phys] >= 0 && _handles.TryGetValue(_mappedHandle[phys], out var pages))
                    {
                        int lp = _mappedPage[phys];
                        if (lp >= 0 && lp < pages.Count)
                        {
                            System.Buffer.BlockCopy(pages[lp], pageOff, dst, dstOffset + copied, chunk);
                            copied += chunk;
                            continue;
                        }
                    }
                    Array.Clear(dst, dstOffset + copied, chunk);
                    copied += chunk;
                }
            }
        }

        public void WriteBlock(int physical, byte[] src, int srcOffset, int length)
        {
            if (src == null || length <= 0) return;
            int rel = physical - 0xD0000;
            int copied = 0;
            lock (_lock)
            {
                while (copied < length)
                {
                    int curRel = rel + copied;
                    if ((uint)curRel >= 0x10000) return;
                    int phys = curRel >> 14;
                    int pageOff = curRel & (PageSize - 1);
                    int chunk = Math.Min(length - copied, PageSize - pageOff);
                    if (_mappedHandle[phys] >= 0 && _handles.TryGetValue(_mappedHandle[phys], out var pages))
                    {
                        int lp = _mappedPage[phys];
                        if (lp >= 0 && lp < pages.Count)
                        {
                            System.Buffer.BlockCopy(src, srcOffset + copied, pages[lp], pageOff, chunk);
                        }
                    }
                    copied += chunk;
                }
            }
        }

        public (int Handle, int LogicalPage) GetMappedPage(int physicalPage = 0)
        {
            if ((uint)physicalPage > 3) return (-1, -1);
            lock (_lock)
            {
                return (_mappedHandle[physicalPage], _mappedPage[physicalPage]);
            }
        }

        public bool TryReadLogicalBlock(int handle, int startLogicalPage, byte[] dst, int length)
        {
            if (handle < 0 || startLogicalPage < 0 || dst == null || length <= 0) return false;
            lock (_lock)
            {
                if (!_handles.TryGetValue(handle, out var pages)) return false;
                if (startLogicalPage >= pages.Count) return false;
                int copied = 0;
                int lp = startLogicalPage;
                while (copied < length && lp < pages.Count)
                {
                    int chunk = Math.Min(PageSize, length - copied);
                    System.Buffer.BlockCopy(pages[lp], 0, dst, copied, chunk);
                    copied += chunk;
                    lp++;
                }
                if (copied < length) Array.Clear(dst, copied, length - copied);
                return copied > 0;
            }
        }

        /// <summary>Services INT 67h. Registers are passed by ref; returns true if the function was recognized.</summary>
        public void Int67(ref int ax, ref int bx, ref int dx)
        {
            int ah = (ax >> 8) & 0xFF; int al = ax & 0xFF;
            lock (_lock)
            {
                int status = 0;
                switch (ah)
                {
                    case 0x40: break; // get status
                    case 0x41: bx = FrameSegment; break; // page frame segment
                    case 0x42: bx = FreePages; dx = TotalPages; break; // unallocated / total pages
                    case 0x43: // allocate pages
                    {
                        int n = bx & 0xFFFF;
                        if (n == 0) { status = 0x89; break; }
                        if (n > FreePages) { status = (n > TotalPages) ? 0x87 : 0x88; break; }
                        var list = new List<byte[]>(n); for (int i = 0; i < n; i++) list.Add(new byte[PageSize]);
                        int h = _nextHandle++; _handles[h] = list; dx = h; break;
                    }
                    case 0x44: // map/unmap handle page: AL=physical page, BX=logical page (0xFFFF = unmap), DX=handle
                    {
                        int phys = al; if (phys > 3) { status = 0x8B; break; }
                        if ((bx & 0xFFFF) == 0xFFFF) { _mappedHandle[phys] = -1; _mappedPage[phys] = -1; break; }
                        if (!_handles.TryGetValue(dx & 0xFFFF, out var pages)) { status = 0x83; break; }
                        if ((bx & 0xFFFF) >= pages.Count) { status = 0x8A; break; }
                        _mappedHandle[phys] = dx & 0xFFFF; _mappedPage[phys] = bx & 0xFFFF; break;
                    }
                    case 0x45: // deallocate
                    {
                        int h = dx & 0xFFFF; if (!_handles.Remove(h)) { status = 0x83; break; }
                        for (int i = 0; i < 4; i++) if (_mappedHandle[i] == h) { _mappedHandle[i] = -1; _mappedPage[i] = -1; }
                        break;
                    }
                    case 0x46: ax = (ax & 0xFF00) | 0x40; return; // version 4.0
                    case 0x4B: bx = _handles.Count; break;
                    case 0x4C: { int h = dx & 0xFFFF; if (_handles.TryGetValue(h, out var p)) bx = p.Count; else status = 0x83; break; }
                    default: status = 0x84; break;
                }
                ax = (status << 8) | al;
            }
        }
    }
}
