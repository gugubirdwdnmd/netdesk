using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class NetworkComparison : DeskWindow
{
    readonly TextBox target = new TextBox { Text = "https://example.com", Width = 290 };
    readonly Button baseline = new Button { Text = "测量网络 A", AutoSize = true };
    readonly Button compare = new Button { Text = "测量网络 B", AutoSize = true, Enabled = false };
    readonly TextBox left = ReportBox();
    readonly TextBox right = ReportBox();
    readonly Func<string, string> measure;
    string measuredUrl;

    static TextBox ReportBox()
    {
        return new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            WordWrap = false, Dock = DockStyle.Fill };
    }

    public NetworkComparison(Func<string, string> measureNetwork)
    {
        measure = measureNetwork;
        Text = "双网络对比";
        Size = new Size(1020, 580);
        MinimumSize = new Size(750, 380);
        Font = new Font("Microsoft YaHei UI", 10);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6) };
        bar.Controls.AddRange(new Control[] { target, baseline, compare });
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = 980, SplitterDistance = 490 };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        Controls.Add(split);
        Controls.Add(bar);
        left.Text = "连接第一个网络，输入网址，然后点击“测量网络 A”。";
        right.Text = "测完 A 后切换到另一个网络，再点击“测量网络 B”。";
        baseline.Click += async (s, e) => await CaptureReport(false);
        compare.Click += async (s, e) => await CaptureReport(true);
        target.TextChanged += (s, e) => compare.Enabled = target.Text.Trim() == measuredUrl;
    }

    async Task CaptureReport(bool second)
    {
        var destination = second ? right : left;
        var url = target.Text.Trim();
        if (url.Length == 0) { destination.Text = "请输入网址"; return; }
        target.Enabled = baseline.Enabled = compare.Enabled = false;
        if (!second) { measuredUrl = null; right.Clear(); }
        destination.Text = "正在测量…";
        try
        {
            var report = await Task.Run(() => measure(url));
            if (IsDisposed) return;
            destination.Text = (second ? "网络 B" : "网络 A") + "  " + DateTime.Now.ToString("G")
                + Environment.NewLine + url + Environment.NewLine + report;
            if (!second) measuredUrl = url;
        }
        catch (Exception ex) { if (!IsDisposed) destination.Text = ex.Message; }
        finally
        {
            if (!IsDisposed) { target.Enabled = baseline.Enabled = true; compare.Enabled = measuredUrl == url; }
        }
    }
}
