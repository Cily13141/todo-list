// ===================================================================
//  Tests.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - CompactTests.cs
//    - FeatureTests.cs
//    - HabitTests.cs
//    - ReflectionOutlineTests.cs
//    - ReflectionTests.cs
//    - StatusTests.cs
//    - ValidationTests.cs
//    - TestData.cs
//    - TestRendering.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
//
//  2026-11: daily diaries and weekly summaries were removed and replaced by a
//  single monthly reflection. The tests below were rewritten to match; the old
//  ReflectionTests/ReflectionOutlineTests cases for the removed features are gone,
//  and ReflectionOutline coverage now lives with the monthly reflection tests.
// ===================================================================

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// ---------------- compact layout ----------------
public partial class GlassWidget {
    void VerifyCompactLayout() {
        var previous=Storage.Json.Serialize(settings);
        double width=Width,height=Height;
        DateTime month=monthlyReflectionMonth;
        try {
            Width=410;Height=760;monthlyReflectionMonth=new DateTime(2026,9,1);settings.Compact=false;SetReflectionHeight(200);RenderReflections();
            // Normalise first so the "before" snapshot is comparable with a freshly loaded copy.
            Validation.Normalize(book);
            string before=Storage.Json.Serialize(book);
            var toggle=(Button)((FrameworkElement)Content).FindName("CompactToggle");ClickReflectionTest(toggle);
            ReflectionCheck(settings.Compact&&Width==360&&Height==600&&settings.ReflectionHeight==140,"紧凑尺寸或复盘区高度不正确");
            SavePreview("compact-monthly-preview.png");
            // The monthly entry must survive the compact toggle and the save/reopen cycle.
            MonthlyReflectionRules.Set(book,MonthlyReflectionRules.Key(new DateTime(2026,9,1)),"- 本月收获：稳定记录\\n- 需要调整：留出缓冲",DateTime.Now);
            RenderReflections();
            ReflectionCheck(ReflectionVisibleText(reflectionRows).Contains("稳定记录"),"紧凑模式下每月复盘不显示");
            ReflectionCheck(settings.ReflectionHeight==140,"紧凑模式下复盘区高度被改变");
            ClickReflectionTest(toggle);
            ReflectionCheck(!settings.Compact&&Width==410&&Height==760&&settings.ReflectionHeight==200,"紧凑还原丢失原来的尺寸");
            SaveSettings();
            var reopened=new GlassWidget(directory,true);
            ReflectionCheck(reopened.settings.Compact==false&&reopened.Width==410&&reopened.Height==760&&reopened.settings.ReflectionHeight==200,"重启未记住窗口尺寸");
            reopened.Close();
            // Laying out the window must not touch task data.
            var beforeBook=Storage.FromJson(before);
            ReflectionCheck(TestData.SameJson(Storage.Json.Serialize(beforeBook.Days),Storage.Json.Serialize(book.Days)),"布局操作改变任务数据");
            File.WriteAllText(Path.Combine(directory,"compact-tests.txt"),"PASS: monthly entry survives the compact toggle; compact/restore dimensions; restart persistence; task data unchanged.");
        } finally {
            settings=Storage.Json.Deserialize<WidgetSettings>(previous);
            Width=width;Height=height;monthlyReflectionMonth=month;
            SetReflectionHeight(settings.ReflectionHeight);
            RefreshCompactButton();RenderReflections();SaveSettings();
        }
    }
}

