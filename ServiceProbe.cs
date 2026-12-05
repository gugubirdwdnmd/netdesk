using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

static class ServiceProbe
{
    public static Uri Parse(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        Uri uri;
        if (!Uri.TryCreate(text.Contains("://") ? text : "https://" + text, UriKind.Absolute, out uri)
            || (uri.Scheme != "http" && uri.Scheme != "https") || uri.Port < 1
            || uri.UserInfo.Length > 0 || uri.Host.Length == 0)
            throw new ArgumentException("请输入域名或 HTTP(S) 网址，可指定端口。");
        return new Uri(uri.GetLeftPart(UriPartial.Authority));
    }

    public static Uri[] ParseTargets(string text)
    {
        var parts=text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length>2)throw new ArgumentException("每次最多对照两个目标，请以空格分隔。");
        return parts.Select(Parse).Distinct().ToArray();
    }
    public static Task<string> Sample(Uri target)
    {
        return SampleTargets(target==null?new Uri[0]:new[]{target});
    }
    public static async Task<string> SampleTargets(Uri[] targets)
    {
        var checks=new[]{Task.Run(()=>Gateways())}.Concat(targets.Select(Connect)).ToArray();
        return string.Join("   |   ",await Task.WhenAll(checks));
    }

    static string Gateways()
    {
        try
        {
            var gateways = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                .Select(g => g.Address).Where(ip => ip.AddressFamily == AddressFamily.InterNetwork)
                .Distinct().ToArray();
            if (gateways.Length == 0) return "无 IPv4 网关";
            return string.Join("   ", gateways.Select(ip =>
            {
                try { using (var ping = new Ping()) {
                    var reply = ping.Send(ip, 900);
                    return "网关 " + ip + "  " + (reply.Status == IPStatus.Success
                        ? reply.RoundtripTime + " ms" : reply.Status.ToString());
                }} catch (Exception ex) { return "网关 " + ip + "  " + ex.GetBaseException().Message; }
            }));
        }
        catch (Exception ex) { return "网关读取失败  " + ex.Message; }
    }

    static async Task<string> Connect(Uri target)
    {
        var label = "TCP " + target.Authority + "  ";
        using (var client = new TcpClient(AddressFamily.InterNetworkV6))
        {
            try
            {
                client.Client.DualMode = true;
                var sw = Stopwatch.StartNew();
                var connect = client.ConnectAsync(target.DnsSafeHost, target.Port);
                if (await Task.WhenAny(connect, Task.Delay(2200)) != connect)
                {
                    ObserveFailure(connect);
                    return label + "超时";
                }
                await connect;
                return label + "已连接 " + sw.ElapsedMilliseconds + " ms";
            }
            catch (Exception ex) { return label + ex.GetBaseException().Message; }
        }
    }

    static async void ObserveFailure(Task task)
    {
        try { await task; } catch (Exception) { /* Timeout already recorded. */ }
    }
}
