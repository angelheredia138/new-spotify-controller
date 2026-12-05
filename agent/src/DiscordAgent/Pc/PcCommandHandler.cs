using System.Runtime.InteropServices;
using DiscordAgent.Models;

namespace DiscordAgent.Pc;

/// <summary>
/// Executes the Pi's <c>audio.*</c> and <c>media.*</c> commands.
/// </summary>
public class PcCommandHandler
{
    private readonly IAudioControl Audio;
    private readonly IMediaControl Media;
    private readonly ILogger<PcCommandHandler> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PcCommandHandler"/> class.
    /// </summary>
    /// <param name="audio">The PC's audio.</param>
    /// <param name="media">The PC's media session.</param>
    /// <param name="logger">The logger instance.</param>
    public PcCommandHandler(IAudioControl audio, IMediaControl media, ILogger<PcCommandHandler> logger)
    {
        Audio = audio;
        Media = media;
        Logger = logger;
    }

    /// <summary>
    /// Whether a command is one of this handler's.
    /// </summary>
    /// <param name="cmd">The command name.</param>
    /// <returns>True for <c>audio.*</c> and <c>media.*</c>.</returns>
    public static bool Handles(string cmd) =>
        cmd.StartsWith("audio.", StringComparison.Ordinal) || cmd.StartsWith("media.", StringComparison.Ordinal);

    /// <summary>
    /// Executes a command.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>The response.</returns>
    public async Task<ResponseMessage> HandleAsync(AgentCommand command)
    {
        var validation = Validate(command);
        if (validation != null)
        {
            return Fail(command, validation);
        }

        try
        {
            switch (command.Cmd)
            {
                case AgentCommandNames.AudioSetVolume:
                    Audio.SetVolume(ClampPercent(command.Volume!.Value));
                    break;
                case AgentCommandNames.AudioSetMute:
                    Audio.SetMute(command.Value!.Value);
                    break;
                case AgentCommandNames.AudioSetOutput:
                    Audio.SetDefaultOutput(command.DeviceId!);
                    break;
                case AgentCommandNames.AudioGetSessions:
                    return new ResponseMessage(command.Id, true, Sessions: Audio.GetSessions());
                case AgentCommandNames.AudioSetSessionVolume:
                    Audio.SetSessionVolume(command.SessionId!, ClampPercent(command.Volume!.Value));
                    break;
                case AgentCommandNames.AudioSetSessionMute:
                    Audio.SetSessionMute(command.SessionId!, command.Value!.Value);
                    break;
                case AgentCommandNames.MediaPlayPause:
                    await Media.PlayPauseAsync();
                    break;
                case AgentCommandNames.MediaNext:
                    await Media.NextAsync();
                    break;
                case AgentCommandNames.MediaPrevious:
                    await Media.PreviousAsync();
                    break;
            }

            return new ResponseMessage(command.Id, true);
        }
        catch (PcControlException ex)
        {
            Logger.LogInformation("{Command} refused: {Code} {Message}", command.Cmd, ex.Code, ex.Message);
            return Fail(command, new AgentError(ex.Code, ex.Message));
        }
        catch (COMException ex)
        {
            Logger.LogWarning("{Command} failed in Windows: 0x{HResult:X8} {Message}", command.Cmd, ex.HResult, ex.Message);
            return Fail(command, new AgentError(
                command.Cmd.StartsWith("media.", StringComparison.Ordinal) ? AgentErrorCodes.MediaUnavailable : AgentErrorCodes.AudioUnavailable,
                "Windows refused the change."));
        }
    }

    /// <summary>
    /// Clamps a percentage to 0–100.
    /// </summary>
    /// <param name="value">The requested value.</param>
    /// <returns>The value, within 0–100.</returns>
    public static int ClampPercent(int value) => Math.Clamp(value, 0, 100);

    private static AgentError? Validate(AgentCommand command)
    {
        return command.Cmd switch
        {
            AgentCommandNames.AudioSetVolume when command.Volume == null => BadRequest("audio.setVolume requires a volume."),
            AgentCommandNames.AudioSetMute when command.Value == null => BadRequest("audio.setMute requires a value."),
            AgentCommandNames.AudioSetOutput when string.IsNullOrEmpty(command.DeviceId) => BadRequest("audio.setOutput requires a deviceId."),
            AgentCommandNames.AudioSetSessionVolume when string.IsNullOrEmpty(command.SessionId) || command.Volume == null =>
                BadRequest("audio.setSessionVolume requires a sessionId and a volume."),
            AgentCommandNames.AudioSetSessionMute when string.IsNullOrEmpty(command.SessionId) || command.Value == null =>
                BadRequest("audio.setSessionMute requires a sessionId and a value."),
            AgentCommandNames.AudioSetVolume or AgentCommandNames.AudioSetMute or AgentCommandNames.AudioSetOutput
                or AgentCommandNames.AudioGetSessions or AgentCommandNames.AudioSetSessionVolume
                or AgentCommandNames.AudioSetSessionMute or AgentCommandNames.MediaPlayPause
                or AgentCommandNames.MediaNext or AgentCommandNames.MediaPrevious => null,
            _ => BadRequest($"Unknown command '{command.Cmd}'.")
        };
    }

    private static AgentError BadRequest(string message) => new(AgentErrorCodes.BadRequest, message);

    private static ResponseMessage Fail(AgentCommand command, AgentError error) => new(command.Id, false, error);
}
