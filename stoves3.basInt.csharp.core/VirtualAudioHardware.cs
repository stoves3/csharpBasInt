using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace stoves3.basInt.csharp.core
{
    /// <summary>Receives audio produced by the emulated sound hardware (implemented by the web/console host).</summary>
    public interface IAudioSink
    {
        /// <summary>Plays unsigned 8-bit mono PCM (Sound Blaster DMA single-cycle transfer).</summary>
        void PlayPcm8(byte[] samples, int sampleRate);
        void StopPcm();
        /// <summary>Starts (looping) playback of a parsed Standard MIDI File (SBMIDI driver).</summary>
        void PlayMidi(MidiSequence sequence);
        void StopMidi();
    }

    /// <summary>
    /// Emulated late-1990s MIDI-capable Sound Blaster 16-compatible audio subsystem:
    /// - DSP (reset/read/write/command ports at 2x4h-2xEh, DSP version 4.05, 8-bit single-cycle DMA PCM)
    /// - OPL2/OPL3 FM Synthesizer (ports 388h-38Bh and Sound Blaster mirrors 2x0h-2x3h / 2x8h-2x9h) with Timer 1/2 detection
    /// - MPU-401 MIDI UART interface (ports 330h-331h)
    /// - 8237 DMA controller subset (channels 0..3, page ports 87h/83h/81h/82h)
    /// - Resident SBMIDI driver state (INT 80h)
    /// </summary>
    public sealed class VirtualAudioHardware
    {
        private readonly object _lock = new();
        public Func<int, byte> ReadPhysical = p => 0;
        public Func<int, string> ResolveSourceLabel;
        public IAudioSink Sink;

        // ---- DSP (Sound Blaster 16) ----
        private readonly Queue<byte> _dspOut = new();
        private int _pendingCommand = -1, _paramsLeft;
        private readonly List<int> _params = new();
        private int _timeConstant = 131; // ~11 kHz default
        public bool SpeakerOn { get; private set; }
        private int _lastResetWrite;
        private readonly byte[] _mixer = new byte[256];
        private int _mixerIndex;

        // ---- OPL2/OPL3 FM Synthesizer (AdLib 388h-38Bh / SB 2x0h-2x3h, 2x8h-2x9h) ----
        private readonly byte[] _oplRegs = new byte[256];
        private readonly byte[] _oplRegsHigh = new byte[256];
        private int _oplIndex;
        private bool _oplSelectHigh;
        private byte _oplStatus;
        private int _oplT1Preset, _oplT2Preset;
        private bool _oplT1Mask, _oplT2Mask;
        private bool _oplT1Running, _oplT2Running;
        private long _oplT1StartTicks, _oplT2StartTicks;
        private int _oplT1Reads, _oplT2Reads;

        // ---- MPU-401 MIDI UART (330h data / 331h status & command) ----
        private readonly Queue<byte> _mpuIn = new();
        public bool MpuUartMode { get; private set; }

        // ---- 8237 DMA (channels 0..3) ----
        private readonly int[] _dmaAddr = new int[4], _dmaCount = new int[4], _dmaPage = new int[4], _dmaMode = new int[4];
        private readonly bool[] _dmaMasked = { true, true, true, true };
        private bool _dmaFlipFlop;
        private bool _countReadHigh;
        private int _lastActiveChannel = 1;

        // ---- playback state ----
        private DateTime _playStart;
        private double _playSeconds;
        private int _playTotal;
        private int _playChannel;
        private int _lastPlayAddress;
        private int _lastPlayLength;
        public bool PcmPlaying { get { lock (_lock) return _playTotal > 0 && (DateTime.UtcNow - _playStart).TotalSeconds < _playSeconds; } }
        public long PcmBytesPlayed { get; private set; }
        public int LastSampleRate { get; private set; }
        public int LastDmaChannel { get { lock (_lock) return _playChannel; } }
        public int LastDmaPhysicalAddress { get { lock (_lock) return _lastPlayAddress; } }
        public int LastDmaLength { get { lock (_lock) return _lastPlayLength; } }
        public int PcmEventCount { get; private set; }
        public string LastPcmSource { get; private set; }

        // ---- SBMIDI ----
        public int MidiSongSegment { get; private set; }
        public int MidiSongOffset { get; private set; }
        public bool MidiPlaying { get; private set; }
        public int MidiStartCount { get; private set; }
        public MidiSequence LastMidi { get; private set; }
        public string LastMidiSource { get; private set; }
        public List<int> ActiveMidiChannels { get; private set; } = new();
        public List<AudioEventEntry> RecentAudioEvents { get; } = new();

        public sealed class AudioEventEntry
        {
            public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
            public string Kind { get; init; } // "MIDI" or "SFX"
            public string Action { get; init; } // "PLAY", "STOP", "DMA"
            public string SourceLabel { get; init; } // e.g. "THEEND.MID" or "RESOURCE.BIN @ 12C2h"
            public string MemoryRef { get; init; } // "SEG:OFFh" or "DMA1 @ XXXXXh"
            public string ChannelsOrFormat { get; init; }
            public string Detail { get; init; }
            public int DurationMs { get; init; }
        }

        private void RecordAudioEventLocked(AudioEventEntry entry)
        {
            RecentAudioEvents.Add(entry);
            while (RecentAudioEvents.Count > 100) RecentAudioEvents.RemoveAt(0);
        }

        public static bool IsDspPort(int port) => port >= 0x210 && port <= 0x28F && ((port & 0xF) is 0x4 or 0x5 or 0x6 or 0xA or 0xC or 0xE);
        public static bool IsOplPort(int port) =>
            (port >= 0x388 && port <= 0x38B) ||
            (port >= 0x210 && port <= 0x28F && ((port & 0xF) is 0x0 or 0x1 or 0x2 or 0x3 or 0x8 or 0x9));
        public static bool IsMpuPort(int port) => port == 0x330 || port == 0x331;
        public static bool IsDmaPort(int port) => (port >= 0 && port <= 0x0F) || port == 0x81 || port == 0x82 || port == 0x83 || port == 0x87;

        public void Reset()
        {
            lock (_lock)
            {
                _dspOut.Clear(); _pendingCommand = -1; _paramsLeft = 0; _params.Clear();
                Array.Clear(_oplRegs, 0, _oplRegs.Length);
                Array.Clear(_oplRegsHigh, 0, _oplRegsHigh.Length);
                _oplIndex = 0; _oplSelectHigh = false; _oplStatus = 0;
                _oplT1Preset = _oplT2Preset = 0;
                _oplT1Mask = _oplT2Mask = false;
                _oplT1Running = _oplT2Running = false;
                _oplT1Reads = _oplT2Reads = 0;
                _mpuIn.Clear(); MpuUartMode = false;
                _playTotal = 0; _lastPlayAddress = 0; _lastPlayLength = 0; _dmaFlipFlop = false; _countReadHigh = false;
                PcmBytesPlayed = 0; LastSampleRate = 0; PcmEventCount = 0; LastPcmSource = null;
                MidiPlaying = false; MidiSongSegment = MidiSongOffset = 0; MidiStartCount = 0; LastMidi = null; LastMidiSource = null;
                ActiveMidiChannels = new List<int>();
                RecentAudioEvents.Clear();
                _mixer[0x22] = 0xCC; // Default SB master volume
                _mixer[0x04] = 0xCC; // Default SB voice volume
                _mixer[0x26] = 0xCC; // Default SB FM/MIDI volume
            }
        }

        public bool OutPort(int port, byte v)
        {
            lock (_lock)
            {
                if (IsOplPort(port))
                {
                    WriteOpl(port, v);
                    return true;
                }
                if (IsMpuPort(port))
                {
                    if (port == 0x331)
                    {
                        if (v == 0xFF) // Reset MPU-401
                        {
                            MpuUartMode = false;
                            _mpuIn.Clear();
                            _mpuIn.Enqueue(0xFE); // ACK
                        }
                        else if (v == 0x3F) // Enter UART mode
                        {
                            MpuUartMode = true;
                            _mpuIn.Enqueue(0xFE); // ACK
                        }
                    }
                    return true;
                }
                if (IsDspPort(port))
                {
                    switch (port & 0xF)
                    {
                        case 0x4: _mixerIndex = v; break;
                        case 0x5: _mixer[_mixerIndex & 0xFF] = v; break;
                        case 0x6:
                            if (v == 0 && _lastResetWrite == 1) { _dspOut.Clear(); _dspOut.Enqueue(0xAA); _pendingCommand = -1; _paramsLeft = 0; SpeakerOn = false; }
                            _lastResetWrite = v;
                            break;
                        case 0xC: WriteDsp(v); break;
                    }
                    return true;
                }
                if (!IsDmaPort(port)) return false;
                int ch;
                switch (port)
                {
                    case 0x0: case 0x2: case 0x4: case 0x6:
                        ch = port / 2; SetWord(ref _dmaAddr[ch], v); return true;
                    case 0x1: case 0x3: case 0x5: case 0x7:
                        ch = port / 2; SetWord(ref _dmaCount[ch], v); return true;
                    case 0x0A:
                        ch = v & 3; _dmaMasked[ch] = (v & 4) != 0; if (!_dmaMasked[ch]) _lastActiveChannel = ch; return true;
                    case 0x0B: _dmaMode[v & 3] = v; return true;
                    case 0x0C: _dmaFlipFlop = false; _countReadHigh = false; return true;
                    case 0x87: _dmaPage[0] = v; return true;
                    case 0x83: _dmaPage[1] = v; return true;
                    case 0x81: _dmaPage[2] = v; return true;
                    case 0x82: _dmaPage[3] = v; return true;
                }
                return true;
            }
        }

        private void WriteOpl(int port, byte v)
        {
            bool isAddrPort = port == 0x388 || port == 0x38A ||
                              (port >= 0x210 && port <= 0x28F && ((port & 0xF) is 0x0 or 0x2 or 0x8));
            if (isAddrPort)
            {
                _oplIndex = v;
                _oplSelectHigh = port == 0x38A || (port >= 0x210 && port <= 0x28F && (port & 0xF) == 0x2);
                return;
            }

            if (_oplSelectHigh)
            {
                _oplRegsHigh[_oplIndex & 0xFF] = v;
                return;
            }

            _oplRegs[_oplIndex & 0xFF] = v;
            switch (_oplIndex)
            {
                case 0x02:
                    _oplT1Preset = v;
                    break;
                case 0x03:
                    _oplT2Preset = v;
                    break;
                case 0x04:
                    if ((v & 0x80) != 0)
                    {
                        // Reset Timer 1/2 overflow & IRQ status flags
                        _oplStatus = 0;
                        _oplT1Running = false;
                        _oplT2Running = false;
                        _oplT1Reads = 0;
                        _oplT2Reads = 0;
                    }
                    else
                    {
                        _oplT1Mask = (v & 0x40) != 0;
                        _oplT2Mask = (v & 0x20) != 0;
                        if ((v & 0x01) != 0 && !_oplT1Mask)
                        {
                            _oplT1Running = true;
                            _oplT1StartTicks = Stopwatch.GetTimestamp();
                            _oplT1Reads = 0;
                        }
                        else if ((v & 0x01) == 0)
                        {
                            _oplT1Running = false;
                        }
                        if ((v & 0x02) != 0 && !_oplT2Mask)
                        {
                            _oplT2Running = true;
                            _oplT2StartTicks = Stopwatch.GetTimestamp();
                            _oplT2Reads = 0;
                        }
                        else if ((v & 0x02) == 0)
                        {
                            _oplT2Running = false;
                        }
                    }
                    break;
            }
        }

        private byte ReadOplStatus()
        {
            long now = Stopwatch.GetTimestamp();
            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            if (_oplT1Running && !_oplT1Mask)
            {
                _oplT1Reads++;
                double targetMs = Math.Max(0.08, (256 - _oplT1Preset) * 0.08);
                if (_oplT1Reads >= 4 || (now - _oplT1StartTicks) * ticksToMs >= targetMs)
                {
                    _oplStatus |= 0xC0; // IRQ (bit 7) + Timer 1 overflow (bit 6)
                }
            }

            if (_oplT2Running && !_oplT2Mask)
            {
                _oplT2Reads++;
                double targetMs = Math.Max(0.32, (256 - _oplT2Preset) * 0.32);
                if (_oplT2Reads >= 4 || (now - _oplT2StartTicks) * ticksToMs >= targetMs)
                {
                    _oplStatus |= 0xA0; // IRQ (bit 7) + Timer 2 overflow (bit 5)
                }
            }

            return _oplStatus;
        }

        private void SetWord(ref int target, byte v)
        {
            if (!_dmaFlipFlop) target = (target & 0xFF00) | v; else target = (target & 0x00FF) | (v << 8);
            _dmaFlipFlop = !_dmaFlipFlop;
        }

        private void WriteDsp(byte v)
        {
            if (_pendingCommand >= 0)
            {
                _params.Add(v);
                if (--_paramsLeft == 0) { int c = _pendingCommand; _pendingCommand = -1; ExecuteCommand(c); }
                return;
            }
            int n = v switch { 0x10 => 1, 0x40 => 1, 0x41 => 2, 0x42 => 2, 0x48 => 2, 0x14 => 2, 0x24 => 2, 0x80 => 2, 0xE0 => 1, 0x04 => 1, _ => 0 };
            _params.Clear();
            if (n == 0) { ExecuteCommand(v); return; }
            _pendingCommand = v; _paramsLeft = n;
        }

        private void ExecuteCommand(int cmd)
        {
            switch (cmd)
            {
                case 0x40: _timeConstant = _params[0]; break;
                case 0x41: case 0x42: break;
                case 0xD1: SpeakerOn = true; break;
                case 0xD3: SpeakerOn = false; break;
                case 0xD0: case 0xD4: case 0xDA: case 0xD5: case 0xD6: StopPcmLocked(); break;
                case 0xE1: _dspOut.Enqueue(4); _dspOut.Enqueue(5); break; // Sound Blaster 16 DSP version 4.05
                case 0xE0: _dspOut.Enqueue((byte)~_params[0]); break;
                case 0x14: case 0x24: StartDma(((_params[1] << 8) | _params[0]) + 1); break;
                case 0x80: break; // silence
            }
        }

        private void StopPcmLocked()
        {
            if (_playTotal > 0) Sink?.StopPcm();
            _playTotal = 0;
        }

        private void StartDma(int length)
        {
            int ch = _lastActiveChannel & 3;
            int phys = (_dmaPage[ch] << 16) + _dmaAddr[ch];
            int rate = 1_000_000 / Math.Max(1, 256 - _timeConstant);
            var data = new byte[length];
            for (int i = 0; i < length; i++) data[i] = ReadPhysical(phys + i);
            string srcLabel = ResolveSourceLabel?.Invoke(phys);
            _playStart = DateTime.UtcNow; _playTotal = length; _playChannel = ch; _lastPlayAddress = phys; _lastPlayLength = length;
            _playSeconds = (double)length / rate;
            LastSampleRate = rate; PcmBytesPlayed += length; PcmEventCount++; LastPcmSource = srcLabel;
            RecordAudioEventLocked(new AudioEventEntry
            {
                Kind = "SFX",
                Action = "DMA",
                SourceLabel = srcLabel,
                MemoryRef = $"DMA{ch} @ {phys:X5}h",
                ChannelsOrFormat = $"8-bit mono · {rate:N0} Hz",
                Detail = $"{length:N0} B PCM",
                DurationMs = (int)Math.Round(_playSeconds * 1000.0)
            });
            Sink?.PlayPcm8(data, rate);
        }

        public (bool Handled, byte Value) InPort(int port)
        {
            lock (_lock)
            {
                if (IsOplPort(port))
                {
                    bool isStatusPort = port == 0x388 || port == 0x38A ||
                                        (port >= 0x210 && port <= 0x28F && ((port & 0xF) is 0x0 or 0x2 or 0x8));
                    return (true, isStatusPort ? ReadOplStatus() : (byte)0xFF);
                }
                if (IsMpuPort(port))
                {
                    if (port == 0x331)
                        return (true, (byte)(_mpuIn.Count > 0 ? 0x00 : 0x80)); // bit 7 = 0 when data ready, bit 6 = 0 ready to write
                    return (true, _mpuIn.Count > 0 ? _mpuIn.Dequeue() : (byte)0xFF);
                }
                if (IsDspPort(port))
                {
                    switch (port & 0xF)
                    {
                        case 0x5: return (true, _mixer[_mixerIndex & 0xFF]);
                        case 0xA: return (true, _dspOut.Count > 0 ? _dspOut.Dequeue() : (byte)0xFF);
                        case 0xC: return (true, 0x00);
                        case 0xE: return (true, (byte)(_dspOut.Count > 0 ? 0x80 : 0x00));
                    }
                    return (true, 0xFF);
                }
                if (!IsDmaPort(port)) return (false, 0);
                if ((port == 1 || port == 3 || port == 5 || port == 7))
                {
                    int ch = port / 2;
                    int remaining = _dmaCount[ch];
                    if (_playTotal > 0 && _playChannel == ch)
                    {
                        double el = (DateTime.UtcNow - _playStart).TotalSeconds;
                        remaining = el >= _playSeconds ? 0xFFFF : Math.Max(0, _playTotal - 1 - (int)(_playTotal * el / _playSeconds));
                    }
                    byte b = _countReadHigh ? (byte)(remaining >> 8) : (byte)remaining;
                    _countReadHigh = !_countReadHigh;
                    return (true, b);
                }
                if (port == 0x08) return (true, 0);
                if (port == 0 || port == 2 || port == 4 || port == 6) return (true, (byte)_dmaAddr[port / 2]);
                return (true, 0);
            }
        }

        // ---- SBMIDI driver (INT 80h) ----
        public void MidiSetSong(int seg, int off)
        {
            MidiSongSegment = seg & 0xFFFF; MidiSongOffset = off & 0xFFFF;
        }

        public bool MidiPlay(Func<int, int, byte> read, string sourceLabel = null)
        {
            int seg = MidiSongSegment, off = MidiSongOffset;
            if (!MidiSequence.TryParseFromMemory(a => read(seg, (off + a) & 0xFFFF), out var seq)) return false;
            int phys = ((seg & 0xFFFF) * 16 + (off & 0xFFFF)) & 0xFFFFF;
            string resolved = !string.IsNullOrWhiteSpace(sourceLabel) ? sourceLabel : ResolveSourceLabel?.Invoke(phys);
            var chSet = new SortedSet<int>();
            foreach (var ev in seq.Events) chSet.Add(ev.Status & 0x0F);
            lock (_lock)
            {
                LastMidi = seq;
                LastMidiSource = resolved;
                MidiPlaying = true;
                MidiStartCount++;
                ActiveMidiChannels = new List<int>(chSet);
                string chLabel = ActiveMidiChannels.Count > 0 ? $"Ch {string.Join(",", ActiveMidiChannels)}" : "No ch";
                RecordAudioEventLocked(new AudioEventEntry
                {
                    Kind = "MIDI",
                    Action = "PLAY",
                    SourceLabel = resolved,
                    MemoryRef = $"{seg:X4}:{off:X4}h",
                    ChannelsOrFormat = $"SMF Fmt {seq.Format} · {seq.TrackCount} trk · {chLabel}",
                    Detail = $"{seq.Events.Count:N0} events",
                    DurationMs = (int)Math.Round(seq.DurationMs)
                });
            }
            Sink?.PlayMidi(seq);
            return true;
        }

        public void MidiStop()
        {
            bool wasPlaying;
            int seg, off;
            string src;
            lock (_lock)
            {
                wasPlaying = MidiPlaying;
                seg = MidiSongSegment;
                off = MidiSongOffset;
                src = LastMidiSource;
                MidiPlaying = false;
                if (wasPlaying)
                {
                    RecordAudioEventLocked(new AudioEventEntry
                    {
                        Kind = "MIDI",
                        Action = "STOP",
                        SourceLabel = src,
                        MemoryRef = $"{seg:X4}:{off:X4}h",
                        ChannelsOrFormat = "SBMIDI INT 80h",
                        Detail = "Playback stopped",
                        DurationMs = 0
                    });
                }
            }
            if (wasPlaying) Sink?.StopMidi();
        }
    }
}
