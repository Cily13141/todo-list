// ===================================================================
//  Storage.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - Batch.cs
//    - TaskStates.cs
//    - Validation.cs
//    - BatchTests.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
// ===================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;


// ---------------- from Batch.cs ----------------
// Core list operations. The interactive "批量管理" window has been removed: its
// before-batch.json snapshot had not been touched since 2026-09-19, while the everyday need is
// simply "start this day over". What remains is the non-interactive core, driven by the
// standalone clear tool (see ClearTool.cs).
public enum BatchAction { Delete, Complete, Reopen, MarkIncomplete }

public class BatchTarget {
    public int ParentIndex, ChildIndex=-1;
}

public static class BatchOperations {
    public static Dictionary<string,List<Todo>> Section(Notebook book,int section) {
        return book.Section(section);
    }

    public static Notebook Build(Notebook original,int section,string key,IList<BatchTarget> selected,BatchAction action) {
        if(selected==null||selected.Count==0)throw new Exception("请先选择任务。");
        if(!Enum.IsDefined(typeof(BatchAction),action))throw new ArgumentOutOfRangeException("action");
        var result=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(original));
        // Keep the working copy shaped exactly like a freshly loaded notebook, so a later
        // read of the saved file compares equal field for field.
        Validation.Normalize(result);
        var collection=Section(result,section);List<Todo> items;
        if(!collection.TryGetValue(key,out items))throw new Exception("当前列表已发生变化，请重新打开批量管理。");
        foreach(var target in selected)if(target.ParentIndex<0||target.ParentIndex>=items.Count||target.ChildIndex < -1||target.ChildIndex>=items[target.ParentIndex].Children.Count)throw new Exception("所选任务已发生变化，请重新选择。");
        var parents=new HashSet<int>(selected.Where(t=>t.ChildIndex==-1).Select(t=>t.ParentIndex));
        foreach(var group in selected.Where(t=>t.ChildIndex>=0&&!parents.Contains(t.ParentIndex)).GroupBy(t=>t.ParentIndex)) {
            var parent=items[group.Key];
            foreach(int index in group.Select(t=>t.ChildIndex).Distinct().OrderByDescending(i=>i)) {
                if(action==BatchAction.Delete)parent.Children.RemoveAt(index);
                else TaskStates.Set(parent.Children[index],StateFor(action));
            }
            TaskStates.RefreshParent(parent,action!=BatchAction.Delete);
        }
        foreach(int index in parents.OrderByDescending(i=>i)) {
            if(action==BatchAction.Delete)items.RemoveAt(index);
            else TaskStates.Set(items[index],StateFor(action));
        }
        return result;
    }

    static TaskState StateFor(BatchAction action) {return action==BatchAction.Complete?TaskState.Completed:action==BatchAction.MarkIncomplete?TaskState.NotCompleted:TaskState.Pending;}

    // Removes whole periods. This is what the standalone clear tool calls: every parent task in
    // the chosen day / week / month goes, together with its subtasks and notes.
    public static int Clear(Notebook book,IList<int> sections,DateTime day) {
        int removed=0;
        foreach(int section in sections) {
            var items=book.Section(section);
            string key=Periods.Key(section,day);
            List<Todo> bucket;
            if(items.TryGetValue(key,out bucket)){removed+=bucket.Count;items.Remove(key);}
        }
        return removed;
    }
    // How much a clear would remove, so the tool can ask for confirmation with real numbers.
    public static int Pending(Notebook book,IList<int> sections,DateTime day) {
        int count=0;
        foreach(int section in sections) {
            var items=book.Section(section);
            List<Todo> bucket;
            if(items.TryGetValue(Periods.Key(section,day),out bucket))count+=bucket.Count;
        }
        return count;
    }
}

// ---------------- from TaskStates.cs ----------------
public enum TaskState { Pending, Completed, NotCompleted }

