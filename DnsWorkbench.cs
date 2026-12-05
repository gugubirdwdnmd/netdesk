using System;
using System.Drawing;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class DnsWorkbench : DeskWindow
{
    readonly TextBox domain = new TextBox { Width = 195 };
    readonly TextBox server = new TextBox { Width = 135 };
    readonly ComboBox type = new ComboBox { Width = 75, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Button query = new Button { Text = "查询", AutoSize = true };
    readonly TextBox systemResult = Output();
    readonly TextBox customResult = Output();
    readonly Func<string,string> lookup;

    static TextBox Output()
    {
        return new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Both, WordWrap = false };
    }
    static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, Margin = new Padding(3,7,3,0) };
    }
    public DnsWorkbench(string initial, Func<string,string> run)
    {
        lookup = run;
        Text = "DNS 工作台";
        Size = new Size(1050,580);
        MinimumSize = new Size(820,400);
        Font = new Font("Microsoft YaHei UI",10);
        domain.Text = initial;
        type.Items.AddRange(new[]{"A","AAAA","CNAME","MX","TXT","NS","SOA","SRV","PTR"});
        type.SelectedIndex = 0;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(5) };
        bar.Controls.AddRange(new Control[]{Caption("名称"),domain,type,Caption("对照 DNS（选填 IP）"),server,query});
        var split = new SplitContainer { Width = 980, SplitterDistance = 490, Dock = DockStyle.Fill };
        split.Panel1.Controls.Add(systemResult); split.Panel2.Controls.Add(customResult);
        systemResult.Text = "系统解析器";
        customResult.Text = "填写 DNS 服务器 IP，可同时查询并对照。";
        Controls.Add(split); Controls.Add(bar);
        AcceptButton = query;
        query.Click += async (s,e) => await Query();
    }
    async Task Query()
    {
        string name = domain.Text.Trim(), address = server.Text.Trim(), rr = type.Text;
        IPAddress ip;
        if(name.Length==0 || name.Contains("\n") || name.Contains("\r")) {systemResult.Text="请输入 DNS 名称";return;}
        if(address.Length>0 && !IPAddress.TryParse(address,out ip)) {customResult.Text="请输入有效的 IPv4 或 IPv6 服务器地址";return;}
        query.Enabled = domain.Enabled = server.Enabled = type.Enabled = false;
        systemResult.Text = "正在查询系统解析器…";
        customResult.Text = address.Length==0 ? "未指定对照服务器" : "正在查询 "+address+"…";
        try
        {
            var first = Display(systemResult,"系统解析器",rr+"\n"+name+"\n");
            var second = address.Length==0 ? Task.FromResult(0) : Display(customResult,address,rr+"\n"+name+"\n"+address);
            await Task.WhenAll(first,second);
        }
        finally { if(!IsDisposed) query.Enabled = domain.Enabled = server.Enabled = type.Enabled = true; }
    }
    async Task Display(TextBox box,string label,string request)
    {
        string result;
        try { result = await Task.Run(()=>lookup(request)); }
        catch(Exception ex){ result=ex.Message; }
        if(!IsDisposed)box.Text = label+Environment.NewLine+result;
    }
}
