// ===================================================================
//  Types.cs
//  Pure data types and rules with no window dependency, extracted so the
//  standalone clear tool can compile them without pulling in the UI.
//  Habit/HabitRules come from Habits.cs; MonthlyReflection/MonthlyDraft/
//  MonthlyReflectionRules come from MonthlyReflection.cs. Those files keep
//  the UI half (partial class GlassWidget).
// ===================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public class Habit {
    public string Id=Guid.NewGuid().ToString("N"),Title="",Note="",StartDate="";
    public bool Paused=false;
    public List<string> CheckedDates=new List<string>();
}
public static class HabitRules {
    public static string Key(DateTime date){return date.ToString("yyyy-MM-dd");}
    public static Habit Create(string title,string note,DateTime start){return new Habit {Title=title.Trim(),Note=note,StartDate=Key(start)};}
    public static void Validate(Notebook book) {
        Validate(book,new LoadReport());
    }
    public static void Validate(Notebook book,LoadReport report) {
        if(book.Habits==null)book.Habits=new List<Habit>();
        var ids=new HashSet<string>();DateTime parsed;var kept=new List<Habit>();
        foreach(var habit in book.Habits) {
            if(habit==null){report.Quarantined.Add("打卡：有一条打卡项目为空");continue;}
            if(string.IsNullOrWhiteSpace(habit.Title)){habit.Title="（未命名打卡项）";report.Recovered.Add("打卡：有一条项目缺少名称，已保留其 "+habit.CheckedDates.Count+" 条记录");}
            if(string.IsNullOrWhiteSpace(habit.Id)||!ids.Add(habit.Id)){habit.Id=Guid.NewGuid().ToString("N");ids.Add(habit.Id);report.Recovered.Add("打卡「"+habit.Title+"」：编号缺失或重复，已重新生成");}
            if(!DateTime.TryParseExact(habit.StartDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)){habit.StartDate=Key(DateTime.Today);report.Recovered.Add("打卡「"+habit.Title+"」：开始日期无效，已改为今天");}
            if(habit.CheckedDates==null)habit.CheckedDates=new List<string>();
            int before=habit.CheckedDates.Count;
            habit.CheckedDates=habit.CheckedDates.Where(d=>DateTime.TryParseExact(d,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)&&string.CompareOrdinal(d,habit.StartDate)>=0).Distinct().OrderBy(d=>d,StringComparer.Ordinal).ToList();
            if(habit.CheckedDates.Count!=before)report.Quarantined.Add("打卡「"+habit.Title+"」：有 "+(before-habit.CheckedDates.Count)+" 条日期无效或早于开始日期，已隔离保留");
            kept.Add(habit);
        }
        book.Habits=kept;
    }
    public static bool Seed(Notebook book,DateTime today) {
        if(book.HabitsInitialized)return false;
        if(book.Habits.Count==0){book.Habits.Add(Create("健身","",today));book.Habits.Add(Create("喂猫","",today));}
        book.HabitsInitialized=true;return true;
    }
    public static bool Visible(Habit habit,DateTime day){return (!habit.Paused&&string.CompareOrdinal(habit.StartDate,Key(day))<=0)||habit.CheckedDates.Contains(Key(day));}
    public static bool Done(Habit habit,DateTime day){return habit.CheckedDates.Contains(Key(day));}
    public static void SetDone(Habit habit,DateTime day,bool done,DateTime today) {
        if(day.Date>today.Date)throw new Exception("不能提前打卡未来的日期。");
        string key=Key(day);
        if(string.CompareOrdinal(key,habit.StartDate)<0)throw new Exception("这个日期早于项目开始日期。");
        if(habit.Paused&&done)throw new Exception("请先启用这个打卡项目。");
        habit.CheckedDates.RemoveAll(d=>d==key);
        if(done)habit.CheckedDates.Add(key);
        habit.CheckedDates.Sort(StringComparer.Ordinal);
    }
}

// ---------------- from HabitWidget.cs ----------------

public class MonthlyReflection {
    public string Text="";
    public string UpdatedAt="";
}

public class MonthlyDraft {
    public string Month="";
    public string Text="";
}

public static class MonthlyReflectionRules {
    public const string Heading="【每月复盘】";

    // ---- keys ----
    public static string Key(DateTime day) { return day.ToString("yyyy-MM"); }
    public static string CurrentKey { get { return Key(DateTime.Today); } }

    // Parses a yyyy-MM key. Returns false rather than throwing so callers can skip bad entries
    // instead of failing the whole load.
    public static bool TryParseKey(string key,out DateTime month) {
        month=DateTime.MinValue;
        if(string.IsNullOrWhiteSpace(key)) return false;
        return DateTime.TryParseExact(key.Trim(),"yyyy-MM",CultureInfo.InvariantCulture,DateTimeStyles.None,out month);
    }

    public static DateTime Shift(string key,int months) {
        DateTime month;
        if(!TryParseKey(key,out month)) month=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
        return month.AddMonths(months);
    }

    public static string MonthName(string key) {
        DateTime month;
        if(!TryParseKey(key,out month)) return key;
        return month.ToString("yyyy 年 M 月",CultureInfo.InvariantCulture);
    }

    // ---- storage ----
    public static string Text(Notebook book,string key) {
        if(book==null||book.MonthlyReflections==null) return "";
        MonthlyReflection entry;
        return book.MonthlyReflections.TryGetValue(key,out entry)&&entry!=null?entry.Text:"";
    }

