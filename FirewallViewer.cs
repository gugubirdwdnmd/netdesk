using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class FirewallViewer : DeskWindow
{
    sealed class Entry
    {
        public string Time,Action,Protocol,Source,Destination,SourcePort,DestinationPort;
        public bool Utc;
    }
    static List<Entry> Read(string path)
    {
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var input=new StreamReader(stream)){
            var entries=new Queue<Entry>();var fields=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            string line;bool utc=false;
            while((line=input.ReadLine())!=null){
                if(line.StartsWith("#Time Format:",StringComparison.OrdinalIgnoreCase)){
                    utc=line.Substring(13).Trim().Equals("UTC",StringComparison.OrdinalIgnoreCase);continue;
                }
                if(line.StartsWith("#Fields:",StringComparison.OrdinalIgnoreCase)){
                    fields.Clear();var names=line.Substring(8).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                    for(int i=0;i<names.Length;i++)fields[names[i]]=i;
                    continue;
                }
                if(line.Length==0||line[0]=='#'||fields.Count==0)continue;
                var parts=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                Func<string,string> get=name=>{int index;return fields.TryGetValue(name,out index)&&index<parts.Length?parts[index]:"";};
                if(get("action").Length==0)continue;
                entries.Enqueue(new Entry{Time=get("date")+" "+get("time"),Utc=utc,Action=get("action"),Protocol=get("protocol"),
                    Source=get("src-ip"),Destination=get("dst-ip"),SourcePort=get("src-port"),DestinationPort=get("dst-port")});
                if(entries.Count>5000)entries.Dequeue();
            }
            if(fields.Count==0)throw new InvalidDataException("未找到 Windows 防火墙日志的 #Fields 字段表头");
            return entries.Reverse().ToList();
        }
    }
    readonly TextBox search=new TextBox{Width=190};
    readonly ComboBox action=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=85};
    readonly ListView grid=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true};
    readonly Label status=new Label{AutoSize=true};
    readonly Button open=new Button{Text="打开日志"};
    readonly Button refresh=new Button{Text="刷新"};
    List<Entry> records=new List<Entry>();
    string path;
    public FirewallViewer(string initial,EventJournal journal)
    {
        Text="Windows 防火墙日志";Size=new Size(980,560);MinimumSize=new Size(700,360);
        action.Items.AddRange(new[]{"全部","ALLOW","DROP"});action.SelectedIndex=0;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=44};
        bar.Controls.AddRange(new Control[]{open,refresh,action,new Label{Text="时间 / IP / 端口",AutoSize=true},search,status});
        foreach(var name in new[]{"时间（日志原值）","动作","协议","源 IP","目标 IP","源端口","目标端口"})grid.Columns.Add(name);
        int[] widths={160,75,75,190,190,75,75};for(int i=0;i<widths.Length;i++)grid.Columns[i].Width=widths[i];
        Controls.Add(grid);Controls.Add(bar);
        grid.DoubleClick+=async(s,e)=>{
            if(grid.SelectedItems.Count!=1)return;
            var entry=(Entry)grid.SelectedItems[0].Tag;
            DateTime time;
            if(!DateTime.TryParseExact(entry.Time,"yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture,
                entry.Utc?System.Globalization.DateTimeStyles.AssumeUniversal:System.Globalization.DateTimeStyles.AssumeLocal,out time)){
                status.Text="无法解析该行时间";return;
            }
            try{string replay=await Task.Run(()=>journal.Around(time.ToLocalTime()));
                if(IsDisposed)return;
                using(var dialog=new Form{Text="同一时刻回放 · "+entry.Time,Size=new Size(860,440)}){
                    dialog.Controls.Add(new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
                        Text=entry.Action+"  "+entry.Source+" → "+entry.Destination+Environment.NewLine+replay});
                    dialog.ShowDialog(this);
                }
            }catch(Exception ex){if(!IsDisposed)status.Text=ex.Message;}
        };
        search.TextChanged+=(s,e)=>Render();action.SelectedIndexChanged+=(s,e)=>Render();
        refresh.Click+=async(s,e)=>await LoadPath(path);
        open.Click+=async(s,e)=>{using(var d=new OpenFileDialog{Filter="防火墙日志|*.log;*.txt|所有文件|*.*"})
            if(d.ShowDialog(this)==DialogResult.OK)await LoadPath(d.FileName);};
        path=initial;Shown+=async(s,e)=>await LoadPath(path);
    }
    async Task LoadPath(string next)
    {
        open.Enabled=refresh.Enabled=false;status.Text="读取中…";
        try{var data=await Task.Run(()=>Read(next));if(IsDisposed)return;
            path=next;records=data;Text="防火墙日志 · "+Path.GetFileName(path);Render();}
        catch(Exception ex){if(!IsDisposed){status.Text="读取失败，可打开已有日志";grid.Items.Clear();records.Clear();Text="防火墙日志 · "+ex.Message;}}
        finally{if(!IsDisposed)open.Enabled=refresh.Enabled=true;}
    }
    void Render()
    {
        string q=search.Text.Trim();string choice=action.Text;
        grid.BeginUpdate();
        try{grid.Items.Clear();
            foreach(var r in records){
                var values=new[]{r.Time,r.Action,r.Protocol,r.Source,r.Destination,r.SourcePort,r.DestinationPort};
                if(choice!="全部"&&!choice.Equals(r.Action,StringComparison.OrdinalIgnoreCase))continue;
                if(!values.Any(x=>x.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0))continue;
                grid.Items.Add(new ListViewItem(values){Tag=r});
            }
        }finally{grid.EndUpdate();}
        status.Text=grid.Items.Count+" / "+records.Count+" 条 · 双击回放";
    }
}
