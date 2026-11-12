using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>A logger that keeps every formatted line, so a test can prove that a secret never reached a log.</summary>
/// <typeparam name="T">The category type.</typeparam>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    /// <summary>Gets every formatted log line, with the text of any exception appended.</summary>
    public List<string> Lines { get; } = [];

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Lines.Add(formatter(state, exception) + exception);
    }
}
