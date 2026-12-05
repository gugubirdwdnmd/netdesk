using System;
using System.Drawing;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class ConversionDesk : DeskWindow
{
    static readonly string[] Modes = { "URL 编码","URL 解码","文本 → 十六进制 UTF-8","十六进制 UTF-8 → 文本",
        "Unix 秒 → UTC 时间","Unix 毫秒 → UTC 时间","带时区时间 → Unix 秒","PEM 证书信息","Base64 编码","Base64 解码" };
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    static readonly DateTimeOffset Epoch = new DateTimeOffset(1970,1,1,0,0,0,TimeSpan.Zero);
    internal static string Transform(int mode,string text)
    {
        switch(mode){
        case 0:return System.Net.WebUtility.UrlEncode(text);
        case 1:return System.Net.WebUtility.UrlDecode(text);
        case 2:return BitConverter.ToString(Utf8.GetBytes(text)).Replace("-"," ");
        case 3:
            string hex=Regex.Replace(text,@"\s+","");
            if(hex.Length%2!=0)throw new FormatException("每个字节需要两位十六进制数字");
            var bytes=new byte[hex.Length/2];
            for(int i=0;i<bytes.Length;i++)bytes[i]=byte.Parse(hex.Substring(i*2,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture);
            return Utf8.GetString(bytes);
        case 4:case 5:
            long value=long.Parse(text.Trim(),CultureInfo.InvariantCulture);
            return Epoch.AddTicks(checked(value*(mode==4?TimeSpan.TicksPerSecond:TimeSpan.TicksPerMillisecond))).ToString("yyyy-MM-dd HH:mm:ss.fff 'UTC'");
        case 6:
            var iso=text.Trim();
            if(!Regex.IsMatch(iso,@"(?:Z|[+-]\d{2}:\d{2})$"))throw new FormatException("请指定时区，例如 2026-01-01T08:00:00+08:00");
            var moment=DateTimeOffset.Parse(iso,CultureInfo.InvariantCulture);
            return Math.Floor((decimal)(moment-Epoch).Ticks/TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture);
        case 7:
            var matches=Regex.Matches(text,@"-----BEGIN CERTIFICATE-----\s*([A-Za-z0-9+/=\s]+?)\s*-----END CERTIFICATE-----");
            if(matches.Count==0)throw new FormatException("请粘贴含 BEGIN CERTIFICATE 与 END CERTIFICATE 的 PEM 证书");
            var result=new StringBuilder();
            foreach(Match match in matches)using(var cert=new X509Certificate2(Convert.FromBase64String(match.Groups[1].Value))){
                result.AppendLine("主体  "+cert.Subject);result.AppendLine("签发者  "+cert.Issuer);
                result.AppendLine("生效  "+cert.NotBefore.ToUniversalTime().ToString("u"));result.AppendLine("到期  "+cert.NotAfter.ToUniversalTime().ToString("u"));
                result.AppendLine("序列号  "+cert.SerialNumber);
                foreach(var ext in cert.Extensions)if(ext.Oid.Value=="2.5.29.17")result.AppendLine("备用名称  "+ext.Format(true));
                result.AppendLine();
            }
            return result.ToString().TrimEnd();
        case 8:return Convert.ToBase64String(Utf8.GetBytes(text));
        case 9:return Utf8.GetString(Convert.FromBase64String(text));
        default:throw new ArgumentOutOfRangeException("mode");
        }
    }
    public ConversionDesk()
    {
        Text="离线转换与证书查看";Size=new Size(850,560);MinimumSize=new Size(600,400);
        var mode=new ComboBox{Width=220,DropDownStyle=ComboBoxStyle.DropDownList};
        mode.Items.AddRange(Modes);mode.SelectedIndex=0;
        var run=new Button{Text="转换"};var reuse=new Button{Text="结果转为输入",AutoSize=true,Enabled=false};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=44};bar.Controls.AddRange(new Control[]{mode,run,reuse});
        var panes=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,Height=470,SplitterDistance=215};
        var input=new TextBox{Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=0};
        var output=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        panes.Panel1.Controls.Add(input);panes.Panel2.Controls.Add(output);Controls.Add(panes);Controls.Add(bar);
        run.Click+=async(s,e)=>{string source=input.Text;int index=mode.SelectedIndex;run.Enabled=mode.Enabled=input.Enabled=reuse.Enabled=false;
            try{string converted=await Task.Run(()=>Transform(index,source));if(!IsDisposed){output.Text=converted;reuse.Enabled=true;}}
            catch(Exception ex){if(!IsDisposed)output.Text=ex.Message;}finally{if(!IsDisposed)run.Enabled=mode.Enabled=input.Enabled=true;}};
        reuse.Click+=(s,e)=>input.Text=output.Text;
    }
}
