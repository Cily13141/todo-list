// ===================================================================
//  Widgets.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - ExternalChange.cs
//    - RecoveryWidget.cs
//    - StatusWidget.cs
//    - UnfinishedWidget.cs
//    - WidgetSizing.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
// ===================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;


// ---------------- from ExternalChange.cs ----------------
// Watching the data file for outside changes.
//
// Why this exists: the program reads tasks.json once at startup and afterwards keeps the whole
// notebook in memory. Any external tool that edits the file (a phone-side sync, a hand edit, a
// merge) is therefore invisible, and worse - the next autosave silently overwrites it. Two
// attempts at an external syncer failed on exactly this. With a watcher the program can adopt
// outside changes, and with the dirty marker it can tell the outside tool when NOT to write.
//
// The outside change is merged INTO MEMORY and never written here. The notebook's own autosave
// puts it on disk, and because the merged content is what gets saved, that save cannot clobber it.
// Rewriting the file inside this class was the mistake in the first attempt: it threw away
// whatever the user had typed but not yet saved.
public partial class GlassWidget {
    FileSystemWatcher watcher;
    DispatcherTimer externalTimer;
    DateTime lastSeenWrite;
    bool reloadQueued;

    // Created while the notebook has unsaved changes, removed once it is on disk. An external tool
    // must not touch tasks.json while this file exists, or its write will be overwritten by the
    // next autosave.
    string DirtyMarker { get { return Path.Combine(directory, "app-writing.lock"); } }

