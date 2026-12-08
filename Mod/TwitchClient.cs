using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace ValleyFinder;

public record ChatCommand(string User, string Word, string Argument, bool IsPrivileged);

/// <summary>
/// Reads Twitch chat anonymously over IRC (TLS). Read-only: it never posts and needs no password or token.
/// Runs on a background thread; the game thread drains <see cref="Commands"/>.
/// </summary>
public class TwitchClient
{
    public ConcurrentQueue<ChatCommand> Commands { get; } = new();

    volatile string _status = "Not connected";
    volatile bool _connected;
    CancellationTokenSource _cts;

    public string Status => _status;
    public bool Connected => _connected;
    public bool Running => _cts != null;
    public string Channel { get; private set; } = "";

    /// <summary>Accepts "name", "#name" or a twitch.tv link; returns "" if it can't be a channel name.</summary>
    public static string CleanChannel(string text)
    {
        text = (text ?? "").Trim().ToLowerInvariant();
        int at = text.IndexOf("twitch.tv/", StringComparison.Ordinal);
        if (at >= 0) text = text[(at + 10)..];
        text = text.TrimStart('#', '@').Split('/', '?')[0];
        return text.Length is >= 3 and <= 25 && text.All(c => c == '_' || (c < 128 && char.IsLetterOrDigit(c))) ? text : "";
    }

    public void Start(string channel)
    {
        Stop();
        channel = CleanChannel(channel);
        if (channel == "") { _status = "That doesn't look like a channel name"; return; }
        Channel = channel;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _status = "Connecting to #" + channel + "...";
        Task.Run(() => Loop(channel, ct));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        _connected = false;
        _status = "Not connected";
        Commands.Clear();
    }

    async Task Loop(string channel, CancellationToken ct)
    {
        int backoff = 2;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var tcp = new TcpClient();
                using var reg = ct.Register(() => { try { tcp.Close(); } catch { } });
                await tcp.ConnectAsync("irc.chat.twitch.tv", 6697, ct);
                using var ssl = new SslStream(tcp.GetStream());
                await ssl.AuthenticateAsClientAsync("irc.chat.twitch.tv");
                using var reader = new StreamReader(ssl, Encoding.UTF8);
                using var writer = new StreamWriter(ssl, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };

                await writer.WriteLineAsync("CAP REQ :twitch.tv/tags");
                await writer.WriteLineAsync("PASS SCHMOOPIIE");
                await writer.WriteLineAsync("NICK justinfan" + Random.Shared.Next(10000, 99999));
                await writer.WriteLineAsync("JOIN #" + channel);

                string line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    if (ct.IsCancellationRequested) return;
                    if (line.StartsWith("PING", StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("PONG" + line[4..]);
                        continue;
                    }
                    // 366 = end of names list, sent once the join really worked
                    if (line.Contains(" 366 ") || line.Contains(" ROOMSTATE #" + channel))
                    {
                        _connected = true;
                        _status = "Connected to #" + channel;
                        backoff = 2;
                    }
                    var cmd = Parse(line);
                    if (cmd != null && Commands.Count < 50) Commands.Enqueue(cmd);
                }
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) _status = "Connection lost, retrying (" + ex.GetType().Name + ")";
            }

            if (ct.IsCancellationRequested) return;
            _connected = false;
            try { await Task.Delay(TimeSpan.FromSeconds(backoff), ct); } catch { return; }
            backoff = Math.Min(backoff * 2, 60);
        }
    }

    public static ChatCommand Parse(string line)
    {
        int priv = line.IndexOf(" PRIVMSG ", StringComparison.Ordinal);
        if (priv < 0) return null;
        int msgStart = line.IndexOf(" :", priv, StringComparison.Ordinal);
        if (msgStart < 0) return null;
        string message = line[(msgStart + 2)..].Trim();
        if (!message.StartsWith('!')) return null;
        var parts = message[1..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        string user = null, badges = "";
        int sp = line.StartsWith('@') ? line.IndexOf(' ') : -1;
        if (sp > 1)
        {
            foreach (var tag in line[1..sp].Split(';'))
            {
                int eq = tag.IndexOf('=');
                if (eq < 0) continue;
                var key = tag[..eq]; var val = tag[(eq + 1)..];
                if (key == "display-name") user = val;
                else if (key == "badges") badges = val;
            }
        }
        if (string.IsNullOrEmpty(user))
        {
            int colon = line.IndexOf(':', sp > 0 ? sp : 0);
            int bang = colon >= 0 ? line.IndexOf('!', colon) : -1;
            user = bang > colon ? line[(colon + 1)..bang] : "chat";
        }

        string arg = parts.Length > 1 ? parts[1].Trim() : "";
        if (arg.Length > 40) arg = arg[..40];
        return new ChatCommand(user, parts[0].ToLowerInvariant(), arg,
            badges.Contains("broadcaster/") || badges.Contains("moderator/"));
    }
}
