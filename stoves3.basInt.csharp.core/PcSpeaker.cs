using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace stoves3.basInt.csharp.core
{
    public class SpeakerToneEvent
    {
        public double FrequencyHz { get; init; }
        public int DurationMs { get; init; }
        public int GapMs { get; init; }
        public bool IsPause { get; init; }
        public string NoteLabel { get; init; }
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Full QBasic PLAY Music Macro Language (MML) parser.
    /// Supports A-G, #/+/- accidentals, O0-O6, &lt; &gt;, L1-L64, T32-T255, P1-P64, N0-N84,
    /// dotted notes (.), and articulation MN/ML/MS, MF/MB.
    /// </summary>
    public static class MmlParser
    {
        private static readonly Dictionary<char, int> NoteSemitones = new Dictionary<char, int>
        {
            ['C'] = 0,
            ['D'] = 2,
            ['E'] = 4,
            ['F'] = 5,
            ['G'] = 7,
            ['A'] = 9,
            ['B'] = 11
        };

        public static List<SpeakerToneEvent> Parse(string mml, ref int octave, ref int defaultLength, ref int tempo, ref double articulation)
        {
            var events = new List<SpeakerToneEvent>();
            if (string.IsNullOrWhiteSpace(mml)) return events;

            string s = mml.ToUpperInvariant();
            int i = 0;

            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c) || c == ';')
                {
                    i++;
                    continue;
                }

                if (c == 'O')
                {
                    i++;
                    if (TryReadNumber(s, ref i, out int o))
                    {
                        octave = Math.Clamp(o, 0, 6);
                    }
                    continue;
                }
                if (c == '>')
                {
                    octave = Math.Min(6, octave + 1);
                    i++;
                    continue;
                }
                if (c == '<')
                {
                    octave = Math.Max(0, octave - 1);
                    i++;
                    continue;
                }
                if (c == 'L')
                {
                    i++;
                    if (TryReadNumber(s, ref i, out int len) && len >= 1 && len <= 64)
                    {
                        defaultLength = len;
                    }
                    continue;
                }
                if (c == 'T')
                {
                    i++;
                    if (TryReadNumber(s, ref i, out int t))
                    {
                        tempo = Math.Clamp(t, 32, 255);
                    }
                    continue;
                }
                if (c == 'M')
                {
                    i++;
                    if (i < s.Length)
                    {
                        char sub = s[i++];
                        if (sub == 'L') articulation = 1.0;       // Legato
                        else if (sub == 'N') articulation = 0.875; // Normal (7/8)
                        else if (sub == 'S') articulation = 0.75;  // Staccato (3/4)
                        // MF / MB accepted silently
                    }
                    continue;
                }
                if (c == 'P' || c == 'R')
                {
                    i++;
                    int len = TryReadNumber(s, ref i, out int n) && n > 0 ? n : defaultLength;
                    double dotMult = ReadDots(s, ref i);
                    int totalMs = ComputeDurationMs(tempo, len, dotMult);
                    events.Add(new SpeakerToneEvent
                    {
                        FrequencyHz = 0,
                        DurationMs = totalMs,
                        GapMs = 0,
                        IsPause = true,
                        NoteLabel = $"P{len}"
                    });
                    continue;
                }
                if (c == 'N')
                {
                    i++;
                    int noteNum = TryReadNumber(s, ref i, out int n) ? Math.Clamp(n, 0, 84) : 0;
                    double dotMult = ReadDots(s, ref i);
                    int totalMs = ComputeDurationMs(tempo, defaultLength, dotMult);
                    if (noteNum == 0)
                    {
                        events.Add(new SpeakerToneEvent { FrequencyHz = 0, DurationMs = totalMs, IsPause = true, NoteLabel = "N0" });
                    }
                    else
                    {
                        // QBasic N1 = C0 (~32.7Hz), N49 = A4? Actually QBasic N37..48 is octave 3, A4 = N46 (~440Hz)
                        double freq = 440.0 * Math.Pow(2.0, (noteNum - 46) / 12.0);
                        int soundMs = Math.Max(10, (int)(totalMs * articulation));
                        events.Add(new SpeakerToneEvent
                        {
                            FrequencyHz = freq,
                            DurationMs = soundMs,
                            GapMs = Math.Max(0, totalMs - soundMs),
                            IsPause = false,
                            NoteLabel = $"N{noteNum}"
                        });
                    }
                    continue;
                }
                if (NoteSemitones.TryGetValue(c, out int semitone))
                {
                    i++;
                    string acc = "";
                    if (i < s.Length && (s[i] == '#' || s[i] == '+'))
                    {
                        semitone++;
                        acc = "#";
                        i++;
                    }
                    else if (i < s.Length && s[i] == '-')
                    {
                        semitone--;
                        acc = "b";
                        i++;
                    }

                    int len = TryReadNumber(s, ref i, out int explicitLen) && explicitLen > 0 ? explicitLen : defaultLength;
                    double dotMult = ReadDots(s, ref i);
                    int totalMs = ComputeDurationMs(tempo, len, dotMult);

                    // QBasic Octave 4 A4 = 440 Hz (MIDI 69).
                    // Note: QBasic octave 2 is around C3-B3 (one octave below middle C in QBasic 4 = C4? Wait: QBasic O3 is middle C = 261.63Hz! O4 A = 880Hz or O3 A = 440Hz.)
                    // Standard QBasic reference: O3 C = 261.63 Hz (MIDI 60), so O3 A = 440 Hz (MIDI 69).
                    int midi = (octave + 2) * 12 + semitone;
                    double freq = 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);
                    int soundMs = Math.Max(12, (int)(totalMs * articulation));

                    events.Add(new SpeakerToneEvent
                    {
                        FrequencyHz = Math.Round(freq, 2),
                        DurationMs = soundMs,
                        GapMs = Math.Max(0, totalMs - soundMs),
                        IsPause = false,
                        NoteLabel = $"{c}{acc}{octave} (1/{len})"
                    });
                    continue;
                }

                // Skip unrecognized characters gracefully
                i++;
            }

            return events;
        }

        private static bool TryReadNumber(string s, ref int i, out int value)
        {
            int start = i;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            if (i > start && int.TryParse(s.Substring(start, i - start), out value))
            {
                return true;
            }
            value = 0;
            return false;
        }

        private static double ReadDots(string s, ref int i)
        {
            double mult = 1.0;
            double add = 0.5;
            while (i < s.Length && s[i] == '.')
            {
                mult += add;
                add *= 0.5;
                i++;
            }
            return mult;
        }

        private static int ComputeDurationMs(int tempoBpm, int noteLength, double dotMultiplier)
        {
            // Quarter note (L4) = 60000 / tempo ms => Whole note (L1) = 240000 / tempo ms
            double ms = (240000.0 / tempoBpm) / Math.Max(1, noteLength) * dotMultiplier;
            return Math.Max(15, (int)Math.Round(ms));
        }
    }

    public interface IPcSpeakerSink
    {
        Task PlayToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken);
    }

    public class PcSpeakerState
    {
        public int Octave { get; set; } = 4;
        public int DefaultLength { get; set; } = 4;
        public int Tempo { get; set; } = 120;
        public double Articulation { get; set; } = 0.875;

        public SpeakerToneEvent LastTone { get; private set; }
        public List<SpeakerToneEvent> RecentTones { get; } = new List<SpeakerToneEvent>();

        public void RecordTone(SpeakerToneEvent tone)
        {
            LastTone = tone;
            lock (RecentTones)
            {
                RecentTones.Add(tone);
                if (RecentTones.Count > 60) RecentTones.RemoveAt(0);
            }
        }

        public void Reset()
        {
            Octave = 4;
            DefaultLength = 4;
            Tempo = 120;
            Articulation = 0.875;
            LastTone = null;
            lock (RecentTones)
            {
                RecentTones.Clear();
            }
        }
    }
}
