using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.McpServer;

public sealed class ScrubbingConsoleFormatter : ConsoleFormatter
{
    public const string FormatterName = "wolfware-scrubbed";

    public ScrubbingConsoleFormatter()
        : base(FormatterName)
    {
    }

    public override void Write<TState>(
        in LogEntry<TState> logEntry,
        IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        ArgumentNullException.ThrowIfNull(textWriter);
        string? message = logEntry.Formatter?.Invoke(logEntry.State, logEntry.Exception);
        if (string.IsNullOrEmpty(message) && logEntry.Exception is null)
        {
            return;
        }

        string safeMessage = LogScrubber.Scrub(message);
        textWriter.Write('[');
        textWriter.Write(logEntry.LogLevel);
        textWriter.Write("] ");
        textWriter.Write(logEntry.Category);
        textWriter.Write(": ");
        textWriter.WriteLine(safeMessage);

        if (logEntry.Exception is not null)
        {
            textWriter.WriteLine(LogScrubber.Scrub(logEntry.Exception.ToString()));
        }
    }
}
