using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class ConnectionWatch : DeskWindow
{
    internal sealed class Row
    {
        public string Program, Local, Remote, State, Path;
        public int Pid;
        public string Key { get { return Pid + "|" + Local + "|" + Remote; } }
        public string DisplayState {
            get {
                if(State!="Listen")return State;
                string host=Local.Substring(0,Local.LastIndexOf(':')).Trim('[',']');
                var ip=IPAddress.Parse(host);
                if(IPAddress.IsLoopback(ip))return "监听 · 仅本机";
                if(ip.Equals(IPAddress.Any))return "监听 · 全部 IPv4 接口";
                if(ip.Equals(IPAddress.IPv6Any))return "监听 · 全部 IPv6 接口";
                return "监听 · 指定地址";
            }
        }
        public override string ToString() { return Program + " (" + Pid + ")   " + Local + " → " + Remote + "   " + DisplayState; }
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, int reserved);
    static readonly string[] States = { "未知","Closed","Listen","SynSent","SynReceived","Established","FinWait1","FinWait2","CloseWait","Closing","LastAck","TimeWait","DeleteTCB" };

    static string Endpoint(IntPtr row, int offset, bool v6)
    {
        int length = v6 ? 16 : 4;
        byte[] bytes = new byte[length];
        Marshal.Copy(IntPtr.Add(row, offset), bytes, 0, length);
        IPAddress ip = v6 ? new IPAddress(bytes, (uint)Marshal.ReadInt32(row, offset+16)) : new IPAddress(bytes);
        int portOffset = offset + (v6 ? 20 : 4);
        int port = Marshal.ReadByte(row,portOffset)*256 + Marshal.ReadByte(row,portOffset+1);
        return (v6 ? "["+ip+"]" : ip.ToString()) + ":" + port;
    }
    internal static Row[] Snapshot()
    {
        var rows = new List<Row>();
        foreach(int family in new[]{2,23})
        {
            bool v6=family==23;
            int size=0;
            uint code=GetExtendedTcpTable(IntPtr.Zero,ref size,false,family,5,0);
            if(code==50 && v6) continue;
            while(code==122)
            {
                var buffer=Marshal.AllocHGlobal(size);
                try
                {
                    code=GetExtendedTcpTable(buffer,ref size,false,family,5,0);
                    if(code!=0) continue;
                    int count=Marshal.ReadInt32(buffer);
                    for(int i=0;i<count;i++)
                    {
                        var p=IntPtr.Add(buffer,4+i*(v6?56:24));
                        int state=Marshal.ReadInt32(p,v6?48:0);
                        rows.Add(new Row { Local=Endpoint(p,v6?0:4,v6),Remote=Endpoint(p,v6?24:12,v6),
                            State=state>=0 && state<States.Length ? States[state] : state.ToString(),
                            Pid=Marshal.ReadInt32(p,v6?52:20) });
                    }
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            if(code!=0) throw new Win32Exception((int)code);
        }
        foreach(var group in rows.GroupBy(r=>r.Pid))
        {
            string name="未知进程", path="";
            try { using(var process=Process.GetProcessById(group.Key)){
                name=process.ProcessName;path=process.MainModule.FileName;
            }} catch(Win32Exception){} catch(ArgumentException){} catch(InvalidOperationException){}
            foreach(var row in group){row.Program=name;row.Path=path;}
        }
        return rows.OrderBy(r=>r.Program).ThenBy(r=>r.Pid).ThenBy(r=>r.Local).ToArray();
    }

    readonly Timer timer=new Timer{Interval=2500};
    readonly TextBox filter=new TextBox{Width=195};
    sealed class BufferedList : ListView { public BufferedList() { DoubleBuffered=true; } }
    readonly ListView current=new BufferedList{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,ShowItemToolTips=true};
    readonly ListBox history=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
    readonly Label status=new Label{AutoSize=true};
    readonly CheckBox grouped=new CheckBox{Text="按程序分组",Checked=true,AutoSize=true};
    Row[] latest;
    bool busy,paused;
    readonly Dictionary<string,DateTime> firstSeen=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,ProgramPreference> preferences=new Dictionary<string,ProgramPreference>(StringComparer.OrdinalIgnoreCase);
    public ConnectionWatch(Func<int,string,string> check)
    {
        Text="谁在联网";Size=new Size(1030,630);MinimumSize=new Size(690,430);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=44,Padding=new Padding(5)};
        var pause=new Button{AutoSize=true,Text="暂停"};
        bar.Controls.AddRange(new Control[]{new Label{Text="筛选程序 / 地址",AutoSize=true},filter,pause,grouped,status});
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,Height=540,SplitterDistance=355};
        foreach(var title in new[]{"程序","PID","本地地址","远端地址","状态","文件路径"})current.Columns.Add(title);
        int[] widths={135,65,195,225,110,330};
        for(int i=0;i<widths.Length;i++)current.Columns[i].Width=widths[i];
        split.Panel1.Controls.Add(current);split.Panel2.Controls.Add(history);
        Controls.Add(split);Controls.Add(bar);
        filter.TextChanged+=(s,e)=>Render();
        grouped.CheckedChanged+=(s,e)=>Render();
        var context=new ContextMenuStrip();
        var probe=context.Items.Add("测试此远端 TCP 端口");
        current.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right){var item=current.GetItemAt(e.X,e.Y);current.SelectedItems.Clear();if(item!=null)item.Selected=true;}};
        context.Opening+=(s,e)=>{probe.Enabled=current.SelectedItems.Count==1 && ((Row)current.SelectedItems[0].Tag).State!="Listen";};
        probe.Click+=async(s,e)=>{
            if(current.SelectedItems.Count!=1)return;
            var row=(Row)current.SelectedItems[0].Tag;
            try{var target=ServiceProbe.Parse("https://"+row.Remote);var report=await ServiceProbe.Sample(target);
                if(!IsDisposed)Record("端口测试   "+row.Program+"   "+report);
            }catch(Exception ex){if(!IsDisposed)Record("端口测试   "+row.Remote+"   "+ex.Message);}
        };
        current.ContextMenuStrip=context;
        current.DoubleClick+=(s,e)=>{
            if(current.SelectedItems.Count==0)return;
            var row=(Row)current.SelectedItems[0].Tag;
            string key=Identity(row);
            using(var dialog=new ProgramDetails(row,firstSeen[key],check))
                if(dialog.ShowDialog(this)==DialogResult.OK){preferences[key]=ProgramPreference.Load(row.Path);Render();}
        };
        pause.Click+=(s,e)=>{paused=!paused;pause.Text=paused?"继续":"暂停";if(!paused)RefreshTable();};
        timer.Tick+=(s,e)=>RefreshTable();Shown+=(s,e)=>{timer.Start();RefreshTable();};
        FormClosed+=(s,e)=>timer.Dispose();
    }
    async void RefreshTable()
    {
        if(busy||paused)return;
        busy=true;
        try
        {
            var next=await Task.Run(()=>Snapshot());
            if(IsDisposed||paused)return;
            foreach(var row in next){
                var key=Identity(row);
                if(!firstSeen.ContainsKey(key)){firstSeen[key]=DateTime.Now;preferences[key]=ProgramPreference.Load(row.Path);}
            }
            if(latest!=null)
            {
                var oldKeys=new HashSet<string>(latest.Select(r=>r.Key));
                var newKeys=new HashSet<string>(next.Select(r=>r.Key));
                var online=new HashSet<string>(latest.Where(r=>r.State=="Established").Select(Identity),StringComparer.OrdinalIgnoreCase);
                foreach(var group in next.Where(r=>r.State=="Established").GroupBy(Identity,StringComparer.OrdinalIgnoreCase))
                    if(!online.Contains(group.Key)&&preferences[group.Key].Reconnect)Alert("重新联网",group.First());
                foreach(var row in next.Where(r=>r.State=="Listen"&&!oldKeys.Contains(r.Key)))
                    if(preferences[Identity(row)].Listen)Alert("新增监听",row);
                foreach(var row in next.Where(r=>!oldKeys.Contains(r.Key)))Change("新出现",row);
                foreach(var row in latest.Where(r=>!newKeys.Contains(r.Key)))Change("已消失",row);
            }
            latest=next;Render();
        }
        catch(Exception ex){if(!IsDisposed)status.Text=ex.Message;}
        finally{busy=false;}
    }
    static string Identity(Row row){return string.IsNullOrEmpty(row.Path)?row.Program+" #"+row.Pid:row.Path;}
    void Alert(string reason,Row row){Text="谁在联网 · "+row.Program+" "+reason;Change("★ "+reason,row);System.Media.SystemSounds.Asterisk.Play();}
    void Change(string action,Row row)
    {
        Record(action+"   "+row);
    }
    void Record(string text)
    {
        history.Items.Insert(0,DateTime.Now.ToLongTimeString()+"   "+text);
        if(history.Items.Count>500)history.Items.RemoveAt(history.Items.Count-1);
    }
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window,int message,IntPtr horizontal,IntPtr vertical);
    void Render()
    {
        if(latest==null)return;
        var query=filter.Text.Trim();
        // Native grouped lists may reset their viewport when a group header changes.
        ListViewItem anchor=null;
        for(int y=24;y<current.ClientSize.Height && anchor==null;y+=8)
            anchor=current.GetItemAt(8,y);
        int anchorY=anchor==null?0:anchor.Bounds.Y;
        var remaining=current.Items.Cast<ListViewItem>().ToLookup(item=>((Row)item.Tag).Key)
            .ToDictionary(bucket=>bucket.Key,bucket=>new Queue<ListViewItem>(bucket));
        var groups=current.Groups.Cast<ListViewGroup>().ToDictionary(g=>g.Name,StringComparer.OrdinalIgnoreCase);
        var usedGroups=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(current.ShowGroups!=grouped.Checked)current.ShowGroups=grouped.Checked;
        var visible=latest.Where(r=>query.Length==0 || r.ToString().IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
        foreach(var program in visible.GroupBy(Identity,StringComparer.OrdinalIgnoreCase)){
            ListViewGroup group=null;
            if(grouped.Checked){
                usedGroups.Add(program.Key);
                string header=program.First().Program+"  ("+program.Count()+")";
                if(!groups.TryGetValue(program.Key,out group)){
                    group=new ListViewGroup(program.Key,header);
                    current.Groups.Add(group);
                }else if(group.Header!=header)group.Header=header;
            }
            foreach(var row in program){
                Queue<ListViewItem> bucket;
                ListViewItem item;
                if(remaining.TryGetValue(row.Key,out bucket) && bucket.Count>0){
                    item=bucket.Dequeue();
                    var old=(Row)item.Tag;
                    if(old.Program!=row.Program)item.Text=row.Program;
                    if(old.State!=row.State)item.SubItems[4].Text=row.DisplayState;
                    if(old.Path!=row.Path)item.SubItems[5].Text=row.Path;
                    if(item.Group!=group)item.Group=group;
                }else{
                    item=new ListViewItem(new[]{row.Program,row.Pid.ToString(),row.Local,row.Remote,row.DisplayState,row.Path});
                    if(group!=null)item.Group=group;
                    current.Items.Add(item);
                }
                item.Tag=row;
                string note=preferences[program.Key].Note??"";
                if(item.ToolTipText!=note)item.ToolTipText=note;
            }
        }
        foreach(var bucket in remaining.Values)
            foreach(var item in bucket)item.Remove();
        foreach(var pair in groups)
            if(!usedGroups.Contains(pair.Key))current.Groups.Remove(pair.Value);
        if(anchor!=null && anchor.ListView==current){
            int shift=anchor.Bounds.Y-anchorY;
            if(shift!=0)SendMessage(current.Handle,0x1014,IntPtr.Zero,new IntPtr(shift)); // LVM_SCROLL
        }
        status.Text=current.Items.Count+" / "+latest.Length+" 行   ·   双击查看签名与备注";
    }
}
