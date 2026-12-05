using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class ReportExport : DeskWindow
{
    readonly TextBox preview = new TextBox {
        Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both,
        WordWrap = false, MaxLength = 0, AcceptsReturn = true, AcceptsTab = true
    };

    public static string Summary(int action, string name, string source)
    {
        var report = new StringBuilder();
        report.AppendLine("NetDesk · " + name);
        report.AppendLine("导出时间  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        report.AppendLine();
        var lines = Regex.Split(source, @"\r?\n");
        if (action == 2 || action == 7)
        {
            int dns = lines.Count(x => x.StartsWith("DNS  "));
            int tcp = lines.Count(x => x.StartsWith("TCP  "));
            if (action == 2) report.AppendLine("DNS 返回记录  " + (dns > 0 ? "有" : "未观察到"));
            if (tcp > 0)
            {
                int connected = lines.Count(x => Regex.IsMatch(x, @"^TCP  \S+  \d+ ms\s*$"));
                report.AppendLine("TCP 连接成功  " + connected + " / " + tcp);
            }
            foreach (var line in lines)
            {
                var status = Regex.Match(line, @"^HTTP ([1-5]\d\d)\s");
                if (status.Success) report.AppendLine("HTTP 状态  " + status.Groups[1].Value);
                var family = Regex.Match(line, @"^(IPv[46])  直连  (完成|解析失败|连接失败|超时|TLS 握手失败|证书验证失败|curl 错误 \d+)  HTTP=(\d{3})(?:\s|$)");
                if(family.Success)report.AppendLine(family.Groups[1].Value+"  "+family.Groups[2].Value+
                    (family.Groups[3].Value=="000"?"":"  HTTP "+family.Groups[3].Value));
                if(line=="IPv4  无对应地址" || line=="IPv6  无对应地址")report.AppendLine(line);
            }
            if (lines.Any(x=>x.StartsWith("检查失败"))) report.AppendLine("检查过程中出现错误");
        }
        else if (action == 8)
        {
            foreach (var line in lines)
                if (Regex.IsMatch(line, @"^(哈希一致|哈希不一致|未提供参考值|签名状态  [A-Za-z]+|实际 SHA-256  [0-9A-F]{64})$"))
                    report.AppendLine(line);
        }
        else if (action == 13)
        {
            var times = lines.Select(x=>Regex.Match(x,@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)  ★"))
                .Where(x=>x.Success).Select(x=>x.Groups[1].Value).Distinct().ToArray();
            report.AppendLine("回放内的标记时间  " + string.Join("，",times));
        }
        else if (action == 5)
            report.AppendLine(lines.Any(x=>x.Trim()=="配置一致")?"配置一致":"请根据对比结果补充观察");
        else report.AppendLine("排查现象（可填写）");
        return report.ToString();
    }

    public ReportExport(int action, string name, string source)
    {
        Text = "预览并导出报告";
        Size = new Size(820,580);
        MinimumSize = new Size(580,360);
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
        mode.Items.AddRange(new[]{"简版（只含选定诊断字段）","原始结果（保留全部内容）"});
        var save = new Button { Text = "保存预览内容", AutoSize = true };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(5) };
        bar.Controls.AddRange(new Control[]{mode,save});
        Controls.Add(preview); Controls.Add(bar);
        string[] drafts = { Summary(action,name,source),source };
        int previous = -1;
        mode.SelectedIndexChanged += (s,e) => {
            if(previous >= 0) drafts[previous] = preview.Text;
            previous = mode.SelectedIndex;
            preview.Text = drafts[previous];
        };
        mode.SelectedIndex = 0;
        save.Click += (s,e) => {
            using(var dialog = new SaveFileDialog { Filter = "文本报告|*.txt", FileName = "网络排查报告.txt" })
            {
                if(dialog.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(dialog.FileName,preview.Text,Encoding.UTF8); Close(); }
                catch(Exception ex){ MessageBox.Show(this,ex.Message,"保存失败"); }
            }
        };
    }
}
