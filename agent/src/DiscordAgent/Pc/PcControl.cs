using DiscordAgent.Models;

namespace DiscordAgent.Pc;

/// <summary>
/// Reads and changes the PC's audio. Each change is followed by a refresh, so its state
/// event is published before the method returns: the Pi sees the change before it sees
/// the command succeed, as with Discord's commands.
/// </summary>
public interface IAudioControl
{
    /// <summary>Sets the default output's master volume.</summary>
    /// <param name="volume">0–100.</param>
    void SetVolume(int volume);

    /// <summary>Mutes or unmutes the default output.</summary>
    /// <param name="mute">True to mute.</param>
    void SetMute(bool mute);

    /// <summary>Makes an output the default for every role.</summary>
    /// <param name="deviceId">An <see cref="AudioOutputDto.Id"/>.</param>
    void SetDefaultOutput(string deviceId);

    /// <summary>Lists the apps on the default output.</summary>
    /// <returns>The apps, those making sound first.</returns>
    IReadOnlyList<AudioSessionDto> GetSessions();

    /// <summary>Sets one app's volume.</summary>
    /// <param name="sessionId">An <see cref="AudioSessionDto.Id"/>.</param>
    /// <param name="volume">0–100.</param>
    void SetSessionVolume(string sessionId, int volume);

    /// <summary>Mutes or unmutes one app.</summary>
    /// <param name="sessionId">An <see cref="AudioSessionDto.Id"/>.</param>
    /// <param name="mute">True to mute.</param>
    void SetSessionMute(string sessionId, bool mute);
}

/// <summary>
/// Controls the media session the PC state shows.
/// </summary>
public interface IMediaControl
{
    /// <summary>Toggles play and pause.</summary>
    /// <returns>A task that completes when Windows has passed it on.</returns>
    Task PlayPauseAsync();

    /// <summary>Skips forward.</summary>
    /// <returns>A task that completes when Windows has passed it on.</returns>
    Task NextAsync();

    /// <summary>Skips back.</summary>
    /// <returns>A task that completes when Windows has passed it on.</returns>
    Task PreviousAsync();
}

/// <summary>
/// Locks, restarts and shuts down the PC.
/// </summary>
public interface IPowerControl
{
    /// <summary>Locks the PC, as Win+L does.</summary>
    void Lock();

    /// <summary>Starts a restart a moment from now, so the Pi gets its answer first.</summary>
    void Restart();

    /// <summary>Starts a shutdown a moment from now, so the Pi gets its answer first.</summary>
    void ShutDown();
}

/// <summary>
/// Attaches and detaches the second monitor.
/// </summary>
public interface IDisplayControl
{
    /// <summary>
    /// Shows both monitors, or the main one only. Followed by a refresh, so the state
    /// event goes out before the method returns.
    /// </summary>
    /// <param name="mode">One of <see cref="DisplayModes"/>.</param>
    void SetMode(string mode);
}

/// <summary>
/// A PC command that could not be carried out, with the stable code to send the Pi.
/// </summary>
public sealed class PcControlException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PcControlException"/> class.
    /// </summary>
    /// <param name="code">One of <see cref="AgentErrorCodes"/>.</param>
    /// <param name="message">A human-readable description.</param>
    public PcControlException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>One of <see cref="AgentErrorCodes"/>.</summary>
    public string Code { get; }
}
