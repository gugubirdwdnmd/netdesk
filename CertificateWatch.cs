using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

sealed class CertificateWatch : DeskWindow
{
    internal static readonly string ListPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetDesk","certificate-hosts.txt");
    internal static string[] Hosts(){return File.Exists(ListPath)?File.ReadAllLines(ListPath).Where(x=>x.Length>0).ToArray():new string[0];}
    internal static Uri Endpoint(string input)
    {
        var uri=ServiceProbe.Parse(input);
        if(uri==null||uri.Scheme!="https")throw new ArgumentException("请输入 HTTPS 主机或域名，可指定端口");
        return uri;
    }
    internal static string Describe(string authority, DateTime expiry,DateTime now,bool trusted,out bool warn)
    {
        double days=(expiry.ToUniversalTime()-now.ToUniversalTime()).TotalDays;
        warn=!trusted||days<=30;
        string state=days<=0?"已到期":days<=30?"即将到期":"有效期正常";
        return authority+"   "+state+"   "+expiry.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"   "+(trusted?"系统信任":"证书验证未通过");
    }
    internal sealed class Finding{public string Text;public bool Warn;}
    internal static async Task<Finding> Check(string host)
    {
        try{
            var uri=Endpoint(host);
            using(var socket=new TcpClient()){
                var conn=socket.ConnectAsync(uri.IdnHost,uri.Port);
                await Limited(conn).ConfigureAwait(false);
                bool trusted=false;
                // Inspect the presented certificate even if expired. This socket carries no application data.
                using(var tls=new SslStream(socket.GetStream(),false,(s,c,chain,errors)=>{trusted=errors==SslPolicyErrors.None;return true;})){
                    await Limited(tls.AuthenticateAsClientAsync(uri.IdnHost)).ConfigureAwait(false);
                    using(var cert=new X509Certificate2(tls.RemoteCertificate)){
                        bool warn;string text=Describe(uri.Authority,cert.NotAfter,DateTime.UtcNow,trusted,out warn);
                        return new Finding{Text=text,Warn=warn};
                    }
                }
            }
        }catch(Exception ex){return new Finding{Text=host+"   检查失败   "+ex.GetBaseException().Message};}
    }
    static async Task Limited(Task task)
    {
        if(await Task.WhenAny(task,Task.Delay(5000)).ConfigureAwait(false)!=task){
            IgnoreAfterTimeout(task);throw new TimeoutException("等待超过 5 秒");
        }
        await task.ConfigureAwait(false);
    }
    static async void IgnoreAfterTimeout(Task task){try{await task.ConfigureAwait(false);}catch(Exception){}}
    public CertificateWatch()
    {
        Text="证书到期提醒";Size=new Size(880,460);
        var input=new TextBox{Width=230};
        var add=new Button{Text="收藏主机"};var remove=new Button{Text="移除选中"};var check=new Button{Text="立即检查"};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=42};
        bar.Controls.AddRange(new Control[]{input,add,remove,check});
        var hosts=new ListBox{Dock=DockStyle.Left,Width=230};
        var result=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
            Text="收藏 HTTPS 主机后，打开 NetDesk 时及运行期间每 24 小时检查一次。距到期 30 天内会在主窗口提示。"};
        Controls.Add(result);Controls.Add(hosts);Controls.Add(bar);
        hosts.Items.AddRange(Hosts());
        Action<List<string>> persist=list=>{
            Directory.CreateDirectory(Path.GetDirectoryName(ListPath));
            string temp=ListPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllLines(temp,list);if(File.Exists(ListPath))File.Replace(temp,ListPath,null);else File.Move(temp,ListPath);}
            finally{if(File.Exists(temp))File.Delete(temp);}
            hosts.Items.Clear();hosts.Items.AddRange(list.ToArray());
        };
        add.Click+=(s,e)=>{try{var value=Endpoint(input.Text).GetLeftPart(UriPartial.Authority);var list=Hosts().ToList();
            if(!list.Contains(value,StringComparer.OrdinalIgnoreCase)){list.Add(value);persist(list);}hosts.SelectedItem=value;
        }catch(Exception ex){result.Text=ex.Message;}};
        remove.Click+=(s,e)=>{if(hosts.SelectedItem==null)return;try{var list=Hosts().ToList();list.Remove(hosts.SelectedItem.ToString());persist(list);}catch(Exception ex){result.Text=ex.Message;}};
        check.Click+=async(s,e)=>{
            var items=hosts.Items.Cast<string>().ToArray();check.Enabled=add.Enabled=remove.Enabled=false;result.Text="";
            try{foreach(var host in items){var finding=await Check(host);if(IsDisposed)return;result.AppendText(finding.Text+Environment.NewLine);}
                if(items.Length==0)result.Text="先收藏一个主机";
            }finally{if(!IsDisposed)check.Enabled=add.Enabled=remove.Enabled=true;}
        };
    }
}
