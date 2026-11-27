using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DiscordAgent.Logging;

/// <summary>
/// Writes log lines to a daily file under the data directory.
/// <para>
/// The installed agent runs with no window, so without a file there is nowhere to look
/// when something goes wrong. Deliberately minimal — one file per day, a week retained —
/// to avoid taking a logging-framework dependency for a single sink.
/// </para>
/// </summary>
[ProviderAlias("File")]
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const int RetainedDays = 7;

    private readonly string Directory;
    private readonly object Gate = new();
    private StreamWriter? Writer;
    private DateOnly CurrentDay;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileLoggerProvider"/> class.
    /// </summary>
    /// <param name="directory">The directory to write logs into.</param>
    public FileLoggerProvider(string directory)
    {
        Directory = directory;
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(this, categoryName);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (Gate)
        {
            Writer?.Dispose();
            Writer = null;
        }
    }

    /// <summary>
    /// Appends one entry. Logging must never take the agent down, so failures are dropped.
    /// </summary>
    internal void Write(string entry)
    {
        lock (Gate)
        {
            try
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                if (Writer == null || today != CurrentDay)
                {
                    Writer?.Dispose();
                    System.IO.Directory.CreateDirectory(Directory);
                    var path = Path.Combine(Directory, $"agent-{today:yyyyMMdd}.log");
                    Writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        AutoFlush = true
                    };
                    CurrentDay = today;
                    PruneOldFiles(today);
                }

                Writer.WriteLine(entry);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void PruneOldFiles(DateOnly today)
    {
        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "agent-*.log"))
        {
            var stamp = Path.GetFileNameWithoutExtension(file)["agent-".Length..];
            if (DateOnly.TryParseExact(stamp, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && day < today.AddDays(-RetainedDays))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    private sealed class FileLogger : ILogger
    {
        private readonly FileLoggerProvider Provider;
        private readonly string Category;

        public FileLogger(FileLoggerProvider provider, string category)
        {
            Provider = provider;
            Category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var entry = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{ShortLevel(logLevel)}] {Category}: {formatter(state, exception)}";
            if (exception != null)
            {
                entry += Environment.NewLine + exception;
            }

            Provider.Write(entry);
        }

        private static string ShortLevel(LogLevel level) => level switch
        {
            LogLevel.Trace => "TRC",
            LogLevel.Debug => "DBG",
            LogLevel.Information => "INF",
            LogLevel.Warning => "WRN",
            LogLevel.Error => "ERR",
            LogLevel.Critical => "CRT",
            _ => "???"
        };
    }
}
