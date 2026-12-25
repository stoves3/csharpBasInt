using System;
using System.Threading;
using System.Threading.Tasks;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// Host abstraction connecting the QBasic execution engine to any frontend
    /// (Blazor Web Studio, .NET Console Runner, or automated test harness).
    /// </summary>
    public interface IQBasicHost
    {
        VirtualScreenBuffer Screen { get; }
        VirtualFileSystem FileSystem { get; }
        SystemConfig Config { get; }
        PcSpeakerState Speaker { get; }
        PcMemoryMap Memory => null;
        /// <summary>Optional audio output for Sound Blaster PCM (DMA) and MIDI (SBMIDI) playback.</summary>
        IAudioSink AudioSink => null;
        VirtualMouseState Mouse => null;

        /// <summary>
        /// Non-blocking check for the next keypress in the keyboard buffer (QBasic INKEY$).
        /// Returns empty string if no key is pending.
        /// </summary>
        string PollKey();

        /// <summary>
        /// Checks whether any key is pending without removing it (used for interruptible SLEEP).
        /// </summary>
        bool HasPendingKey();

        /// <summary>
        /// Reads a full line of input from the user (QBasic INPUT / LINE INPUT),
        /// echoing typed characters to the virtual screen.
        /// </summary>
        Task<string> ReadLineAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Plays a single PC speaker tone or pause event.
        /// </summary>
        Task PlaySpeakerToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken);

        /// <summary>
        /// BIOS Data Area 0040:0017h keyboard modifier flags (1=RShift, 2=LShift, 4=Ctrl, 8=Alt).
        /// Used by QBasic PEEK(&amp;H417) checks (e.g. PXPNTPLS.BAS Alt key).
        /// </summary>
        int KeyboardShiftStatus => 0;

        /// <summary>
        /// Resolves another .BAS program's source text for QBasic RUN "other.bas" / CHAIN.
        /// </summary>
        bool TryResolveBasProgram(string programName, out string resolvedName, out string sourceText)
        {
            resolvedName = null;
            sourceText = null;
            return false;
        }

        /// <summary>
        /// Notifies the host that RUN/CHAIN switched execution to another .BAS program.
        /// </summary>
        void OnProgramChained(string programName, string sourceText) { }

        /// <summary>
        /// Notifies the host that an informational or diagnostic event occurred.
        /// </summary>
        void LogEvent(string message);
    }
}
