using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;

sealed class EventJournal
{
    readonly string directory;
    DateTime cleaned;
    public EventJournal(string directory) { this.directory = directory; }

    public void Append(DateTime time, string text)
    {
        Directory.CreateDirectory(directory);
        if (cleaned != time.Date)
        {
            foreach (var file in Directory.GetFiles(directory, "????-??-??.log"))
            {
                DateTime date;
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None,
                    out date) && date < time.Date.AddDays(-6)) File.Delete(file);
            }
            cleaned = time.Date;
        }
        File.AppendAllText(Path.Combine(directory, time.ToString("yyyy-MM-dd") + ".log"),
            time.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine, Encoding.UTF8);
    }

    List<string> ReadDays(DateTime first,DateTime last)
    {
        var rows = new List<string>();
        for (DateTime day=first.Date;day<=last.Date;day=day.AddDays(1))
        {
            var file = Path.Combine(directory, day.ToString("yyyy-MM-dd") + ".log");
            if (File.Exists(file))
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var reader=new StreamReader(stream,Encoding.UTF8)){
                    string row;while((row=reader.ReadLine())!=null)rows.Add(row);
                }
        }
        return rows;
    }
    internal string Around(DateTime at)
    {
        var start=at.AddSeconds(-30);var end=at.AddSeconds(30);
        var rows=ReadDays(start.AddDays(-1),end);
        var window=rows.Where(row=>{DateTime time;return Timestamp(row,out time)&&time>=start&&time<=end;}).ToList();
        string previous=PreviousAssociation(rows,start);
        try{window.AddRange(WirelessEvents(start,end.AddSeconds(1)));}
        catch(EventLogException ex){window.Add("无线日志不可用  "+ex.Message);}
        catch(UnauthorizedAccessException){window.Add("没有权限读取无线日志");}
        string report=window.Count==0?"此前后 30 秒没有可用记录":string.Join(Environment.NewLine,window.OrderBy(row=>row,StringComparer.Ordinal));
        return previous==null?report:previous+Environment.NewLine+report;
    }
    static string PreviousAssociation(List<string> rows,DateTime before)
    {
        for(int i=rows.Count-1;i>=0;i--){
            var row=rows[i];DateTime stamp;
            if(!Timestamp(row,out stamp)||stamp>=before)continue;
            if(row.EndsWith("  记录开始",StringComparison.Ordinal))break;
            if(row.Length>21 && row.IndexOf("无线关联  ",21,StringComparison.Ordinal)==21)
                return "窗口前最近观测  "+row;
        }
        return null;
    }
    public string Review(DateTime now)
    {
        var rows=ReadDays(now.AddDays(-6),now);
        var markers = rows.Where(r => r.Length>21 && r.Substring(21).StartsWith("★ 用户标记",StringComparison.Ordinal)).ToList();
        var lines = new List<string>();
        lines.Add("近七天的标记与前后 30 秒记录");
        if (markers.Count == 0) lines.Add("还没有标记。掉线时按 F8 或已注册的全局快捷键。");
        int index = 0;
        foreach (var marker in markers.Skip(Math.Max(0, markers.Count - 12)))
        {
            DateTime at;
            if (!Timestamp(marker, out at)) continue;
            lines.Add(""); lines.Add("【" + marker + "】");
            string previous=PreviousAssociation(rows,at.AddSeconds(-30));
            if(previous!=null)lines.Add(previous);
            var window=new List<string>();
            DateTime stamp;
            while (index < rows.Count && Timestamp(rows[index], out stamp) && stamp < at.AddSeconds(-30)) index++;
            for (int i = index; i < rows.Count; i++)
            {
                if (!Timestamp(rows[i], out stamp)) continue;
                if (stamp > at.AddSeconds(30)) break;
                window.Add(rows[i]);
            }
            try {window.AddRange(WirelessEvents(at.AddSeconds(-30),at.AddSeconds(31)));}
            catch(EventLogException ex){lines.Add("无线日志不可用  "+ex.Message);}
            catch(UnauthorizedAccessException){lines.Add("没有权限读取无线日志");}
            string observation=Observation(window);
            if(observation!=null)lines.Add(observation);
            lines.AddRange(window.OrderBy(row=>row,StringComparer.Ordinal));
        }
        lines.Add(""); lines.Add("最近 60 条记录");
        lines.AddRange(rows.Skip(Math.Max(0, rows.Count - 60)));
        return string.Join(Environment.NewLine, lines);
    }
    internal static string Observation(IEnumerable<string> rows)
    {
        bool mixed=false,gatewayResponded=false,serviceFailure=false;
        foreach(var row in rows){
            if(row.Contains("Windows 无线事件 8003  已断开"))
                return "观察结果  Windows 在这段时间记录了无线断开，可先检查无线链路。";
            int boundary=row.IndexOf("   |   TCP ",StringComparison.Ordinal);
            if(boundary<0)continue;
            var services=row.Substring(boundary).Split(new[]{"   |   TCP "},StringSplitOptions.RemoveEmptyEntries);
            bool connected=services.Any(s=>s.Contains("  已连接 "));
            bool failed=services.Any(s=>!s.Contains("  已连接 "));
            mixed|=connected&&failed;
            if(failed && row.Substring(0,boundary).Contains(" ms"))gatewayResponded=true;
            serviceFailure|=failed;
        }
        if(mixed)return "观察结果  同一轮检查中，一个目标端口已连接，另一个未连接。可优先检查失败的目标及其访问路径。";
        if(gatewayResponded)return "观察结果  目标 TCP 连接失败时，至少一个本机网关仍有回应。可继续对照目标服务和外网路径。";
        if(serviceFailure)return "观察结果  这段时间观察到目标 TCP 连接失败。";
        return null;
    }
    internal static List<string> WirelessEvents(DateTime start,DateTime end)
    {
        string from=start.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
        string until=end.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
        string xpath="*[System[(EventID=8000 or EventID=8001 or EventID=8002 or EventID=8003) and TimeCreated[@SystemTime >= '"+from+"' and @SystemTime < '"+until+"']]]";
        var query=new EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational",PathType.LogName,xpath);
        var result=new List<string>();
        using(var reader=new EventLogReader(query)){
            EventRecord ev;
            while((ev=reader.ReadEvent())!=null)using(ev){
                if(!ev.TimeCreated.HasValue)continue;
                string label=ev.Id==8000?"开始连接":ev.Id==8001?"连接成功":ev.Id==8002?"连接失败":"已断开";
                result.Add(ev.TimeCreated.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"  Windows 无线事件 "+ev.Id+"  "+label);
            }
        }
        return result;
    }
    static bool Timestamp(string row, out DateTime time)
    {
        return DateTime.TryParseExact(row.Length >= 19 ? row.Substring(0,19) : "", "yyyy-MM-dd HH:mm:ss",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out time);
    }
}