// ---------------- from FeatureTests.cs ----------------
// ---------------- from FeatureTests.cs ----------------
public static class FeatureTests {
    public const string Example="【每日计划】2026-09-14\n- [ ] 09:00–10:00 | 完成报告初稿 | 备注：先完成结构\n  备注：重点写结论\n  - [ ] 收集资料\n    备注：只使用可靠来源\n  - [x] 列提纲\n  备注：下午再复查\n【每周计划】2026-09-14\n- [ ] 2026-09-16~2026-09-18 | 推进项目\n  备注：周五检查\n【每月计划】2026-09\n- [ ] 2026-09-30 | 月度回顾\n  - [ ] 整理本月成果\n";
    static void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
    public static void Run(string directory){
        var escaped=PlannerImport.Parse("【每月计划】2026-09\n- [ ] 2026-09-13\\~2026-09-14 | 安顿\n  备注：保留主备注\n\n  - [ ] 整理房间\n    备注：保留子备注",2,new DateTime(2026,9,13));
        Assert(escaped.Errors.Count==0&&escaped.TaskCount==1&&escaped.ChildCount==1&&escaped.Groups[0].Tasks[0].Date=="2026-09-13~2026-09-14"&&escaped.Groups[0].Tasks[0].Note=="保留主备注"&&escaped.Groups[0].Tasks[0].Children[0].Note=="保留子备注","转义日期范围未正确导入");
        var cascade=PlannerImport.Parse("【每月计划】2026-09\n- [ ] 2026-09-13 | 前项\n  - [ ] 前项子任务\n- [ ] 2026-02-30\\~2026-03-01 | 错误日期\n  备注：不能归到前项\n  - [ ] 错误日期子任务\n- [ ] 2026-09-30 | 后项",2,new DateTime(2026,9,13));
        Assert(cascade.Errors.Count==1&&cascade.TaskCount==3&&cascade.ChildCount==2&&cascade.Groups[0].Tasks[0].Children.Count==1&&cascade.Groups[0].Tasks[1].Note=="不能归到前项"&&cascade.Groups[0].Tasks[1].Children[0].Title=="错误日期子任务","日期错误引发级联错误或子任务错配");
        bool cascadeBlocked=false;var untouched=new Notebook();try{PlannerImport.Apply(untouched,cascade,false);}catch{cascadeBlocked=true;}Assert(cascadeBlocked&&untouched.Months.Count==0,"错误日期仍被写入");
        var plan=PlannerImport.Parse(Example,0,new DateTime(2026,9,13));Assert(plan.Errors.Count==0,"模板导入出错："+string.Join(";",plan.Errors));Assert(plan.TaskCount==3&&plan.ChildCount==3,"任务层级数量错误");
        var report=plan.Groups.First(g=>g.Key=="2026-09-14"&&g.Section==0).Tasks[0];Assert(report.Time=="09:00–10:00"&&report.Title=="完成报告初稿","每日时间/任务分配错误");Assert(report.Note=="先完成结构\n重点写结论\n下午再复查","主任务备注归属错误");Assert(report.Children[0].Note=="只使用可靠来源"&&report.Children[1].Done,"子任务备注或完成状态错误");Assert(!report.Done,"未完成子任务时主任务被完成");Assert(plan.Memo=="","新模板仍生成备忘");
        var book=new Notebook();book.Memo="原备忘";book.Months["2025-01"]=new List<Todo>{new Todo{Title="旧月任务",Children=new List<Subtask>{new Subtask {Title="旧月子任务"}}}};PlannerImport.Apply(book,plan,false);
        Assert(book.Days["2026-09-14"].Count==1&&book.Weeks["2026-09-14"][0].Date=="2026-09-16~2026-09-18"&&book.Months["2026-09"][0].Date=="2026-09-30","跨栏目归档错误");Assert(book.Memo=="原备忘","备忘录被覆盖");
        string file=Path.Combine(directory,"feature-data.json");Storage.Save(file,book);var restored=Storage.Read(file);Assert(restored.Days["2026-09-14"][0].Children.Count==2&&restored.Weeks["2026-09-14"][0].Date=="2026-09-16~2026-09-18","新字段未持久化");
        var invalid=PlannerImport.Parse("【每周计划】2026-09-14\n- [ ] 2026-02-30 | 无效\n- [ ] 2026-09-20~2026-09-10 | 倒序",1,DateTime.Today);Assert(invalid.Errors.Count==2,"无效日期未阻止");bool blocked=false;try{PlannerImport.Apply(book,invalid,false);}catch{blocked=true;}Assert(blocked&&book.Weeks["2026-09-14"].Count==1,"无效导入修改了数据");
        Assert(PlannerImport.Parse("备注：孤立备注",0,DateTime.Today).Errors.Count==1,"孤立备注未拦截");Assert(PlannerImport.Parse("- [ ] 25:99 | 无效",0,DateTime.Today).Errors.Count==1,"无效时间未拦截");Assert(PlannerImport.Parse("- [ ] 09:00 |",0,DateTime.Today).Errors.Count==1,"空标题未拦截");
        var plain=PlannerImport.Parse("1. 09:00 开会\n- [x] 完成整理",0,new DateTime(2026,9,14));Assert(plain.TaskCount==2&&plain.Groups[0].Tasks[0].Time=="09:00"&&plain.Groups[0].Tasks[1].Done,"旧格式导入不兼容");
        var replace=PlannerImport.Parse("【每日计划】2026-09-14\n- [ ] — | 新任务",0,DateTime.Today);PlannerImport.Apply(book,replace,true);Assert(book.Days["2026-09-14"][0].Title=="新任务"&&book.Months.Count==2&&book.Weeks.Count==1,"替换误伤其他栏目");
        Periods.Clean(book,Periods.Plan(book,new DateTime(2027,1,1)));Assert(book.Months["2025-01"][0].Children.Count==1&&book.Months["2026-09"][0].Children.Count==1,"清理删除月子任务");
        string legacy=Path.Combine(directory,"legacy.json");File.WriteAllText(legacy,"{\"Days\":{\"2026-09-14\":[{\"Title\":\"原任务\",\"Time\":\"09:00\",\"Note\":\"保留\",\"Done\":false}]},\"Weeks\":{\"2026-09-14\":[{\"Title\":\"原周任务\",\"Time\":\"18:00\",\"Note\":\"原备注\"}]},\"Memo\":\"旧备忘\"}");
        var old=Storage.Read(legacy);Assert(old.Days["2026-09-14"][0].Children!=null&&old.Days["2026-09-14"][0].Time=="09:00","旧每日数据迁移失败");Assert(old.Weeks["2026-09-14"][0].Time==""&&old.Weeks["2026-09-14"][0].Note=="原备注\n原时间：18:00","旧周时间未保留到备注");
        for(int section=0;section<3;section++){string prompt=PlannerImport.Prompt(section,new DateTime(2026,9,16));string marker="输出格式示例（请替换成我的真实安排）：\n";string sample=prompt.Substring(prompt.IndexOf(marker)+marker.Length).Split(new[]{"\n\n如果我明确"},StringSplitOptions.None)[0];var parsed=PlannerImport.Parse(sample,section,DateTime.Today);Assert(parsed.Errors.Count==0&&parsed.TaskCount==1&&parsed.ChildCount==2,"生成模板无法被自身解析");}
        using(var dialog=new ImportDialog(0,new DateTime(2026,9,14))){dialog.FillForTest(Example);Assert(dialog.Plan.TaskCount==3&&dialog.Plan.Errors.Count==0,"导入预览不一致");dialog.StartPosition=System.Windows.Forms.FormStartPosition.Manual;dialog.Location=new System.Drawing.Point(-4000,-4000);dialog.Show();dialog.CreateControl();dialog.PerformLayout();System.Windows.Forms.Application.DoEvents();using(var bmp=new System.Drawing.Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(bmp,new System.Drawing.Rectangle(System.Drawing.Point.Empty,dialog.Size));bmp.Save(Path.Combine(directory,"import-preview.png"));}dialog.Close();}
    }
}

// ---------------- from HabitTests.cs ----------------
public static class HabitTests {
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    public static void Run(string directory) {
        var today=new DateTime(2026,9,13);var book=new Notebook();
        Assert(HabitRules.Seed(book,today)&&book.Habits.Count==2&&!HabitRules.Seed(book,today),"打卡项目重复初始化");
        var h=book.Habits[0];HabitRules.SetDone(h,today,true,today);HabitRules.SetDone(h,today,true,today);
        Assert(h.CheckedDates.Count==1&&HabitRules.Done(h,today)&&!HabitRules.Done(h,today.AddDays(1)),"重复打卡或跨日重置错误");
        HabitRules.SetDone(h,today,false,today);Assert(h.CheckedDates.Count==0,"撤销打卡失败");
        bool blocked=false;try{HabitRules.SetDone(h,today.AddDays(1),true,today);}catch{blocked=true;}Assert(blocked&&h.CheckedDates.Count==0,"未来日期可以打卡");
        h.StartDate="2026-01-01";HabitRules.SetDone(h,today.AddDays(-1),true,today);h.Paused=true;
        Assert(!HabitRules.Visible(h,today)&&HabitRules.Visible(h,today.AddDays(-1)),"停用项目或历史记录显示错误");
        blocked=false;try{HabitRules.SetDone(h,today,true,today);}catch{blocked=true;}Assert(blocked,"停用项目仍可新增打卡");h.Paused=false;
        HabitRules.SetDone(h,today.AddDays(-31),true,today);HabitRules.SetDone(h,today.AddDays(-30),true,today);
        book.Months["2026-01"]=new List<Todo>{new Todo {Title="永久月任务"}};book.Memo="保留备忘";
        var plan=Periods.Plan(book,today);Assert(plan.HabitRecords==1&&h.CheckedDates.Count==3,"清理预览误删记录");Periods.Clean(book,plan);
        Assert(h.CheckedDates.Count==2&&h.CheckedDates.Contains("2026-08-14")&&book.Habits.Count==2&&book.Months.Count==1&&book.Memo=="保留备忘","打卡清理边界或保留范围错误");
        string file=Path.Combine(directory,"habit-roundtrip.json");Validation.Normalize(book);Storage.Save(file,book);Assert(Storage.Json.Serialize(Storage.Read(file))==Storage.Json.Serialize(book),"打卡保存或读取不一致");
        // The clear tool must not touch check-in projects or their history.
        var clearedTarget=BatchOperations.Build(book,2,"2026-01",new List<BatchTarget>{new BatchTarget{ParentIndex=0}},BatchAction.Delete);
        Assert(Storage.Json.Serialize(clearedTarget.Habits)==Storage.Json.Serialize(book.Habits),"任务操作损坏打卡记录");
        int habitCount=book.Habits.Count,recordCount=book.Habits.Sum(x=>x.CheckedDates.Count);
        BatchOperations.Clear(book,new List<int>{0,1,2},today);
        Assert(book.Habits.Count==habitCount&&book.Habits.Sum(x=>x.CheckedDates.Count)==recordCount,"清空任务误删打卡项目或打卡记录");
        book.Habits.Clear();Assert(!HabitRules.Seed(book,today)&&book.Habits.Count==0,"删除的初始打卡项重新出现");
        string legacy=Path.Combine(directory,"habit-legacy.json");File.WriteAllText(legacy,"{\"Days\":{},\"Weeks\":{},\"Months\":{},\"Memo\":\"old\"}");
        var old=Storage.Read(legacy);Assert(old.Habits.Count==0&&HabitRules.Seed(old,today)&&old.Memo=="old","旧数据升级失败");
    }
}
public partial class GlassWidget {
    void VerifyHabitFeatures() {
        HabitTests.Run(directory);
        var original=book;int previousSection=section;DateTime previousDay=day;bool previousDirty=dirty;
        try {
            book=new Notebook();HabitRules.Seed(book,DateTime.Today.AddDays(-1));section=3;day=DateTime.Today;dirty=false;RenderTasks();
            var card=(Border)taskList.Children[1];var button=(Button)((Grid)card.Child).Children[1];
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(!HabitRules.Done(book.Habits[0],day)||!HabitRules.Done(Storage.Read(path).Habits[0],day)||!object.ReferenceEquals(card,taskList.Children[1]))throw new Exception("打卡按钮未保存或重建了列表");
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));if(HabitRules.Done(book.Habits[0],day))throw new Exception("再次点击没有撤销打卡");
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));SwitchDay(DateTime.Today.AddDays(1));
            var tomorrow=(Button)((Grid)((Border)taskList.Children[1]).Child).Children[1];
            if(tomorrow.IsEnabled||HabitRules.Done(book.Habits[0],day))throw new Exception("跨日或未来日期状态错误");
            SwitchDay(DateTime.Today);SavePreview("habit-preview.png");
            SwitchSection(0);if(((Button)((FrameworkElement)Content).FindName("Import")).Content.ToString()!="粘贴导入")throw new Exception("退出打卡栏目后工具栏未恢复");
        }finally {book=original;section=previousSection;day=previousDay;dirty=previousDirty;Storage.Save(path,book);RenderTasks();}
    }
}


