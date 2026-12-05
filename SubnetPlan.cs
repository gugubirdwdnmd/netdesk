using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

static class SubnetPlan
{
    internal static string Address(long number)
    {
        return string.Join(".",new[]{number>>24,(number>>16)&255,(number>>8)&255,number&255});
    }
    public static string Calculate(string input)
    {
        var fields=input.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(fields.Length<2)throw new FormatException("格式示例：192.168.1.0/24 100 50 20");
        var cidr=fields[0].Split('/');
        int prefix;
        IPAddress ip;
        if(cidr.Length!=2||!int.TryParse(cidr[1],out prefix)||prefix<0||prefix>32
            ||!IPAddress.TryParse(cidr[0],out ip)||ip.GetAddressBytes().Length!=4)
            throw new FormatException("请输入 IPv4 网段和前缀长度");
        long address=0;
        foreach(byte b in ip.GetAddressBytes())address=(address<<8)|b;
        long capacity=1L<<(32-prefix);
        long start=address/capacity*capacity, cursor=start;
        var groups=new List<KeyValuePair<int,long>>();
        for(int i=1;i<fields.Length;i++)
        {
            long hosts;
            if(!long.TryParse(fields[i],out hosts)||hosts<1||hosts>4294967294L)
                throw new FormatException("每组需求须为正整数，且不超过 IPv4 可用地址数");
            groups.Add(new KeyValuePair<int,long>(i,hosts));
        }
        var lines=new List<string>{"父网段  "+Address(start)+"/"+prefix,"按普通局域网规划，每段预留网络地址和广播地址。",""};
        foreach(var group in groups.OrderByDescending(x=>x.Value))
        {
            long size=4;int bits=30;
            while(size-2<group.Value){size*=2;bits--;}
            if(cursor+size>start+capacity)throw new ArgumentException("父网段空间不足，无法满足全部主机需求。");
            lines.Add("第 "+group.Key+" 组（需 "+group.Value+" 台）  "+Address(cursor)+"/"+bits);
            lines.Add("可用  "+Address(cursor+1)+" — "+Address(cursor+size-2)+"    广播  "+Address(cursor+size-1));
            cursor+=size;
        }
        lines.Add("");lines.Add("剩余地址数  "+(start+capacity-cursor));
        return string.Join(Environment.NewLine,lines);
    }
}
