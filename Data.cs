// ===================================================================
//  Data.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - Models.cs
//    - Importing.cs
//    - ClipboardText.cs
//    - Migration.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
// ===================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;


// ---------------- from Models.cs ----------------
public class Subtask { public bool Done {get;set;} public bool NotCompleted {get;set;} public string Title {get;set;} public string Note {get;set;} }
// Id and Rev are managed by the phone-side sync tool, not by this program: Id gives an item a
// stable identity (so "title edited" is not seen as "deleted + added") and Rev records when it last
// changed, which is what the external merge needs to decide which version is later. Both are simply
// carried through here so they survive a round trip through the data file.
public class Todo { public bool Done {get;set;} public bool NotCompleted {get;set;} public string SystemTag {get;set;} public string Title {get;set;} public string Note {get;set;} public string Time {get;set;} public string Date {get;set;} public List<Subtask> Children {get;set;} public string Id {get;set;} public string Rev {get;set;} public Todo(){Children=new List<Subtask>();} }
public class Notebook {
    public Dictionary<string,List<Todo>> Days = new Dictionary<string,List<Todo>>();
    public Dictionary<string,List<Todo>> Weeks = new Dictionary<string,List<Todo>>();
    public Dictionary<string,List<Todo>> Months = new Dictionary<string,List<Todo>>();
    public string Memo = "";
    public List<Habit> Habits = new List<Habit>();
    public bool HabitsInitialized = false;
    public Dictionary<string,MonthlyReflection> MonthlyReflections = new Dictionary<string,MonthlyReflection>();
    public string PlanningProfile = "";
    // Holds anything that could not be placed in the sections above. Never written back
    // to tasks.json, but preserved in the recovery dossier so nothing is lost.
    [ScriptIgnore] public Dictionary<string,List<Todo>> QuarantinedDays = new Dictionary<string,List<Todo>>();
    [ScriptIgnore] public Dictionary<string,List<Todo>> QuarantinedWeeks = new Dictionary<string,List<Todo>>();
    [ScriptIgnore] public Dictionary<string,List<Todo>> QuarantinedMonths = new Dictionary<string,List<Todo>>();
    [ScriptIgnore] public LoadReport LoadWarnings = new LoadReport();
    // Set by the loader when the file still carried the storage fields of the removed daily diary
    // and weekly summary. The window writes the notebook back once so those fields disappear.
    [ScriptIgnore] public bool DroppedLegacyReflections=false;
    // Single accessor for the three task sections. Callers used to rebuild this ternary
    // (and its bounds check) themselves in several files.
    public Dictionary<string,List<Todo>> Section(int section) {
        if(section==0)return Days;
        if(section==1)return Weeks;
        if(section==2)return Months;
        throw new ArgumentOutOfRangeException("section");
    }
}
public class CleanupPlan {
    public List<string> Days = new List<string>(), Weeks = new List<string>();
    public int Tasks, Unfinished;
    public int HabitRecords;
    public string HabitCutoff="";
}
public static class Periods {
    public static DateTime Monday(DateTime d){return d.Date.AddDays(-((int)d.DayOfWeek+6)%7);}
    public static string SectionName(int section){return section==0?"每日":section==1?"每周":"每月";}
    // The archive key for one of the three task sections. Weekly entries are filed under the
    // Monday of their week so any day in the week resolves to the same bucket.
    public static string Key(int section,DateTime day){return section==0?day.ToString("yyyy-MM-dd"):section==1?Monday(day).ToString("yyyy-MM-dd"):day.ToString("yyyy-MM");}
    public static CleanupPlan Plan(Notebook book,DateTime now){
        var plan=new CleanupPlan();var cutoff=now.Date.AddDays(-30);plan.HabitCutoff=cutoff.ToString("yyyy-MM-dd");
        plan.HabitRecords=book.Habits.Sum(h=>h.CheckedDates.Count(d=>string.CompareOrdinal(d,plan.HabitCutoff)<0));
        foreach(var pair in book.Days)if(DateTime.ParseExact(pair.Key,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)<cutoff){plan.Days.Add(pair.Key);plan.Tasks+=pair.Value.Count;plan.Unfinished+=pair.Value.Count(t=>!t.Done);}
        foreach(var pair in book.Weeks)if(DateTime.ParseExact(pair.Key,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture).AddDays(6)<cutoff){plan.Weeks.Add(pair.Key);plan.Tasks+=pair.Value.Count;plan.Unfinished+=pair.Value.Count(t=>!t.Done);}
        return plan;
    }
    // Only tasks and check-in records are trimmed. Monthly reflections are permanent and are
    // deliberately never touched here.
    public static void Clean(Notebook book,CleanupPlan plan){foreach(string key in plan.Days)book.Days.Remove(key);foreach(string key in plan.Weeks)book.Weeks.Remove(key);if(!string.IsNullOrEmpty(plan.HabitCutoff))foreach(var habit in book.Habits)habit.CheckedDates.RemoveAll(d=>string.CompareOrdinal(d,plan.HabitCutoff)<0);}
}
public static class Storage {
    public static JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
    public static void Save(string path, Notebook book) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        File.WriteAllText(temp, Json.Serialize(book), new UTF8Encoding(false));
        if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
    }
    public static Notebook Read(string path) {
        return FromJson(File.ReadAllText(path,Encoding.UTF8),path);
    }
    public static Notebook FromJson(string text) {
        return FromJson(text,"");
    }
    public static Notebook FromJson(string text,string sourcePath) {
        // A byte-order mark pasted in front of the JSON would otherwise break deserialization.
        string cleaned=(text??"").TrimStart('\uFEFF');
        // Daily diaries and weekly summaries were removed from the program. Their storage fields
        // are stripped here rather than left in place: leaving them would keep dead data in every
        // save, and it would also mean the file still advertises features that no longer exist.
        // The contents were exported to text files before removal, and older backups remain
        // readable because the fields are simply ignored.
        bool droppedLegacy;cleaned=DropLegacyReflections(cleaned,out droppedLegacy);
        Notebook b = Json.Deserialize<Notebook>(cleaned);
        if(b==null) throw new Exception("备份内容不是有效的清单数据");
        // Data that is valid JSON but carries none of this program's fields - a settings file,
        // a random object, or a half-overwritten file - must not be mistaken for an empty
        // notebook, because the next autosave would then replace the real data with nothing.
        // An entirely empty object is still accepted so a hand-made blank file can be loaded.
        bool anyField=HasContent(cleaned);
        if(!anyField && cleaned.Replace(" ","").Replace("\n","").Replace("\r","").Replace("\t","")!="{}")
            throw new Exception("备份内容不完整");
        Validation.Validate(b,sourcePath,cleaned);
        // A file that still carried the removed fields must be written back once, so the cleanup
        // happens on the next save instead of waiting for an unrelated edit.
        b.DroppedLegacyReflections=droppedLegacy;
        return b;
    }
    static readonly string[] LegacyReflectionFields={"Reflections","WeeklyReflections","SundayReviewDates"};
    // Removes the storage keys of the removed features from the raw JSON. Works on the parsed
    // object rather than by pattern-matching text, so nested data cannot be damaged.
    static string DropLegacyReflections(string json,out bool dropped) {
        dropped=false;
        if(string.IsNullOrEmpty(json)) return json;
        bool mentioned=false;
        foreach(string field in LegacyReflectionFields)
            if(json.IndexOf("\""+field+"\"",StringComparison.Ordinal)>=0) { mentioned=true;break; }
        if(!mentioned) return json;
        try {
            var root=Json.Deserialize<Dictionary<string,object>>(json);
            if(root==null) return json;
            bool removed=false;
            foreach(string field in LegacyReflectionFields) if(root.Remove(field)) removed=true;
            if(!removed) return json;
            dropped=true;
            return Json.Serialize(root);
        } catch(Exception) { return json; }
    }
    // True when the JSON text mentions at least one field this program owns. Checked on the
    // raw text because a fully unknown object deserializes into a Notebook with all defaults
    // and is indistinguishable from a legitimately empty one. The old reflection field names stay
    // in this list so that opening a backup from before the change is still recognised as ours
    // rather than rejected as "not our data".
    static readonly string[] OwnFields={"Days","Weeks","Months","Memo","Habits","HabitsInitialized","MonthlyReflections","PlanningProfile","Reflections","WeeklyReflections","SundayReviewDates"};
    static bool HasContent(string text) {
        if(string.IsNullOrEmpty(text))return false;
        foreach(string field in OwnFields)if(text.IndexOf("\""+field+"\"",StringComparison.Ordinal)>=0)return true;
        return false;
    }
    public static bool ValidTime(string value){return string.IsNullOrWhiteSpace(value)||Regex.IsMatch(value.Trim(),@"^(?:[01]?\d|2[0-3])[:：][0-5]\d(?:\s*[-—–~～至到]\s*(?:[01]?\d|2[0-3])[:：][0-5]\d)?$");}
    public static string NormalizeTime(string value){if(string.IsNullOrWhiteSpace(value))return "";return Regex.Replace(Regex.Replace(value.Trim(),@"\s*[-—–~～至到]\s*","–"),@"(?<!\d)(\d{1,2})[:：](\d{2})",m=>m.Groups[1].Value.PadLeft(2,'0')+":"+m.Groups[2].Value);}
    public static void ExtractTime(Todo task){
        var match=Regex.Match(task.Title,@"^(?<time>(?:[01]?\d|2[0-3])[:：][0-5]\d(?:\s*[-—–~～至到]\s*(?:[01]?\d|2[0-3])[:：][0-5]\d)?)(?=\s|[|｜]|$)\s*[|｜]?\s*(?<title>.+)$");
        if(match.Success){task.Time=NormalizeTime(match.Groups["time"].Value);task.Title=match.Groups["title"].Value.Trim();}
    }
    public static List<Todo> Parse(string input) {
        var list = new List<Todo>();
        foreach(string raw in input.Replace("\r","").Split('\n')) {
            string s=raw.Trim();
            if(s.Length==0 || s.StartsWith("```") || Regex.IsMatch(s,@"^#{1,6}\s") || Regex.IsMatch(s,@"^[-*_]{3,}$")) continue;
            s=Regex.Replace(s,@"^(?:[-*+•]\s+|\d+[.)、．]\s*)", "");
            bool done=Regex.IsMatch(s,@"^\[[xX✓]\]\s*");
            s=Regex.Replace(s,@"^\[[ xX✓]\]\s*", "").Trim();
            s=s.Replace("**", "");
            if(s.StartsWith("|")&&s.EndsWith("|"))s=s.Trim('|').Trim();
            if(Regex.IsMatch(s,@"^[:\-\s|]+$")||Regex.IsMatch(s,@"^时间\s*[|\t]\s*(任务|事项|内容|安排)\s*$"))continue;
            if(s.Length>0){var task=new Todo {Title=s,Note="",Done=done,Time=""};ExtractTime(task);list.Add(task);}
        }
        return list;
    }
}