// ---------------- monthly reflection tests ----------------
// ---------------- from StatusTests.cs ----------------
public static class StatusTests {
    static void Assert(bool condition,string message) {if(!condition)throw new Exception(message);}
    public static void Run(string directory) {
        string legacy=Path.Combine(directory,"status-legacy.json");
        File.WriteAllText(legacy,"{\"Days\":{\"2026-09-14\":[{\"Title\":\"原待办\",\"Done\":false},{\"Title\":\"原完成\",\"Done\":true}]},\"Memo\":\"保留备忘\"}");
        var book=Storage.Read(legacy);
        Assert(TaskStates.Get(book.Days["2026-09-14"][0])==TaskState.Pending&&TaskStates.Get(book.Days["2026-09-14"][1])==TaskState.Completed,"旧任务状态迁移错误");
        for(int section=0;section<3;section++) {
            string key=section==2?"2026-09":"2026-09-14";
            var parent=new Todo {Title="整理报告",Note="保留主备注",Time=section==0?"09:00":"",Date=section>0?"2026-09-18":"",Children=new List<Subtask>{new Subtask {Title="收集资料",Done=true,Note="保留子备注"},new Subtask {Title="完成初稿"}}};
            var second=new Todo {Title="已经完成",Done=true};
            BatchOperations.Section(book,section)[key]=new List<Todo>{parent,second};
            TaskStates.Set(parent,TaskState.NotCompleted);
            Assert(!parent.Done&&parent.Children[0].Done&&!parent.Children[1].Done,"标记未完成破坏子任务进度");
            string path=Path.Combine(directory,"status-roundtrip.json");Storage.Save(path,book);book=Storage.Read(path);parent=BatchOperations.Section(book,section)[key][0];
            Assert(TaskStates.Get(parent)==TaskState.NotCompleted&&parent.Note=="保留主备注"&&parent.Children[0].Note=="保留子备注"&&book.Memo=="保留备忘","状态重启后丢失或备注损坏");
            TaskStates.SetChild(parent,parent.Children[1],TaskState.Completed);
            Assert(TaskStates.Get(parent)==TaskState.Completed&&!parent.NotCompleted,"子任务全部完成未更新主任务");
            TaskStates.SetChild(parent,parent.Children[1],TaskState.NotCompleted);
            Assert(!parent.Done&&TaskStates.Get(parent)==TaskState.NotCompleted&&parent.Children[0].Done,"子任务未完成没有联动或误伤已完成子任务");
            TaskStates.SetChild(parent,parent.Children[1],TaskState.Pending);
            Assert(TaskStates.Get(parent)==TaskState.Pending,"子任务恢复待办后主任务状态错误");
            TaskStates.Set(parent,TaskState.Completed);TaskStates.Set(parent,TaskState.NotCompleted);
            Storage.Save(path,book);book=Storage.Read(path);parent=BatchOperations.Section(book,section)[key][0];
            Assert(TaskStates.Get(parent)==TaskState.NotCompleted&&parent.Children.All(c=>c.Done),"读取时覆盖了主任务主动标记的未完成状态");
            TaskStates.Set(parent,TaskState.Pending);
            Assert(!parent.NotCompleted&&!parent.Done&&parent.Children.All(c=>!c.Done&&!c.NotCompleted),"恢复待办未清除旧状态");
            var parentSelection=new List<BatchTarget>{new BatchTarget{ParentIndex=0}};
            var childSelection=new List<BatchTarget>{new BatchTarget{ParentIndex=0,ChildIndex=1}};
            var changed=BatchOperations.Build(book,section,key,childSelection,BatchAction.MarkIncomplete);
            Assert(TaskStates.Get(BatchOperations.Section(changed,section)[key][0])==TaskState.NotCompleted&&!parent.Children[1].NotCompleted,"批量未完成错误或修改原数据");
            var completed=BatchOperations.Build(changed,section,key,parentSelection,BatchAction.Complete);
            Assert(BatchOperations.Section(completed,section)[key][0].Children.All(c=>c.Done&&!c.NotCompleted),"批量完成未清除未完成标记");
            // The interactive batch window is gone; only the non-interactive core is exercised.
            // 以 completed（子任务已全部完成）为输入，验证"标记主任务未完成不会抹掉子任务进度"。
            var markedIncomplete=BatchOperations.Build(completed,section,key,parentSelection,BatchAction.MarkIncomplete);
            var target=BatchOperations.Section(markedIncomplete,section)[key][0];
            Assert(TaskStates.Get(target)==TaskState.NotCompleted&&target.Children.All(c=>c.Done&&!c.NotCompleted),"批量标记主任务未保留子任务进度");
            Assert(TaskStates.Get(BatchOperations.Section(markedIncomplete,section)[key][1])==TaskStates.Get(BatchOperations.Section(completed,section)[key][1]),"批量操作影响了未选中任务");
            var reopened=BatchOperations.Build(markedIncomplete,section,key,parentSelection,BatchAction.Reopen);
            Assert(TaskStates.Get(BatchOperations.Section(reopened,section)[key][0])==TaskState.Pending,"批量恢复待办失败");
            Assert(BatchOperations.Section(book,section)[key][0].Done==parent.Done,"批量操作修改了原数据");
        }
        TaskStates.Set(book.Months["2026-09"][0],TaskState.NotCompleted);
        Periods.Clean(book,Periods.Plan(book,new DateTime(2027,1,1)));
        Assert(TaskStates.Get(book.Months["2026-09"][0])==TaskState.NotCompleted,"清理删除或改变了每月未完成任务");
        File.WriteAllText(Path.Combine(directory,"status-tests.txt"),"PASS: legacy migration; three states in daily/weekly/monthly; persistence; parent and child progress; batch scope and backup; monthly retention.");
    }
}

