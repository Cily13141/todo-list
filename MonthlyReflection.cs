using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

// ===================================================================
//  MonthlyReflection.cs — UI half
//
//  The monthly reflection replaced both the daily diary and the weekly summary. There is one entry
//  per month, keyed by yyyy-MM, and it is never removed by the monthly cleanup: the whole point of
//  the change was that reflections accumulate rather than rotate out.
//
//  The types and rules live in Types.cs (MonthlyReflection, MonthlyDraft, MonthlyReflectionRules)
//  so the standalone clear tool can compile them without the window. This file is only the UI:
//  the bottom panel, the paste dialog, the point editor and the history window.
// ===================================================================
public partial class GlassWidget {
    // The month currently shown in the bottom panel.
    DateTime monthlyReflectionMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
    string CurrentReflectionKey { get { return MonthlyReflectionRules.Key(monthlyReflectionMonth); } }

    void GoToReflectionMonth(int months) {
        monthlyReflectionMonth=monthlyReflectionMonth.AddMonths(months);
        RenderReflections();
    }

    void GoToReflectionMonthToday() {
        monthlyReflectionMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
        RenderReflections();
    }

    // ---- paste ----
    void PasteMonthlyReflection() {
        if(!SaveBook()) return;
        BuildMonthlyPasteDialog().ShowDialog();
    }

