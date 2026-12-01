using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Quotation.Contracts;

namespace Quotation.ApiClient;

/// <summary>NW-1: why the server could not be reached.</summary>
public enum ReachCase
{
    /// <summary>It answers now (it was a moment's trouble): sign in again.</summary>
    AnswersNow,
    /// <summary>The server PC is on the network but port 5080 does not answer: most likely its network turned Public.</summary>
    Blocked,
    /// <summary>The server PC answers but nothing listens on the port: the Quotation Server is not running.</summary>
    NotStarted,
    /// <summary>A Quotation Server answers at another address (the server PC got a new address).</summary>
    NewAddress,
    /// <summary>Nothing answers: the server PC is off or not on this network.</summary>
    NotFound,
}

/// <summary>The result of the check: the case, and for <see cref="ReachCase.NewAddress"/> the address that works.</summary>
public sealed record ReachResult(ReachCase Case, string Host, string? PcName = null, string? NewServerUrl = null);

/// <summary>How the port answered.</summary>
public enum PortAnswer { Accepted, Refused, NoAnswer }

/// <summary>
/// NW-1: after a failed sign-in, tells apart why the Quotation Server cannot be reached — a few seconds at most, only on the
/// office network: the server's port, the Quotation Server finder (any server on the network), and whether the server PC
/// itself answers (ping, or its network card seen by this PC).
/// </summary>
public static class ServerReachability
{
    public static async Task<ReachResult> CheckAsync(Uri server, CancellationToken ct = default)
    {
        var host = server.Host;
        var port = server.Port;
        var address = await ResolveAsync(host, ct).ConfigureAwait(false);
        // 4 s: Windows tries a refused connection again for about 2 s before it says "refused"
        var answer = address is null ? PortAnswer.NoAnswer : await PortAsync(address, port, TimeSpan.FromSeconds(4), ct).ConfigureAwait(false);
        if (answer == PortAnswer.Accepted) return new(ReachCase.AnswersNow, host);
        if (answer == PortAnswer.Refused) return new(ReachCase.NotStarted, host);

        var servers = await FindServersAsync(port, ct).ConfigureAwait(false);
        foreach (var (at, name, serverPort) in servers)
        {
            if (address is not null && at.Equals(address)) continue;
            if (await PortAsync(at, serverPort, TimeSpan.FromSeconds(1.5), ct).ConfigureAwait(false) == PortAnswer.Accepted)
                return new(ReachCase.NewAddress, host, name, $"http://{at}:{serverPort}");
        }
        var sameAnswered = address is not null && servers.Any(s => s.Address.Equals(address));
        var alive = sameAnswered || (address is not null && await IsOnNetworkAsync(address, ct).ConfigureAwait(false));
        return new(Decide(answer, alive, foundElsewhere: false), host, servers.FirstOrDefault(s => address is not null && s.Address.Equals(address)).Name);
    }

    /// <summary>The case from what was seen (kept apart so it can be tested without a network).</summary>
    public static ReachCase Decide(PortAnswer port, bool serverPcAnswers, bool foundElsewhere) => port switch
    {
        PortAnswer.Accepted => ReachCase.AnswersNow,
        PortAnswer.Refused => ReachCase.NotStarted,
        _ when foundElsewhere => ReachCase.NewAddress,
        _ when serverPcAnswers => ReachCase.Blocked,
        _ => ReachCase.NotFound,
    };

    private static async Task<IPAddress?> ResolveAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var ip)) return ip;
        if (ServerFinder.IsPcName(host) && await ServerFinder.FindAsync(host, 5080, ct).ConfigureAwait(false) is { } found) return found;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(2));
            var all = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cts.Token).ConfigureAwait(false);
            return all.FirstOrDefault();
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }

    public static async Task<PortAnswer> PortAsync(IPAddress address, int port, TimeSpan wait, CancellationToken ct)
    {
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(wait);
        try
        {
            await socket.ConnectAsync(address, port, cts.Token).ConfigureAwait(false);
            return PortAnswer.Accepted;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
        {
            return PortAnswer.Refused;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return PortAnswer.NoAnswer;
        }
    }

    /// <summary>Every Quotation Server on the office network (the finder question for any server).</summary>
    private static async Task<List<(IPAddress Address, string Name, int Port)>> FindServersAsync(int port, CancellationToken ct)
    {
        var found = new List<(IPAddress, string, int)>();
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
            if (OperatingSystem.IsWindows())
            {
                try { udp.Client.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null); }
                catch (SocketException) { }
            }
            var question = FinderMessages.FindRequest("");
            foreach (var target in ServerFinder.AskAt?.ToList() ?? ServerFinder.BroadcastAddresses())
            {
                try { await udp.SendAsync(question, new IPEndPoint(target, port), ct).ConfigureAwait(false); }
                catch (SocketException) { }
            }
            var until = DateTime.UtcNow.AddSeconds(1.5);
            while (DateTime.UtcNow < until && !ct.IsCancellationRequested)
            {
                using var slice = CancellationTokenSource.CreateLinkedTokenSource(ct);
                slice.CancelAfter(until - DateTime.UtcNow);
                try
                {
                    var reply = await udp.ReceiveAsync(slice.Token).ConfigureAwait(false);
                    if (FinderMessages.TryReadAnyHere(reply.Buffer, out var name, out var serverPort)
                        && !found.Any(f => f.Item1.Equals(reply.RemoteEndPoint.Address)))
                        found.Add((reply.RemoteEndPoint.Address, name, serverPort));
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
        {
        }
        return found;
    }

    /// <summary>The server PC itself answers: a ping, or (when its firewall drops pings) its network card seen by this PC.</summary>
    private static async Task<bool> IsOnNetworkAsync(IPAddress address, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            if ((await ping.SendPingAsync(address, TimeSpan.FromSeconds(1), cancellationToken: ct).ConfigureAwait(false)).Status == IPStatus.Success)
                return true;
        }
        catch (Exception ex) when (ex is PingException or InvalidOperationException or OperationCanceledException or PlatformNotSupportedException)
        {
        }
        return await SeenOnNetworkAsync(address, ct).ConfigureAwait(false);
    }

    private static readonly Regex MacAddress = new("([0-9a-f]{1,2}[-:]){5}[0-9a-f]{1,2}", RegexOptions.IgnoreCase);

    /// <summary>This PC's list of network cards nearby ("arp") has the server PC's: it is switched on.</summary>
    private static async Task<bool> SeenOnNetworkAsync(IPAddress address, CancellationToken ct)
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())) return false;
        try
        {
            var args = OperatingSystem.IsWindows() ? $"-a {address}" : $"-n {address}";
            using var p = Process.Start(new ProcessStartInfo("arp", args)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (p is null) return false;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var text = await p.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(false);
            return text.Split('\n').Any(l => l.Contains(address.ToString(), StringComparison.Ordinal) && MacAddress.IsMatch(l)
                                             && !l.Contains("ff-ff-ff-ff-ff-ff", StringComparison.OrdinalIgnoreCase)
                                             && !l.Contains("ff:ff:ff:ff:ff:ff", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException or IOException)
        {
            return false;
        }
    }
}
