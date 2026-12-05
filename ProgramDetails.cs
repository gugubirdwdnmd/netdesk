using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

sealed class ProgramPreference
{
    public string Note="";
    public bool Listen,Reconnect;
    public static string Key(string path)
    {
        using(var sha=SHA256.Create())
            return @"Software\NetDesk\ProgramNotes\"+BitConverter.ToString(sha.ComputeHash(
                Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()))).Replace("-","");
    }
    public static ProgramPreference Load(string path)
    {
        var pref=new ProgramPreference();
        if(string.IsNullOrEmpty(path))return pref;
        using(var key=Registry.CurrentUser.OpenSubKey(Key(path))){
            if(key!=null){pref.Note=(string)key.GetValue("Note","");pref.Listen=Equals(key.GetValue("Listen"),1);
                pref.Reconnect=Equals(key.GetValue("Reconnect"),1);}
        }
        return pref;
    }
    public void Save(string path)
    {
        using(var key=Registry.CurrentUser.CreateSubKey(Key(path))){
            key.SetValue("Note",Note);key.SetValue("Listen",Listen?1:0);key.SetValue("Reconnect",Reconnect?1:0);
        }
    }
}

sealed class ProgramDetails : DeskWindow
{
    public ProgramDetails(ConnectionWatch.Row row,DateTime seen,Func<int,string,string> check)
    {
        Text="联网程序详情 · "+row.Program;Size=new Size(780,520);
        var details=new TextBox{Multiline=true,Dock=DockStyle.Fill,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        details.Text=row+Environment.NewLine+"本次观察首次出现  "+seen.ToString("G")+Environment.NewLine+
            "程序路径  "+(string.IsNullOrEmpty(row.Path)?"系统未提供":row.Path);
        var note=new TextBox{Width=230};
        var listening=new CheckBox{AutoSize=true,Text="新增监听提醒"};
        var reconnect=new CheckBox{AutoSize=true,Text="重新联网提醒"};
        var save=new Button{Text="保存",AutoSize=true};
        var editor=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=72,Padding=new Padding(5)};
        editor.Controls.AddRange(new Control[]{new Label{Text="程序备注",AutoSize=true},note,listening,reconnect,save});
        Controls.Add(details);Controls.Add(editor);
        editor.Enabled=!string.IsNullOrEmpty(row.Path);
        try{var pref=ProgramPreference.Load(row.Path);note.Text=pref.Note;listening.Checked=pref.Listen;reconnect.Checked=pref.Reconnect;}
        catch(Exception ex){details.AppendText(Environment.NewLine+ex.Message);}
        save.Click+=(s,e)=>{try{new ProgramPreference{Note=note.Text,Listen=listening.Checked,Reconnect=reconnect.Checked}.Save(row.Path);DialogResult=DialogResult.OK;}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"保存失败");}};
        Shown+=async(s,e)=>{
            try{if(editor.Enabled){
                string sig=await Task.Run(()=>check(8,row.Path));
                if(IsDisposed)return;details.AppendText(Environment.NewLine+sig);
            }
            if(row.State!="Listen"){
                string address=row.Remote.Substring(0,row.Remote.LastIndexOf(':')).Trim('[',']');
                string names=await Task.Run(()=>check(25,address));
                if(!IsDisposed)details.AppendText(Environment.NewLine+"系统 DNS 缓存中的候选名称（同一 IP 可被多个域名共用）"+Environment.NewLine+names);
            }}catch(Exception ex){if(!IsDisposed)details.AppendText(Environment.NewLine+ex.Message);}
        };
    }
}