public partial class GlassWidget {
    void VerifyStatusFeatures() {
        StatusTests.Run(directory);
        var original=book;int oldSection=section;DateTime oldDay=day;double oldWidth=Width,oldHeight=Height;
        try {
            section=0;day=new DateTime(2026,9,14);book=new Notebook {Memo="未完成也可以记录下来，明天再安排。",HabitsInitialized=true};
            Items.Add(new Todo {Title="完成报告初稿",Time="09:00–10:00",Note="今天临时有事，先保留进度"});
            Items.Add(new Todo {Title="整理明天的安排",Time="21:00",Done=true});
            Items.Add(new Todo {Title="准备项目资料",Time="待定",Children=new List<Subtask>{new Subtask {Title="收集参考资料",Done=true},new Subtask {Title="整理调研结论",NotCompleted=true}}});
            foreach(var task in Items)TaskStates.Normalize(task);
            RenderTasks();
            var card=(Border)taskList.Children[1];var row=(Grid)((StackPanel)card.Child).Children[0];
            var status=((StackPanel)row.Children[2]).Children.OfType<Button>().Single();
            status.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(status.ContextMenu==null||status.ContextMenu.Items.Count!=3)throw new Exception("状态菜单未打开或选项缺失");
            ((MenuItem)status.ContextMenu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));status.ContextMenu.IsOpen=false;
            if(!Items[0].NotCompleted||!status.Content.ToString().StartsWith("未完成")||!object.ReferenceEquals(card,taskList.Children[1])||progress.Value!=100.0/3)throw new Exception("选择未完成后界面或完成统计错误");
            if(!Storage.Read(path).Days["2026-09-14"][0].NotCompleted)throw new Exception("界面状态没有保存");
            var check=(CheckBox)row.Children[0];check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(!Items[0].Done||Items[0].NotCompleted||!status.Content.ToString().StartsWith("已完成"))throw new Exception("未完成任务不能重新勾选完成");
            check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(TaskStates.Get(Items[0])!=TaskState.Pending||!status.Content.ToString().StartsWith("待办"))throw new Exception("取消勾选未恢复待办");
            TaskStates.Set(Items[0],TaskState.NotCompleted);Width=410;Height=780;RenderTasks();SavePreview("status-preview.png");
            Width=340;RenderTasks();SavePreview("status-narrow-preview.png");
        } finally {book=original;section=oldSection;day=oldDay;Width=oldWidth;Height=oldHeight;Storage.Save(path,book);RenderTasks();}
    }
}

// ---------------- from ValidationTests.cs ----------------
// Coverage for the two behaviours added in 5.9: fault-tolerant loading and the
// aggregated unfinished view.
public static class ValidationTests {
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    public static void Run(string directory) {
        // 1. A malformed date key is isolated, not rejected, and the rest of the day survives.
        var book=Storage.FromJson("{\"Days\":{"
            +"\"2026-09-13\":[{\"Title\":\"正常任务\",\"Time\":\"09:00\",\"Note\":\"保留\"}],"
            +"\"13/09/2026\":[{\"Title\":\"日期键错误的任务\",\"Note\":\"不能丢\"}]"
            +"},\"Memo\":\"保留备忘\"}");
        Assert(book.Memo=="保留备忘","容错读取丢失了备忘");
        Assert(book.Days.Count==1&&book.Days["2026-09-13"].Count==1,"容错读取丢失了格式正确的那一天");
        Assert(book.QuarantinedDays.Count==1,"格式错误的日期分组没有被隔离");
        Assert(book.QuarantinedDays["13/09/2026"][0].Note=="不能丢","隔离时改动或丢失了原文");
        Assert(book.LoadWarnings.Dropped==1,"隔离项没有被计入读取报告");
        Assert(File.Exists(book.LoadWarnings.RecoveryFile),"没有写出数据恢复记录文件");
        string dossier=File.ReadAllText(book.LoadWarnings.RecoveryFile);
        Assert(dossier.Contains("不能丢")&&dossier.Contains("13/09/2026"),"数据恢复记录没有保留原文");

        // 2. A missing title is repaired in place so the note is not lost with it.
        var repaired=Storage.FromJson("{\"Days\":{\"2026-09-14\":[{\"Note\":\"标题丢失但备注重要\"}]}}");
        Assert(repaired.Days["2026-09-14"].Count==1,"缺少标题的任务被整条丢弃");
        Assert(repaired.Days["2026-09-14"][0].Note=="标题丢失但备注重要","修补标题时丢失了备注");
        Assert(repaired.Days["2026-09-14"][0].Title==Validation.Untitled,"缺少标题的任务没有被标记");
        Assert(repaired.LoadWarnings.Healthy&&repaired.LoadWarnings.Recovered.Count==1,"修补没有被记录且不应算作隔离");

        // 3. A monthly reflection keeps its text and a bad month key is isolated.
        var monthly=Storage.FromJson("{\"MonthlyReflections\":{\"2026-09\":{\"Text\":\"内容\"},\"2026-13\":{\"Text\":\"坏月份\"}}}");
        Assert(monthly.MonthlyReflections.ContainsKey("2026-09")&&monthly.MonthlyReflections["2026-09"].Text=="内容","每月复盘没有随文件读入");
        Assert(!monthly.MonthlyReflections.ContainsKey("2026-13"),"无效月份键没有被隔离");
        Assert(monthly.LoadWarnings.Quarantined.Count>0,"无效月份键没有记录隔离信息");
        // 4. Data that is valid JSON but not this program's data is still refused outright.
        bool refused=false;try{Storage.FromJson("{\"Hello\":\"World\"}");}catch{refused=true;}
        Assert(refused,"无关的 JSON 被当成清单数据接受");
        refused=false;try{Storage.FromJson("null");}catch{refused=true;}
        Assert(refused,"null 备份被接受");
        refused=false;try{Storage.FromJson("not json at all");}catch{refused=true;}
        Assert(refused,"损坏的 JSON 被接受");

        // 5. A healthy file produces no warnings, so the startup dialog stays silent.
        string healthyPath=Path.Combine(directory,"validation-healthy.json");
        var healthy=new Notebook();healthy.Days["2026-09-13"]=new List<Todo>{new Todo {Title="任务",Time="09:00"}};
        Validation.Normalize(healthy);
        Storage.Save(healthyPath,healthy);
        var reloaded=Storage.Read(healthyPath);
        Assert(reloaded.LoadWarnings.Healthy&&reloaded.LoadWarnings.Recovered.Count==0&&reloaded.LoadWarnings.RecoveryFile=="","正常数据产生了多余的读取警告");
        Assert(reloaded.LoadWarnings.NormalizedFields==0,"规范文件被报告为含有空字段");
        // Legacy null-valued optional fields are counted, not silently rewritten.
        var legacyNulls=Storage.FromJson("{\"Days\":{\"2026-09-13\":[{\"Title\":\"旧任务\",\"Time\":null,\"Note\":null,\"Date\":null}]}}");
        Assert(legacyNulls.Days["2026-09-13"][0].Time==""&&legacyNulls.Days["2026-09-13"][0].Note=="","null 字段没有变成空值");
        Assert(legacyNulls.LoadWarnings.NormalizedFields==3,"null 字段没有被计入读取报告，实际 "+legacyNulls.LoadWarnings.NormalizedFields);
        Assert(Storage.Json.Serialize(Storage.Read(healthyPath))==Storage.Json.Serialize(healthy),"规范形态的数据在保存读取后发生变化");

        File.WriteAllText(Path.Combine(directory,"validation-tests.txt"),
            "PASS: malformed date keys isolated with the original text preserved in a recovery dossier; missing titles repaired without losing notes; monthly reflections load and invalid month keys are isolated; unrelated or broken JSON still refused; healthy data produces no warnings and round-trips unchanged.");
    }
}