// ---------------- from Importing.cs ----------------
public class ImportGroup {
    public int Section;public DateTime Anchor;public List<Todo> Tasks=new List<Todo>();
    public string Key {get{return Section==0?Anchor.ToString("yyyy-MM-dd"):Section==1?Periods.Monday(Anchor).ToString("yyyy-MM-dd"):Anchor.ToString("yyyy-MM");}}
    public string Label {get{return (Section==0?"每日":Section==1?"每周":"每月")+" · "+Key;}}
}
public class ImportPlan {
    public List<ImportGroup> Groups=new List<ImportGroup>();public List<string> Errors=new List<string>();public string Memo="";
    public int TaskCount {get{return Groups.Sum(g=>g.Tasks.Count);}}
    public int ChildCount {get{return Groups.Sum(g=>g.Tasks.Sum(t=>t.Children.Count));}}
}
public static class PlannerImport {
    public static bool NormalizeDate(string input,int year,out string value){
        value="";if(string.IsNullOrWhiteSpace(input))return true;
        // Markdown may escape a range separator when copied as plain text.
        string dateInput=Regex.Replace(input.Trim(),@"\\(?=[~～—–])","");
        var parts=Regex.Split(dateInput,@"\s*(?:~|～|至|到|—|–)\s*");if(parts.Length>2)return false;
        var dates=new List<DateTime>();foreach(string part in parts){DateTime d;string text=part.Trim().Replace('/','-');if(Regex.IsMatch(text,@"^\d{1,2}-\d{1,2}$"))text=year+"-"+text;if(!DateTime.TryParseExact(text,new[]{"yyyy-MM-dd","yyyy-M-d","yyyy-MM-d","yyyy-M-dd"},CultureInfo.InvariantCulture,DateTimeStyles.None,out d))return false;dates.Add(d);}
        if(dates.Count==2&&dates[1]<dates[0])return false;value=string.Join("~",dates.Select(d=>d.ToString("yyyy-MM-dd")));return true;
    }
    static ImportGroup Group(ImportPlan plan,int section,DateTime anchor){var group=new ImportGroup {Section=section,Anchor=anchor};var existing=plan.Groups.FirstOrDefault(g=>g.Section==section&&g.Key==group.Key);if(existing!=null)return existing;plan.Groups.Add(group);return group;}
    public static string Append(string before,string after){return string.IsNullOrEmpty(before)?after:before+"\n"+after;}
    public static void Apply(Notebook book,ImportPlan plan,bool replace){
        if(plan.Errors.Count>0)throw new Exception("请先修正导入格式错误");
        if(!string.IsNullOrWhiteSpace(plan.Memo))throw new Exception("随手备忘已取消，请改为任务备注或写入底部复盘。");
        foreach(var group in plan.Groups){if(group.Tasks.Count==0)continue;var target=group.Section==0?book.Days:group.Section==1?book.Weeks:book.Months;if(replace||!target.ContainsKey(group.Key))target[group.Key]=new List<Todo>();target[group.Key].AddRange(group.Tasks);}
    }
    public static ImportPlan Parse(string input,int defaultSection,DateTime defaultAnchor){
        var plan=new ImportPlan();ImportGroup group=Group(plan,defaultSection,defaultAnchor);Todo parent=null;Subtask child=null;int parentIndent=0,childIndent=0,noteIndent=0,lineNumber=0;Action<string> appendNote=null;
        foreach(string rawLine in input.Replace("\r","").Split('\n')){
            lineNumber++;string raw=rawLine.Replace("\t","    ");int indent=raw.Length-raw.TrimStart().Length;string s=raw.Trim();
            if(s.Length==0||s.StartsWith("```"))continue;
            var heading=Regex.Match(Regex.Replace(s,@"^#{1,6}\s*",""),@"^【(每日|每周|每月)(?:计划|任务)?】\s*(\d{4}-\d{2}(?:-\d{2})?)\s*$");
            if(heading.Success){DateTime anchor;int section=heading.Groups[1].Value=="每日"?0:heading.Groups[1].Value=="每周"?1:2;string text=heading.Groups[2].Value;if(text.Length==7&&section==2)text+="-01";if(!DateTime.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out anchor)){plan.Errors.Add("第 "+lineNumber+" 行：标题日期无效");continue;}group=Group(plan,section,anchor);parent=null;child=null;appendNote=null;continue;}
            if(s.StartsWith("【每日")||s.StartsWith("【每周")||s.StartsWith("【每月")){plan.Errors.Add("第 "+lineNumber+" 行：标题应写为【每日计划】2026-09-14、【每周计划】2026-09-14 或【每月计划】2026-09");continue;}
            if(Regex.IsMatch(s,@"^#{1,6}\s")||Regex.IsMatch(s,@"^[-*_]{3,}$"))continue;
            var memo=Regex.Match(s,@"^(?:备忘|备忘录)[:：]\s*(.*)$");
            if(memo.Success){plan.Errors.Add("第 "+lineNumber+" 行：随手备忘已取消，请改为任务备注或写入底部复盘；原文保留在预览中");plan.Memo=Append(plan.Memo,memo.Groups[1].Value);appendNote=v=>plan.Memo=Append(plan.Memo,v);noteIndent=indent;continue;}
            var note=Regex.Match(Regex.Replace(s,@"^>\s*",""),@"^备注[:：]\s*(.*)$");
            if(note.Success){
                if(parent==null){plan.Errors.Add("第 "+lineNumber+" 行：备注前面没有任务");continue;}
                if(child!=null&&indent>childIndent){Subtask target=child;appendNote=v=>target.Note=Append(target.Note,v);}else{Todo target=parent;appendNote=v=>target.Note=Append(target.Note,v);child=null;}
                appendNote(note.Groups[1].Value);noteIndent=indent;continue;
            }
            bool bullet=Regex.IsMatch(s,@"^(?:[-*+•]\s+|\d+[.)、．]\s*|\[[ xX✓-]\])");
            if(!bullet&&appendNote!=null&&indent>noteIndent){appendNote(s);continue;}
            appendNote=null;s=Regex.Replace(s,@"^(?:[-*+•]\s+|\d+[.)、．]\s*)","");bool done=Regex.IsMatch(s,@"^\[[xX✓]\]"),unfinished=Regex.IsMatch(s,@"^\[-\]");s=Regex.Replace(s,@"^\[[ xX✓-]\]\s*","").Replace("**","").Trim();
            string inlineNote="";var inline=Regex.Match(s,@"\s*[|｜]\s*备注[:：]\s*(.*)$");if(inline.Success){inlineNote=inline.Groups[1].Value;s=s.Substring(0,inline.Index).Trim();}
            if(string.IsNullOrWhiteSpace(s)){plan.Errors.Add("第 "+lineNumber+" 行：任务内容为空");continue;}
            if(Regex.IsMatch(s,@"^[^|｜]*[|｜]\s*$")){plan.Errors.Add("第 "+lineNumber+" 行：分隔符后面没有任务内容");continue;}
            if(bullet&&parent!=null&&indent>parentIndent){if(indent>parentIndent+2&&child!=null&&indent>childIndent){plan.Errors.Add("第 "+lineNumber+" 行：目前支持一层子任务，请统一缩进两格");continue;}child=new Subtask {Title=s,Note=inlineNote,Done=done,NotCompleted=unfinished};parent.Children.Add(child);childIndent=indent;continue;}
            if(indent>0&&parent==null&&bullet){plan.Errors.Add("第 "+lineNumber+" 行：子任务前面没有主任务");continue;}
            var task=new Todo {Title=s,Note=inlineNote,Done=done,NotCompleted=unfinished,Time="",Date=""};
            string schedule=null,title=null;
            var separated=Regex.Match(s,@"^(.*?)\s*[|｜]\s*(.+)$");
            if(separated.Success){schedule=separated.Groups[1].Value.Trim();title=separated.Groups[2].Value.Trim();}
            else if(group.Section==0){Storage.ExtractTime(task);}
            else{var dated=Regex.Match(s,@"^(\d{4}-\d{1,2}-\d{1,2}(?:\s*[~～至到–—]\s*\d{4}-\d{1,2}-\d{1,2})?)\s+(.+)$");if(dated.Success){schedule=dated.Groups[1].Value;title=dated.Groups[2].Value;}else if(Regex.IsMatch(s,@"^\d{1,2}[:：]\d{2}")){plan.Errors.Add("第 "+lineNumber+" 行：每周和每月任务请使用日期");continue;}}
            if(schedule!=null){
                if(schedule=="—"||schedule=="-"||schedule=="待定")schedule="";
                if(group.Section==0){if(!Storage.ValidTime(schedule)){plan.Errors.Add("第 "+lineNumber+" 行：每日时间格式无效（"+schedule+"）；本任务及其备注、子任务已保留在预览中，修正后才能导入");}else task.Time=Storage.NormalizeTime(schedule);}
                else{string normalized;if(!NormalizeDate(schedule,group.Anchor.Year,out normalized)){plan.Errors.Add("第 "+lineNumber+" 行：日期格式无效或日期范围倒置（"+schedule+"）；本任务及其备注、子任务已保留在预览中，修正后才能导入");}else task.Date=normalized;}
                task.Title=title;
            }
            group.Tasks.Add(task);parent=task;parentIndent=indent;child=null;
        }
        foreach(var g in plan.Groups)foreach(var task in g.Tasks)TaskStates.Normalize(task);
        return plan;
    }
    public static string Prompt(int section,DateTime anchor){
        return Prompt(section,anchor,"");
    }
    public static string Prompt(int section,DateTime anchor,string profile){
        if(section==1)anchor=Periods.Monday(anchor);
        string kind=section==0?"每日":section==1?"每周":"每月";string heading="【"+kind+"计划】"+(section==2?anchor.ToString("yyyy-MM"):anchor.ToString("yyyy-MM-dd"));
        string when=section==0?"09:00–10:00":anchor.ToString("yyyy-MM-dd");
        return "请根据我这次提供的信息，帮我生成"+kind+"计划，供“"+AppInfo.Display+"”桌面程序直接导入。这是一份独立模板，即使在新账号或新对话也适用；请不要假设你已经了解我的历史安排。\n\n"+
        "我的规划偏好：\n"+(string.IsNullOrWhiteSpace(profile)?"［填写目标、固定安排、作息和优先级，也可留空］":profile)+"\n\n"+
        "目标日期 / 周 / 月："+heading+"\n可用时间：［我来填写］\n必须完成：［我来填写］\n固定安排：［我来填写］\n其他事项与限制：［我来填写］\n\n"+
        "规划要求：优先安排固定事项和重要任务，估算合理时长，预留休息和缓冲，避免冲突。复杂任务拆为可执行的子任务。信息不够时先问我，不编造约定或截止日期。\n\n"+
        "状态规则：新任务使用 [ ]（待办）；仅在我明确说已完成时使用 [x]；我明确记录没有完成时使用 [-]。不要用表情代替方括号。本文仅用于日程导入；每日和每周复盘请使用独立复盘模板，不要将复盘正文混入任务。\n\n"+
        "输出规则：只输出一个纯文本代码块，不要表格或额外解释。第一行是计划标题，标题末尾不要添加星期、括号或日期范围。每日任务使用 HH:mm 或 HH:mm-HH:mm，每周和每月任务使用 YYYY-MM-DD；日期范围必须写为 YYYY-MM-DD~YYYY-MM-DD，两端完整且先后顺序正确。直接输出 ~ 和 |，不要添加反斜杠转义。没有时间或日期则写 —；每天、月底、长期等无法确定的安排写入备注，不猜日期。主任务用 - [ ]；子任务缩进两个空格，仅支持一层。任务备注放在子任务之前，缩进两个空格，以备注：开头；子任务备注缩进四个空格。子任务若有时间或日期写入其备注。提醒写入相关任务备注，或单独列为待办。随手备忘已取消，不输出备忘字段。字段中的 | 仅用来分隔时间/日期和任务。输出前检查各行格式和备注归属。\n\n"+
        "输出格式示例（请替换成我的真实安排）：\n"+heading+"\n- [ ] "+when+" | 完成报告初稿\n  备注：优先处理核心内容\n  - [ ] 收集资料\n    备注：整理可靠来源\n  - [ ] 写出初稿\n\n"+
        "如果我明确要求同时输出多种计划，可以依次使用【每日计划】YYYY-MM-DD、【每周计划】YYYY-MM-DD、【每月计划】YYYY-MM 标题，程序会分别归档。周计划标题的日期取该周周一，不要把“周一”两字写到标题里。";
    }
}

