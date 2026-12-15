// ===================================================================
//  Habits.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - Habits.cs
//    - HabitWidget.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
// ===================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;


// ---------------- from Habits.cs ----------------
public partial class GlassWidget {
    void ConfigureHabitToolbar() {
        var root=(FrameworkElement)Content;bool habits=section==3,unfinished=section==4,special=habits||unfinished;
        ((Button)root.FindName("Add")).Content=habits?"＋ 打卡项":unfinished?"＋ 新任务":"＋ 任务";
        ((Button)root.FindName("Import")).Content=habits?"打卡记录":unfinished?"粘贴导入":"粘贴导入";
        ((Button)root.FindName("CopyPrompt")).Content=habits?"管理项目":unfinished?"复制模板":"复制模板";
        progress.Visibility=unfinished?Visibility.Collapsed:Visibility.Visible;
        countLabel.Margin=new Thickness(0,3,0,0);

        ((Button)root.FindName("HabitTab")).Background=Brush(habits?"#5098C7B5":"#16FFFFFF");
        ((Button)root.FindName("UnfinishedTab")).Background=Brush(unfinished?"#5098C7B5":"#16FFFFFF");
        ConfigureBatchButton();
    }
    Habit FindHabit(string id){return book.Habits.First(h=>h.Id==id);}
    bool ChangeHabits(Action<Notebook> change,bool render) {
        if(!SaveBook())return false;
        try {
            var updated=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));change(updated);HabitRules.Validate(updated);Storage.Save(path,updated);book=updated;dirty=false;
            if(render)RenderTasks();saveLabel.Text="打卡已保存 · "+DateTime.Now.ToString("HH:mm");return true;
        }catch(Exception ex){MessageBox.Show(this,"打卡未保存：\n"+ex.Message,"请重试");return false;}
    }
    void UpdateHabitCount() {
        var list=book.Habits.Where(h=>HabitRules.Visible(h,day)).ToList();int done=list.Count(h=>HabitRules.Done(h,day));
        countLabel.Text=list.Count==0?"添加一个每天想坚持的小习惯":done+" / "+list.Count+" 已打卡"+(day.Date>DateTime.Today?" · 未来日期仅查看":"");progress.Value=list.Count==0?0:done*100.0/list.Count;
    }
    void RenderHabits() {
        dateLabel.Text=day.ToString("MM 月 dd 日 · dddd");todayButton.Content="今天";
        dayTab.Background=weekTab.Background=monthTab.Background=Brush("#16FFFFFF");taskList.Children.Clear();
        taskList.Children.Add(new TextBlock {Text="每天一次 · 点击打卡，再点可撤销",Foreground=Brush("#B8DCCF"),FontSize=11,Margin=new Thickness(5,3,0,10)});
        var list=book.Habits.Where(h=>HabitRules.Visible(h,day)).ToList();
        if(list.Count==0)taskList.Children.Add(new TextBlock {Text="这一天没有打卡项目。\n可添加新项目，或在“管理项目”中启用。",TextWrapping=TextWrapping.Wrap,Foreground=Brush("#AAC3D3"),Margin=new Thickness(4,18,4,12),LineHeight=23});
        foreach(var habit in list) {
            string id=habit.Id;DateTime targetDay=day;
            var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition());body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(84)});
            var words=new StackPanel {Margin=new Thickness(0,0,8,0)};body.Children.Add(words);
            words.Children.Add(new TextBlock {Text=habit.Title,TextWrapping=TextWrapping.Wrap,FontSize=15,Foreground=Brush("#F3F8FB")});
            if(!string.IsNullOrWhiteSpace(habit.Note))words.Children.Add(new TextBlock {Text=habit.Note,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush("#ADC5D1"),Margin=new Thickness(0,5,0,0)});
            var stats=new TextBlock {FontSize=11,Foreground=Brush("#B8DCCF"),Margin=new Thickness(0,7,0,0)};words.Children.Add(stats);
            var button=new Button {MinHeight=34,Padding=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(button,1);body.Children.Add(button);
            Action paint=()=>{var current=FindHabit(id);bool done=HabitRules.Done(current,targetDay);button.Content=done?"✓ 已打卡":"打卡";button.Background=Brush(done?"#5098C7B5":"#16FFFFFF");button.IsEnabled=targetDay.Date<=DateTime.Today&&(!current.Paused||done);button.ToolTip=done?"点击撤销这一天的打卡":"完成后点击打卡";stats.Text="本月已打卡 "+current.CheckedDates.Count(d=>d.StartsWith(targetDay.ToString("yyyy-MM")+"-",StringComparison.Ordinal))+" 天"+(current.Paused?" · 已停用":"");};
            button.Click+=(s,e)=>{bool next=!HabitRules.Done(FindHabit(id),targetDay);if(ChangeHabits(b=>HabitRules.SetDone(b.Habits.First(h=>h.Id==id),targetDay,next,DateTime.Today),false)){paint();UpdateHabitCount();}};paint();
            taskList.Children.Add(new Border {Child=body,CornerRadius=new CornerRadius(12),Background=Brush("#10FFFFFF"),BorderBrush=Brush("#20FFFFFF"),BorderThickness=new Thickness(1),Padding=new Thickness(13),Margin=new Thickness(0,0,0,9)});
        }
        UpdateHabitCount();
    }
    void EditHabit(string id) {
        Habit item=id==null?null:FindHabit(id);var dialog=Dialog(item==null?"添加每日打卡":"修改打卡项目",430,405);
        var root=new StackPanel {Margin=new Thickness(20)};dialog.Content=root;
        root.Children.Add(new TextBlock {Text="每天重复的事项"});var title=new TextBox {Text=item==null?"":item.Title,Padding=new Thickness(8),Margin=new Thickness(0,7,0,12)};root.Children.Add(title);
        root.Children.Add(new TextBlock {Text="备注（可选）"});var note=new TextBox {Text=item==null?"":item.Note,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=75,Padding=new Thickness(8),Margin=new Thickness(0,7,0,12),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(note);
        root.Children.Add(new TextBlock {Text="开始日期"});var start=new DatePicker {SelectedDate=item==null?DateTime.Today:DateTime.ParseExact(item.StartDate,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),Margin=new Thickness(0,7,0,15)};root.Children.Add(start);
        var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};root.Children.Add(row);var cancel=PlainButton("取消");cancel.IsCancel=true;row.Children.Add(cancel);var save=PlainButton("保存");row.Children.Add(save);
        save.Click+=(s,e)=>{if(string.IsNullOrWhiteSpace(title.Text)){title.Focus();return;}if(!start.SelectedDate.HasValue)return;
            if(item!=null&&item.CheckedDates.Any(d=>string.CompareOrdinal(d,HabitRules.Key(start.SelectedDate.Value))<0)){MessageBox.Show(dialog,"开始日期不能晚于已有的打卡记录。");return;}
            if(ChangeHabits(b=>{if(id==null)b.Habits.Add(HabitRules.Create(title.Text,note.Text,start.SelectedDate.Value));else{var h=b.Habits.First(x=>x.Id==id);h.Title=title.Text.Trim();h.Note=note.Text;h.StartDate=HabitRules.Key(start.SelectedDate.Value);}},true))dialog.Close();};
        dialog.ShowDialog();
    }
    void ManageHabits() {
        var dialog=Dialog("管理每日打卡项目",510,480);dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=430;dialog.MinHeight=300;
        var dock=new DockPanel {Margin=new Thickness(18)};dialog.Content=dock;
        var hint=new TextBlock {Text="停用后不再出现在日常打卡中，历史记录仍保留。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(hint,Dock.Top);dock.Children.Add(hint);
        var rows=new StackPanel();dock.Children.Add(new ScrollViewer {Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Action refresh=null;refresh=()=>{rows.Children.Clear();if(book.Habits.Count==0)rows.Children.Add(new TextBlock {Text="暂无项目，请回到打卡栏目点击“＋ 打卡项”。",TextWrapping=TextWrapping.Wrap});foreach(var habit in book.Habits){string id=habit.Id;var box=new StackPanel {Margin=new Thickness(0,0,0,15)};rows.Children.Add(box);box.Children.Add(new TextBlock {Text=habit.Title+(habit.Paused?"（已停用）":""),TextWrapping=TextWrapping.Wrap,FontSize=14});var buttons=new WrapPanel {Margin=new Thickness(0,7,0,0)};box.Children.Add(buttons);
            var edit=PlainButton("编辑");buttons.Children.Add(edit);edit.Click+=(s,e)=>{dialog.Close();EditHabit(id);};
            var pause=PlainButton(habit.Paused?"启用":"停用");buttons.Children.Add(pause);pause.Click+=(s,e)=>{if(ChangeHabits(b=>{var h=b.Habits.First(x=>x.Id==id);h.Paused=!h.Paused;},true))refresh();};
            var delete=PlainButton("删除");buttons.Children.Add(delete);delete.Click+=(s,e)=>{var h=FindHabit(id);if(MessageBox.Show(dialog,"删除“"+h.Title+"”及其 "+h.CheckedDates.Count+" 条打卡记录？\n只想暂时关闭时，可以选择停用。","删除打卡项目",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes&&ChangeHabits(b=>b.Habits.RemoveAll(x=>x.Id==id),true))refresh();};
        }};refresh();dialog.ShowDialog();
    }
    void ShowHabitHistory() {
        var dialog=Dialog("打卡记录",490,480);dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=400;dialog.MinHeight=300;
        var dock=new DockPanel {Margin=new Thickness(18)};dialog.Content=dock;var top=new DockPanel {Margin=new Thickness(0,0,0,16)};DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
        var next=PlainButton("下月");DockPanel.SetDock(next,Dock.Right);top.Children.Add(next);var prev=PlainButton("上月");DockPanel.SetDock(prev,Dock.Left);top.Children.Add(prev);var label=new TextBlock {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};top.Children.Add(label);
        var rows=new StackPanel();dock.Children.Add(new ScrollViewer {Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});DateTime month=new DateTime(day.Year,day.Month,1);
        Action render=()=>{label.Text=month.ToString("yyyy 年 MM 月");rows.Children.Clear();rows.Children.Add(new TextBlock {Text="可回到打卡栏目切换日期补打卡或撤销。\n这里只显示尚未清理的记录。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,15),Foreground=Brush("#637383")});foreach(var habit in book.Habits){var dates=habit.CheckedDates.Where(d=>d.StartsWith(month.ToString("yyyy-MM")+"-",StringComparison.Ordinal)).ToList();rows.Children.Add(new TextBlock {Text=habit.Title+(habit.Paused?"（已停用）":"")+" · "+dates.Count+" 天",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});rows.Children.Add(new TextBlock {Text=dates.Count==0?"暂无打卡记录":string.Join("、",dates.Select(d=>int.Parse(d.Substring(8)).ToString()+"日")),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,18),LineHeight=22});}};
        prev.Click+=(s,e)=>{month=month.AddMonths(-1);render();};next.Click+=(s,e)=>{month=month.AddMonths(1);render();};render();dialog.ShowDialog();
    }
}