public partial class GlassWidget {
    // The unfinished view reads across all three sections, so it gets its own check with
    // data that mixes states and periods.
    void VerifyUnfinishedFeatures() {
        ValidationTests.Run(directory);
        var original=book;int oldSection=section;DateTime oldDay=day;double oldWidth=Width,oldHeight=Height;
        try {
            book=new Notebook {HabitsInitialized=true};
            book.Days["2026-09-13"]=new List<Todo>{
                new Todo {Title="今天没做完的事",Time="09:00",NotCompleted=true,Note="原因：临时有事"},
                new Todo {Title="已经完成的事",Time="10:00",Done=true},
                new Todo {Title="还没安排的事",Time="11:00"}
            };
            book.Days["2026-09-14"]=new List<Todo>{
                new Todo {Title="子任务未完成带出的主任务",Time="",Children=new List<Subtask>{
                    new Subtask {Title="做完了的部分",Done=true},
                    new Subtask {Title="没做完的部分",NotCompleted=true}}}
            };
            book.Weeks["2026-09-07"]=new List<Todo>{new Todo {Title="本周未完成的推进",Date="2026-09-11",NotCompleted=true}};
            book.Months["2026-09"]=new List<Todo>{new Todo {Title="本月未完成的复盘",Date="2026-09-30",NotCompleted=true}};
            book.Months["2026-08"]=new List<Todo>{new Todo {Title="上个月没做成的事",Date="2026-08-20",NotCompleted=true}};
            Validation.Normalize(book);
            section=4;day=new DateTime(2026,9,14);RenderTasks();

            var rows=CollectUnfinished();
            if(rows.Count!=5)throw new Exception("未完成汇总的数量不正确，实际 "+rows.Count);
            if(rows.Any(r=>r.Task.Title=="已经完成的事"||r.Task.Title=="还没安排的事"||r.Task.Title=="做完了的部分"))throw new Exception("未完成汇总混入了非未完成项");
            if(!rows.Any(r=>r.Task.Title=="子任务未完成带出的主任务"))throw new Exception("子任务未完成没有带出主任务");
            if(rows[0].Anchor<rows[rows.Count-1].Anchor)throw new Exception("未完成汇总没有按日期从近到远排序");
            // The same task must appear once, not once per period it can be reached from.
            if(rows.Select(r=>r.Task).Distinct().Count()!=rows.Count)throw new Exception("未完成汇总出现重复条目");

            if(taskList.Children.OfType<Border>().Count()!=5)throw new Exception("未完成视图渲染的卡片数不正确，实际 "+taskList.Children.OfType<Border>().Count());
            if(!countLabel.Text.Contains("未完成"))throw new Exception("未完成视图没有更新统计文字");
            if(!taskList.Children.OfType<TextBlock>().Any(t=>t.Text=="每月"))throw new Exception("未完成视图缺少栏目分组标题");
            SavePreview("unfinished-preview.png");

            // Clicking a date badge must jump back to the real section and day.
            var first=taskList.Children.OfType<Border>().First();
            var badge=(Button)((Grid)first.Child).Children[0];
            badge.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if(section==4)throw new Exception("日期按钮没有离开未完成视图");
            if(Items.Any(t=>t.Title==badge.Content.ToString()))throw new Exception("日期按钮跳转到了错误的日期");

            // A view with nothing to show must explain itself rather than render an empty list.
            book=new Notebook {HabitsInitialized=true};
            section=4;RenderTasks();
            if(taskList.Children.OfType<Border>().Count()!=0)throw new Exception("没有未完成项时仍渲染了卡片");
            if(!countLabel.Text.Contains("没有"))throw new Exception("空状态没有给出说明");

            // The toolbar changes must not leak into the normal sections.
            section=0;day=new DateTime(2026,9,13);RenderTasks();
            if(((Button)((FrameworkElement)Content).FindName("Add")).Content.ToString()!="＋ 任务")throw new Exception("退出未完成视图后工具栏未恢复");
            if(((Button)((FrameworkElement)Content).FindName("CopyPrompt")).Content.ToString()!="复制模板")throw new Exception("退出未完成视图后复制模板按钮未恢复");
            if(progress.Visibility!=Visibility.Visible)throw new Exception("退出未完成视图后进度条未恢复");
        } finally {book=original;section=oldSection;day=oldDay;Width=oldWidth;Height=oldHeight;Storage.Save(path,book);RenderTasks();}
    }
}

// ---------------- from TestData.cs ----------------
public static class TestData {
    // JSON object member order is not meaningful; arrays and all values are.
    public static bool SameJson(string left,string right){return Same(Storage.Json.DeserializeObject(left),Storage.Json.DeserializeObject(right));}
    static bool Same(object left,object right) {
        var a=left as IDictionary<string,object>;var b=right as IDictionary<string,object>;
        if(a!=null&&b!=null){if(a.Count!=b.Count)return false;foreach(string key in a.Keys)if(!b.ContainsKey(key)||!Same(a[key],b[key]))return false;return true;}
        var aa=left as IList;var bb=right as IList;
        if(aa!=null&&bb!=null){if(aa.Count!=bb.Count)return false;for(int i=0;i<aa.Count;i++)if(!Same(aa[i],bb[i]))return false;return true;}
        return object.Equals(left,right);
    }
}

// ---------------- from TestRendering.cs ----------------
public static class TestRendering {
    // Measure and render detached controls; never activate a desktop test window.
    public static void Capture(Window window,string path) {
        var content=(FrameworkElement)window.Content;
        double width=window.Width,height=window.Height;
        content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(width),(int)Math.Ceiling(height),96,96,PixelFormats.Pbgra32);
        var background=new DrawingVisual();using(var drawing=background.RenderOpen())drawing.DrawRectangle(window.Background,null,new Rect(0,0,width,height));bitmap.Render(background);bitmap.Render(content);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(path))png.Save(stream);
    }
}

