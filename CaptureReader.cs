using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Collections.Generic;

static class CaptureReader
{
    static uint U32(byte[] b,int n,bool little)
    {
        return little ? (uint)(b[n]|b[n+1]<<8|b[n+2]<<16|b[n+3]<<24)
                      : (uint)(b[n]<<24|b[n+1]<<16|b[n+2]<<8|b[n+3]);
    }
    static int U16(byte[] b,int n,bool little)
    {
        return little ? b[n]|b[n+1]<<8 : b[n]<<8|b[n+1];
    }
    static byte[] Read(BinaryReader r,int size)
    {
        if(size<0 || size>16*1024*1024)throw new InvalidDataException("记录长度超限");
        var data=r.ReadBytes(size);
        if(data.Length!=size)throw new EndOfStreamException("抓包文件被截断");
        return data;
    }
    sealed class Context
    {
        public readonly Dictionary<string,int> Queries=new Dictionary<string,int>();
        public readonly Dictionary<string,int> Segments=new Dictionary<string,int>();
    }
    static string Packet(byte[] b,int n,int end,int link,Context context,int number)
    {
        if(link!=1)return "链路类型 "+link;
        if(end-n<14)return "截短的以太网帧";
        int type=U16(b,n+12,false); n+=14;
        while((type==0x8100||type==0x88a8)&&end-n>=4){type=U16(b,n+2,false);n+=4;}
        int protocol;int size; int address;
        if(type==0x0800 && end-n>=20){
            int header=(b[n]&15)*4;
            if(header<20 || end-n<header)return "IPv4 首部截断";
            if((U16(b,n+6,false)&8191)!=0)return "IPv4 分片";
            end=Math.Min(end,n+U16(b,n+2,false));
            size=4;address=n+12;protocol=b[n+9];n+=header;
        }else if(type==0x86dd && end-n>=40){
            end=Math.Min(end,n+40+U16(b,n+4,false));
            size=16;address=n+8;protocol=b[n+6];n+=40;
        }else return type==0x0806?"ARP":"EtherType 0x"+type.ToString("X4");
        string from=new IPAddress(b.Skip(address).Take(size).ToArray()).ToString();
        string to=new IPAddress(b.Skip(address+size).Take(size).ToArray()).ToString();
        if(size==16){from="["+from+"]";to="["+to+"]";}
        if((protocol==6||protocol==17)&&end-n>=4){
            int src=U16(b,n,false),dst=U16(b,n+2,false);
            var tag=protocol==6?"TCP":"UDP";
            string source=from+":"+src,destination=to+":"+dst;
            if(protocol==6&&end-n>=20){
                int flags=b[n+13];
                if((flags&4)!=0)tag+=" RST";
                else if((flags&2)!=0)tag+=(flags&16)!=0?" SYN/ACK":" SYN";
                else if((flags&1)!=0)tag+=" FIN";
                else if((flags&16)!=0)tag+=" ACK";
                int header=(b[n+12]>>4)*4;
                if(header>=20 && end>n+header){
                    string key=source+">"+destination+"|"+U32(b,n+4,false)+"|"+(end-n-header);
                    int previous;
                    if(context.Segments.TryGetValue(key,out previous))
                        tag+=" 疑似重传（序号、方向与长度重复，先见 #"+previous+"）";
                    context.Segments[key]=number;
                }
            }
            if(protocol==17&&(src==53||dst==53)&&end-n>=20){
                bool query=(b[n+10]&128)==0;string id=U16(b,n+8,false).ToString("X4");
                tag+=query?" DNS 查询":" DNS 应答";tag+=" ID="+id;
                string key=(query?source+">"+destination:destination+">"+source)+"|"+id;
                if(query)context.Queries[key]=number;
                else{int previous;if(context.Queries.TryGetValue(key,out previous)){
                    tag+=" 对应查询 #"+previous;context.Queries.Remove(key);}
                    else tag+=" 未观察到对应查询";}
            }
            return tag+"   "+from+":"+src+" → "+to+":"+dst;
        }
        return "IP 协议 "+protocol+"   "+from+" → "+to;
    }
    static string Stamp(decimal seconds)
    {
        var epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        if(seconds < -62135596800m || seconds >=253402300800m)return "超出时间范围";
        return epoch.AddTicks((long)(seconds*TimeSpan.TicksPerSecond)).ToString("yyyy-MM-dd HH:mm:ss.ffffff'Z'",System.Globalization.CultureInfo.InvariantCulture);
    }
    sealed class CaptureClock
    {
        double units=1000000;
        long offset;
        public CaptureClock(byte[] tail,bool little)
        {
            for(int n=4;n+4<=tail.Length-4;){
                int code=U16(tail,n,little),len=U16(tail,n+2,little);n+=4;
                if(code==0)break;
                if(n+len>tail.Length-4)throw new InvalidDataException("接口选项长度无效");
                if(code==9 && len==1){int v=tail[n];units=Math.Pow(v<128?10:2,v&127);}
                if(code==14 && len==8){
                    ulong hi=U32(tail,little?n+4:n,little),lo=U32(tail,little?n:n+4,little);
                    offset=unchecked((long)((hi<<32)|lo));
                }
                n+=(len+3)&~3;
            }
        }
        public string Format(decimal raw){return Stamp(offset+(decimal)((double)raw/units));}
    }
    public static string Report(string path)
    {
        using(var r=new BinaryReader(File.OpenRead(path))){
            var output=new StringBuilder();var signature=Read(r,4);
            var magic=BitConverter.ToString(signature);int count=0;var classic=new Context();
            if(magic=="0A-0D-0D-0A"){
                r.BaseStream.Position=0;bool little=true;var links=new List<int>();
                var clocks=new List<CaptureClock>();var contexts=new List<Context>();
                while(r.BaseStream.Position<r.BaseStream.Length && count<2000){
                    var head=Read(r,12);bool section=U32(head,0,true)==0x0a0d0d0a;
                    if(section){var bom=U32(head,8,true);if(bom!=0x1a2b3c4d&&bom!=0x4d3c2b1a)throw new InvalidDataException("无效的字节序");little=bom==0x1a2b3c4d;links.Clear();contexts.Clear();clocks.Clear();}
                    int len=checked((int)U32(head,4,little));
                    if(len<16||len%4!=0)throw new InvalidDataException("无效的块长度");
                    var tail=Read(r,len-12);if(U32(tail,tail.Length-4,little)!=len)throw new InvalidDataException("块长度不匹配");
                    uint kind=U32(head,0,little);
                    if(kind==1){links.Add(U16(head,8,little));contexts.Add(new Context());clocks.Add(new CaptureClock(tail,little));}
                    if(kind==6 && tail.Length>=20){
                        int index=checked((int)U32(head,8,little));int captured=checked((int)U32(tail,8,little));
                        if(index>=links.Count||captured>tail.Length-20)throw new InvalidDataException("无效的数据包长度或接口");
                        ++count;
                        output.AppendLine(count+"  "+clocks[index].Format(U32(tail,0,little)*4294967296m+U32(tail,4,little))+"  "+Packet(tail,16,16+captured,links[index],contexts[index],count));
                    }
                }
            }else{
                bool little=magic=="D4-C3-B2-A1"||magic=="4D-3C-B2-A1";
                if(!little&&magic!="A1-B2-C3-D4"&&magic!="A1-B2-3C-4D")throw new InvalidDataException("请选择 PCAP 或 PCAPNG 文件");
                var header=Read(r,20);int link=U16(header,little?16:18,little);
                while(r.BaseStream.Position<r.BaseStream.Length && count<2000){
                    var packetHeader=Read(r,16);var data=Read(r,checked((int)U32(packetHeader,8,little)));
                    ++count;
                    decimal seconds=U32(packetHeader,0,little)+U32(packetHeader,4,little)/(magic=="4D-3C-B2-A1"||magic=="A1-B2-3C-4D"?1000000000m:1000000m);
                    output.AppendLine(count+"  "+Stamp(seconds)+"  "+Packet(data,0,data.Length,link,classic,count));
                }
            }
            return "离线预览  "+count+" 个包（最多 2000 个）"+Environment.NewLine+output;
        }
    }
}