    public static void Set(Notebook book,string key,string text,DateTime now) {
        if(book.MonthlyReflections==null) book.MonthlyReflections=new Dictionary<string,MonthlyReflection>();
        string normalized=(text??"").Replace("\r\n","\n").Replace("\r","\n");
        if(Text(book,key)==normalized) return;
        book.MonthlyReflections[key]=new MonthlyReflection { Text=normalized, UpdatedAt=now.ToString("o") };
    }

    public static bool Has(Notebook book,string key) {
        return !string.IsNullOrWhiteSpace(Text(book,key));
    }

    public static List<string> Keys(Notebook book) {
        if(book==null||book.MonthlyReflections==null) return new List<string>();
        return book.MonthlyReflections.Keys.OrderByDescending(k=>k,StringComparer.Ordinal).ToList();
    }

    // ---- validation ----
    // Bad keys are isolated rather than trusted: a key that is not yyyy-MM can never be addressed
    // by the UI, so leaving it in the dictionary would hide it from the user forever.
    public static void Validate(Notebook book,LoadReport report) {
        if(book.MonthlyReflections==null) { book.MonthlyReflections=new Dictionary<string,MonthlyReflection>(); }
        if(book.PlanningProfile==null) book.PlanningProfile="";
        var kept=new Dictionary<string,MonthlyReflection>();
        foreach(var pair in book.MonthlyReflections) {
            if(pair.Value==null) { if(report!=null)report.Quarantined.Add("每月复盘「"+pair.Key+"」：内容为空值，已隔离"); continue; }
            if(pair.Value.Text==null) pair.Value.Text="";
            DateTime month;
            string key=(pair.Key??"").Trim();
            if(!TryParseKey(key,out month)) {
                if(report!=null)report.Quarantined.Add("每月复盘「"+pair.Key+"」：月份格式应为 YYYY-MM，已隔离保留");
                continue;
            }
            string canonical=key;
            if(kept.ContainsKey(canonical)) {
                kept[canonical].Text=kept[canonical].Text.TrimEnd()+"\n\n"+pair.Value.Text;
                if(report!=null)report.Recovered.Add("每月复盘「"+canonical+"」：重复月份已合并");
            } else {
                kept[canonical]=pair.Value;
            }
        }
        book.MonthlyReflections=kept;
    }

    // ---- parsing a pasted block ----
    // Same contract as before: a first line of 【每月复盘】YYYY-MM pins the month, otherwise the
    // currently shown month is used. Fenced code blocks are stripped, and one block per paste.
    public static MonthlyDraft Parse(string text,string fallbackKey) {
        var lines=(text??"").Replace("\r\n","\n").Replace("\r","\n").Trim().Split('\n').ToList();
        if(lines.Count>=2&&lines[0].TrimStart().StartsWith("```")&&lines[lines.Count-1].Trim()=="```") {
            lines.RemoveAt(lines.Count-1);lines.RemoveAt(0);
        }
        var draft=new MonthlyDraft { Month=fallbackKey };
        bool headingFound=false;
        for(int i=0;i<lines.Count;i++) {
            string line=Regex.Replace(lines[i].Trim(),@"^#{1,6}\s*","");
            if(!line.StartsWith(Heading)) continue;
            if(headingFound) throw new Exception("一次请粘贴一个月的复盘。");
            if(i!=0) throw new Exception("【每月复盘】标题必须放在第一行。");
            headingFound=true;
            string value=line.Substring(Heading.Length).Trim();
            DateTime month;
            if(!TryParseKey(value,out month)) throw new Exception("月份请写成 YYYY-MM，例如 "+Heading+CurrentKey+"。");
            draft.Month=Key(month);
        }
        if(headingFound) lines.RemoveAt(0);
        draft.Text=string.Join("\n",lines).Trim();
        if(string.IsNullOrWhiteSpace(draft.Text)) throw new Exception("请先粘贴复盘内容。");
        return draft;
    }

    public static void Apply(Notebook book,MonthlyDraft draft,bool replace,DateTime now) {
        string current=Text(book,draft.Month);
        Set(book,draft.Month,replace||string.IsNullOrWhiteSpace(current)?draft.Text:current.TrimEnd()+"\n\n"+draft.Text,now);
    }

    // ---- prompt for a chat assistant ----
    public static string Prompt(string key,string profile) {
        return "请作为我的月度复盘整理助手。即使这是一个全新账号或新对话，也请仅依据这次提供的资料工作，不假定已经了解我的历史。\n"+
        "复盘月份："+MonthName(key)+"\n我的规划偏好：\n"+(string.IsNullOrWhiteSpace(profile)?"［可填写，也可留空］":profile)+"\n\n"+
        "我会在下面补充这个月的原始记录。请保留事实、感受、未完成原因和不确定性，不替我编造经历，也不替我作诊断。\n"+
        "输出一个纯文本代码块，不要表格或代码块之外的解释。第一行严格写 "+Heading+key+"。正文只使用下面三个栏目，每栏一行，以 - 开头；需要补充说明时缩进两格续行。没提到的栏目写“未记录”。\n"+
        "正文尽量精简：本月收获只留最重要的一到两项，需要调整只写一项，下月重点最多三项，合计不超过 200 个中文字。这段文字只进入每月复盘，每月复盘长期保留，不参与月度清理。\n\n"+
        Heading+key+"\n- 本月收获：\n- 需要调整：\n- 下月重点：\n\n我的原始记录：\n［在这里粘贴］";
    }
}