public static class TaskStates {
    public static TaskState Get(Subtask task) {
        return task.NotCompleted ? TaskState.NotCompleted : task.Done ? TaskState.Completed : TaskState.Pending;
    }
    public static TaskState Get(Todo task) {
        if(task.NotCompleted || task.Children.Any(c=>c.NotCompleted))return TaskState.NotCompleted;
        return task.Done ? TaskState.Completed : TaskState.Pending;
    }
    public static string Label(TaskState state) {
        return state==TaskState.Completed ? "已完成" : state==TaskState.NotCompleted ? "未完成" : "待办";
    }
    public static void Set(Subtask task,TaskState state) {
        if(!Enum.IsDefined(typeof(TaskState),state))throw new ArgumentOutOfRangeException("state");
        task.Done=state==TaskState.Completed;
        task.NotCompleted=state==TaskState.NotCompleted;
    }
    public static void Set(Todo task,TaskState state) {
        if(!Enum.IsDefined(typeof(TaskState),state))throw new ArgumentOutOfRangeException("state");
        task.Done=state==TaskState.Completed;
        task.NotCompleted=state==TaskState.NotCompleted;
        // Recording an unfinished outcome preserves the progress of every child.
        if(state!=TaskState.NotCompleted)foreach(var child in task.Children)Set(child,state);
    }
    public static void SetChild(Todo parent,Subtask child,TaskState state) {
        Set(child,state);RefreshParent(parent,true);
    }
    public static void RefreshParent(Todo parent,bool progressChanged) {
        if(parent.Children.Count>0) {
            bool allDone=parent.Children.All(c=>c.Done&&!c.NotCompleted);
            if(progressChanged&&allDone)parent.NotCompleted=false;
            parent.Done=allDone&&!parent.NotCompleted;
        } else if(parent.NotCompleted)parent.Done=false;
    }
    public static void Normalize(Todo task) {
        foreach(var child in task.Children)if(child.NotCompleted)child.Done=false;
        RefreshParent(task,false);
    }
}

// ---------------- from Validation.cs ----------------
// Fault-tolerant loading.
//
// The previous loader threw as soon as any single task or date key failed validation,
// which forced the whole notebook to fall back to the .bak file. Because the data file
// is deliberately hand-editable, one mistyped character could cost every change made
// after the last backup.
//
// Loading now keeps everything it can read, moves anything it cannot into Quarantine,
// and writes a readable recovery dossier next to the data file before the notebook is
// ever saved again. Nothing is silently dropped.
public class LoadReport {
    public List<string> Warnings = new List<string>();
    public List<string> Quarantined = new List<string>();
    public List<string> Recovered = new List<string>();
    public string RecoveryFile = "";
    // Optional fields that were written as null (older versions did this routinely) and are
    // held as empty text in memory. Recorded so the startup summary is not silent about it.
    public int NormalizedFields;
    public int Dropped {get{return Quarantined.Count;}}
    public bool Healthy {get{return Quarantined.Count==0;}}
}

public static class Validation {
    // A valid task always has a title. Readers of hand-edited JSON sometimes lose the
    // "Title" key entirely, and dropping the note along with it would be worse than
    // renaming the task so the user can find and fix it.
    public const string Untitled = "（未命名任务·原数据缺少标题）";

    static bool DateKey(string key,string format) {
        DateTime parsed;
        return !string.IsNullOrWhiteSpace(key)
            && DateTime.TryParseExact(key,format,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out parsed);
    }

    static string FreeKey(Dictionary<string,List<Todo>> store,string key) {
        int suffix=2;string candidate=key+"#"+suffix;
        while(store.ContainsKey(candidate))candidate=key+"#"+(++suffix);
        return candidate;
    }

    // Moves one unusable bucket out of the live notebook into quarantine under a stable
    // key, so the isolated copy keeps its original date label.
    static void Isolate(LoadReport report,Dictionary<string,List<Todo>> section,Dictionary<string,List<Todo>> store,string key,string reason,List<Todo> items) {
        store[store.ContainsKey(key)?FreeKey(store,key):key]=items??new List<Todo>();
        section.Remove(key);
        report.Quarantined.Add(reason);
    }