    Window BuildMonthlyPasteDialog() {
        string importKey=CurrentReflectionKey;
        var dialog=Dialog("粘贴每月复盘",560,620);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=420;dialog.MinHeight=440;
        var dock=new DockPanel { Margin=new Thickness(20) };dialog.Content=dock;
        var header=new TextBlock {
            Text="可直接粘贴普通文字或代码块。第一行写 "+MonthlyReflectionRules.Heading+"YYYY-MM 可指定月份；\n不写标题则存到当前显示的月份（"+importKey+"）。",
            TextWrapping=TextWrapping.Wrap,LineHeight=22,Margin=new Thickness(0,0,0,12) };
        DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        var footer=new StackPanel { Margin=new Thickness(0,12,0,0) };DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var info=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10) };footer.Children.Add(info);
        var replace=new CheckBox { Content="替换该月已复盘内容（默认追加）",Margin=new Thickness(0,0,0,12) };footer.Children.Add(replace);
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };footer.Children.Add(buttons);
        var paste=PlainButton("读取剪贴板");buttons.Children.Add(paste);
        var cancel=PlainButton("取消");cancel.IsCancel=true;buttons.Children.Add(cancel);
        var save=PlainButton("确认保存");buttons.Children.Add(save);
        var input=new TextBox { AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10) };
        dock.Children.Add(input);

        MonthlyDraft draft=null;
        Action preview=()=>{
            try {
                draft=MonthlyReflectionRules.Parse(input.Text,importKey);
                string target=MonthlyReflectionRules.MonthName(draft.Month);
                bool exists=MonthlyReflectionRules.Has(book,draft.Month);
                info.Text=target+(exists?" · 已有记录，默认追加":" · 暂无记录");
                info.Foreground=Brush("#8FD3B8");save.IsEnabled=true;
            } catch(Exception ex) { draft=null;info.Text=ex.Message;info.Foreground=Brush("#E9B37A");save.IsEnabled=false; }
        };
        input.TextChanged+=(s,e)=>preview();
        Action read=()=>{try{if(Clipboard.ContainsText())input.Text=Clipboard.GetText();else info.Text="剪贴板里没有文字，可以直接在上方输入。";}catch(Exception ex){info.Text="未能读取剪贴板："+ex.Message;}};
        paste.Click+=(s,e)=>read();
        save.Click+=(s,e)=>{
            preview();if(draft==null) return;
            bool clobber=replace.IsChecked==true&&MonthlyReflectionRules.Has(book,draft.Month);
            if(clobber&&MessageBox.Show(dialog,"替换 "+MonthlyReflectionRules.MonthName(draft.Month)+" 的复盘内容？","确认替换",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            try {
                var updated=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));
                MonthlyReflectionRules.Apply(updated,draft,replace.IsChecked==true,DateTime.Now);
                Storage.Save(path,updated);book=updated;dirty=false;
                DateTime parsed;
                if(MonthlyReflectionRules.TryParseKey(draft.Month,out parsed)) monthlyReflectionMonth=new DateTime(parsed.Year,parsed.Month,1);
                RenderTasks();saveLabel.Text="每月复盘已保存";dialog.Close();
            } catch(Exception ex) { info.Text="保存失败，输入内容仍保留："+ex.Message; }
        };
        preview();
        // Only auto-read the clipboard in the real program; a self-test must not depend on it.
        if(!testing) read();
        return dialog;
    }

    void CopyMonthlyPrompt() {
        CopyToClipboard(MonthlyReflectionRules.Prompt(CurrentReflectionKey,book.PlanningProfile),"已复制每月复盘模板");
    }

    void CopyToClipboard(string text,string success) {
        try { if(testing) copiedReflectionForTest=text;else SetClipboard(text);saveLabel.Text=success; }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"复制失败"); }
    }

    // ---- editing one entry ----
    Window BuildMonthlyEditorDialog() {
        var dialog=Dialog("编辑每月复盘 · "+MonthlyReflectionRules.MonthName(CurrentReflectionKey),570,560);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=380;dialog.MinHeight=340;
        var dock=new DockPanel { Margin=new Thickness(20) };dialog.Content=dock;
        var hint=new TextBlock {
            Text="直接编辑，自动保存。建议三栏：本月收获、需要调整、下月重点。\n每月复盘长期保留，不参与月度清理。",
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12) };
        DockPanel.SetDock(hint,Dock.Top);dock.Children.Add(hint);
        var close=PlainButton("完成");close.HorizontalAlignment=HorizontalAlignment.Right;
        close.Margin=new Thickness(0,12,0,0);DockPanel.SetDock(close,Dock.Bottom);dock.Children.Add(close);
        close.Click+=(s,e)=>dialog.Close();
        var editor=new TextBox {
            Text=MonthlyReflectionRules.Text(book,CurrentReflectionKey),AcceptsReturn=true,
            TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Padding=new Thickness(10) };
        dock.Children.Add(editor);
        editor.TextChanged+=(s,e)=>{MonthlyReflectionRules.Set(book,CurrentReflectionKey,editor.Text,DateTime.Now);MarkDirty();};
        dialog.Closing+=(s,e)=>{if(!SaveBook())e.Cancel=true;};
        return dialog;
    }

    // ---- history ----
    // Split into build and show so a self-test can inspect the window without blocking on a dialog.
    void ShowMonthlyHistory() { BuildMonthlyHistoryDialog().ShowDialog(); }

    Window BuildMonthlyHistoryDialog() {
        var dialog=Dialog("历年每月复盘 · 永久保留",520,540);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=380;dialog.MinHeight=330;
        var rows=new StackPanel { Margin=new Thickness(18) };
        dialog.Content=new ScrollViewer { Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        foreach(string key in MonthlyReflectionRules.Keys(book)) {
            string text=MonthlyReflectionRules.Text(book,key);
            if(string.IsNullOrWhiteSpace(text)) continue;
            string captured=key;
            var button=PlainButton(MonthlyReflectionRules.MonthName(captured)+"   查看 / 编辑");
            button.Margin=new Thickness(0,4,0,5);button.HorizontalAlignment=HorizontalAlignment.Left;
            button.Click+=(s,e)=>{
                dialog.Close();
                DateTime parsed;
                if(MonthlyReflectionRules.TryParseKey(captured,out parsed)) monthlyReflectionMonth=new DateTime(parsed.Year,parsed.Month,1);
                RenderReflections();
            };
            rows.Children.Add(button);
            string flat=text.Replace("\n"," ");
            rows.Children.Add(new TextBlock {
                Text=flat.Length>100?flat.Substring(0,100)+"…":flat,TextWrapping=TextWrapping.Wrap,
                Foreground=Brush("#93A9B8"),Margin=new Thickness(0,0,0,13) });
        }
        if(rows.Children.Count==0) rows.Children.Add(new TextBlock { Text="还没有每月复盘记录，写下第一条吧。" });
        return dialog;
    }

    // ---- the bottom panel's "···" menu ----
    void ShowMonthlyOptions(Button target) {
        var menu=new ContextMenu();
        menu.Items.Add(Menu("编辑这个月的复盘",()=>BuildMonthlyEditorDialog().ShowDialog()));
        menu.Items.Add(Menu("复制每月复盘模板",()=>CopyMonthlyPrompt()));
        menu.Items.Add(Menu("历史记录",()=>ShowMonthlyHistory()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menu("清空这个月的复盘",()=>ClearMonthlyReflection()));
        menu.PlacementTarget=target;menu.IsOpen=true;
    }

    void ClearMonthlyReflection() {
        if(!MonthlyReflectionRules.Has(book,CurrentReflectionKey)) { saveLabel.Text="这个月还没有复盘";return; }
        if(MessageBox.Show(this,"清空 "+MonthlyReflectionRules.MonthName(CurrentReflectionKey)+" 的复盘内容？\n这一操作不能撤销。","确认清空",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        if(!SaveBook()) return;
        try {
            var updated=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));
            MonthlyReflectionRules.Set(updated,CurrentReflectionKey,"",DateTime.Now);
            Storage.Save(path,updated);book=updated;dirty=false;RenderTasks();saveLabel.Text="已清空这个月的复盘";
        } catch(Exception ex) { MessageBox.Show(this,"清空失败："+ex.Message,"清空失败"); }
    }

    // ---- monthly reminder ----
    // Replaces the old Sunday reminder. One task per month, added on the first day the program is
    // opened in the last week of that month, and only once per month.
    void EnsureMonthlyReview() {
        DateTime today=DateTime.Today;
        DateTime lastDay=new DateTime(today.Year,today.Month,1).AddMonths(1).AddDays(-1);
        if(today<lastDay.AddDays(-3)) return;
        string monthKey=MonthlyReflectionRules.Key(today);   // yyyy-MM，用于复盘键与去重标记
        if(MonthlyReflectionRules.Has(book,monthKey)) return;
        string tag="reflection-month:"+monthKey;
        foreach(var pair in book.Days) foreach(var task in pair.Value) if(task.SystemTag==tag) return;
        // The reminder task has to land in a DAY bucket, whose key format is yyyy-MM-dd. Using the
        // monthly key here put "2026-11" under Days, which the loader correctly refuses as a daily
        // key - so every launch quarantined it and wrote another recovery record.
        string dayKey=Periods.Key(0,today);
        List<Todo> tasks;
        if(!book.Days.TryGetValue(dayKey,out tasks)) { tasks=new List<Todo>();book.Days[dayKey]=tasks; }
        tasks.Add(new Todo {
            Title="完成本月复盘",
            Time="",
            SystemTag=tag,
            Note="在小窗底部选择「每月复盘」，写三栏：本月收获、需要调整、下月重点。回顾范围 "+MonthlyReflectionRules.MonthName(monthKey)+"；建议 200 字以内。每月复盘长期保留，不参与清理。" });
        MarkDirty();
    }
}

public partial class GlassWidget {
    // ---- bottom panel wiring ----
    StackPanel reflectionRows;
    Button reflectionDateButton,reflectionAction;

    void InitializeReflectionFooter(FrameworkElement root) {
        reflectionRows=(StackPanel)root.FindName("ReflectionRows");
        reflectionDateButton=(Button)root.FindName("ReflectionDate");
        reflectionAction=(Button)root.FindName("ReflectionAction");
        ((Button)root.FindName("ReflectionPrev")).Click+=(s,e)=>GoToReflectionMonth(-1);
        ((Button)root.FindName("ReflectionNext")).Click+=(s,e)=>GoToReflectionMonth(1);
        ((Button)root.FindName("ReflectionToday")).Click+=(s,e)=>GoToReflectionMonthToday();
        ((Button)root.FindName("ReflectionPaste")).Click+=(s,e)=>PasteMonthlyReflection();
        ((Button)root.FindName("ReflectionMore")).Click+=(s,e)=>ShowMonthlyOptions((Button)s);
        reflectionAction.Click+=(s,e)=>BuildReflectionPointDialog(CurrentReflectionKey,-1).ShowDialog();
        reflectionDateButton.Click+=(s,e)=>BuildMonthlyEditorDialog().ShowDialog();
        RenderReflections();
    }

    // Renders the shown month. Rows are one bullet per line so a single point can be edited
    // without touching the rest, which is what the old per-day editor did.
    void RenderReflections() {
        if(reflectionRows==null) return;
        reflectionDateButton.Content=MonthlyReflectionRules.MonthName(CurrentReflectionKey);
        string text=MonthlyReflectionRules.Text(book,CurrentReflectionKey);
        bool isCurrent=CurrentReflectionKey==MonthlyReflectionRules.CurrentKey;
        reflectionAction.Content=isCurrent?"＋ 记录一条":"＋ 补记";
        reflectionDateButton.ToolTip=MonthlyReflectionRules.Heading+CurrentReflectionKey+"\n"+
            "每月复盘长期保留，不参与月度清理。点「···」可编辑全文、复制模板、查看历史或清空本月。";

        reflectionRows.Children.Clear();
        var points=ReflectionOutline.Read(text);
        if(points.Count==0) {
            reflectionRows.Children.Add(new TextBlock {
                Text=isCurrent?"这个月还没有复盘。点「＋ 记录一条」，或直接点「···」→「编辑这个月的复盘」。":"这一个月没有留下复盘。",
                TextWrapping=TextWrapping.Wrap,Foreground=Brush("#7C93A3"),Margin=new Thickness(2,6,2,6) });
            return;
        }
        for(int i=0;i<points.Count;i++) {
            int index=i;var point=points[i];
            var border=new Border {
                Background=Brush(point.Heading?"#12FFFFFF":"#0AFFFFFF"),
                CornerRadius=new CornerRadius(5),
                Padding=new Thickness(7,5,7,5),
                Margin=new Thickness(0,0,0,5) };
            var row=new DockPanel();
            var menu=new Button { Content="···",Width=22,FontSize=13,Padding=new Thickness(0),Margin=new Thickness(4,0,0,0) };
            DockPanel.SetDock(menu,Dock.Right);
            menu.Click+=(s,e)=>{
                var m=new ContextMenu();
                m.Items.Add(Menu("编辑这一条",()=>BuildReflectionPointDialog(CurrentReflectionKey,index).ShowDialog()));
                m.Items.Add(Menu("删除这一条",()=>DeleteReflectionPoint(index)));
                m.PlacementTarget=menu;m.IsOpen=true;
            };
            row.Children.Add(menu);
            row.Children.Add(new TextBlock {
                Text=point.Display,TextWrapping=TextWrapping.Wrap,LineHeight=20,
                FontSize=point.Heading?12:12.5,
                FontWeight=point.Heading?FontWeights.SemiBold:FontWeights.Normal });
            border.Child=row;
            reflectionRows.Children.Add(border);
        }
    }

    void DeleteReflectionPoint(int index) {
        try {
            string text=MonthlyReflectionRules.Text(book,CurrentReflectionKey);
            string updated=ReflectionOutline.Change(text,index,"",true);
            MonthlyReflectionRules.Set(book,CurrentReflectionKey,updated,DateTime.Now);
            MarkDirty();SaveBook();RenderReflections();saveLabel.Text="已删除这一条";
        } catch(Exception ex) { MessageBox.Show(this,ex.Message,"删除失败"); }
    }

    // Adds or edits one bullet. `index` below zero appends a new bullet.
    Window BuildReflectionPointDialog(string key,int index) {
        bool adding=index<0;
        var dialog=Dialog(adding?"为 "+MonthlyReflectionRules.MonthName(key)+" 记录一条":"修改这一条",500,340);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=360;dialog.MinHeight=250;
        var dock=new DockPanel { Margin=new Thickness(18) };dialog.Content=dock;
        var hint=new TextBlock {
            Text=MonthlyReflectionRules.Heading+key+"\n一条只写一件事，也可以换行补充细节。",
            TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,0,0,10) };
        DockPanel.SetDock(hint,Dock.Top);dock.Children.Add(hint);
        var footer=new StackPanel { Margin=new Thickness(0,10,0,0) };DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var feedback=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8) };footer.Children.Add(feedback);
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };footer.Children.Add(buttons);
        var cancel=PlainButton("取消");cancel.IsCancel=true;buttons.Children.Add(cancel);
        var save=PlainButton("保存");buttons.Children.Add(save);
        var input=new TextBox { AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8) };
        dock.Children.Add(input);
        if(!adding) {
            var points=ReflectionOutline.Read(MonthlyReflectionRules.Text(book,key));
            if(index<points.Count) input.Text=points[index].Text;
        }
        save.Click+=(s,e)=>{
            try {
                string text=MonthlyReflectionRules.Text(book,key);
                string updated=adding?ReflectionOutline.Add(text,input.Text):ReflectionOutline.Change(text,index,input.Text,false);
                MonthlyReflectionRules.Set(book,key,updated,DateTime.Now);
                MarkDirty();SaveBook();RenderReflections();saveLabel.Text=adding?"已记录一条":"已修改";
                dialog.Close();
            } catch(Exception ex) { feedback.Text=ex.Message; }
        };
        return dialog;
    }
}
