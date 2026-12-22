using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.basFuncs
{
    /// <summary>
    /// Implements QBasic file I/O (OPEN, CLOSE, PRINT #, INPUT #, LINE INPUT #, WRITE #, EOF, LOF, FREEFILE)
    /// directly on top of the simulated VirtualFileSystem drives.
    /// </summary>
    public class QBasicFileManager
    {
        private class OpenStream
        {
            public int Handle { get; init; }
            public string DosPath { get; init; }
            public string Mode { get; init; } // INPUT, OUTPUT, APPEND, BINARY, RANDOM
            public MemoryStream Stream { get; init; }
            public StreamReader Reader { get; init; }
            public StreamWriter Writer { get; init; }
        }

        private readonly VirtualFileSystem _vfs;
        private readonly Dictionary<int, OpenStream> _streams = new Dictionary<int, OpenStream>();

        public QBasicFileManager(VirtualFileSystem vfs)
        {
            _vfs = vfs;
        }

        public int FreeFile()
        {
            for (int i = 1; i <= 255; i++)
                if (!_streams.ContainsKey(i)) return i;
            throw new InvalidOperationException("No free file handles available.");
        }

        public void Open(string dosPath, string mode, int handle)
        {
            if (_streams.ContainsKey(handle))
                throw new InvalidOperationException($"File handle #{handle} is already open.");

            string normMode = (mode ?? "RANDOM").ToUpperInvariant();
            MemoryStream ms;
            StreamReader reader = null;
            StreamWriter writer = null;

            if (normMode == "INPUT")
            {
                if (!_vfs.TryGetFile(dosPath, out var entry))
                    throw new FileNotFoundException($"File not found in virtual DOS filesystem: {dosPath}");
                ms = new MemoryStream(entry.Content, writable: false);
                reader = new StreamReader(ms, Encoding.UTF8, true);
            }
            else if (normMode == "OUTPUT")
            {
                ms = new MemoryStream();
                writer = new StreamWriter(ms, new UTF8Encoding(false)) { AutoFlush = true };
            }
            else if (normMode == "APPEND")
            {
                ms = new MemoryStream();
                if (_vfs.TryGetFile(dosPath, out var entry))
                {
                    ms.Write(entry.Content, 0, entry.Content.Length);
                }
                writer = new StreamWriter(ms, new UTF8Encoding(false)) { AutoFlush = true };
            }
            else
            {
                ms = new MemoryStream();
                if (_vfs.TryGetFile(dosPath, out var entry))
                {
                    ms.Write(entry.Content, 0, entry.Content.Length);
                    ms.Position = 0;
                }
                reader = new StreamReader(ms, Encoding.UTF8, true, 1024, leaveOpen: true);
                writer = new StreamWriter(ms, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            }

            _streams[handle] = new OpenStream
            {
                Handle = handle,
                DosPath = dosPath,
                Mode = normMode,
                Stream = ms,
                Reader = reader,
                Writer = writer
            };
            _vfs.RegisterOpenHandle(handle, dosPath, normMode);
        }

        public void PrintText(int handle, string text, bool newLine)
        {
            var s = GetStream(handle);
            if (s.Writer == null) throw new InvalidOperationException($"File #{handle} is not open for output.");
            if (newLine) s.Writer.WriteLine(text);
            else s.Writer.Write(text);
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            FlushToVfs(s);
        }

        public void WriteCsv(int handle, IReadOnlyList<QBasicValue> values)
        {
            var parts = new List<string>(values.Count);
            foreach (var v in values)
            {
                if (v.IsString) parts.Add($"\"{v.AsString()}\"");
                else parts.Add(v.FormatForInspector());
            }
            PrintText(handle, string.Join(",", parts), true);
        }

        public string ReadLine(int handle)
        {
            var s = GetStream(handle);
            if (s.Reader == null) throw new InvalidOperationException($"File #{handle} is not open for input.");
            string line = s.Reader.ReadLine() ?? string.Empty;
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            return line;
        }

        public string ReadField(int handle)
        {
            var s = GetStream(handle);
            if (s.Reader == null) throw new InvalidOperationException($"File #{handle} is not open for input.");

            var sb = new StringBuilder();
            int ch;
            while ((ch = s.Reader.Peek()) != -1 && (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n'))
                s.Reader.Read();

            if (ch == -1) return string.Empty;

            if (ch == '"')
            {
                s.Reader.Read(); // opening quote
                while ((ch = s.Reader.Read()) != -1 && ch != '"')
                    sb.Append((char)ch);
                // Consume trailing comma or newline
                while ((ch = s.Reader.Peek()) != -1 && (ch == ' ' || ch == '\t')) s.Reader.Read();
                if (s.Reader.Peek() == ',') s.Reader.Read();
            }
            else
            {
                while ((ch = s.Reader.Read()) != -1 && ch != ',' && ch != '\r' && ch != '\n')
                    sb.Append((char)ch);
                if (ch == '\r' && s.Reader.Peek() == '\n') s.Reader.Read();
            }

            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            return sb.ToString().Trim();
        }

        public string ReadChars(int handle, int count)
        {
            var s = GetStream(handle);
            if (s.Reader == null) return string.Empty;
            char[] buf = new char[Math.Max(0, count)];
            int read = s.Reader.Read(buf, 0, buf.Length);
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            return new string(buf, 0, read);
        }

        public bool IsEof(int handle)
        {
            var s = GetStream(handle);
            if (s.Mode == "BINARY" || s.Mode == "RANDOM")
                return s.Stream.Position >= s.Stream.Length;
            return s.Reader == null || s.Reader.EndOfStream;
        }

        public long GetLength(int handle)
        {
            var s = GetStream(handle);
            return s.Stream.Length;
        }

        public long GetPosition(int handle)
        {
            var s = GetStream(handle);
            return s.Stream.Position;
        }

        /// <summary>QBasic SEEK #handle, pos (1-based byte offset in BINARY mode).</summary>
        public void Seek(int handle, long position1Based)
        {
            var s = GetStream(handle);
            long byteOffset = Math.Max(0, position1Based - 1);
            s.Writer?.Flush();
            s.Stream.Position = byteOffset;
            s.Reader?.DiscardBufferedData();
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
        }

        public byte[] ReadBinaryBytes(int handle, int count, long? position1Based = null)
        {
            var s = GetStream(handle);
            if (position1Based.HasValue)
            {
                Seek(handle, position1Based.Value);
            }
            byte[] buf = new byte[Math.Max(0, count)];
            if (buf.Length > 0)
            {
                int total = 0;
                while (total < buf.Length)
                {
                    int n = s.Stream.Read(buf, total, buf.Length - total);
                    if (n <= 0) break;
                    total += n;
                }
            }
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            return buf;
        }

        public void WriteBinaryBytes(int handle, byte[] bytes, long? position1Based = null)
        {
            var s = GetStream(handle);
            if (position1Based.HasValue)
            {
                Seek(handle, position1Based.Value);
            }
            if (bytes != null && bytes.Length > 0)
            {
                s.Stream.Write(bytes, 0, bytes.Length);
            }
            _vfs.UpdateHandlePosition(handle, s.Stream.Position);
            FlushToVfs(s);
        }

        public void Close(int? handle = null)
        {
            if (handle.HasValue)
            {
                if (_streams.TryGetValue(handle.Value, out var s))
                {
                    FlushToVfs(s);
                    s.Reader?.Dispose();
                    s.Writer?.Dispose();
                    s.Stream.Dispose();
                    _streams.Remove(handle.Value);
                    _vfs.UnregisterOpenHandle(handle.Value);
                }
            }
            else
            {
                foreach (var kv in new List<OpenStream>(_streams.Values))
                {
                    FlushToVfs(kv);
                    kv.Reader?.Dispose();
                    kv.Writer?.Dispose();
                    kv.Stream.Dispose();
                }
                _streams.Clear();
                _vfs.ClearAllOpenHandles();
            }
        }

        private void FlushToVfs(OpenStream s)
        {
            if (s.Mode == "OUTPUT" || s.Mode == "APPEND" || s.Mode == "BINARY" || s.Mode == "RANDOM")
            {
                s.Writer?.Flush();
                _vfs.WriteFile(s.DosPath, s.Stream.ToArray(), "Output");
            }
        }

        private OpenStream GetStream(int handle)
        {
            if (!_streams.TryGetValue(handle, out var s))
                throw new InvalidOperationException($"File handle #{handle} is not open.");
            return s;
        }
    }
}
