using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using QRCoder;

namespace SimDash.Web;

public static class Network
{
    /// <summary>
    /// IPv4 de la LAN, la más probable primero: interfaces con puerta de enlace (la red de casa) antes que
    /// adaptadores virtuales (Hyper-V, WSL, VirtualBox, VPN…).
    /// </summary>
    public static List<IPAddress> LanAddresses()
    {
        var found = new List<(IPAddress Ip, int Score)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            IPInterfaceProperties props;
            try { props = ni.GetIPProperties(); } catch (NetworkInformationException) { continue; }
            bool gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            string desc = (ni.Name + " " + ni.Description).ToLowerInvariant();
            bool virt = new[] { "virtual", "vethernet", "hyper-v", "wsl", "vmware", "vbox", "docker", "tailscale", "zerotier", "vpn", "tap-", "loopback" }.Any(desc.Contains);
            foreach (var ua in props.UnicastAddresses)
            {
                var ip = ua.Address;
                if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) continue;
                var b = ip.GetAddressBytes();
                if (b[0] == 169 && b[1] == 254) continue; // sin DHCP
                bool priv = b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
                int score = (gateway ? 4 : 0) + (priv ? 2 : 0) + (virt ? -5 : 0) + (ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 ? 1 : 0);
                found.Add((ip, score));
            }
        }
        return found.OrderByDescending(f => f.Score).Select(f => f.Ip).Distinct().ToList();
    }

    /// <summary>QR para la consola con medios bloques (dos filas de módulos por línea).</summary>
    public static string[] ConsoleQr(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.L);
        var m = data.ModuleMatrix;
        int n = m.Count;
        var lines = new List<string>();
        for (int y = 0; y < n; y += 2)
        {
            var sb = new System.Text.StringBuilder(n);
            for (int x = 0; x < n; x++)
            {
                bool top = m[y][x];
                bool bottom = y + 1 < n && m[y + 1][x];
                sb.Append((top, bottom) switch
                {
                    (true, true) => '█',
                    (true, false) => '▀',
                    (false, true) => '▄',
                    _ => ' ',
                });
            }
            lines.Add(sb.ToString());
        }
        return lines.ToArray();
    }

    public static string SvgQr(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(8);
    }
}
