using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
class Desk:DeskWindow {
 ComboBox menu=new ComboBox(); TextBox input=new TextBox(),result=new TextBox(); Button run=new Button();
 readonly EventJournal journal; Timer timer=new Timer(); bool probing; string lastAssociation;
 readonly Timer certTimer=new Timer{Interval=86400000};
 async void CheckCertificates(){
 certTimer.Stop();
 try{foreach(var host in CertificateWatch.Hosts()){if(IsDisposed)return;var finding=await CertificateWatch.Check(host);if(IsDisposed)return;
 if(finding.Warn){Log(finding.Text);if(!Text.Contains("证书提醒"))Text+="   |   证书提醒：请查看证书到期提醒";}}}
 catch(Exception ex){if(!IsDisposed)Log("证书提醒读取失败  "+ex.Message);}
 finally{if(!IsDisposed)certTimer.Start();}
 }
 readonly ComboBox eventTag=new ComboBox{Width=100,MaxLength=32};
 Uri[] monitorTargets=new Uri[0]; static string[] names={"进程与 TCP 连接","本机监听端口","网址分层体检","无线网络事件","网络配置快照","与基线对比","链接拆解","短链接跳转链","文件哈希与签名","DNS 工作台","子网计算","Base64 编码","Base64 解码","回看最近七天网络事件","防火墙日志","双网络对比","二维码图片检查","设置掉线对照目标","离线抓包预览","谁在联网（实时）","查看目标 IP 的出口路由","按主机数划分子网","离线转换与证书查看","文本差异对照","证书到期提醒","校园网断线取证","游戏掉线取证","代理残留检查"};
 static string Script(){
 using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("checks.ps1"))
 using(var reader=new StreamReader(stream,Encoding.UTF8))return reader.ReadToEnd();
 }
 static string Check(int index,string value){
 var script=Convert.ToBase64String(Encoding.UTF8.GetBytes(Script()));
 var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -Command \"& ([scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::In.ReadToEnd()))))\"");
 start.RedirectStandardInput=true;
 start.UseShellExecute=false;start.CreateNoWindow=true;start.RedirectStandardOutput=true;start.RedirectStandardError=true;start.StandardOutputEncoding=Encoding.UTF8;start.StandardErrorEncoding=Encoding.UTF8;
 start.EnvironmentVariables["PSModulePath"]=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\Modules");start.EnvironmentVariables["NETDESK_ACTION"]=index.ToString();start.EnvironmentVariables["NETDESK_VALUE"]=value;
 using(var p=Process.Start(start)){var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();p.StandardInput.Write(script);p.StandardInput.Close();if(!p.WaitForExit(45000)){p.Kill();return "检查超时";}return stdout.Result+stderr.Result;}
 }
 void Log(string message){try{journal.Append(DateTime.Now,message);}catch(IOException ex){Text="记录保存失败  "+ex.Message;}catch(UnauthorizedAccessException ex){Text="记录保存失败  "+ex.Message;}}
 Button AddShortcut(FlowLayoutPanel panel,string caption,int index,bool immediate){
 var button=new Button{Text=caption,AutoSize=true};
 button.Click+=(sender,args)=>{if(!run.Enabled)return;menu.SelectedIndex=index;if(immediate)run.PerformClick();else{input.Focus();input.SelectAll();}};
 panel.Controls.Add(button);return button;
 }
 string lastUrl,lastReport,previousReport;
 readonly Button compareLast=new Button{Text="与上次比较",AutoSize=true,Visible=false};
 void ComparisonState(){
 compareLast.Visible=menu.SelectedIndex==2;
 compareLast.Enabled=run.Enabled && previousReport!=null && input.Text.Trim()==lastUrl;
 }
 void RememberReport(string url,string text){
 previousReport=url==lastUrl?lastReport:null;
 lastReport=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+Environment.NewLine+text;
 lastUrl=url;
 }
 Desk():this(new EventJournal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetDesk","events"))){}
 internal Desk(EventJournal journal){this.journal=journal;Text="网络观测台 · NetDesk";Size=new Size(1000,680);MinimumSize=new Size(700,460);Font=new Font("Microsoft YaHei UI",10);
 var panel=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8)};menu.DropDownStyle=ComboBoxStyle.DropDownList;menu.Width=175;menu.Items.AddRange(names);input.Width=260;run.Text="运行";var export=new Button{Text="导出报告",Width=95};
 AddShortcut(panel,"谁在联网",19,true);AddShortcut(panel,"网站打不开",2,false);AddShortcut(panel,"回看掉线",13,true);AddShortcut(panel,"检查链接",6,false);AddShortcut(panel,"校园网断线",25,false);AddShortcut(panel,"游戏掉线",26,false);var proxy=AddShortcut(panel,"代理检查",27,true);panel.SetFlowBreak(proxy,true);panel.Controls.AddRange(new Control[]{menu,input,run,export,compareLast});var copy=new Button{Text="复制结果",AutoSize=true};panel.Controls.Add(copy); panel.SetFlowBreak(copy,true);var reduce=new CheckBox{Text="减少动效",AutoSize=true,Checked=!Motion};reduce.CheckedChanged+=(s,e)=>Motion=!reduce.Checked;panel.Controls.Add(reduce);copy.Click+=(s,e)=>{if(!run.Enabled || result.TextLength==0)return;try{Clipboard.SetText(result.Text);copy.Text="已复制";Pulse(copy);}catch(System.Runtime.InteropServices.ExternalException){copy.Text="复制失败，请重试";}};panel.Controls.Add(new Label{AutoSize=true,Text="本地工作台    ·    F8 标记当前时刻    ·    场景"});eventTag.Items.AddRange(new[]{"日常","游戏","会议","校园网"});eventTag.Text="日常";panel.Controls.Add(eventTag);var markNow=new Button{Text="刚才断了",AutoSize=true};markNow.Click+=(s,e)=>Mark("按钮");panel.Controls.Add(markNow);
 result.Multiline=true;result.ReadOnly=true;result.WordWrap=false;result.ScrollBars=ScrollBars.Both;result.Dock=DockStyle.Fill;result.Font=new Font("Consolas",11);Controls.Add(result);Controls.Add(panel);
 menu.SelectedIndexChanged+=(s,e)=>{copy.Text="复制结果";Pulse(menu);int i=menu.SelectedIndex;input.Text=i==2||i==6||i==7?"https://example.com":i==9?"example.com":i==10?"192.168.1.2/24":"";input.Enabled=new[]{2,6,7,8,9,10,11,12,17,20,21,25,26}.Contains(i);if(i==21)input.Text="192.168.1.0/24 100 50 20";if(i==20)input.Text="1.1.1.1";if(i==17)input.Text=string.Join(" ",monitorTargets.Select(t=>t.GetLeftPart(UriPartial.Authority)));result.Text=i==25||i==26?"断线时点运行，记录场景标记并汇总附近记录、当前网关与代理状态。可填一至两个服务域名或网址，持续对照至本次退出。":i==27?"检查当前用户的代理配置及本机代理端口。":i==21?"输入父网段和各组所需的主机数量，以空格分隔。":i==17?"输入一至两个服务网址，以空格分隔。每五秒同时检查网关和各目标的 TCP 端口。留空运行可关闭对照，仅本次启动生效。":i==4?"运行后保存当前网络配置为对比基线。":i==8?"可在输入框粘贴发布方的 SHA-256 或含文件名的 sha256sum 校验行，再点运行选择文件；也可直接拖入一个文件。":"";};menu.SelectedIndexChanged+=(s,e)=>ComparisonState();input.TextChanged+=(s,e)=>ComparisonState();compareLast.Click+=(s,e)=>{using(var view=new TextComparison(previousReport,lastReport))view.ShowDialog(this);};menu.SelectedIndex=19;
 run.Click+=async(s,e)=>{int i=menu.SelectedIndex;string val=input.Text;string reference=input.Text;if(i==10){using(var explorer=new SubnetExplorer(val))explorer.ShowDialog(this);return;}if(i==14){using(var viewer=new FirewallViewer(Path.Combine(Environment.SystemDirectory,@"LogFiles\Firewall\pfirewall.log"),journal))viewer.ShowDialog(this);return;}if(i==24){using(var certs=new CertificateWatch())certs.ShowDialog(this);return;}if(i==23){using(var diff=new TextComparison())diff.ShowDialog(this);return;}if(i==22){using(var converter=new ConversionDesk())converter.ShowDialog(this);return;}if(i==9){using(var dns=new DnsWorkbench(val,q=>Check(9,q)))dns.ShowDialog(this);return;}if(i==19){using(var live=new ConnectionWatch(Check))live.ShowDialog(this);return;}if(i==8||i==16||i==18)using(var d=new OpenFileDialog()){if(i==18)d.Filter="抓包文件|*.pcap;*.pcapng;*.cap|所有文件|*.*";if(d.ShowDialog()!=DialogResult.OK)return;val=d.FileName;}if(i==18){using(var capture=new CaptureView(val))capture.ShowDialog(this);return;}if(i==17){try{monitorTargets=ServiceProbe.ParseTargets(val);result.Text=monitorTargets.Length==0?"已关闭服务对照":"正在对照 "+string.Join("、",monitorTargets.Select(t=>t.Authority))+"，请在网络事件回放中查看结果。";Log(result.Text);}catch(Exception ex){result.Text=ex.Message;}return;}if(i==15){using(var comparison=new NetworkComparison(url=>Check(15,url)))comparison.ShowDialog(this);return;}if(i==25||i==26){
 try{if(!string.IsNullOrWhiteSpace(val))monitorTargets=ServiceProbe.ParseTargets(val);}
 catch(ArgumentException ex){result.Text=ex.Message;return;}
 eventTag.Text=i==25?"校园网":"游戏";Mark("场景取证");
 }
 DateTime at=DateTime.Now;var targets=monitorTargets;
 run.Enabled=menu.Enabled=input.Enabled=false;ComparisonState();result.Text="检查中…";var progress=new Timer{Interval=420};int dots=0;
 progress.Tick+=(a,b)=>{if(Motion)result.Text="检查中"+new string('·',1+(dots++%3));};progress.Start();try{string text=await Task.Run(()=>i==25||i==26?Incident(at,targets):i==11?Convert.ToBase64String(Encoding.UTF8.GetBytes(val)):i==12?Encoding.UTF8.GetString(Convert.FromBase64String(val)):i==13?journal.Review(DateTime.Now):i==21?SubnetPlan.Calculate(val):i==6?LinkInspection.Inspect(val):i==8?FileVerification.Inspect(val,reference,path=>Check(8,path)):i==16?ReadQr(val):Check(i,val));result.Text=string.IsNullOrWhiteSpace(text)?"无匹配记录":text;if(i==2)RememberReport(val.Trim(),text);}catch(Exception ex){result.Text=ex.Message;}finally{progress.Dispose();run.Enabled=menu.Enabled=true;input.Enabled=new[]{2,6,7,8,9,10,11,12,17,20,21,25,26}.Contains(i);ComparisonState();}};
 export.Click+=(s,e)=>{if(!run.Enabled||string.IsNullOrWhiteSpace(result.Text))return;using(var dialog=new ReportExport(menu.SelectedIndex,menu.Text,result.Text))dialog.ShowDialog(this);};
 AllowDrop=true;
 DragEnter+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];e.Effect=run.Enabled && files!=null && files.Length==1 && File.Exists(files[0])?DragDropEffects.Copy:DragDropEffects.None;};
 DragDrop+=async(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(!run.Enabled||files==null||files.Length!=1)return;
 bool qr=menu.SelectedIndex==16 || (menu.SelectedIndex!=8 && new[]{".png",".jpg",".jpeg",".bmp",".gif",".tif",".tiff"}.Contains(Path.GetExtension(files[0]).ToLowerInvariant()));
 int destination=qr?16:8;if(menu.SelectedIndex!=destination)menu.SelectedIndex=destination;
 string reference=input.Text;run.Enabled=menu.Enabled=false;result.Text=qr?"正在本地读取二维码…":"正在核验文件…";
 try{result.Text=await Task.Run(()=>qr?ReadQr(files[0]):FileVerification.Inspect(files[0],reference,path=>Check(8,path)));}catch(Exception ex){result.Text=ex.Message;}finally{run.Enabled=menu.Enabled=true;ComparisonState();}};
 KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.F8)Mark("窗口 F8");};
 timer.Interval=5000;timer.Tick+=async(s,e)=>{if(probing)return;probing=true;try{var wireless=Task.Run(()=>WirelessAssociation.Read());var msg=await ServiceProbe.SampleTargets(monitorTargets);Log(msg);var association=await wireless;if(association!=null && association!=lastAssociation){Log("无线关联  "+association);lastAssociation=association;}}catch(Exception ex){Log(ex.Message);}finally{probing=false;}};certTimer.Tick+=(s,e)=>CheckCertificates();Shown+=(s,e)=>CheckCertificates();FormClosed+=(s,e)=>certTimer.Dispose();Log("记录开始");timer.Start();FormClosed+=(s,e)=>timer.Stop();}
 string Incident(DateTime at,Uri[] targets){
 var sample=ServiceProbe.SampleTargets(targets);
 var nearby=journal.Around(at);
 return "掉线标记  "+at.ToString("yyyy-MM-dd HH:mm:ss")+Environment.NewLine+nearby+
 Environment.NewLine+Environment.NewLine+"当前采样  "+sample.GetAwaiter().GetResult()+
 Environment.NewLine+Check(27,"")+Environment.NewLine+"标记后满 30 秒，可点“回看掉线”查看后续采样。";
 }
 static string ReadQr(string path){
 using(var image=new Bitmap(path)){
 var reader=new ZXing.BarcodeReader{AutoRotate=true};
 reader.Options.PossibleFormats=new[]{ZXing.BarcodeFormat.QR_CODE};
 var decoded=reader.Decode(image);
 if(decoded==null)return "未识别到二维码";
 if(decoded.Text.StartsWith("WIFI:",StringComparison.OrdinalIgnoreCase)){
 string ssid="",security="未指定";
 var field=new StringBuilder();bool escaped=false;
 foreach(char ch in decoded.Text.Substring(5)+";"){
 if(escaped){field.Append(ch);escaped=false;continue;}
 if(ch=='\\'){escaped=true;continue;}
 if(ch!=';'){field.Append(ch);continue;}
 string part=field.ToString();field.Clear();
 if(part.StartsWith("S:",StringComparison.OrdinalIgnoreCase))ssid=part.Substring(2);
 if(part.StartsWith("T:",StringComparison.OrdinalIgnoreCase))security=part.Substring(2);
 }
 return "Wi-Fi 配置二维码（密码已隐藏）"+Environment.NewLine+"网络名  "+ssid+Environment.NewLine+"加密类型  "+security;
 }
 Uri uri;if(Uri.TryCreate(decoded.Text,UriKind.Absolute,out uri)&&(uri.Scheme=="http"||uri.Scheme=="https"))return LinkInspection.Inspect(decoded.Text);
 return decoded.Text;
 }}
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
 bool hotKeyRegistered;
 protected override void OnShown(EventArgs e){
 base.OnShown(e);hotKeyRegistered=RegisterHotKey(Handle,1,0x4003,0x79);
 Text+=hotKeyRegistered?"   |   Ctrl+Alt+F10 全局打点":"   |   全局快捷键不可用，可点击“刚才断了”";
 }
 protected override void OnHandleDestroyed(EventArgs e){if(hotKeyRegistered){UnregisterHotKey(Handle,1);hotKeyRegistered=false;}base.OnHandleDestroyed(e);}
 protected override void WndProc(ref Message m){if(m.Msg==0x312 && m.WParam.ToInt64()==1)Mark("全局快捷键");base.WndProc(ref m);}
 void Mark(string source){string tag=eventTag.Text.Trim();Log("★ 用户标记"+(tag.Length==0?"":"  ["+tag+"]")+"  来源："+source);if(menu.SelectedIndex==13)run.PerformClick();}
 [STAThread]static void Main(){AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>{if(new System.Reflection.AssemblyName(args.Name).Name!="zxing")return null;using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("zxing.dll"))using(var data=new MemoryStream()){stream.CopyTo(data);return System.Reflection.Assembly.Load(data.ToArray());}};Application.EnableVisualStyles();Application.Run(new Desk());}
}