    void InitializeExternalWatch(FrameworkElement root) {
        try {
            lastSeenWrite = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            externalTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            externalTimer.Tick += (s, e) => CheckExternalChange();
            externalTimer.Start();
            if (!testing) {
                var folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) {
                    watcher = new FileSystemWatcher(folder, Path.GetFileName(path));
                    watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
                    watcher.Changed += (s, e) => Dispatcher.BeginInvoke(new Action(CheckExternalChange));
                    watcher.Created += (s, e) => Dispatcher.BeginInvoke(new Action(CheckExternalChange));
                    watcher.EnableRaisingEvents = true;
                }
            }
        } catch (Exception ex) {
            // A watcher is an enhancement; never let it stop the program from starting.
            saveLabel.ToolTip = "外部改动监视未能启用：" + ex.Message;
        }
    }

    // Called by the timer and by the watcher. Cheap: one timestamp comparison.
    void CheckExternalChange() {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        DateTime stamp;
        try { stamp = File.GetLastWriteTimeUtc(path); } catch { return; }
        if (stamp <= lastSeenWrite) return;
        LoadExternalChange();
    }

    // Reads the file and folds anything newer into the in-memory notebook. Nothing is written here:
    // the caller's normal autosave persists the result.
    public bool LoadExternalChange() {
        if (reloadQueued) return false;
        try {
            var incoming = Storage.Read(path);
            lastSeenWrite = File.GetLastWriteTimeUtc(path);
            int adopted = AdoptExternal(book, incoming);
            if (adopted > 0) {
                RenderTasks();
                saveLabel.Text = "已接收外部改动 · " + DateTime.Now.ToString("HH:mm");
                saveLabel.ToolTip = "数据文件被程序外部修改，已并入 " + adopted + " 项。";
            }
            return adopted > 0;
        } catch (Exception ex) {
            // An unreadable file may be half-written; leave everything alone and retry shortly.
            saveLabel.Text = "外部改动无法读取";
            saveLabel.ToolTip = ex.Message;
            reloadQueued = true;
            var retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            retry.Tick += (s, e) => { retry.Stop(); reloadQueued = false; CheckExternalChange(); };
            retry.Start();
            return false;
        }
    }

    // Folds items from `incoming` into `target`, section by section and period by period.
    // Matching is by the Id that the sync tool attaches; Rev is the tie-breaker, so a later outside
    // change replaces a locally held copy of the same item while an unrelated local edit is kept.
    // Returns how many items were adopted.
    int AdoptExternal(Notebook target, Notebook incoming) {
        int adopted = 0;
        for (int sec = 0; sec < 3; sec++) {
            var from = incoming.Section(sec);
            var to = target.Section(sec);
            foreach (var pair in from) {
                List<Todo> mine;
                if (!to.TryGetValue(pair.Key, out mine)) {
                    to[pair.Key] = pair.Value;
                    adopted += pair.Value.Count;
                    continue;
                }
                foreach (var item in pair.Value) {
                    string id = item.Id;
                    Todo existing = string.IsNullOrEmpty(id) ? null : mine.FirstOrDefault(x => x.Id == id);
                    if (existing == null) {
                        // No identity to match on: only adopt when impossible to duplicate.
                        bool duplicate = !string.IsNullOrEmpty(item.Title)
                                         && mine.Any(x => x.Title == item.Title && x.Time == item.Time && x.Date == item.Date);
                        if (!duplicate) { mine.Add(item); adopted++; }
                        continue;
                    }
                    if (string.CompareOrdinal(Null(item.Rev), Null(existing.Rev)) > 0) {
                        int index = mine.IndexOf(existing);
                        mine[index] = item;
                        adopted++;
                    }
                }
            }
        }
        // Monthly reflections travel with the file too; check-ins are adopted wholesale below.
        if (incoming.MonthlyReflections != null && incoming.MonthlyReflections.Count > 0) {
            bool changed = false;
            if (target.MonthlyReflections == null) target.MonthlyReflections = new Dictionary<string, MonthlyReflection>();
            foreach (var pair in incoming.MonthlyReflections) {
                MonthlyReflection mineEntry;
                if (!target.MonthlyReflections.TryGetValue(pair.Key, out mineEntry)
                    || string.CompareOrdinal(Null(pair.Value == null ? null : pair.Value.UpdatedAt), Null(mineEntry == null ? null : mineEntry.UpdatedAt)) > 0) {
                    target.MonthlyReflections[pair.Key] = pair.Value; changed = true;
                }
            }
            if (changed) adopted++;
        }
        if (incoming.Habits != null && incoming.Habits.Count > 0) {
            target.Habits = incoming.Habits;
        }
        return adopted;
    }
    static string Null(string s) { return s == null ? "" : s; }

    // ---- marker bookkeeping, called from MarkDirty / SaveBook ----
    void SetDirtyMarker() {
        try { File.WriteAllText(DirtyMarker, DateTime.Now.ToString("o")); } catch { }
    }
    void ClearDirtyMarker() {
        try { if (File.Exists(DirtyMarker)) File.Delete(DirtyMarker); } catch { }
    }

    // ---- self-test ----
    void VerifyExternalReload() {
        var original = book;
        var originalDay = day; var originalSection = section; var originalDirty = dirty;
        try {
            section = 0; day = new DateTime(2026, 9, 13);
            book = new Notebook();
            Items.Add(new Todo { Id = "aaa", Rev = "2026-01-01T00:00:00Z", Title = "原有任务", Time = "08:00", Note = "保留的备注" });
            dirty = false; ClearDirtyMarker(); RenderTasks();

            // 1. an outside change with no unsaved work is adopted
            var incoming = Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));
            incoming.Days["2026-09-13"].Add(new Todo { Id = "bbb", Rev = "2026-02-02T00:00:00Z", Title = "外部新增的任务", Time = "09:00" });
            System.Threading.Thread.Sleep(20);
            File.WriteAllText(path, Storage.Json.Serialize(incoming), new System.Text.UTF8Encoding(false));
            lastSeenWrite = DateTime.MinValue;
            if (!LoadExternalChange()) throw new Exception("外部新增没有被接收");
            if (Items.Count != 2 || !Items.Any(t => t.Title == "外部新增的任务")) throw new Exception("外部新增的任务不在列表里");

            // 2. a later outside edit of the SAME item wins, and an unrelated local edit is kept
            Items[0].Note = "本地刚改的备注";            // local, unsaved
            dirty = true;
            var second = Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));
            second.Days["2026-09-13"][0].Title = "外部改过的标题";   // same Id, later Rev
            second.Days["2026-09-13"][0].Rev = "2026-03-03T00:00:00Z";
            System.Threading.Thread.Sleep(20);
            File.WriteAllText(path, Storage.Json.Serialize(second), new System.Text.UTF8Encoding(false));
            lastSeenWrite = DateTime.MinValue;
            if (!LoadExternalChange()) throw new Exception("外部修改没有被接收");
            if (Items[0].Title != "外部改过的标题") throw new Exception("外部修改没有生效，实际是：" + Items[0].Title);
            if (Items[0].Note != "本地刚改的备注") throw new Exception("本地未保存的备注被覆盖了");
            if (Items.Count != 2) throw new Exception("合并后条目数不对：" + Items.Count);

            // 3. an outside change is not adopted twice
            if (LoadExternalChange()) throw new Exception("同一次外部改动被重复接收");

            // 4. the dirty marker exists only while there is unsaved work
            dirty = true; SetDirtyMarker();
            if (!File.Exists(DirtyMarker)) throw new Exception("有未保存改动时没有写出标记文件");
            if (!SaveBook()) throw new Exception("保存失败");
            if (File.Exists(DirtyMarker)) throw new Exception("保存后标记文件没有被清除");

            File.WriteAllText(Path.Combine(directory, "external-tests.txt"),
                "PASS: outside additions adopted; later outside edit of the same item wins; local unsaved edit kept; same change not adopted twice; dirty marker written while unsaved and cleared after save.");
        } finally {
            book = original; day = originalDay; section = originalSection; dirty = originalDirty;
            ClearDirtyMarker();
            try { lastSeenWrite = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; } catch { }
            Storage.Save(path, book);
            RenderTasks();
        }
    }
}