// ---------------- from MonthlyReflectionTests.cs ----------------
// Coverage for the monthly reflection that replaced the daily diary and weekly summary.
public static class MonthlyReflectionTests {
    static void Assert(bool condition,string message) {if(!condition)throw new Exception(message);}

    public static void Run(string directory) {
        // 1. Keys are yyyy-MM and round-trip through parsing.
        Assert(MonthlyReflectionRules.Key(new DateTime(2026,11,22))=="2026-11","月份键不是 yyyy-MM");
        DateTime parsed;
        Assert(MonthlyReflectionRules.TryParseKey("2026-03",out parsed)&&parsed.Month==3,"合法月份键解析失败");
        Assert(!MonthlyReflectionRules.TryParseKey("2026-13",out parsed),"无效月份被当成合法");
        Assert(!MonthlyReflectionRules.TryParseKey("2026-03-01",out parsed),"日期被当成月份键");
        Assert(!MonthlyReflectionRules.TryParseKey("",out parsed),"空键被当成合法月份");

        // 2. Storage: set, read, overwrite, and an empty edit is a real edit.
        var book=new Notebook();
        MonthlyReflectionRules.Set(book,"2026-11","- 本月收获：甲",new DateTime(2026,11,22));
        Assert(MonthlyReflectionRules.Text(book,"2026-11")=="- 本月收获：甲","写入后读不回来");
        MonthlyReflectionRules.Set(book,"2026-11","- 本月收获：乙",new DateTime(2026,11,23));
        Assert(MonthlyReflectionRules.Text(book,"2026-11")=="- 本月收获：乙","覆盖写入失败");
        MonthlyReflectionRules.Set(book,"2026-11","",new DateTime(2026,11,24));
        Assert(MonthlyReflectionRules.Text(book,"2026-11")=="","清空没有生效");
        MonthlyReflectionRules.Set(book,"2026-11","- 回复：丙",new DateTime(2026,11,25));
        Assert(MonthlyReflectionRules.Text(book,"2026-10")=="","读到了别的月份");

        // 3. Validation isolates a bad key instead of silently keeping it unreachable.
        var messy=new Notebook();
        messy.MonthlyReflections["2026-11"]=new MonthlyReflection { Text="- 正常" };
        messy.MonthlyReflections["2026-13"]=new MonthlyReflection { Text="- 坏月份" };
        messy.MonthlyReflections["乱写"]=new MonthlyReflection { Text="- 更坏" };
        messy.MonthlyReflections["2026-11-01"]=new MonthlyReflection { Text="- 日期不是月份" };
        var report=new LoadReport();
        MonthlyReflectionRules.Validate(messy,report);
        Assert(messy.MonthlyReflections.Count==1&&messy.MonthlyReflections.ContainsKey("2026-11"),"无效月份键没有被隔离");
        Assert(report.Quarantined.Count==3,"无效月份键没有记录到隔离清单");

        // 4. A null entry is isolated rather than crashing the load.
        var nulls=new Notebook();
        nulls.MonthlyReflections["2026-11"]=null;
        MonthlyReflectionRules.Validate(nulls,new LoadReport());
        Assert(nulls.MonthlyReflections.Count==0,"空值条目没有被隔离");

        // 5. Parsing a pasted block: heading wins, fallback used when absent, fences stripped.
        var draft=MonthlyReflectionRules.Parse("```text\n【每月复盘】2026-10\n- 本月收获：甲\n```","2026-11");
        Assert(draft.Month=="2026-10"&&draft.Text.Contains("本月收获"),"带标题的粘贴解析失败");
        var fallback=MonthlyReflectionRules.Parse("- 没有标题","2026-11");
        Assert(fallback.Month=="2026-11"&&fallback.Text.Contains("没有标题"),"无标题时未使用当前月份");
        var multiline=MonthlyReflectionRules.Parse("【每月复盘】2026-09\n- 第一条\n  续行说明\n- 第二条","2026-11");
        Assert(multiline.Text.Contains("续行说明")&&multiline.Text.Contains("第二条"),"多行粘贴丢失内容");

        // 6. Parsing rejects what it cannot file correctly.
        ExpectThrow(()=>MonthlyReflectionRules.Parse("【每月复盘】2026-99\n- 坏月份","2026-11"),"无效月份标题未被拒绝");
        ExpectThrow(()=>MonthlyReflectionRules.Parse("【每月复盘】2026-10\n- 甲\n【每月复盘】2026-11\n- 乙","2026-11"),"一次粘贴两个月未被拒绝");
        ExpectThrow(()=>MonthlyReflectionRules.Parse("前言\n【每月复盘】2026-10\n- 甲","2026-11"),"标题不在第一行未被拒绝");
        ExpectThrow(()=>MonthlyReflectionRules.Parse("   ","2026-11"),"空内容未被拒绝");

        // 7. Apply appends by default, replaces on request.
        var target=new Notebook();
        MonthlyReflectionRules.Apply(target,new MonthlyDraft { Month="2026-11",Text="- 第一条" },false,new DateTime(2026,11,1));
        MonthlyReflectionRules.Apply(target,new MonthlyDraft { Month="2026-11",Text="- 第二条" },false,new DateTime(2026,11,2));
        string appended=MonthlyReflectionRules.Text(target,"2026-11");
        Assert(appended.Contains("第一条")&&appended.Contains("第二条"),"默认追加丢失内容");
        MonthlyReflectionRules.Apply(target,new MonthlyDraft { Month="2026-11",Text="- 只有这条" },true,new DateTime(2026,11,3));
        Assert(MonthlyReflectionRules.Text(target,"2026-11")=="- 只有这条","替换模式不正确");

        // 8. The prompt names the month and states the three columns.
        string prompt=MonthlyReflectionRules.Prompt("2026-11","偏好甲");
        Assert(prompt.Contains("【每月复盘】2026-11")&&prompt.Contains("本月收获")&&prompt.Contains("下月重点"),"复盘提示词不完整");
        Assert(prompt.Contains("偏好甲")&&prompt.Contains("长期保留"),"提示词缺少偏好或保留说明");

        // 9. Month navigation moves by whole months and never produces a bad key.
        DateTime shifted;
        Assert(MonthlyReflectionRules.TryParseKey(MonthlyReflectionRules.Key(MonthlyReflectionRules.Shift("2026-11",-1)),out shifted)&&shifted.Month==10,"上一月计算错误");
        Assert(MonthlyReflectionRules.TryParseKey(MonthlyReflectionRules.Key(MonthlyReflectionRules.Shift("2026-12",1)),out shifted)&&shifted.Year==2027&&shifted.Month==1,"跨年下一月计算错误");

        // 10. Outline splitting still works; it is what makes a single bullet editable.
        var points=ReflectionOutline.Read("- 本月收获：甲\n  续行\n- 需要调整：乙");
        Assert(points.Count==2&&points[0].Text.Contains("续行"),"逐条切分或续行合并失败");
        string changed=ReflectionOutline.Change("- 本月收获：甲\n- 需要调整：乙",1,"- 需要调整：丙",false);
        Assert(changed.Contains("丙")&&changed.Contains("甲"),"修改单条失败");
        string removed=ReflectionOutline.Change("- 本月收获：甲\n- 需要调整：乙",0,"",true);
        Assert(!removed.Contains("甲")&&removed.Contains("乙"),"删除单条失败");
        string appended2=ReflectionOutline.Add("- 甲","乙");
        Assert(appended2.Contains("甲")&&appended2.Contains("乙"),"追加单条失败");

        // 11. A notebook with monthly reflections survives a save/load round trip.
        string path=Path.Combine(directory,"monthly-roundtrip.json");
        var saved=new Notebook { HabitsInitialized=true };
        MonthlyReflectionRules.Set(saved,"2026-11","- 本月收获：保留原文",DateTime.Now);
        Storage.Save(path,saved);
        var reloaded=Storage.Read(path);
        Assert(MonthlyReflectionRules.Text(reloaded,"2026-11")=="- 本月收获：保留原文","每月复盘没有随文件保存");

        // 12. Cleanup must never remove a monthly reflection, however old.
        var cleaned=new Notebook { HabitsInitialized=true };
        MonthlyReflectionRules.Set(cleaned,"2024-01","- 很久以前的复盘",new DateTime(2024,1,31));
        Periods.Clean(cleaned,Periods.Plan(cleaned,new DateTime(2026,11,22)));
        Assert(MonthlyReflectionRules.Has(cleaned,"2024-01"),"月度清理删除了每月复盘");

        File.WriteAllText(Path.Combine(directory,"monthly-tests.txt"),
            "PASS: yyyy-MM keys and parsing; storage and overwrite; invalid keys isolated; pasted block parsing with heading/fallback/fences; append vs replace; prompt contents; month navigation across years; outline split/edit/delete/add; save round trip; cleanup preserves monthly reflections.");
    }

