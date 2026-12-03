using DiscordAgent.Auth;
using DiscordAgent.Rpc;
using Microsoft.Extensions.DependencyInjection;

namespace DiscordAgent;

/// <summary>
/// The <c>--channel &lt;id&gt;</c> diagnostic: authenticates with the stored grant and
/// prints what <c>GET_CHANNEL</c> returns for one channel, with message text redacted.
/// For finding out what Discord reports about a DM, group or server channel.
/// </summary>
public static class ChannelCommand
{
    /// <summary>
    /// Reads the channel and prints it.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="channelId">The channel to read.</param>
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

            var data = await client.SendCommandAsync(RpcCommands.GetChannel, new { ChannelId = channelId }, cancellationToken);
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
