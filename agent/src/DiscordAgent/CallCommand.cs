using DiscordAgent.Auth;
using DiscordAgent.Rpc;
using Microsoft.Extensions.DependencyInjection;

namespace DiscordAgent;

/// <summary>
/// The <c>--call &lt;id&gt;</c> diagnostic: authenticates with the stored grant and joins
/// one DM or group DM's call with <c>SELECT_VOICE_CHANNEL</c>, printing what Discord
/// returns (message text redacted). For finding out whether joining an empty DM call
/// rings the others.
/// </summary>
public static class CallCommand
{
    /// <summary>
    /// Joins the channel's call and prints the result.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="channelId">The DM or group DM to call.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, string channelId, CancellationToken cancellationToken)
    {
        var connector = services.GetRequiredService<DiscordConnector>();
        var authenticator = services.GetRequiredService<DiscordAuthenticator>();

        try
        {
            await using var client = await connector.ConnectAsync(cancellationToken);
            var auth = await authenticator.AuthenticateAsync(client, cancellationToken);
            if (auth.Outcome != AuthOutcome.Authenticated)
            {
                Console.Error.WriteLine($"Not authenticated ({auth.Outcome}); run --authorize first.");
                return 3;
            }

            var started = DateTimeOffset.UtcNow;
            var data = await client.SendCommandAsync(
                RpcCommands.SelectVoiceChannel,
                new { ChannelId = channelId, Force = true },
                cancellationToken);
            Console.WriteLine($"SELECT_VOICE_CHANNEL ok in {(DateTimeOffset.UtcNow - started).TotalMilliseconds:F0} ms");
            Console.WriteLine(RpcPayloads.ToRedactedJson(data));
            return 0;
        }
        catch (DiscordNotRunningException)
        {
            Console.Error.WriteLine("Discord is not running.");
            return 2;
        }
        catch (DiscordRpcException ex)
        {
            Console.Error.WriteLine($"Discord refused: {ex.Message}");
            return 3;
        }
    }
}
