using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    /// <summary>One channel-voice MIDI event with an absolute time in milliseconds.</summary>
    public readonly record struct MidiEvent(double TimeMs, byte Status, byte Data1, byte Data2);

    /// <summary>A parsed Standard MIDI File (format 0/1) flattened to a time-ordered list of channel events.</summary>
    public sealed class MidiSequence
    {
        public IReadOnlyList<MidiEvent> Events { get; private init; } = Array.Empty<MidiEvent>();
        public double DurationMs { get; private init; }
        public int Format { get; private init; }
        public int TrackCount { get; private init; }

        /// <summary>Compact JSON-friendly representation: flat [timeMs, status, data1, data2, ...].</summary>
        public double[] ToFlatArray()
        {
            var arr = new double[Events.Count * 4];
            for (int i = 0; i < Events.Count; i++)
            {
                var e = Events[i];
                arr[i * 4] = Math.Round(e.TimeMs, 1); arr[i * 4 + 1] = e.Status; arr[i * 4 + 2] = e.Data1; arr[i * 4 + 3] = e.Data2;
            }
            return arr;
        }

        /// <summary>
        /// Reads an SMF image out of (emulated) memory: the file is self-delimiting (MThd + MTrk chunk lengths),
        /// so only the pointer is needed, not the length.
        /// </summary>
        public static bool TryParseFromMemory(Func<int, byte> read, out MidiSequence seq, int maxBytes = 262144)
        {
            seq = null;
            if (read(0) != 'M' || read(1) != 'T' || read(2) != 'h' || read(3) != 'd') return false;
            int hdrLen = (read(4) << 24) | (read(5) << 16) | (read(6) << 8) | read(7);
            int pos = 8 + hdrLen;
            int tracks = (read(10) << 8) | read(11);
            for (int t = 0; t < tracks && pos < maxBytes; t++)
            {
                if (read(pos) != 'M' || read(pos + 1) != 'T' || read(pos + 2) != 'r' || read(pos + 3) != 'k') break;
                int len = (read(pos + 4) << 24) | (read(pos + 5) << 16) | (read(pos + 6) << 8) | read(pos + 7);
                if (len < 0 || pos + 8 + len > maxBytes) { len = Math.Max(0, Math.Min(len, maxBytes - pos - 8)); pos += 8 + len; break; }
                pos += 8 + len;
            }
            var data = new byte[pos];
            for (int i = 0; i < pos; i++) data[i] = read(i);
            return TryParse(data, out seq);
        }

        public static bool TryParse(byte[] d, out MidiSequence seq)
        {
            seq = null;
            if (d == null || d.Length < 14 || d[0] != 'M' || d[1] != 'T' || d[2] != 'h' || d[3] != 'd') return false;
            int hdrLen = (d[4] << 24) | (d[5] << 16) | (d[6] << 8) | d[7];
            int format = (d[8] << 8) | d[9];
            int ntrks = (d[10] << 8) | d[11];
            int division = (d[12] << 8) | d[13];
            if (division == 0) return false;
            bool smpte = (division & 0x8000) != 0;
            double ticksPerQuarter = division;
            double smpteTicksPerSec = 0;
            if (smpte) { int fps = 256 - (division >> 8); int tpf = division & 0xFF; smpteTicksPerSec = Math.Max(1, fps * tpf); }

            var raw = new List<(long Tick, byte St, byte D1, byte D2)>();
            var tempos = new List<(long Tick, int Mpq)> { (0, 500000) };
            int pos = 8 + hdrLen;
            for (int t = 0; t < ntrks && pos + 8 <= d.Length; t++)
            {
                if (d[pos] != 'M' || d[pos + 1] != 'T' || d[pos + 2] != 'r' || d[pos + 3] != 'k') break;
                int len = (d[pos + 4] << 24) | (d[pos + 5] << 16) | (d[pos + 6] << 8) | d[pos + 7];
                int p = pos + 8; int end = Math.Min(d.Length, p + Math.Max(0, len));
                long tick = 0; int running = 0;
                while (p < end)
                {
                    long delta = 0; int b;
                    int guard = 0;
                    do { b = d[p++]; delta = (delta << 7) | (uint)(b & 0x7F); } while ((b & 0x80) != 0 && p < end && ++guard < 4);
                    tick += delta;
                    if (p >= end) break;
                    int st = d[p];
                    if (st == 0xFF)
                    {
                        p++; if (p >= end) break; int type = d[p++];
                        long ml = 0; guard = 0;
                        do { b = d[p++]; ml = (ml << 7) | (uint)(b & 0x7F); } while ((b & 0x80) != 0 && p < end && ++guard < 4);
                        if (type == 0x51 && ml == 3 && p + 3 <= end) tempos.Add((tick, (d[p] << 16) | (d[p + 1] << 8) | d[p + 2]));
                        p += (int)ml;
                        if (type == 0x2F) break;
                    }
                    else if (st == 0xF0 || st == 0xF7)
                    {
                        p++; long ml = 0; guard = 0;
                        do { b = d[p++]; ml = (ml << 7) | (uint)(b & 0x7F); } while ((b & 0x80) != 0 && p < end && ++guard < 4);
                        p += (int)ml;
                    }
                    else
                    {
                        if ((st & 0x80) != 0) { running = st; p++; } else if (running == 0) { p++; continue; }
                        int status = running; int type = status & 0xF0;
                        byte d1 = p < end ? d[p++] : (byte)0; byte d2 = 0;
                        if (type != 0xC0 && type != 0xD0) d2 = p < end ? d[p++] : (byte)0;
                        raw.Add((tick, (byte)status, d1, d2));
                    }
                }
                pos += 8 + Math.Max(0, len);
            }
            if (raw.Count == 0) return false;

            tempos = tempos.OrderBy(x => x.Tick).ToList();
            double TickToMs(long tick)
            {
                if (smpte) return tick * 1000.0 / smpteTicksPerSec;
                double ms = 0; long lastTick = 0; int mpq = 500000;
                foreach (var (tt, m) in tempos)
                {
                    if (tt > tick) break;
                    ms += (tt - lastTick) * mpq / ticksPerQuarter / 1000.0; lastTick = tt; mpq = m;
                }
                return ms + (tick - lastTick) * mpq / ticksPerQuarter / 1000.0;
            }
            var evs = raw.OrderBy(r => r.Tick).Select(r => new MidiEvent(TickToMs(r.Tick), r.St, r.D1, r.D2)).ToList();
            seq = new MidiSequence { Events = evs, DurationMs = evs[^1].TimeMs, Format = format, TrackCount = ntrks };
            return true;
        }
    }
}