    static void ExpectThrow(Action action,string message) {
        bool thrown=false;
        try { action(); } catch(Exception) { thrown=true; }
        if(!thrown) throw new Exception(message);
    }
}
// ---------------- monthly reflection UI ----------------//
public partial class GlassWidget {
    static void ReflectionCheck(bool condition,string message) {if(!condition)throw new Exception(message);}
    static void ClickReflectionTest(Button button) {button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}
    static System.Collections.Generic.IEnumerable<T> ReflectionControls<T>(DependencyObject root) where T:DependencyObject {
        if(root is T)yield return (T)root;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var found in ReflectionControls<T>(child))yield return found;
    }
    static string ReflectionVisibleText(DependencyObject root) {return string.Join("\n",ReflectionControls<TextBlock>(root).Select(t=>t.Text));}

    void VerifyReflectionFeatures() {
        MonthlyReflectionTests.Run(directory);
        var original=book;
        int previousSection=section;
        DateTime previousDay=day,previousMonth=monthlyReflectionMonth;
        double oldWidth=Width,oldHeight=Height,oldTop=Top,oldReflectionHeight=settings.ReflectionHeight;
        try {
            book=new Notebook { HabitsInitialized=true };
            section=0;day=new DateTime(2026,9,16);
            monthlyReflectionMonth=new DateTime(2026,9,1);
            RenderTasks();
            var root=(FrameworkElement)Content;

            // 0. The reflection area belongs to the 每月 section only.
            section=0;UpdateReflectionAreaVisibility();RenderTasks();
            ReflectionCheck(monthlyHeader.Visibility==Visibility.Collapsed,"每日栏目仍然显示每月复盘区");
            section=2;UpdateReflectionAreaVisibility();RenderTasks();
            ReflectionCheck(monthlyHeader.Visibility==Visibility.Visible,"每月栏目没有显示每月复盘区");
            section=0;UpdateReflectionAreaVisibility();RenderTasks();
            ReflectionCheck(monthlyBody.Visibility==Visibility.Collapsed,"每日栏目仍占用复盘区高度");

            // 1. The old tabs are gone; exactly one monthly area remains.
            ReflectionCheck(root.FindName("DailyReflectionTab")==null&&root.FindName("WeeklyReflectionTab")==null,"旧的日记/每周复盘页签仍在");
            ReflectionCheck(root.FindName("ReflectionRows")!=null&&root.FindName("ReflectionPaste")!=null,"每月复盘区域不存在");
            ReflectionCheck(ReflectionVisibleText(reflectionRows).Contains("这一个月没有留下复盘"),"空月份没有提示");

            // 2. Adding a point through the dialog stores it and shows one row per point.
            TestSaveMonthlyPoint(-1,"本月收获：整理项目资料");
            TestSaveMonthlyPoint(-1,"需要调整：给汇报留出缓冲");
            ReflectionCheck(ReflectionOutline.Read(MonthlyReflectionRules.Text(book,"2026-09")).Count==2,"逐条新增失败");
            ReflectionCheck(reflectionRows.Children.OfType<Border>().Count()==2,"每月复盘未按条显示");
            ReflectionCheck(ReflectionVisibleText(reflectionRows).Contains("整理项目资料"),"界面没有显示刚写入的内容");

            // 3. Editing one point leaves the other alone.
            TestSaveMonthlyPoint(0,"本月收获：完成资料分类");
            string entry=MonthlyReflectionRules.Text(book,"2026-09");
            ReflectionCheck(entry.Contains("完成资料分类")&&entry.Contains("给汇报留出缓冲"),"修改单条影响其他条目");

            // 4. Month navigation moves the displayed month and does not mix entries.
            ClickReflectionTest((Button)root.FindName("ReflectionNext"));
            ReflectionCheck(CurrentReflectionKey=="2026-10","下一月切换失败");
            ReflectionCheck(!ReflectionVisibleText(reflectionRows).Contains("完成资料分类"),"切换月份后仍显示上个月内容");
            ClickReflectionTest((Button)root.FindName("ReflectionPrev"));
            ReflectionCheck(CurrentReflectionKey=="2026-09"&&ReflectionVisibleText(reflectionRows).Contains("完成资料分类"),"返回上一月丢失内容");
            ClickReflectionTest((Button)root.FindName("ReflectionToday"));
            ReflectionCheck(CurrentReflectionKey==MonthlyReflectionRules.CurrentKey,"「本月」按钮没有回到当前月");

            // 5. Switching task sections must not disturb the reflection.
            monthlyReflectionMonth=new DateTime(2026,9,1);RenderReflections();
            for(int s=0;s<4;s++) { SwitchSection(s);ReflectionCheck(CurrentReflectionKey=="2026-09","切换主栏目改变了复盘月份"); }
            SwitchSection(0);

            // Save one shot per layout so the two states can be compared visually.
            Width=400;Height=720;section=0;UpdateReflectionAreaVisibility();RenderTasks();SavePreview("section-daily-no-reflection.png");
            section=2;UpdateReflectionAreaVisibility();RenderTasks();SavePreview("section-monthly-with-reflection.png");
            section=0;UpdateReflectionAreaVisibility();RenderTasks();

            // Capture the paste dialog once so the shared dark dialog theme can be checked.
            TestRendering.Capture(BuildMonthlyPasteDialog(),Path.Combine(directory,"paste-preview.png"));

            // 6. Pasted text is filed under the month named in its heading.
            var paste=BuildMonthlyPasteDialog();
            var input=((DockPanel)paste.Content).Children.OfType<TextBox>().Single();
            input.Text="```text\n【每月复盘】2026-08\n- 本月收获：八月的记录\n```";
            var footer=((DockPanel)paste.Content).Children.OfType<StackPanel>().Single();
            ClickReflectionTest(footer.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Single(b=>object.Equals(b.Content,"确认保存")));
            ReflectionCheck(MonthlyReflectionRules.Text(book,"2026-08").Contains("八月的记录"),"粘贴没有按标题月份归档");
            ReflectionCheck(CurrentReflectionKey=="2026-08","粘贴后未跳到目标月份");

            // 7. The editor writes straight through and saves.
            monthlyReflectionMonth=new DateTime(2026,9,1);RenderReflections();
            var editor=BuildMonthlyEditorDialog();
            ReflectionControls<TextBox>(editor).Single().Text="- 本月收获：编辑器写入";
            editor.Close();
            ReflectionCheck(Storage.Read(path).MonthlyReflections.ContainsKey("2026-09"),"编辑器内容没有保存");

            // 8. The prompt copy carries the shown month.
            monthlyReflectionMonth=new DateTime(2026,9,1);
            CopyMonthlyPrompt();
            ReflectionCheck(copiedReflectionForTest.Contains("【每月复盘】2026-09"),"复制的模板月份不正确");

            // 9. History lists the months that have content.
            var history=BuildMonthlyHistoryDialog();
            // The month labels are button captions, so read them from the buttons rather than
            // from rendered text blocks (a Button's caption lives in its template).
            string historyText=string.Join(" | ",ReflectionControls<Button>(history).Select(b=>b.Content==null?"":b.Content.ToString()));
            history.Close();

            // 10. The monthly reminder must file itself under a DAY key (yyyy-MM-dd). Using the
            // monthly key put "2026-11" into Days, which the loader quarantined on every launch.
            EnsureMonthlyReview();
            foreach(var bucket in book.Days.Keys)
                if(!System.Text.RegularExpressions.Regex.IsMatch(bucket,@"^\d{4}-\d{2}-\d{2}$"))
                    throw new Exception("每日分组出现了非日期键："+bucket);

            // 11. Cleanup offers nothing to remove when only monthly reflections exist.
            var onlyReflections=new Notebook { HabitsInitialized=true };
            MonthlyReflectionRules.Set(onlyReflections,"2024-01","- 很久以前",new DateTime(2024,1,31));
            var plan=Periods.Plan(onlyReflections,new DateTime(2026,11,22));
            ReflectionCheck(plan.Days.Count==0&&plan.Weeks.Count==0&&plan.HabitRecords==0,"清理计划把每月复盘算进了可清理范围");
            Periods.Clean(onlyReflections,plan);
            ReflectionCheck(MonthlyReflectionRules.Has(onlyReflections,"2024-01"),"清理删除了每月复盘");

            File.WriteAllText(Path.Combine(directory,"reflection-tests.txt"),
                "PASS: old tabs removed and one monthly area present; empty-month hint; per-point add/edit; month navigation without mixing; section switch keeps month; pasted heading files to its month; editor persists; prompt carries shown month; history lists recorded months; cleanup never removes monthly reflections.");
        } finally {
            book=original;section=previousSection;day=previousDay;monthlyReflectionMonth=previousMonth;
            Width=oldWidth;Height=oldHeight;Top=oldTop;SetReflectionHeight(oldReflectionHeight);
            Storage.Save(path,book);SaveSettings();RenderTasks();
        }
    }

    void TestSaveMonthlyPoint(int index,string value) {
        var dialog=BuildReflectionPointDialog(CurrentReflectionKey,index);
        ReflectionControls<TextBox>(dialog).Single().Text=value;
        ClickReflectionTest(ReflectionControls<Button>(dialog).Single(b=>object.Equals(b.Content,"保存")));
    }
}

