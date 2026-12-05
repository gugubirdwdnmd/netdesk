using System;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Linq;

sealed class SubnetExplorer : DeskWindow
{
    readonly TextBox address=new TextBox{Width=190};
    readonly TrackBar prefix=new TrackBar{Minimum=0,Maximum=32,TickFrequency=4,Dock=DockStyle.Top};
    readonly TextBox result=new TextBox{ReadOnly=true,Multiline=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical};
    readonly Label prefixLabel=new Label{AutoSize=true};
    public SubnetExplorer(string cidr)
    {
        Text="IPv4 子网计算器";Size=new Size(660,360);MinimumSize=new Size(480,310);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=46,Padding=new Padding(6)};
        bar.Controls.AddRange(new Control[]{new Label{Text="IPv4 地址",AutoSize=true},address,prefixLabel});
        Controls.Add(result);Controls.Add(prefix);Controls.Add(bar);
        var parts=cidr.Trim().Split('/');address.Text=parts[0];
        int bits=24;
        if(parts.Length>1 && (!int.TryParse(parts[1],out bits)||bits<0||bits>32))bits=24;
        prefix.Value=bits;
        address.TextChanged+=(s,e)=>Calculate();prefix.ValueChanged+=(s,e)=>Calculate();Calculate();
    }
    void Calculate()
    {
        int bits=prefix.Value;prefixLabel.Text="前缀长度  /"+bits;
        var octets=address.Text.Trim().Split('.');
        byte unused;
        if(octets.Length!=4||octets.Any(x=>!byte.TryParse(x,System.Globalization.NumberStyles.None,null,out unused))){
            result.Text="请输入四段十进制 IPv4 地址";return;
        }
        long ip=0;
        foreach(string part in octets)ip=(ip<<8)|byte.Parse(part);
        long count=1L<<(32-bits),first=ip/count*count,last=first+count-1;
        result.Lines=new[]{"网络  "+SubnetPlan.Address(first)+"/"+bits,"掩码  "+SubnetPlan.Address(0x100000000L-count),
            "地址范围  "+SubnetPlan.Address(first)+" — "+SubnetPlan.Address(last),"地址数  "+count,
            bits==32?"单主机路由":bits==31?"点对点链路可使用两个地址":"普通局域网可用  "+SubnetPlan.Address(first+1)+" — "+SubnetPlan.Address(last-1),
            "掩码位  "+new string('1',bits)+new string('0',32-bits)};
    }
}
