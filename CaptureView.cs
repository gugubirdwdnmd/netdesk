using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class CaptureView : DeskWindow
{
    readonly TextBox filter=new TextBox{Width=210};
    readonly ComboBox protocol=new ComboBox{Width=95,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly ListBox packets=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
    readonly Label status=new Label{AutoSize=true};
    readonly TextBox detail=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
    string[] rows=new string[0];
    public CaptureView(string path)
    {
        Text="离线抓包 · "+System.IO.Path.GetFileName(path);Size=new Size(1060,620);MinimumSize=new Size(690,440);
        protocol.Items.AddRange(new[]{"全部","TCP","UDP","DNS","ARP","疑似重传"});protocol.SelectedIndex=0;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=44,Padding=new Padding(4)};
        bar.Controls.AddRange(new Control[]{protocol,new Label{Text="UTC 时间 / 地址 / 包号",AutoSize=true},filter,status});
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,Height=540,SplitterDistance=370};
        split.Panel1.Controls.Add(packets);split.Panel2.Controls.Add(detail);Controls.Add(split);Controls.Add(bar);
        protocol.SelectedIndexChanged+=(s,e)=>Render();filter.TextChanged+=(s,e)=>Render();
        packets.SelectedIndexChanged+=(s,e)=>{
            string row=packets.SelectedItem as string;if(row==null){detail.Clear();return;}
            string explanation=row.Contains(" DNS ")? "DNS 事务 ID 与相反方向的地址、端口用于关联查询和应答。":
                row.Contains("疑似重传")?"同方向再次出现相同起始序号和数据长度。重复采集也可能出现这一现象。":
                row.Contains(" SYN/ACK")?"服务端回应了连接请求。":row.Contains(" SYN")?"发起端请求建立 TCP 连接。":
                row.Contains(" RST")?"发送端请求复位 TCP 连接。":row.Contains(" FIN")?"发送端请求结束发送。":
                row.Contains(" ACK")?"发送端确认了此前接收到的数据。":"箭头从源地址指向目标地址。";
            detail.Text=row+Environment.NewLine+Environment.NewLine+explanation;
        };
        Shown+=async(s,e)=>{status.Text="正在读取…";try{
            string report=await Task.Run(()=>CaptureReader.Report(path));if(IsDisposed)return;
            rows=report.Split(new[]{Environment.NewLine},StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();Render();
        }catch(Exception ex){if(!IsDisposed)status.Text=ex.Message;}};
    }
    void Render()
    {
        string q=filter.Text.Trim(),p=protocol.Text;
        packets.BeginUpdate();
        try{packets.Items.Clear();packets.Items.AddRange(rows.Where(r=>(p=="全部"||r.Contains(p))
            &&r.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToArray());}
        finally{packets.EndUpdate();}
        status.Text=packets.Items.Count+" / "+rows.Length+" 包（预览前 2000 包）";
        if(packets.Items.Count>0)packets.SelectedIndex=0;else detail.Clear();
    }
}