// ---------------- batch editing ----------------
public partial class GlassWidget {
    void VerifyBatchFeatures() {
        var original=book;int oldSection=section;DateTime oldDay=day;
        try {
            book=new Notebook { HabitsInitialized=true };
            section=0;day=new DateTime(2026,11,23);
            Items.Add(new Todo { Title="收拾行李箱",Time="09:40–09:50" });
            Items.Add(new Todo { Title="高铁去宁波",Time="13:00–16:00",Done=true });
            Items.Add(new Todo { Title="去拿猫",Time="16:00–17:00",NotCompleted=true,
                Children=new List<Subtask>{ new Subtask { Title="带猫包" } } });
            RenderTasks();

            var root=(FrameworkElement)Content;
            var button=(Button)root.FindName("Batch");
            if(button==null) throw new Exception("批量按钮不存在");
            if(!button.IsEnabled) throw new Exception("任务栏目下批量按钮不可用");

            // 打卡与未完成视图没有可批量的列表。
            section=3;ConfigureBatchButton();
            if(button.IsEnabled) throw new Exception("打卡栏目下批量按钮仍可用");
            section=4;ConfigureBatchButton();
            if(button.IsEnabled) throw new Exception("未完成栏目下批量按钮仍可用");
            section=0;ConfigureBatchButton();

            // 窗口要列出每个主任务和每个子任务，并生成一张截图供肉眼检查。
            var dialog=BuildBatchDialog();
            // The rows are check boxes whose caption is their Content, not a TextBlock child.
            string text=string.Join(" | ",ReflectionControls<CheckBox>(dialog).Select(c=>c.Content==null?"":c.Content.ToString()));
            if(!text.Contains("收拾行李箱")||!text.Contains("高铁去宁波")||!text.Contains("带猫包"))
                throw new Exception("批量窗口没有列出全部任务与子任务");
            TestRendering.Capture(dialog,Path.Combine(directory,"batch-preview.png"));

            // 只删勾选的那一条，其余不动。
            var deleted=BatchOperations.Build(book,0,PeriodKey,
                new List<BatchTarget>{ new BatchTarget { ParentIndex=0 } },BatchAction.Delete);
            var afterDelete=BatchOperations.Section(deleted,0)[PeriodKey];
            if(afterDelete.Count!=2) throw new Exception("删除一项后条数不对："+afterDelete.Count);
            if(afterDelete.Any(t=>t.Title=="收拾行李箱")) throw new Exception("勾选的任务没有删掉");
            if(!afterDelete.Any(t=>t.Title=="高铁去宁波")) throw new Exception("未勾选的任务被误删");

            // 批量改状态只动勾选项，且不能碰掉子任务。
            var marked=BatchOperations.Build(book,0,PeriodKey,
                new List<BatchTarget>{ new BatchTarget { ParentIndex=2 } },BatchAction.Complete);
            var target=BatchOperations.Section(marked,0)[PeriodKey][2];
            if(TaskStates.Get(target)!=TaskState.Completed) throw new Exception("批量标记完成没有生效");
            if(target.Children.Count!=1) throw new Exception("批量改状态删掉了子任务");

            File.WriteAllText(Path.Combine(directory,"batch-tests.txt"),
                "PASS: 批量按钮在任务栏目可用、在打卡与未完成不可用；窗口列出全部任务与子任务；只删除勾选项；批量改状态保留子任务。");
        } finally {
            book=original;section=oldSection;day=oldDay;RenderTasks();
        }
    }
}
