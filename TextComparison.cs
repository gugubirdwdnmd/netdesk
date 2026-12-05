using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class TextComparison : DeskWindow
{
    static string[] Lines(string text)
    {
        return text.Length == 0 ? new string[0] : text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
    }

    internal static string[] Differences(string original,string revised)
    {
        var a=Lines(original); var b=Lines(revised);
        int first=0, endA=a.Length, endB=b.Length;
        while(first<endA && first<endB && a[first]==b[first]) first++;
        while(endA>first && endB>first && a[endA-1]==b[endB-1]) {endA--; endB--;}
        int n=endA-first, m=endB-first;
        if(((long)n+1)*(m+1)>8000000) throw new ArgumentException("变化范围太大，请分段比较。");
        var common=new int[n+1,m+1];
        for(int i=n-1;i>=0;i--)
            for(int j=m-1;j>=0;j--)
                common[i,j]=a[first+i]==b[first+j] ? 1+common[i+1,j+1] : Math.Max(common[i+1,j],common[i,j+1]);
        var edits=new List<string>();
        int x=0,y=0;
        while(x<n || y<m){
            if(x<n && y<m && a[first+x]==b[first+y]) { x++; y++; }
            else if(x<n && (y==m || common[x+1,y]>=common[x,y+1])) {
                edits.Add("− 旧 "+(first+x+1)+"    "+a[first+x]); x++;
            } else {
                edits.Add("+ 新 "+(first+y+1)+"    "+b[first+y]); y++;
            }
        }
        return edits.ToArray();
    }

    static TextBox Editor(Control parent,string title)
    {
        var box=new TextBox{Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,MaxLength=0};
        parent.Controls.Add(box);
        parent.Controls.Add(new Label{Dock=DockStyle.Top,Text=title,Height=24});
        return box;
    }
    public TextComparison(string original=null,string revised=null)
    {
        Text="文本差异对照";Size=new Size(900,650);MinimumSize=new Size(620,420);
        var vertical=new SplitContainer{Dock=DockStyle.Fill,Height=570,Orientation=Orientation.Horizontal,SplitterDistance=270};
        var pair=new SplitContainer{Dock=DockStyle.Fill,Width=850,SplitterDistance=420};
        var before=Editor(pair.Panel1,"原始文本");var after=Editor(pair.Panel2,"新文本");
        before.Text=original??"";after.Text=revised??"";
        vertical.Panel1.Controls.Add(pair);
        var output=new RichTextBox{ReadOnly=true,Dock=DockStyle.Fill,WordWrap=false,DetectUrls=false};
        vertical.Panel2.Controls.Add(output);
        var button=new Button{Text="比较差异",Dock=DockStyle.Top,Height=34};
        Controls.Add(vertical);Controls.Add(button);
        button.Click+=async(s,e)=>{
            button.Enabled=before.Enabled=after.Enabled=false;
            string a=before.Text,b=after.Text;
            try {
                var edits=await Task.Run(()=>Differences(a,b));
                if(IsDisposed)return;
                output.Clear();
                if(edits.Length==0)output.Text="两份文本逐行一致";
                else {
                    // Build once so large comparisons do not repeatedly re-layout the control.
                    var rtf=new System.Text.StringBuilder(@"{\rtf1\ansi\uc1{\colortbl ;\red150\green45\blue40;\red20\green100\blue60;}");
                    foreach(string line in edits){
                        rtf.Append(line[0]=='+'?@"\cf2 ":@"\cf1 ");
                        foreach(char c in line){
                            if(c=='{'||c=='}'||c=='\\')rtf.Append('\\');
                            if(c>127)rtf.Append(@"\u").Append((short)c).Append('?');
                            else if(c=='\t')rtf.Append(@"\tab ");
                            else if(c>=32)rtf.Append(c);
                        }
                        rtf.Append(@"\par ");
                    }
                    output.Rtf=rtf.Append('}').ToString();
                }
            } catch(Exception ex){if(!IsDisposed)output.Text=ex.Message;}
            finally{if(!IsDisposed)button.Enabled=before.Enabled=after.Enabled=true;}
        };
        if(original!=null && revised!=null)Shown+=(s,e)=>button.PerformClick();
    }
}
