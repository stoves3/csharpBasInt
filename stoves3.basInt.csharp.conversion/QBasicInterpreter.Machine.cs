using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    public partial class QBasicInterpreter
    {
        private sealed class DosInt21File
        {
            public string DosPath;
            public List<byte> Data;
            public int Position;
            public bool Dirty;
        }

        private readonly Dictionary<int, DosInt21File> _dosInt21Handles = new();
        private int _nextDosInt21Handle = 5;
        private readonly Dictionary<string, int> _dgroupSlotCapacity = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _dgroupLastString = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string ArrName, int Index), (int Offset, int Capacity, string LastValue)> _dgroupArr1DCache = new();
        private X86Cpu _reusableCpu;
        private readonly int[] _callAbsArgBuf = new int[16];
        private int _cachedArrSeg = -1;
        private ArrayStorage _cachedArr;
        private int _cachedArrSeg2 = -1;
        private ArrayStorage _cachedArr2;

        private void ClearArraySegmentCache()
        {
            _cachedArrSeg = -1;
            _cachedArr = null;
            _cachedArrSeg2 = -1;
            _cachedArr2 = null;
        }

        private void ResetMachineState()
        {
            _dosInt21Handles.Clear();
            _nextDosInt21Handle = 5;
            _dgroupSlotCapacity.Clear();
            _dgroupLastString.Clear();
            _dgroupArr1DCache.Clear();
            ClearArraySegmentCache();
            _memory.Audio.Sink = _host.AudioSink;
        }

        private byte MemRead8(int seg, int off)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            if (s == _cachedArrSeg && _cachedArr != null)
                return _cachedArr.ReadRawByte(o);
            if (s == _cachedArrSeg2 && _cachedArr2 != null)
                return _cachedArr2.ReadRawByte(o);
            // Fast path: DGROUP (0x5000) and x86 stacks (0x8D00 / 0x8F00) are plain conventional RAM
            if (s == 0x5000 || s == 0x8F00 || s == 0x8D00)
                return _memory.ReadRamByteDirect((s << 4) + o);
            if (s != 0xA000 && s != 0xD000 &&
                _segmentToArray.TryGetValue(s, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
            {
                _cachedArrSeg2 = _cachedArrSeg;
                _cachedArr2 = _cachedArr;
                _cachedArrSeg = s;
                _cachedArr = arr;
                return arr.ReadRawByte(o);
            }
            return _memory.ReadByte(s, o, _host);
        }

        private void MemWrite8(int seg, int off, byte val)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            if (s == _cachedArrSeg && _cachedArr != null)
            {
                _cachedArr.WriteRawByte(o, val);
                return;
            }
            if (s == _cachedArrSeg2 && _cachedArr2 != null)
            {
                _cachedArr2.WriteRawByte(o, val);
                return;
            }
            if (s != 0x5000 && s != 0x8F00 && s != 0x8D00 && s != 0xA000 && s != 0xD000 &&
                _segmentToArray.TryGetValue(s, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
            {
                _cachedArrSeg2 = _cachedArrSeg;
                _cachedArr2 = _cachedArr;
                _cachedArrSeg = s;
                _cachedArr = arr;
                arr.WriteRawByte(o, val);
                return;
            }
            _memory.WriteByte(s, o, val, _host);
        }

        private void MemReadBlock(int seg, int off, byte[] dst, int len)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            if (s == 0xA000 && _host?.Screen != null)
            {
                var bytes = _host.Screen.ReadVideoMemory(o, len);
                System.Buffer.BlockCopy(bytes, 0, dst, 0, Math.Min(len, bytes.Length));
                if (bytes.Length < len) Array.Clear(dst, bytes.Length, len - bytes.Length);
                return;
            }
            int phys = PcMemoryMap.ToPhysicalAddress(s, o);
            if (VirtualEms.IsFrameAddress(phys) && VirtualEms.IsFrameAddress(phys + len - 1))
            {
                _memory.Ems.ReadBlock(phys, dst, 0, len);
                return;
            }
            if (_segmentToArray.TryGetValue(s, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
            {
                arr.ReadRawBlock(o, dst, len);
                return;
            }
            for (int i = 0; i < len; i++)
                dst[i] = MemRead8(s, (o + i) & 0xFFFF);
        }

        private void MemWriteBlock(int seg, int off, byte[] data, int len)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            if (s == 0xA000 && _host?.Screen != null)
            {
                byte[] slice = len == data.Length ? data : data[..len];
                _host.Screen.WriteVideoMemory(o, slice);
                return;
            }
            int phys = PcMemoryMap.ToPhysicalAddress(s, o);
            if (VirtualEms.IsFrameAddress(phys) && VirtualEms.IsFrameAddress(phys + len - 1))
            {
                _memory.Ems.WriteBlock(phys, data, 0, len);
                if (len >= 64000)
                {
                    var (emsH, emsLp) = _memory.Ems.GetMappedPage(o >> 14);
                    if (emsH >= 0 && emsLp >= 0)
                        MarkEmsImageDirty(emsH, emsLp, len);
                }
                return;
            }
            if (_segmentToArray.TryGetValue(s, out var arrName) && _arrays.TryGetValue(arrName, out var arr))
            {
                arr.WriteRawBlock(o, data, len);
                if (len >= 64000)
                    MarkArrayImageDirty(arrName, s, o, len);
                return;
            }
            for (int i = 0; i < len; i++)
                MemWrite8(s, (o + i) & 0xFFFF, data[i]);
        }

        private X86Cpu CreateCpu() => new()
        {
            DirectRam = _memory.RawRam,
            Read8 = MemRead8,
            Write8 = MemWrite8,
            ReadBlock = MemReadBlock,
            WriteBlock = MemWriteBlock,
            InPort = p => _memory.HandleInPort(p, _host),
            OutPort = (p, v) => _memory.HandleOutPort(p, (byte)(v & 0xFF), _host.Screen),
            GetVector = n => _memory.GetInterruptVector((byte)n),
            SoftwareInterrupt = HandleCpuSoftwareInterrupt
        };

        private X86Cpu GetReusableCpu()
        {
            if (_reusableCpu == null)
            {
                _reusableCpu = CreateCpu();
            }
            else
            {
                _reusableCpu.ResetState();
                _reusableCpu.MaxInstructions = 60_000_000;
            }
            return _reusableCpu;
        }

        private bool HandleCpuSoftwareInterrupt(X86Cpu cpu, int intNum)
        {
            int n = intNum & 0xFF;
            var (vecSeg, _) = _memory.GetInterruptVector((byte)n);

            // If the program hooked this vector with its own real-mode ISR in RAM, run it via the CPU IVT.
            bool isBuiltInVector = vecSeg == 0 || vecSeg == 0xF000 || vecSeg == 0xC000 || vecSeg == 0x0070 ||
                                   vecSeg == 0xC800 || vecSeg == VirtualEms.DeviceSegment || vecSeg == SbMidiDriverImage.Segment;
            if (!isBuiltInVector && n != 0x21 && n != 0x33 && n != 0x67 && n != 0x80)
                return false;

            DispatchSoftwareInterrupt(
                n,
                ref cpu.AX, ref cpu.BX, ref cpu.CX, ref cpu.DX,
                ref cpu.BP, ref cpu.SI, ref cpu.DI, ref cpu.Flags,
                ref cpu.DS, ref cpu.ES);
            return true;
        }

        private void ExecuteCallAbsolute(IReadOnlyList<BasExpr> args, ExecutionFrame callerFrame)
        {
            if (args.Count == 0) return;
            int entryOffset = EvalExpr(args[^1], callerFrame).AsInt() & 0xFFFF;

            int argCount = args.Count - 1;
            int[] pushedWords = argCount <= _callAbsArgBuf.Length ? _callAbsArgBuf : new int[argCount];
            List<(int TempOff, string VarName, string ArrName, int[] Indices)> writebacks = null;
            int tempBase = 0x0400; // Scratch area in DGROUP (0x5000) below _nextDgroupOffset (0x2000)

            for (int i = 0; i < argCount; i++)
            {
                var arg = args[i];
                if (arg is ByValExpr bv)
                {
                    pushedWords[i] = EvalExpr(bv.Inner, callerFrame).AsInt() & 0xFFFF;
                    continue;
                }

                int tempOff = tempBase + i * 4;
                int val = EvalExpr(arg, callerFrame).AsInt();
                _memory.WriteByte(0x5000, tempOff, (byte)(val & 0xFF), _host);
                _memory.WriteByte(0x5000, tempOff + 1, (byte)((val >> 8) & 0xFF), _host);
                pushedWords[i] = tempOff;

                if (arg is VariableExpr ve)
                {
                    writebacks ??= new List<(int, string, string, int[])>(4);
                    writebacks.Add((tempOff, ve.Name, null, null));
                }
                else if (arg is CallOrArrayExpr ae && _arrays.ContainsKey(ae.Name))
                {
                    writebacks ??= new List<(int, string, string, int[])>(4);
                    int[] indices = ae.Arguments.Select(a => EvalExpr(a, callerFrame).AsInt()).ToArray();
                    writebacks.Add((tempOff, null, ae.Name, indices));
                }
            }

            var cpu = GetReusableCpu();
            cpu.DS = 0x5000;
            cpu.ES = 0x5000;
            // Stack top at 8F00:FFFE (phys 9EFFE) — safely in conventional RAM below VGA VRAM (A0000h-AFFFFh).
            if (!cpu.CallFar(_currentDefSeg, entryOffset, 0x8F00, 0xFFFE, pushedWords, argCount))
                throw new InvalidOperationException(cpu.LastError ?? $"CALL ABSOLUTE(&H{entryOffset:X4}) failed.");

            if (argCount == 6 && writebacks == null)
            {
                RecordSlicedSpriteIfValid(
                    pushedWords[0], pushedWords[1],
                    pushedWords[2], pushedWords[3],
                    pushedWords[4], pushedWords[5]);
            }

            if (writebacks != null)
            {
                foreach (var wb in writebacks)
                {
                    int lo = _memory.ReadRamByteDirect(0x50000 + wb.TempOff);
                    int hi = _memory.ReadRamByteDirect(0x50000 + wb.TempOff + 1);
                    short sVal = unchecked((short)(lo | (hi << 8)));
                    if (wb.VarName != null)
                    {
                        var cur = GetVariable(wb.VarName, callerFrame);
                        if (cur.IsNumeric)
                            SetVariable(wb.VarName, QBasicValue.FromNumber(sVal, cur.DataType), callerFrame);
                    }
                    else if (wb.ArrName != null && _arrays.TryGetValue(wb.ArrName, out var arr) && arr.ElementType != QBasicDataType.String)
                    {
                        SetArrayElement(wb.ArrName, wb.Indices, QBasicValue.FromNumber(sVal, arr.ElementType));
                    }
                }
            }
        }

        private void PumpIrq()
        {
            if (!_memory.HasRawIsr9 || !_memory.HasPendingIrq1) return;
            if (!_memory.TryGetCustomIsr9(out int seg, out int off)) return;
            int count = 0;
            while (count++ < 16 && _memory.TryDequeueIrq1(out byte sc))
            {
                var cpu = CreateCpu();
                cpu.InPort = p => p == 0x60 ? sc : _memory.HandleInPort(p, _host);
                cpu.MaxInstructions = 50_000;
                // Stack top at 8D00:FFFE (phys 9CFFE) — safely below CallFar stack and VGA VRAM.
                cpu.RunInterrupt(seg, off, 0x8D00, 0xFFFE);
            }
        }

        private int BindStringArrayElement1DToDgroup(string arrName, int index)
        {
            string key = CanonicalVarKey(arrName);
            string currentVal = GetArrayElement1D(arrName, index).AsString();
            int byteLen = currentVal.Length;
            var cacheKey = (key, index);

            int offset;
            bool unchanged = false;
            lock (_stateLock)
            {
                if (_dgroupArr1DCache.TryGetValue(cacheKey, out var cached) && byteLen + 1 <= cached.Capacity)
                {
                    offset = cached.Offset;
                    if (ReferenceEquals(cached.LastValue, currentVal))
                    {
                        unchanged = true;
                    }
                    else
                    {
                        _dgroupArr1DCache[cacheKey] = (offset, cached.Capacity, currentVal);
                    }
                }
                else
                {
                    int alloc = Math.Max(64, ((byteLen + 16) / 16) * 16);
                    offset = _nextDgroupOffset;
                    _nextDgroupOffset += alloc;
                    _dgroupArr1DCache[cacheKey] = (offset, alloc, currentVal);
                }
            }

            if (!unchanged)
            {
                byte[] raw = QBasicLibrary.StringToFixedBytes(currentVal, byteLen);
                _memory.WriteRamBlock(0x5000, offset, raw, raw.Length);
                _memory.WriteByte(0x5000, offset + raw.Length, 0, _host);
            }
            return offset;
        }

        private int BindStringArrayElementToDgroup(string arrName, int[] indices)
        {
            if (indices.Length == 1)
                return BindStringArrayElement1DToDgroup(arrName, indices[0]);
            string key = CanonicalVarKey(arrName);
            string idxKey = string.Join(",", indices);
            string bindingKey = $"ARR:{key}[{idxKey}]";
            string currentVal = GetArrayElement(arrName, indices).AsString();
            int byteLen = currentVal.Length;

            int offset;
            bool unchanged = false;
            lock (_stateLock)
            {
                if (_varToDgroupOffset.TryGetValue(bindingKey, out offset) &&
                    (!_dgroupSlotCapacity.TryGetValue(bindingKey, out int cap) || byteLen + 1 <= cap))
                {
                    if (_dgroupLastString.TryGetValue(bindingKey, out var prevStr) && ReferenceEquals(prevStr, currentVal))
                    {
                        unchanged = true;
                    }
                    else
                    {
                        _dgroupLastString[bindingKey] = currentVal;
                    }
                }
                else
                {
                    int alloc = Math.Max(64, ((byteLen + 16) / 16) * 16);
                    offset = _nextDgroupOffset;
                    _nextDgroupOffset += alloc;
                    _varToDgroupOffset[bindingKey] = offset;
                    _dgroupSlotCapacity[bindingKey] = alloc;
                    _dgroupLastString[bindingKey] = currentVal;
                }
            }

            if (!unchanged)
            {
                byte[] raw = QBasicLibrary.StringToFixedBytes(currentVal, byteLen);
                _memory.WriteRamBlock(0x5000, offset, raw, raw.Length);
                _memory.WriteByte(0x5000, offset + raw.Length, 0, _host);
            }
            return offset;
        }

        private bool TryExecuteInt21hFileIo(int ah, int al, ref int ax, ref int bx, ref int cx, ref int dx, ref int flags, int effectiveDs)
        {
            switch (ah)
            {
                case 0x3C: // Create or truncate file (DS:DX = ASCIIZ)
                {
                    string name = ReadAsciiZFromMemory(effectiveDs, dx & 0xFFFF);
                    int handle = _nextDosInt21Handle++;
                    _dosInt21Handles[handle] = new DosInt21File
                    {
                        DosPath = name,
                        Data = new List<byte>(),
                        Position = 0,
                        Dirty = true
                    };
                    ax = handle;
                    flags &= ~1;
                    return true;
                }

                case 0x3D: // Open existing file (DS:DX = ASCIIZ)
                {
                    string name = ReadAsciiZFromMemory(effectiveDs, dx & 0xFFFF);
                    if (!_host.FileSystem.TryGetFile(name, out var entry))
                    {
                        ax = 2; // File not found
                        flags |= 1;
                        return true;
                    }
                    int handle = _nextDosInt21Handle++;
                    _dosInt21Handles[handle] = new DosInt21File
                    {
                        DosPath = entry.FullDosPath,
                        Data = new List<byte>(entry.Content ?? Array.Empty<byte>()),
                        Position = 0,
                        Dirty = false
                    };
                    ax = handle;
                    flags &= ~1;
                    return true;
                }

                case 0x3E: // Close file (BX = handle)
                {
                    if (_dosInt21Handles.TryGetValue(bx & 0xFFFF, out var f))
                    {
                        if (f.Dirty)
                            _host.FileSystem.WriteFile(f.DosPath, f.Data.ToArray());
                        _dosInt21Handles.Remove(bx & 0xFFFF);
                        flags &= ~1;
                    }
                    else
                    {
                        ax = 6; // Invalid handle
                        flags |= 1;
                    }
                    return true;
                }

                case 0x3F: // Read from file (BX = handle, CX = count, DS:DX = buffer)
                {
                    if (!_dosInt21Handles.TryGetValue(bx & 0xFFFF, out var f))
                    {
                        ax = 6;
                        flags |= 1;
                        return true;
                    }
                    int count = cx & 0xFFFF;
                    int avail = Math.Max(0, f.Data.Count - f.Position);
                    int toRead = Math.Min(count, avail);
                    int startPos = f.Position;
                    int destOff = dx & 0xFFFF;
                    for (int i = 0; i < toRead; i++)
                        MemWrite8(effectiveDs, (destOff + i) & 0xFFFF, f.Data[f.Position + i]);
                    f.Position += toRead;
                    if (toRead > 0 && !string.IsNullOrWhiteSpace(f.DosPath))
                    {
                        string shortName = System.IO.Path.GetFileName(f.DosPath);
                        if (string.IsNullOrEmpty(shortName)) shortName = f.DosPath;
                        string srcLabel = startPos > 0 ? $"{shortName} @ {startPos:X}h" : shortName;
                        int physDest = PcMemoryMap.ToPhysicalAddress(effectiveDs, destOff);
                        lock (_stateLock)
                        {
                            if (VirtualEms.IsFrameAddress(physDest))
                            {
                                var (emsH, emsLp) = _memory.Ems.GetMappedPage(Math.Max(0, destOff >> 14));
                                if (emsH >= 0 && emsLp >= 0)
                                    _emsPageSourceLabels[(emsH, emsLp)] = srcLabel;
                            }
                            else
                            {
                                _memRangeSources[(effectiveDs & 0xFFFF, destOff)] = srcLabel;
                            }
                        }
                    }
                    ax = toRead;
                    flags &= ~1;
                    return true;
                }

                case 0x40: // Write to file (BX = handle, CX = count, DS:DX = buffer)
                {
                    if (!_dosInt21Handles.TryGetValue(bx & 0xFFFF, out var f))
                    {
                        ax = 6;
                        flags |= 1;
                        return true;
                    }
                    int count = cx & 0xFFFF;
                    int srcOff = dx & 0xFFFF;
                    while (f.Data.Count < f.Position + count) f.Data.Add(0);
                    for (int i = 0; i < count; i++)
                        f.Data[f.Position + i] = MemRead8(effectiveDs, (srcOff + i) & 0xFFFF);
                    f.Position += count;
                    f.Dirty = true;
                    ax = count;
                    flags &= ~1;
                    return true;
                }

                case 0x42: // Move file pointer (BX = handle, AL = origin, CX:DX = signed 32-bit offset)
                {
                    if (!_dosInt21Handles.TryGetValue(bx & 0xFFFF, out var f))
                    {
                        ax = 6;
                        flags |= 1;
                        return true;
                    }
                    int offset = unchecked((short)cx) << 16 | (dx & 0xFFFF);
                    int newPos = (al & 0xFF) switch
                    {
                        0 => offset,
                        1 => f.Position + offset,
                        2 => f.Data.Count + offset,
                        _ => f.Position
                    };
                    f.Position = Math.Max(0, newPos);
                    ax = f.Position & 0xFFFF;
                    dx = (f.Position >> 16) & 0xFFFF;
                    flags &= ~1;
                    return true;
                }
            }
            return false;
        }
    }
}
