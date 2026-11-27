using System.Text.Json;
using DiscordAgent.Auth;
using DiscordAgent.Rpc;
using Microsoft.Extensions.DependencyInjection;

namespace DiscordAgent;

/// <summary>
/// The <c>--authorize</c> mode: runs Discord's consent flow once, interactively, and
/// stores the grant for the worker to use.
/// </summary>
public static class AuthorizeCommand
{
    /// <summary>
    /// Runs the consent flow and reports the result on the console.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var connector = services.GetRequiredService<DiscordConnector>();
        var authenticator = services.GetRequiredService<DiscordAuthenticator>();

        Console.WriteLine("Connecting to Discord...");
        try
        {
            await using var client = await connector.ConnectAsync(cancellationToken);
            Console.WriteLine("Connected. Approve the authorization dialog in Discord (waiting up to 5 minutes)...");

            var authenticated = await authenticator.AuthorizeInteractiveAsync(client, cancellationToken);

            // The AUTHENTICATE response also carries the access token; print only what is safe.
            var user = authenticated.GetProperty("user");
            Console.WriteLine();
            Console.WriteLine($"Authorized as   {user.GetProperty("username").GetString()}");
            Console.WriteLine($"Application     {authenticated.GetProperty("application").GetProperty("name").GetString()}");
            Console.WriteLine($"Scopes          {string.Join(' ', authenticated.GetProperty("scopes").EnumerateArray().Select(s => s.GetString()))}");
            Console.WriteLine($"Expires         {authenticated.GetProperty("expires").GetString()}");

            // Prove the voice scopes actually work, not merely that they were granted.
            var settings = await client.SendCommandAsync(RpcCommands.GetVoiceSettings, null, cancellationToken);
            Console.WriteLine($"Self mute/deaf  {settings.GetProperty("mute").GetBoolean()} / {settings.GetProperty("deaf").GetBoolean()}");

            var channel = await client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, cancellationToken);
            Console.WriteLine(channel.ValueKind == JsonValueKind.Object
                ? $"In call         {channel.GetProperty("id").GetString()} ({channel.GetProperty("voice_states").GetArrayLength()} participants)"
                : "In call         no");

            Console.WriteLine();
            Console.WriteLine("Grant stored. The agent will use it from now on; it refreshes automatically.");
            return 0;
        }
        catch (DiscordNotRunningException)
        {
            Console.Error.WriteLine("Discord is not running. Start Discord and try again.");
            return 2;
        }
        catch (DiscordRpcException ex)
        {
            Console.Error.WriteLine($"Discord refused: {ex.Message}");
            if (ex.RpcMessage.Contains("scope", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine(
                    "This looks like a scope rejection. The RPC scopes rely on the undocumented app-owner " +
                    "exception — make sure you are authorizing with the Discord account that owns the application.");
            }

            return 3;
        }
        catch (DiscordOAuthException ex)
        {
            Console.Error.WriteLine($"Token exchange failed: {ex.Message}");
            Console.Error.WriteLine("Check Discord:ClientSecret and that Discord:RedirectUri is registered on the application.");
            return 4;
        }
        catch (TimeoutException)
        {
            Console.Error.WriteLine("Timed out waiting for the authorization dialog to be approved.");
            return 5;
        }
    }
}
