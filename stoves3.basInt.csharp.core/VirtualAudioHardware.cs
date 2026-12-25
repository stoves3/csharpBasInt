using System;
using System.Collections.Generic;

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
    /// Emulated Sound Blaster 2.0-style DSP (reset/read/write/command ports, DMA single-cycle 8-bit playback),
    /// the 8237 DMA controller subset used for it, and the state of the resident SBMIDI driver (INT 80h).
    /// </summary>
    public sealed class VirtualAudioHardware
    {
        private readonly object _lock = new();
        public Func<int, byte> ReadPhysical = p => 0;
        public IAudioSink Sink;

        // ---- DSP ----
        private readonly Queue<byte> _dspOut = new();
        private int _pendingCommand = -1, _paramsLeft;
        private readonly List<int> _params = new();
        private int _timeConstant = 131; // 11 kHz-ish default
        public bool SpeakerOn { get; private set; }
        private int _lastResetWrite;
        private readonly byte[] _mixer = new byte[256];
        private int _mixerIndex;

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
        public bool PcmPlaying { get { lock (_lock) return _playTotal > 0 && (DateTime.UtcNow - _playStart).TotalSeconds < _playSeconds; } }
        public long PcmBytesPlayed { get; private set; }
        public int LastSampleRate { get; private set; }

        // ---- SBMIDI ----
        public int MidiSongSegment { get; private set; }
        public int MidiSongOffset { get; private set; }
        public bool MidiPlaying { get; private set; }
        public int MidiStartCount { get; private set; }
        public MidiSequence LastMidi { get; private set; }

        public static bool IsDspPort(int port) => port >= 0x210 && port <= 0x28F && ((port & 0xF) is 0x4 or 0x5 or 0x6 or 0xA or 0xC or 0xE);
        public static bool IsDmaPort(int port) => (port >= 0 && port <= 0x0F) || port == 0x81 || port == 0x82 || port == 0x83 || port == 0x87;

        public void Reset()
        {
            lock (_lock)
            {
                _dspOut.Clear(); _pendingCommand = -1; _paramsLeft = 0; _params.Clear();
                _playTotal = 0; _dmaFlipFlop = false; _countReadHigh = false; MidiPlaying = false; MidiSongSegment = MidiSongOffset = 0;
            }
        }

        public bool OutPort(int port, byte v)
        {
            lock (_lock)
            {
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
                case 0xE1: _dspOut.Enqueue(2); _dspOut.Enqueue(1); break; // DSP version 2.01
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
            _playStart = DateTime.UtcNow; _playTotal = length; _playChannel = ch; _playSeconds = (double)length / rate;
            LastSampleRate = rate; PcmBytesPlayed += length;
            Sink?.PlayPcm8(data, rate);
        }

        public (bool Handled, byte Value) InPort(int port)
        {
            lock (_lock)
            {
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

        public bool MidiPlay(Func<int, int, byte> read)
        {
            int seg = MidiSongSegment, off = MidiSongOffset;
            if (!MidiSequence.TryParseFromMemory(a => read(seg, (off + a) & 0xFFFF), out var seq)) return false;
            LastMidi = seq; MidiPlaying = true; MidiStartCount++;
            Sink?.PlayMidi(seq);
            return true;
        }

        public void MidiStop()
        {
            if (MidiPlaying) Sink?.StopMidi();
            MidiPlaying = false;
        }
    }
}
