using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

static class WirelessAssociation
{
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle,IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr handle,ref Guid id,int opcode,IntPtr reserved,out uint size,out IntPtr data,out int valueType);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr data);

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Adapter
    {
        public Guid Id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Description;
        public int State;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ConnectionPrefix
    {
        public int State,Mode;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Profile;
        public uint NameLength;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] Name;
        public int BssType;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)] public byte[] Bssid;
    }
    public static string Read()
    {
        IntPtr handle,list;uint version;
        if(WlanOpenHandle(2,IntPtr.Zero,out version,out handle)!=0)return null;
        try{
            if(WlanEnumInterfaces(handle,IntPtr.Zero,out list)!=0)return null;
            try{
                var rows=new List<string>();
                for(int i=0;i<Marshal.ReadInt32(list);i++){
                    var adapter=(Adapter)Marshal.PtrToStructure(IntPtr.Add(list,8+i*Marshal.SizeOf(typeof(Adapter))),typeof(Adapter));
                    if(adapter.State!=1)continue;
                    IntPtr data;uint size;int valueType;
                    if(WlanQueryInterface(handle,ref adapter.Id,7,IntPtr.Zero,out size,out data,out valueType)!=0)return null;
                    try{
                        if(size<Marshal.SizeOf(typeof(ConnectionPrefix)))return null;
                        var connection=(ConnectionPrefix)Marshal.PtrToStructure(data,typeof(ConnectionPrefix));
                        if(connection.NameLength>32)return null;
                        var ssid=Encoding.UTF8.GetString(connection.Name,0,(int)connection.NameLength).Replace("\r"," ").Replace("\n"," ");
                        rows.Add(adapter.Description+"  SSID "+ssid+"  BSSID "+BitConverter.ToString(connection.Bssid));
                    }finally{WlanFreeMemory(data);}
                }
                rows.Sort(StringComparer.Ordinal);
                return rows.Count==0?"无已连接无线接口":string.Join(" | ",rows);
            }finally{WlanFreeMemory(list);}
        }finally{WlanCloseHandle(handle,IntPtr.Zero);}
    }
}