public class ImportDialog:Form {
    public ImportPlan Plan=new ImportPlan();public bool Replace=false;TextBox input=new TextBox();TreeView preview=new TreeView();Label count=new Label();Button ok;int section;DateTime anchor;
    public ImportDialog(int currentSection,DateTime currentAnchor,string profile=""){
        section=currentSection;anchor=currentAnchor;Text="导入计划 · 自动分配日期、子任务与备注";Size=new Size(780,760);MinimumSize=new Size(650,600);StartPosition=FormStartPosition.CenterParent;Font=new Font("Microsoft YaHei UI",10);BackColor=DarkPanel;ForeColor=DarkText;
        var layout=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=1,RowCount=6};Controls.Add(layout);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,39));layout.RowStyles.Add(new RowStyle(SizeType.Percent,47));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,35));layout.RowStyles.Add(new RowStyle(SizeType.Percent,53));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
        layout.Controls.Add(new Label {Text="标题决定栏目和归档日期；缩进任务变成子任务。\n“备注：”进入任务备注；复盘请从小窗底部单独粘贴。先检查预览，再确认导入。",Dock=DockStyle.Fill},0,0);
        var actions=new FlowLayoutPanel {Dock=DockStyle.Fill};layout.Controls.Add(actions,0,1);
        var paste=new Button {Text="一键粘贴",AutoSize=true};paste.Click+=(s,e)=>{try{string text=ClipboardText.Get();if(text.Length==0)MessageBox.Show("剪贴板里没有文字。");else input.Text=WindowsLines(text);}catch(Exception ex){MessageBox.Show(ex.Message,"粘贴失败");}};actions.Controls.Add(paste);
        var file=new Button {Text="打开 TXT / MD",AutoSize=true};file.Click+=(s,e)=>{using(var d=new OpenFileDialog {Filter="文本文件|*.txt;*.md"})if(d.ShowDialog(this)==DialogResult.OK)try{input.Text=WindowsLines(File.ReadAllText(d.FileName,System.Text.Encoding.UTF8));}catch(Exception ex){MessageBox.Show(ex.Message);}};actions.Controls.Add(file);
        var copy=new Button {Text="复制 ChatGPT 模板",AutoSize=true};copy.Click+=(s,e)=>{try{ClipboardText.Set(PlannerImport.Prompt(section,anchor,profile));MessageBox.Show("已复制完整模板，可直接用于新账号；请补充你的事项。");}catch(Exception ex){MessageBox.Show(ex.Message);}};actions.Controls.Add(copy);
        input.Multiline=true;input.AcceptsReturn=true;input.AcceptsTab=true;input.ScrollBars=ScrollBars.Both;input.WordWrap=false;input.Dock=DockStyle.Fill;input.Font=new Font("Microsoft YaHei UI",10);input.TextChanged+=(s,e)=>RefreshPreview();layout.Controls.Add(input,0,2);
        count.Dock=DockStyle.Fill;count.TextAlign=ContentAlignment.MiddleLeft;layout.Controls.Add(count,0,3);preview.Dock=DockStyle.Fill;preview.HideSelection=false;layout.Controls.Add(preview,0,4);
        var footer=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,7,0,0)};layout.Controls.Add(footer,0,5);
        ok=new Button {Text="确认导入",AutoSize=true};ok.Click+=(s,e)=>{RefreshPreview();if(Plan.Errors.Count==0&&Plan.TaskCount>0)DialogResult=DialogResult.OK;};footer.Controls.Add(ok);
        var cancel=new Button {Text="取消",DialogResult=DialogResult.Cancel};footer.Controls.Add(cancel);CancelButton=cancel;
        var replace=new CheckBox {Text="替换涉及日期的任务（默认追加）",AutoSize=true,Margin=new Padding(0,5,12,0)};replace.CheckedChanged+=(s,e)=>Replace=replace.Checked;footer.Controls.Add(replace);RefreshPreview();
        // WinForms does not inherit a palette, so every control is themed explicitly here.
        // Kept in one place so the import dialog cannot drift back to the light look.
        input.BackColor=DarkField;input.ForeColor=DarkText;input.BorderStyle=BorderStyle.FixedSingle;
        preview.BackColor=DarkField;preview.ForeColor=DarkText;
        preview.LineColor=DarkBorder;preview.BorderStyle=BorderStyle.FixedSingle;
        StyleChildren(this);
    }
    internal static readonly Color DarkPanel=Color.FromArgb(0x22,0x32,0x3F);
    internal static readonly Color DarkField=Color.FromArgb(0x18,0x25,0x30);
    internal static readonly Color DarkText=Color.FromArgb(0xE4,0xF1,0xF6);
    internal static readonly Color DarkMuted=Color.FromArgb(0x9E,0xB6,0xC4);
    internal static readonly Color DarkBorder=Color.FromArgb(0x3C,0x55,0x68);
    internal static readonly Color DarkAccent=Color.FromArgb(0x2E,0x5F,0x6B);
    internal static readonly Color DarkWarn=Color.FromArgb(0xE9,0xB3,0x7A);
    internal static readonly Color DarkError=Color.FromArgb(0xE8,0x8A,0x8A);
    static void StyleChildren(Control root) {
        foreach(Control child in root.Controls) {
            var button=child as Button;
            var label=child as Label;
            var box=child as CheckBox;
            if(button!=null) {
                button.FlatStyle=FlatStyle.Flat;button.UseVisualStyleBackColor=false;
                button.BackColor=DarkAccent;button.ForeColor=DarkText;
                button.FlatAppearance.BorderColor=DarkBorder;button.FlatAppearance.BorderSize=1;
                button.Padding=new Padding(8,3,8,3);
            } else if(label!=null) {
                label.ForeColor=DarkMuted;
            } else if(box!=null) {
                box.ForeColor=DarkText;
            }
            if(child.HasChildren) StyleChildren(child);
        }
    }
    void RefreshPreview(){
        Plan=PlannerImport.Parse(input.Text,section,anchor);preview.BeginUpdate();preview.Nodes.Clear();
        foreach(var group in Plan.Groups){if(group.Tasks.Count==0)continue;var root=preview.Nodes.Add(group.Label);foreach(var task in group.Tasks){string date=group.Section==0?task.Time:task.Date;var node=root.Nodes.Add("["+TaskStates.Label(TaskStates.Get(task))+"] "+(string.IsNullOrEmpty(date)?"":date+"  ")+task.Title);if(TaskStates.Get(task)==TaskState.NotCompleted)node.ForeColor=DarkWarn;if(!string.IsNullOrWhiteSpace(task.Note))node.Nodes.Add("备注："+task.Note.Replace("\n","；"));foreach(var child in task.Children){var sub=node.Nodes.Add("["+TaskStates.Label(TaskStates.Get(child))+"] "+child.Title);if(TaskStates.Get(child)==TaskState.NotCompleted)sub.ForeColor=DarkWarn;if(!string.IsNullOrWhiteSpace(child.Note))sub.Nodes.Add("备注："+child.Note.Replace("\n","；"));}}}
        foreach(var error in Plan.Errors){var n=preview.Nodes.Add(error);n.ForeColor=DarkError;}
        preview.ExpandAll();preview.EndUpdate();count.Text=Plan.TaskCount+" 个主任务 · "+Plan.ChildCount+" 个子任务"+(Plan.Errors.Count>0?" · "+Plan.Errors.Count+" 处格式问题，请修正":" · 按预览归档");count.ForeColor=Plan.Errors.Count>0?DarkError:DarkMuted;ok.Enabled=Plan.Errors.Count==0&&Plan.TaskCount>0;
    }
    static string WindowsLines(string text){return text.Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\r\n");}
    public void FillForTest(string text){input.Text=WindowsLines(text);}
}