    static bool RecoverTask(Todo item,bool dateMode,LoadReport report,string where) {
        if(item==null){report.Quarantined.Add(where+"：任务条目为空");return false;}
        if(string.IsNullOrWhiteSpace(item.Title)){item.Title=Untitled;report.Recovered.Add(where+"：缺少任务标题，已保留原备注");}
        if(item.Time==null)item.Time="";
        if(item.Note==null)item.Note="";
        if(item.Children==null)item.Children=new List<Subtask>();
        var kept=new List<Subtask>();
        foreach(var child in item.Children) {
            if(child==null){report.Quarantined.Add(where+"：「"+item.Title+"」下有一条子任务为空");continue;}
            if(string.IsNullOrWhiteSpace(child.Title)){child.Title=Untitled;report.Recovered.Add(where+"：「"+item.Title+"」下的子任务缺少标题，已保留");}
            if(child.Note==null)child.Note="";
            kept.Add(child);
        }
        item.Children=kept;
        TaskStates.Normalize(item);
        // Daily entries carry a clock time; weekly and monthly entries carry a date.
        // A stray time in the wrong section is preserved as a note instead of discarded.
        if(!dateMode&&string.IsNullOrEmpty(item.Time))Storage.ExtractTime(item);
        if(dateMode&&!string.IsNullOrEmpty(item.Time)){item.Note=(item.Note.Length==0?"":item.Note+"\n")+"原时间："+item.Time;item.Time="";}
        return true;
    }

    static void ValidateSection(Dictionary<string,List<Todo>> section,Dictionary<string,List<Todo>> store,string format,bool dateMode,string label,LoadReport report) {
        foreach(string key in section.Keys.ToList()) {
            var items=section[key];
            if(!DateKey(key,format)) {
                Isolate(report,section,store,key,label+"「"+key+"」：日期格式不是 "+format+"，整组已隔离保留",items);
                continue;
            }
            if(items==null) {
                Isolate(report,section,store,key,label+"「"+key+"」：任务列表为空值，整组已隔离保留",null);
                continue;
            }
            var kept=new List<Todo>();
            for(int index=0;index<items.Count;index++)
                if(RecoverTask(items[index],dateMode,report,label+"「"+key+"」第 "+(index+1)+" 条"))kept.Add(items[index]);
            section[key]=kept;
        }
    }

    public static void Validate(Notebook book,string sourcePath) {
        Validate(book,sourcePath,"");
    }
    public static void Validate(Notebook book,string sourcePath,string rawJson) {
        var report=new LoadReport();
        report.NormalizedFields=CountNulls(rawJson);
        if(book.Days==null)book.Days=new Dictionary<string,List<Todo>>();
        if(book.Weeks==null)book.Weeks=new Dictionary<string,List<Todo>>();
        if(book.Months==null)book.Months=new Dictionary<string,List<Todo>>();
        ValidateSection(book.Days,book.QuarantinedDays,"yyyy-MM-dd",false,"每日",report);
        ValidateSection(book.Weeks,book.QuarantinedWeeks,"yyyy-MM-dd",true,"每周",report);
        ValidateSection(book.Months,book.QuarantinedMonths,"yyyy-MM",true,"每月",report);
        HabitRules.Validate(book,report);
        MonthlyReflectionRules.Validate(book,report);
        if(report.Quarantined.Count>0)WriteDossier(report,book,sourcePath);
        book.LoadWarnings=report;
        Normalize(book);
    }

    // Older versions wrote absent optional fields as JSON null. Counting them on the raw text
    // avoids touching the parsed object and keeps the report honest.
    static int CountNulls(string text) {
        if(string.IsNullOrEmpty(text))return 0;
        int count=0,index=0;
        while((index=text.IndexOf("null",index,StringComparison.Ordinal))>=0){count++;index+=4;}
        return count;
    }

    // Brings every optional text field to a defined value. Legacy files and hand-written
    // JSON omit fields entirely, which deserializes to null; the running program treats
    // null and "" the same, but keeping them uniform means an object round-tripped through
    // the file is identical to the one still in memory.
    public static void Normalize(Notebook book) {
        if(book==null)return;
        foreach(var section in new[]{book.Days,book.Weeks,book.Months}) {
            if(section==null)continue;
            foreach(var pair in section) {
                if(pair.Value==null)continue;
                foreach(var task in pair.Value) {
                    if(task==null)continue;
                    if(task.Time==null)task.Time="";
                    if(task.Note==null)task.Note="";
                    if(task.Date==null)task.Date="";
                    if(task.Title==null)task.Title="";
                    if(task.SystemTag==null)task.SystemTag="";
                    // Id and Rev belong to the external sync tool, but they live in the same file and
                    // have to be uniform for the same reason every other optional field is.
                    if(task.Id==null)task.Id="";
                    if(task.Rev==null)task.Rev="";
                    if(task.Children==null)task.Children=new List<Subtask>();
                    foreach(var child in task.Children) {
                        if(child==null)continue;
                        if(child.Title==null)child.Title="";
                        if(child.Note==null)child.Note="";
                    }
                }
            }
        }
    }

