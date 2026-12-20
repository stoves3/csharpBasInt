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
        /// Notifies the host that an informational or diagnostic event occurred.
        /// </summary>
        void LogEvent(string message);
    }
}