// ---------------- from ClipboardText.cs ----------------
// The Windows clipboard is a single shared resource. Another process holding it makes a write
// throw CLIPBRD_E_CANT_OPEN (0x800401D0) even when the text itself is fine, which is what the
// "复制本周" button used to surface as a raw error. Every write now retries briefly instead of
// failing on the first collision.
//
// System.Windows.Forms.Clipboard is used rather than the WPF one because it retries internally
// as well; it is also callable from both the WPF window and the WinForms dialogs.
public static class ClipboardText {
    public static void Set(string text) {
        Exception last=null;
        for(int attempt=0;attempt<6;attempt++) {
            try{Clipboard.SetText(text);return;}
            catch(Exception ex){last=ex;Thread.Sleep(60+attempt*40);}
        }
        throw new Exception("剪贴板被其他程序占用，请稍后重试，或先关闭正在占用剪贴板的程序。\n\n"+(last==null?"":last.Message));
    }
    public static string Get() {
        Exception last=null;
        for(int attempt=0;attempt<6;attempt++) {
            try{return Clipboard.ContainsText()?Clipboard.GetText():"";}
            catch(Exception ex){last=ex;Thread.Sleep(60+attempt*40);}
        }
        throw new Exception("剪贴板被其他程序占用，暂时无法读取。\n\n"+(last==null?"":last.Message));
    }
    public static bool HasText() {
        try{return Get().Length>0;}catch{return false;}
    }
}