    // Everything isolated during loading is written out as readable text immediately,
    // before any later autosave can replace the original file. The dossier is a final
    // safety net, not a replacement for the normal .bak chain.
    static void WriteDossier(LoadReport report,Notebook book,string sourcePath) {
        try {
            string directory=string.IsNullOrEmpty(sourcePath)?Directory.GetCurrentDirectory():Path.GetDirectoryName(sourcePath);
            if(string.IsNullOrEmpty(directory))directory=Directory.GetCurrentDirectory();
            Directory.CreateDirectory(directory);
            string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string path=Path.Combine(directory,"数据恢复记录-"+stamp+".txt");
            int suffix=2;
            while(File.Exists(path))path=Path.Combine(directory,"数据恢复记录-"+stamp+"-"+(suffix++)+".txt");
            var text=new StringBuilder();
            text.AppendLine("今日清单 · 数据恢复记录");
            text.AppendLine("时间："+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            text.AppendLine("原始文件："+(string.IsNullOrEmpty(sourcePath)?"（未指定）":sourcePath));
            text.AppendLine();
            text.AppendLine("读取时以下内容无法归入正常栏目，已从程序正在使用的数据中隔离，但在这里原样保留。");
            text.AppendLine("数值没有被修改。可以直接从文末的 JSON 里复制回去，修复 data/tasks.json 后重新打开程序。");
            text.AppendLine();
            text.AppendLine("—— 隔离项（"+report.Dropped+" 条说明）——");
            foreach(string line in report.Quarantined)text.AppendLine("· "+line);
            text.AppendLine();
            text.AppendLine("—— 已自动修补并继续使用（"+report.Recovered.Count+" 处）——");
            if(report.Recovered.Count==0)text.AppendLine("（无）");
            foreach(string line in report.Recovered)text.AppendLine("· "+line);
            text.AppendLine();
            text.AppendLine("—— 隔离内容原文（JSON）——");
            text.AppendLine(Storage.Json.Serialize(new {
                Days=book.QuarantinedDays,
                Weeks=book.QuarantinedWeeks,
                Months=book.QuarantinedMonths
            }));
            File.WriteAllText(path,text.ToString(),new UTF8Encoding(false));
            report.RecoveryFile=path;
        }catch(Exception ex){report.Warnings.Add("无法写出数据恢复记录："+ex.Message);}
    }
}

// ---------------- from BatchTests.cs ----------------
public static class BatchTests {
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    public static Notebook Sample() {
        var book=new Notebook {Memo="保留备忘"};
        book.Months["2026-09"]=new List<Todo>{
            new Todo{Title="整理项目资料",Note="保留备注",Date="2026-09-13~2026-09-20",Children=new List<Subtask>{new Subtask{Title="收集参考资料",Note="保留子备注",Done=true},new Subtask{Title="整理调研结论"}}},
            new Todo{Title="完成月末复盘并准备下个月的任务安排",Date="2026-09-30",Children=new List<Subtask>{new Subtask{Title="整理本月成果"},new Subtask{Title="安排下月任务"}}}
        };
        book.Months["2026-08"]=new List<Todo>{new Todo{Title="历史月任务"}};
        book.Days["2026-09-13"]=new List<Todo>{new Todo{Title="每日任务"}};
        book.Weeks["2026-09-07"]=new List<Todo>{new Todo{Title="每周任务"}};
        // The fixture is a stand-in for loaded data, so it gets the same optional-field
        // normalization the loader applies; otherwise a comparison against a re-read file
        // would differ only in null versus empty string.
        Validation.Normalize(book);
        return book;
    }
    public static void Run(string directory) {
        var book=Sample();string original=Storage.Json.Serialize(book);
        var selection=new List<BatchTarget>{new BatchTarget{ParentIndex=0},new BatchTarget{ParentIndex=0},new BatchTarget{ParentIndex=0,ChildIndex=1}};
        var deleted=BatchOperations.Build(book,2,"2026-09",selection,BatchAction.Delete);
        Assert(deleted.Months["2026-09"].Count==1&&deleted.Months["2026-09"][0].Title==book.Months["2026-09"][1].Title,"批量删除主任务范围错误");
        Assert(deleted.Months["2026-08"].Count==1&&deleted.Days.Count==1&&deleted.Weeks.Count==1&&deleted.Memo==book.Memo,"批量删除修改了其他日期或备忘");
        var childSelection=new List<BatchTarget>{new BatchTarget{ParentIndex=0,ChildIndex=1}};
        var childDeleted=BatchOperations.Build(book,2,"2026-09",childSelection,BatchAction.Delete);
        Assert(childDeleted.Months["2026-09"].Count==2&&childDeleted.Months["2026-09"][0].Children.Count==1&&childDeleted.Months["2026-09"][0].Done&&childDeleted.Months["2026-09"][0].Note=="保留备注","子任务批量删除或主任务完成状态错误");
        var completed=BatchOperations.Build(book,2,"2026-09",selection,BatchAction.Complete);
        Assert(completed.Months["2026-09"][0].Done&&completed.Months["2026-09"][0].Children.All(c=>c.Done)&&!completed.Months["2026-09"][1].Done,"批量完成未联动子任务");
        var reopened=BatchOperations.Build(completed,2,"2026-09",childSelection,BatchAction.Reopen);
        Assert(!reopened.Months["2026-09"][0].Done&&reopened.Months["2026-09"][0].Children[0].Done&&!reopened.Months["2026-09"][0].Children[1].Done,"重新打开子任务未联动主任务");
        var cleared=BatchOperations.Build(book,2,"2026-09",new List<BatchTarget>{new BatchTarget{ParentIndex=0},new BatchTarget{ParentIndex=1}},BatchAction.Delete);
        Assert(cleared.Months["2026-09"].Count==0,"全选删除存在漏项");
        for(int section=0;section<2;section++) {
            string key=section==0?"2026-09-13":"2026-09-07";
            var changed=BatchOperations.Build(book,section,key,new List<BatchTarget>{new BatchTarget{ParentIndex=0}},BatchAction.Delete);
            Assert(BatchOperations.Section(changed,section)[key].Count==0&&changed.Months["2026-09"].Count==2,"每日或每周批量范围错误");
        }
        bool rejected=false;try{BatchOperations.Build(book,2,"2026-09",new List<BatchTarget>{new BatchTarget{ParentIndex=99}},BatchAction.Delete);}catch{rejected=true;}Assert(rejected,"不存在的选择未拒绝");
        // The clear tool removes whole periods in one step; nothing else may be touched.
        var target=Sample();int before=target.Months["2026-09"].Count+target.Months["2026-08"].Count+target.Days.Count+target.Weeks.Count;
        int pending=BatchOperations.Pending(target,new List<int>{0,1,2},new DateTime(2026,9,13));
        Assert(pending==4,"待清空数量统计不正确，实际 "+pending);
        int removed=BatchOperations.Clear(target,new List<int>{0,1,2},new DateTime(2026,9,13));
        Assert(removed==4,"清空数量不正确，实际 "+removed);
        Assert(!target.Days.ContainsKey("2026-09-13")&&!target.Weeks.ContainsKey("2026-09-07")&&!target.Months.ContainsKey("2026-09"),"清空没有移除目标周期");
        Assert(target.Months.ContainsKey("2026-08")&&target.Months["2026-08"].Count==1&&target.Memo=="保留备忘","清空误伤了其他周期或备忘");
        Assert(BatchOperations.Pending(target,new List<int>{0,1,2},new DateTime(2026,9,13))==0,"清空后仍报告有待清空内容");
        // Only the requested periods are cleared.
        var single=Sample();BatchOperations.Clear(single,new List<int>{0},new DateTime(2026,9,13));
        Assert(!single.Days.ContainsKey("2026-09-13")&&single.Weeks.ContainsKey("2026-09-07")&&single.Months.ContainsKey("2026-09"),"只清每日时误伤了每周或每月");
    }
}