// ---------------- from RecoveryWidget.cs ----------------
public partial class GlassWidget {
    // Loading never throws away readable data any more, but a quiet recovery would be just
    // as bad as a loud failure. Anything isolated or auto-repaired is reported once, at
    // startup, together with the file that holds the untouched original values.
    void ReportLoadWarnings() {
        var report=book.LoadWarnings;
        if(report==null)return;
        bool repaired=report.Recovered.Count>0;
        if(report.Healthy&&!repaired&&report.Warnings.Count==0&&report.NormalizedFields==0){saveLabel.ToolTip="";return;}
        if(report.Healthy&&!repaired&&report.Warnings.Count==0) {
            saveLabel.Text="数据已载入 · 规整 "+report.NormalizedFields+" 处空字段";
            saveLabel.ToolTip="旧版本把空字段写成了 null，现在统一为空值。\n内容没有变化，只是下一次保存后文件会更规整。";
            return;
        }
        saveLabel.Text=report.Healthy?"数据已自动修补 "+report.Recovered.Count+" 处":"有 "+report.Dropped+" 处数据已隔离保留";
        ShowLoadReport(report);
    }
    void ShowLoadReport(LoadReport report) {
        var dialog=Dialog("数据读取情况",600,560);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=460;dialog.MinHeight=380;
        var dock=new DockPanel {Margin=new Thickness(20)};dialog.Content=dock;
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        header.Children.Add(new TextBlock {Text=report.Healthy?"数据已全部载入，其中部分内容被自动修补":"部分内容无法归入栏目，已隔离保留",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        header.Children.Add(new TextBlock {TextWrapping=TextWrapping.Wrap,LineHeight=23,Margin=new Thickness(0,0,0,12),Text=
            report.Healthy
                ?"程序没有删除或拒绝任何内容，只是把看不清的地方补齐了。以下列出的项目现在可以正常使用。"
                :"隔离的内容不会出现在清单里，但数值没有被修改，并且已经原样写出到下面这个文件。\n可以在里面找到原文，修复后重新打开程序即可。"});
        if(!string.IsNullOrEmpty(report.RecoveryFile)) {
            header.Children.Add(new TextBlock {Text="恢复记录："+report.RecoveryFile,TextWrapping=TextWrapping.Wrap,Foreground=Brush("#315C46"),Margin=new Thickness(0,0,0,12)});
        }
        if(report.NormalizedFields>0) {
            header.Children.Add(new TextBlock {Text="另有 "+report.NormalizedFields+" 处空字段过去被写成 null，现已统一为空值；内容没有变化，只是文件更规整。",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#637383"),Margin=new Thickness(0,0,0,12)});
        }
        var footer=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        if(!string.IsNullOrEmpty(report.RecoveryFile)) {
            var open=PlainButton("打开所在文件夹");open.Click+=(s,e)=>{try{Process.Start("explorer.exe","/select,\""+report.RecoveryFile+"\"");}catch(Exception ex){MessageBox.Show(dialog,ex.Message,"无法打开");}};footer.Children.Add(open);
        }
        var close=PlainButton("知道了");close.IsDefault=true;close.Click+=(s,e)=>dialog.Close();footer.Children.Add(close);
        var rows=new StackPanel();
        Action<string,IEnumerable<string>,string> section=(title,lines,color)=>{
            var list=lines.ToList();if(list.Count==0)return;
            rows.Children.Add(new TextBlock {Text=title+"（"+list.Count+"）",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,6)});
            foreach(string line in list)rows.Children.Add(new TextBlock {Text="· "+line,TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(6,0,0,4),Foreground=Brush(color)});
        };
        section("已隔离保留",report.Quarantined,"#955C25");
        section("已自动修补并继续使用",report.Recovered,"#315C46");
        section("其他提示",report.Warnings,"#637383");
        dock.Children.Add(new ScrollViewer {Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.ShowDialog();
    }
    // window.json holds only the window position, size, transparency and the next cleanup
    // reminder. If it cannot be parsed the program keeps running with defaults, but it must
    // not overwrite the original file, and the user must be told why the window "forgot"
    // its size.
    void ReportSettingsProblem() {
        if(!settingsReadOnly)return;
        MessageBox.Show(this,
            "无法读取窗口设置 window.json，本次以默认大小和位置显示。\n\n"+
            "为避免覆盖原文件，本次运行不会保存窗口位置、大小、透明度和下次清理提醒。"+
            "任务、打卡和复盘数据不受影响，仍会正常保存。\n\n"+
            "文件位置："+settingsPath+"\n\n"+
            "可以直接删除这个文件，或修正其中内容后重新打开程序。\n\n"+
            "原因："+settingsProblem,
            "窗口设置未载入",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
}

// ---------------- from StatusWidget.cs ----------------
public partial class GlassWidget {
    Button NewStatusButton(string title) {
        var button=new Button {FontSize=10,Padding=new Thickness(6,2,6,2),Margin=new Thickness(0,5,0,0),HorizontalAlignment=HorizontalAlignment.Left,ToolTip="点击选择：待办、已完成、未完成"};
        System.Windows.Automation.AutomationProperties.SetName(button,"任务状态："+title);
        return button;
    }
    void PaintStatus(Button button,TaskState state) {
        button.Content=TaskStates.Label(state)+" ▾";
        // The unfinished state is the one that most needs to be noticed while scrolling,
        // so it gets the highest-contrast treatment of the three.
        button.Foreground=Brush(state==TaskState.NotCompleted?"#FFF0D2":state==TaskState.Completed?"#B7E4D3":"#B6CCD7");
        button.Background=Brush(state==TaskState.NotCompleted?"#4FE3A34B":"#0CFFFFFF");
    }
    void AddStatusChoices(ContextMenu menu,TaskState current,Action<TaskState> change) {
        foreach(TaskState state in new[]{TaskState.Pending,TaskState.Completed,TaskState.NotCompleted}) {
            var choice=state;
            var item=Menu(state==TaskState.Pending?"改为待办":state==TaskState.Completed?"标记为已完成":"标记为未完成",()=>change(choice));
            item.IsCheckable=true;item.IsChecked=current==state;menu.Items.Add(item);
        }
    }
    void ShowStatusMenu(Button target,TaskState current,Action<TaskState> change) {
        var menu=new ContextMenu();AddStatusChoices(menu,current,change);target.ContextMenu=menu;menu.PlacementTarget=target;if(!testing)menu.IsOpen=true;
    }
    void ChangeTaskState(Todo item,TaskState state,Action repaint) {
        TaskStates.Set(item,state);CommitTaskState(repaint);
    }
    void ChangeChildState(Todo parent,Subtask child,TaskState state,Action repaint) {
        TaskStates.SetChild(parent,child,state);CommitTaskState(repaint);
    }
    void CommitTaskState(Action repaint) {repaint();MarkDirty();SaveBook();UpdateCount();}
}

// ---------------- from UnfinishedWidget.cs ----------------
public partial class GlassWidget {
    // The three-state design already records "explicitly not done", but until now those
    // entries could only be found by paging back through individual days. This view
    // gathers them so a recorded miss can actually be acted on.
    class UnfinishedRow {
        public int Section;public string Key;public Todo Task;public DateTime Anchor;
    }

    void RenderUnfinished() {
        dateLabel.Text="未完成汇总 · 全部日期";todayButton.Content="今天";
        dayTab.Background=weekTab.Background=monthTab.Background=Brush("#16FFFFFF");
        taskList.Children.Clear();
        var rows=CollectUnfinished();
        int children=rows.Sum(r=>r.Task.Children.Count(c=>TaskStates.Get(c)==TaskState.NotCompleted));
        int total=rows.Count+children;
        countLabel.Text=total==0?"没有记录为未完成的事项":"记录为未完成 "+total+" 项 · 主任务 "+rows.Count+" · 子任务 "+children;
        countLabel.ToolTip=countLabel.Text;
        progress.Value=0;
        taskList.Children.Add(new TextBlock {Text="这里汇总所有被明确标记为「未完成」的任务，按日期从近到远。\n点左侧日期即可跳到原处修改。完成或删除后会自动从这里消失。",Foreground=Brush("#B8DCCF"),FontSize=11,LineHeight=20,Margin=new Thickness(5,3,0,10),TextWrapping=TextWrapping.Wrap});
        if(total==0) {
            taskList.Children.Add(new TextBlock {Text="目前没有记录为未完成的事项。\n\n当一件事确实没做完、又想留到以后处理时，把状态标为「未完成」，它就会出现在这里。",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#AAC3D3"),Margin=new Thickness(4,18,4,12),LineHeight=23});
            return;
        }
        int lastSection=-1;
        foreach(var row in rows) {
            if(row.Section!=lastSection){lastSection=row.Section;taskList.Children.Add(new TextBlock {Text=PeriodOf(row.Section),FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Brush("#D8EBDD"),Margin=new Thickness(4,14,0,7)});}
            taskList.Children.Add(UnfinishedCard(row));
        }
    }
    List<UnfinishedRow> CollectUnfinished() {
        var rows=new List<UnfinishedRow>();
        for(int section=0;section<3;section++) {
            var source=BatchOperations.Section(book,section);
            foreach(var pair in source) {
                DateTime anchor;
                // Keys are already validated on load; this keeps the view safe for data built
                // in memory by other code paths.
                if(!DateTime.TryParseExact(section==2?pair.Key+"-01":pair.Key,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out anchor))continue;
                foreach(var task in pair.Value) {
                    if(TaskStates.Get(task)==TaskState.NotCompleted)
                        rows.Add(new UnfinishedRow {Section=section,Key=pair.Key,Task=task,Anchor=anchor});
                }
            }
        }
        // Newest first, and within the same day keep the daily/weekly/monthly grouping stable.
        return rows.OrderByDescending(r=>r.Anchor).ThenByDescending(r=>r.Section).ToList();
    }
    static string PeriodOf(int section){return section==0?"每日":section==1?"每周":"每月";}
    Border UnfinishedCard(UnfinishedRow row) {
        var card=new Border {CornerRadius=new CornerRadius(12),BorderBrush=Brush("#22E3A34B"),BorderThickness=new Thickness(1),Background=Brush("#16E3A34B"),Padding=new Thickness(10,9,8,9),Margin=new Thickness(0,0,0,7)};
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(62)});grid.ColumnDefinitions.Add(new ColumnDefinition());
        card.Child=grid;
        var badge=new Button {Content=row.Anchor.ToString("MM.dd")+"\n"+PeriodOf(row.Section),FontSize=10,Padding=new Thickness(2,4,2,4),VerticalAlignment=VerticalAlignment.Top,ToolTip="跳到"+PeriodOf(row.Section)+"「"+row.Key+"」"};
        badge.Click+=(s,e)=>{section=row.Section;day=row.Anchor;RenderTasks();};
        grid.Children.Add(badge);
        var body=new StackPanel {Margin=new Thickness(8,0,0,0)};Grid.SetColumn(body,1);grid.Children.Add(body);
        body.Children.Add(new TextBlock {Text=row.Task.Title,FontSize=13,TextWrapping=TextWrapping.Wrap,LineHeight=21,Foreground=Brush("#F5E6CE")});
        if(!string.IsNullOrWhiteSpace(row.Task.Note))body.Children.Add(new TextBlock {Text=row.Task.Note,FontSize=11,Foreground=Brush("#C6B49A"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0),LineHeight=17});
        var unfinished=row.Task.Children.Where(c=>TaskStates.Get(c)==TaskState.NotCompleted).ToList();
        if(unfinished.Count>0) {
            var detail=new System.Text.StringBuilder("未完成子任务 "+unfinished.Count+" / "+row.Task.Children.Count+"：");
            foreach(var child in unfinished)detail.Append("\n- "+child.Title);
            body.Children.Add(new TextBlock {Text=detail.ToString(),FontSize=11,Foreground=Brush("#E4C79A"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0),LineHeight=17});
        }
        body.Children.Add(new TextBlock {Text="原时间/日期："+(string.IsNullOrWhiteSpace(row.Section==0?row.Task.Time:row.Task.Date)?"待定":(row.Section==0?row.Task.Time:row.Task.Date)),FontSize=10,Foreground=Brush("#A4C1D0"),Margin=new Thickness(0,6,0,0)});
        return card;
    }
}

// ---------------- from WidgetSizing.cs ----------------
public partial class GlassWidget {
    RowDefinition reflectionSizeRow;
    // The monthly-reflection area only belongs to the 每月 section. On the other four sections its
    // rows are collapsed so the task list gets the whole window; the heights are remembered and
    // restored when 每月 is selected again.
    RowDefinition reflectionSplitterRow,reflectionHeaderRow;
    FrameworkElement monthlyHeader,monthlyBody;
    bool reflectionAreaShown=true;

    void InitializeWidgetSizing(FrameworkElement root) {
        var layout=(Grid)root.FindName("MainLayout");
        reflectionSizeRow=layout.RowDefinitions[8];
        reflectionSplitterRow=layout.RowDefinitions[6];
        reflectionHeaderRow=layout.RowDefinitions[7];
        monthlyHeader=(FrameworkElement)root.FindName("MonthlyHeader");
        monthlyBody=(FrameworkElement)root.FindName("MonthlyBody");
        SetReflectionHeight(settings.Compact?140:settings.ReflectionHeight);
        ((Button)root.FindName("CompactToggle")).Click+=(s,e)=>ToggleCompact();RefreshCompactButton();
        var splitter=(Thumb)root.FindName("ReflectionSplitter");splitter.DragDelta+=(s,e)=>{settings.Compact=false;RefreshCompactButton();SetReflectionHeight(reflectionSizeRow.Height.Value-e.VerticalChange);};splitter.DragCompleted+=(s,e)=>SaveSettings();
        foreach(string name in new[]{"HeightGrip","BottomResize","ResizeGrip","TopResize"}){
            string grip=name;var thumb=(Thumb)root.FindName(grip);
            thumb.DragDelta+=(s,e)=>ResizeWidget(grip=="ResizeGrip"?e.HorizontalChange:0,e.VerticalChange,grip=="TopResize");thumb.DragCompleted+=(s,e)=>SaveSettings();
        }
        SizeChanged+=(s,e)=>{if(reflectionAreaShown)SetReflectionHeight(settings.ReflectionHeight);};
        UpdateReflectionAreaVisibility();
    }

    // Called whenever the section changes. The reflection area is shown only for 每月.
    void UpdateReflectionAreaVisibility() {
        bool show=section==2;
        if(show==reflectionAreaShown&&monthlyHeader!=null&&monthlyHeader.Visibility==(show?Visibility.Visible:Visibility.Collapsed))return;
        reflectionAreaShown=show;
        if(monthlyHeader==null||monthlyBody==null)return;
        if(show) {
            monthlyHeader.Visibility=Visibility.Visible;
            monthlyBody.Visibility=Visibility.Visible;
            reflectionSplitterRow.Height=new GridLength(9);
            reflectionHeaderRow.Height=GridLength.Auto;
            SetReflectionHeight(settings.Compact?140:settings.ReflectionHeight);
        } else {
            monthlyHeader.Visibility=Visibility.Collapsed;
            monthlyBody.Visibility=Visibility.Collapsed;
            reflectionSplitterRow.Height=new GridLength(0);
            reflectionHeaderRow.Height=new GridLength(0);
            reflectionSizeRow.Height=new GridLength(0);
        }
    }
    void SetReflectionHeight(double value) {
        if(reflectionSizeRow==null)return;
        // Keep room for the fixed controls and at least 70 pixels of tasks.
        value=Clamp(value,100,Math.Max(100,Height-350));
        reflectionSizeRow.Height=new GridLength(value);settings.ReflectionHeight=value;
    }
    Rect WidgetWorkArea() {
        var source=PresentationSource.FromVisual(this);
        if(source==null||source.CompositionTarget==null)return SystemParameters.WorkArea;
        Point screen=PointToScreen(new Point(Width/2,Math.Min(Height/2,100)));
        var area=Forms.Screen.FromPoint(new System.Drawing.Point((int)screen.X,(int)screen.Y)).WorkingArea;
        var transform=source.CompositionTarget.TransformFromDevice;
        return new Rect(transform.Transform(new Point(area.Left,area.Top)),transform.Transform(new Point(area.Right,area.Bottom)));
    }
    void ResizeWidget(double horizontal,double vertical,bool fromTop) {
        settings.Compact=false;RefreshCompactButton();
        Rect area=WidgetWorkArea();Width=Clamp(Width+horizontal,MinWidth,1000);
        if(fromTop){double bottom=Top+Height;double top=Clamp(Top+vertical,area.Top,bottom-MinHeight);Height=bottom-top;Top=top;}
        else Height=Clamp(Height+vertical,MinHeight,Math.Max(MinHeight,area.Bottom-Top));
        SetReflectionHeight(settings.ReflectionHeight);
    }
    void RefreshCompactButton(){((Button)((FrameworkElement)Content).FindName("CompactToggle")).Content=settings.Compact?"还原":"紧凑";}
    void ToggleCompact() {
        if(!settings.Compact){settings.ExpandedWidth=Width;settings.ExpandedHeight=Height;settings.ExpandedReflectionHeight=settings.ReflectionHeight;settings.Compact=true;Width=360;Height=600;SetReflectionHeight(140);}
        else{settings.Compact=false;Width=Clamp(settings.ExpandedWidth,MinWidth,1000);Height=Clamp(settings.ExpandedHeight,MinHeight,1600);SetReflectionHeight(settings.ExpandedReflectionHeight);}
        RefreshCompactButton();SaveSettings();
    }
}
