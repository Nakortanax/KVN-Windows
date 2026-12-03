using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.Security;
using System.Text;

namespace VPNSL.Windows;

internal static class KvnInstanceGuard
{
    internal static bool HasOtherInstance()
    {
        var processes = Process.GetProcessesByName("KVN.Windows");
        try { return processes.Any(p => p.Id != Environment.ProcessId); }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    internal static void AssertNoOtherInstance()
    {
        if (HasOtherInstance())
            throw new InvalidOperationException("Другой КВН запущен. Закройте его перед подключением.");
    }
}

internal static class KvnConnectivity
{
    private static (int Index, IPAddress Address)? Find(string name)
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            var properties = nic.GetIPProperties();
            var index = properties.GetIPv4Properties()?.Index;
            if (index is null || (!string.Equals(nic.Name, name, StringComparison.OrdinalIgnoreCase)
                && name != index.Value.ToString())) continue;
            var ip = properties.UnicastAddresses.FirstOrDefault(x =>
                x.Address.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(x.Address))?.Address;
            if (ip is not null) return (index.Value, ip);
        }
        return null;
    }

    private static Socket Open((int Index, IPAddress Address) nic)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            // Windows IP_UNICAST_IF uses a network-byte-order interface index.
            socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31, IPAddress.HostToNetworkOrder(nic.Index));
            socket.Bind(new IPEndPoint(nic.Address, 0));
            return socket;
        }
        catch { socket.Dispose(); throw; }
    }

    internal static async Task<bool> ProbeTcpAsync(string name, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var nic = Find(name);
            if (nic is null) return false;
            using var socket = Open(nic.Value);
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Parse("1.1.1.1"), 443), timeout.Token);
            return socket.Connected;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    internal static async Task<bool> ProbeHttpsAsync(string name, string host, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var nic = Find(name);
            if (nic is null) return false;
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, timeout.Token);
            foreach (var ip in addresses.Take(3))
            {
                try
                {
                    using var socket = Open(nic.Value);
                    await socket.ConnectAsync(new IPEndPoint(ip, 443), timeout.Token);
                    using var stream = new NetworkStream(socket);
                    using var ssl = new SslStream(stream);
                    await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, timeout.Token);
                    var path = host == "www.google.com" ? "/generate_204" : "/";
                    var request = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\nConnection: close\r\n\r\n");
                    await ssl.WriteAsync(request, timeout.Token);
                    using var reader = new StreamReader(ssl, Encoding.ASCII);
                    var line = await reader.ReadLineAsync(timeout.Token);
                    if (line is not null && line.StartsWith("HTTP/1.") &&
                        line.Split(' ').ElementAtOrDefault(1) is string code &&
                        (host == "www.google.com" ? code == "204" : code.StartsWith("2") || code.StartsWith("3")))
                        return true;
                }
                catch (Exception) when (!timeout.IsCancellationRequested) { }
            }
            return false;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }
}
