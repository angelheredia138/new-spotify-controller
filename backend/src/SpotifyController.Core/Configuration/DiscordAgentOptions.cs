using System.ComponentModel.DataAnnotations;

namespace SpotifyController.Core.Configuration;

/// <summary>
/// Configuration for the link to the Discord agent on the Windows PC.
/// <para>
/// Discord control is off unless <see cref="Enabled"/> is set, and its settings are
/// validated only when it is on. An appliance without the agent must keep starting and
/// playing music exactly as before.
/// </para>
/// </summary>
public class DiscordAgentOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "DiscordAgent";

    /// <summary>
    /// The minimum length of <see cref="AgentToken"/>.
    /// </summary>
    public const int MinimumTokenLength = 32;

    /// <summary>
    /// Whether Discord control is enabled.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The shared bearer token the agent presents when it connects. Must match
    /// <c>Pi:AgentToken</c> in the agent's configuration. Set it outside source control.
    /// </summary>
    public string AgentToken { get; set; } = string.Empty;

    /// <summary>
    /// Whether the browser-facing Discord endpoints require a logged-in session.
    /// <para>
    /// Kestrel listens on every interface, so without this anything on the LAN could
    /// mute the user or join them into calls. Turn it off only for local testing.
    /// </para>
    /// </summary>
    public bool RequireSpotifySession { get; set; } = true;

    /// <summary>
    /// Whether the agent endpoint refuses connections that did not arrive over HTTPS.
    /// <para>
    /// Turn this on once Kestrel has an HTTPS endpoint for the agent. Without it, an agent
    /// misconfigured with a <c>ws://</c> URL would still connect — sending the bearer
    /// token across the LAN in the clear.
    /// </para>
    /// </summary>
    public bool RequireHttps { get; set; }

    /// <summary>
    /// How long to wait for the agent to answer a command. Longer than the agent's own
    /// 10-second Discord timeout, so its more specific error arrives first.
    /// </summary>
    [Range(1, 120)]
    public int CommandTimeoutSeconds { get; set; } = 12;

    /// <summary>
    /// How often to ping the agent.
    /// </summary>
    [Range(1, 120)]
    public int HeartbeatIntervalSeconds { get; set; } = 15;

    /// <summary>
    /// Declare the agent lost after hearing nothing for this long.
    /// </summary>
    [Range(2, 600)]
    public int HeartbeatTimeoutSeconds { get; set; } = 45;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
        {
            yield break;
        }

        if (string.IsNullOrWhiteSpace(AgentToken) || AgentToken.Length < MinimumTokenLength)
        {
            yield return new ValidationResult(
                $"DiscordAgent:AgentToken must be at least {MinimumTokenLength} characters when DiscordAgent:Enabled is true.",
                new[] { nameof(AgentToken) });
        }

        if (HeartbeatTimeoutSeconds <= HeartbeatIntervalSeconds)
        {
            yield return new ValidationResult(
                "DiscordAgent:HeartbeatTimeoutSeconds must be longer than DiscordAgent:HeartbeatIntervalSeconds.",
                new[] { nameof(HeartbeatTimeoutSeconds) });
        }
    }
}
