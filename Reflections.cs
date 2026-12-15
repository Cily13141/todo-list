using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

// ===================================================================
//  Reflections.cs
//
//  What is left of the reflection helpers after daily diaries and weekly summaries were removed.
//  The monthly reflection model itself (keys, storage, parsing, prompts for a chat assistant)
//  lives in MonthlyReflection.cs; this file keeps the two pieces the editor still needs:
//
//    ReflectionOutline  turns an entry's text into individually addressable bullet points, so the
//                       footer can show one row per point and edit or delete a single point
//    CopyText           the clipboard helper the reflection UI shares with migration
//
//  The old daily/weekly rule engine is gone. Its data lives on in the exported text files and in
//  _backups, and any legacy fields left in an old tasks.json are simply ignored when it loads.
// ===================================================================

public class ReflectionPoint {
    public int Start,Length;
    public string Text="",Prefix="";
    public bool Heading;
    public string Display { get { return Regex.Replace(Text,@"\*\*([^*]+)\*\*","$1"); } }
}

public static class ReflectionOutline {
    static string Normalize(string text) { return (text??"").Replace("\r\n","\n").Replace("\r","\n"); }

    static readonly Regex Marker=new Regex(@"^(\s*(?:[-*+•]\s+(?:\[[ xX✓-]\]\s*)?|\d+[.)、．]\s*|#{1,6}\s+))(.*)$");

    public static List<ReflectionPoint> Read(string text) {
        text=Normalize(text);var points=new List<ReflectionPoint>();int offset=0;
        foreach(string line in text.Split('\n')) {
            if(!string.IsNullOrWhiteSpace(line)) {
                var match=Marker.Match(line);
                bool continuation=!match.Success&&char.IsWhiteSpace(line[0])&&points.Count>0&&!points.Last().Heading;
                if(continuation) {
                    var previous=points.Last();
                    previous.Text+="\n"+line.Trim();
                    previous.Length=offset+line.Length-previous.Start;
                } else {
                    string body=match.Success?match.Groups[2].Value:line.Trim();
                    string label=body.Trim('*',' ','\t');
                    points.Add(new ReflectionPoint {
                        Start=offset,Length=line.Length,Text=body,
                        Prefix=match.Success?match.Groups[1].Value:"",
                        Heading=label.Length<40&&(label.EndsWith("：")||label.EndsWith(":")) });
                }
            }
            offset+=line.Length+1;
        }
        return points;
    }

    public static string Change(string original,int index,string value,bool delete) {
        string text=Normalize(original);var points=Read(text);
        if(index<0||index>=points.Count) throw new Exception("这一条记录已变化，请重新打开后修改。");
        var point=points[index];int length=point.Length;
        if(delete) {
            if(point.Start+length<text.Length&&text[point.Start+length]=='\n') length++;
            return text.Remove(point.Start,length);
        }
        if(string.IsNullOrWhiteSpace(value)) throw new Exception("请填写这一条；删除请使用删除按钮。");
        string replacement=point.Prefix+Normalize(value).Trim().Replace("\n","\n  ");
        return text.Substring(0,point.Start)+replacement+text.Substring(point.Start+length);
    }

    public static string Add(string original,string value) {
        if(string.IsNullOrWhiteSpace(value)) throw new Exception("请先写下一条内容。");
        string text=Normalize(original);
        return text+(text.Length==0||text.EndsWith("\n")?"":"\n")+"- "+Normalize(value).Trim().Replace("\n","\n  ");
    }
}

public partial class GlassWidget {
    string copiedReflectionForTest;

    // The one clipboard helper the reflection menus use to copy a prompt for a chat assistant.
    void CopyText(string text,string success) {
        try { if(testing) copiedReflectionForTest=text;else SetClipboard(text);saveLabel.Text=success; }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"复制失败"); }
    }
}