// ---------------- from Migration.cs ----------------
public static class MigrationPackage {
    public static string Handoff(Notebook book,DateTime today) {
        return "今日清单 · 新账号交接说明（"+AppInfo.Version+"）\n\n"+
        "我使用一个本地 Windows 桌面小程序“今日清单”。你负责根据我提供的资料整理计划和复盘，我自行复制、预览并导入。小程序不绑定 ChatGPT 账号，也不会把本地数据自动发给你。\n\n"+
        "请先阅读我随这份说明提供的资料；缺少的个人背景、截止日期和约定请向我确认。不要把历史计划当成已完成事实。任务状态有待办、已完成、未完成，未完成不是已完成。\n\n"+
        "我的当前规划偏好（由我维护）：\n"+(string.IsNullOrWhiteSpace(book.PlanningProfile)?"暂未填写，请先询问我的目标、固定安排、可用时间和当前进度。":book.PlanningProfile)+"\n\n"+
        "使用方式：每日任务填写时间，每周和每月任务填写日期；支持一层子任务和任务备注。小窗底部是「每月复盘」，一个月一条，格式自由，建议写三栏：本月收获、需要调整、下月重点，合计 200 字以内。每月复盘长期保留，不参与清理。随手备忘功能已取消。任务与打卡在每月确认后清理 30 天前的记录。小程序在每月最后几天运行时会添加一次月复盘任务。\n\n"+
        "迁移包中的 data/tasks.json 是小程序完整备份；任务.txt、每月复盘记录.txt 供我检查或按需提供给你。模板文件完整说明输出格式，可以在新对话直接使用，不依赖本对话记忆。请根据当前指令选择日程模板或复盘模板，不混在一个导入代码块里。\n\n"+
        "文件制作日期："+today.ToString("yyyy-MM-dd")+"。请优先确认当前日期和事项是否仍然有效。";
    }
    static string Marker(TaskState state){return state==TaskState.Completed?"[x]":state==TaskState.NotCompleted?"[-]":"[ ]";}
    static void Note(StringBuilder text,string note,string indent) {
        if(string.IsNullOrWhiteSpace(note))return;var lines=note.Replace("\r","").Split('\n');
        text.AppendLine(indent+"备注："+lines[0]);foreach(string line in lines.Skip(1))text.AppendLine(indent+"  "+line);
    }
    public static string TasksText(Notebook book) {
        var text=new StringBuilder();
        for(int section=0;section<3;section++)foreach(var pair in book.Section(section).OrderBy(p=>p.Key,StringComparer.Ordinal)) {
            if(pair.Value.Count==0)continue;text.AppendLine("【"+Periods.SectionName(section)+"计划】"+pair.Key);
            foreach(var task in pair.Value){string schedule=section==0?task.Time:task.Date;text.AppendLine("- "+Marker(TaskStates.Get(task))+" "+(string.IsNullOrWhiteSpace(schedule)?"—":schedule)+" | "+task.Title);Note(text,task.Note,"  ");foreach(var child in task.Children){text.AppendLine("  - "+Marker(TaskStates.Get(child))+" "+child.Title);Note(text,child.Note,"    ");}text.AppendLine();}
        }
        return text.ToString();
    }
    public static string MonthlyReflectionsText(Notebook book) {
        return string.Join("\n\n",MonthlyReflectionRules.Keys(book).OrderBy(k=>k,StringComparer.Ordinal)
            .Where(k=>!string.IsNullOrWhiteSpace(MonthlyReflectionRules.Text(book,k)))
            .Select(k=>MonthlyReflectionRules.Heading+k+"\n"+MonthlyReflectionRules.Text(book,k)));
    }
    static void Entry(ZipArchive zip,string name,string content){using(var writer=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open(),new UTF8Encoding(false)))writer.Write(content);}
    public static void Write(string destination,Notebook book,DateTime today) {
        string temp=destination+".tmp";
        try {
            using(var stream=new FileStream(temp,FileMode.Create,FileAccess.ReadWrite,FileShare.None))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)) {
                Entry(zip,"data/tasks.json",Storage.Json.Serialize(book));Entry(zip,"新账号交接说明.txt",Handoff(book,today));
                Entry(zip,"任务.txt",TasksText(book));
                Entry(zip,"每月复盘记录.txt",MonthlyReflectionsText(book));
                for(int section=0;section<3;section++)Entry(zip,(section==0?"每日":section==1?"每周":"每月")+"计划模板.txt",PlannerImport.Prompt(section,today,book.PlanningProfile));
                Entry(zip,"每月复盘模板.txt",MonthlyReflectionRules.Prompt(MonthlyReflectionRules.CurrentKey,book.PlanningProfile));
                Entry(zip,"迁移使用说明.txt","此包包含全部任务、子任务及状态、备注、打卡、每月复盘、规划偏好。\n恢复到今日清单 "+AppInfo.Version+" 或更新版本：右上角菜单 → 恢复备份 → 选择本 ZIP。也可以从包内取出 data/tasks.json，使用 JSON 恢复。\n换 ChatGPT 账号时，同一电脑上的小程序数据仍在原文件夹。把新账号交接说明和需要的模板粘贴给新账号，并按需提供任务与复盘文本。\n任务与打卡在月度确认清理后删除 30 天前的记录；每月复盘长期保留，不参与清理。\n每日复盘与每周复盘已从程序中移除，旧内容保存在导出文件与 _backups 中。\n本包不包含 ChatGPT 对话历史，也不包含桌面窗口位置、透明度和开机启动设置。不要把 ChatGPT 生成的说明文字当作小程序的完整备份。\n恢复会替换当前全部数据；程序会另存一份恢复前备份。");
            }
            if(File.Exists(destination))File.Replace(temp,destination,null);else File.Move(temp,destination);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static Notebook Read(string path) {
        if(!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))return Storage.Read(path);
        using(var zip=ZipFile.OpenRead(path)) {
            var entries=zip.Entries.Where(e=>e.FullName=="data/tasks.json").ToList();
            if(entries.Count!=1||entries[0].Length>64000000)throw new Exception("迁移包中的任务备份缺失、重复或过大。");
            using(var reader=new StreamReader(entries[0].Open(),Encoding.UTF8))return Storage.FromJson(reader.ReadToEnd());
        }
    }
}
