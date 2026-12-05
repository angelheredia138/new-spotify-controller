using System.Diagnostics;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>What a finished command printed and returned.</summary>
/// <param name="ExitCode">The exit code; -1 when it could not run or timed out.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Standard error, or why it could not run.</param>
public readonly record struct CommandResult(int ExitCode, string Output, string Error)
{
    /// <summary>Whether the command ran and exited 0.</summary>
    public bool Succeeded => ExitCode == 0;
}

/// <summary>Runs a command-line tool and waits for it. A seam for tests.</summary>
public interface ICommandRunner
{
    /// <summary>Runs <paramref name="file"/> with arguments (no shell), giving up after a timeout.</summary>
    Task<CommandResult> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>Runs real processes, each for at most ten seconds.</summary>
public sealed class CommandRunner : ICommandRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async Task<CommandResult> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new CommandResult(-1, "", ex.Message);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            return new CommandResult(process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new CommandResult(-1, "", $"{file} timed out");
        }
    }
}
