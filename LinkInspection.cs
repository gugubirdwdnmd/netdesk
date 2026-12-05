using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

static class LinkInspection
{
    static readonly Lazy<HashSet<string>> Rules = new Lazy<HashSet<string>>(LoadRules);
    static HashSet<string> LoadRules()
    {
        var rules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var idn = new IdnMapping();
        using (var stream = typeof(LinkInspection).Assembly.GetManifestResourceStream("suffixes"))
        using (var file = new StreamReader(stream, Encoding.UTF8))
        {
            string line;
            while ((line = file.ReadLine()) != null)
            {
                if (line.Length == 0 || line.StartsWith("//")) continue;
                string prefix = line.StartsWith("!") ? "!" : line.StartsWith("*.") ? "*." : "";
                rules.Add(prefix + idn.GetAscii(line.Substring(prefix.Length)));
            }
        }
        return rules;
    }

    static string Domain(string host)
    {
        var labels = host.TrimEnd('.').Split('.');
        int count = 1;
        for (int i=0; i<labels.Length; i++)
        {
            string tail = string.Join(".",labels,i,labels.Length-i);
            if (Rules.Value.Contains("!"+tail)) { count=labels.Length-i-1; break; }
            if (Rules.Value.Contains(tail)) count=Math.Max(count,labels.Length-i);
            if (i>0 && Rules.Value.Contains("*."+tail)) count=Math.Max(count,labels.Length-i+1);
        }
        return labels.Length>count ? string.Join(".",labels,labels.Length-count-1,count+1) : "无（主机名本身为公共后缀或单标签）";
    }

    public static string Inspect(string input)
    {
        string text=input.Trim();
        Uri uri;
        if(!Uri.TryCreate(text.Contains("://")?text:"https://"+text,UriKind.Absolute,out uri)
            || (uri.Scheme!="http" && uri.Scheme!="https") || uri.Host.Length==0)
            throw new ArgumentException("请输入 HTTP 或 HTTPS 网址");
        bool dns=uri.HostNameType==UriHostNameType.Dns;
        string host=uri.IdnHost;
        return string.Join(Environment.NewLine,new[]{
            "注册域（含托管平台后缀）  "+(dns ? Domain(host) : "无（IP 地址）"),
            "完整主机名  "+(dns ? new IdnMapping().GetUnicode(host) : uri.Host),
            "ASCII 主机  "+host, "协议  "+uri.Scheme, "端口  "+uri.Port,
            "路径  "+uri.AbsolutePath, "参数  "+uri.Query, "片段  "+uri.Fragment,
            uri.UserInfo.Length==0?"":"此网址含 @ 前的用户信息。实际连接的主机见上方。"
        }).TrimEnd();
    }
}
