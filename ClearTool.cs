using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Standalone "清空" tool. It shares this project's data format with 今日清单 (compiled from the
// same source files, see clear.ps1) so both programs always agree on what a notebook looks like.
//
// Deliberately small: pick a date, tick which periods to wipe, confirm. Unlike the retired
// 批量管理 window there is no task-by-task selection, because the everyday need is "start over",
// not "curate a selection".
public class ClearWindow:Window {
    readonly string directory,path;
    Notebook book;
    DateTime day=DateTime.Today;
    readonly DatePicker picker=new DatePicker {SelectedDate=DateTime.Today};
    readonly CheckBox daily=new CheckBox {Content="这一天（每日）",IsChecked=true};
    readonly CheckBox weekly=new CheckBox {Content="这一周（每周）"};
    readonly CheckBox monthly=new CheckBox {Content="这个月（每月）"};
    readonly TextBlock summary=new TextBlock {TextWrapping=TextWrapping.Wrap,LineHeight=22};
    readonly TextBlock status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0),Foreground=Brush("#637383")};
    Button confirm;

    static Brush Brush(string value){var b=(Brush)new BrushConverter().ConvertFromString(value);b.Freeze();return b;}

    public ClearWindow(string dataDirectory) {
        directory=dataDirectory;path=Path.Combine(directory,"tasks.json");
        Title="清空清单 · 今日清单附带的独立工具";Width=520;Height=520;MinWidth=440;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=13;
        Background=Brush("#F3F6F8");Foreground=Brush("#253747");
        book=ReadBook();
        var root=new StackPanel {Margin=new Thickness(24)};
        Content=new ScrollViewer {Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};

        root.Children.Add(new TextBlock {Text="清空清单",FontSize=20,FontWeight=FontWeights.SemiBold});
        root.Children.Add(new TextBlock {Text="把指定周期的任务整组删除，用于重新做当天的清单。\n删除前会自动留一份备份，删掉的内容事后可以恢复。",TextWrapping=TextWrapping.Wrap,LineHeight=23,Margin=new Thickness(0,8,0,18),Foreground=Brush("#4A5C69")});

        root.Children.Add(new TextBlock {Text="选择日期（周与月会自动对齐到所在周 / 所在月）",Margin=new Thickness(0,0,0,6)});
        picker.Margin=new Thickness(0,0,0,14);picker.SelectedDateChanged+=(s,e)=>{if(picker.SelectedDate.HasValue){day=picker.SelectedDate.Value.Date;Refresh();}};
        root.Children.Add(picker);

        root.Children.Add(new TextBlock {Text="要清空的范围",Margin=new Thickness(0,0,0,6)});
        foreach(var box in new[]{daily,weekly,monthly}){box.Margin=new Thickness(0,0,0,8);box.Checked+=(s,e)=>Refresh();box.Unchecked+=(s,e)=>Refresh();root.Children.Add(box);}

        var preview=new Border {Background=Brushes.White,CornerRadius=new CornerRadius(8),Padding=new Thickness(14),Margin=new Thickness(0,10,0,16)};
        preview.Child=summary;root.Children.Add(preview);
        summary.LineHeight=23;

        var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button {Content="关闭",Padding=new Thickness(16,8,16,8),Margin=new Thickness(8,0,0,0),IsCancel=true};
        cancel.Click+=(s,e)=>Close();
        confirm=new Button {Content="确认清空",Padding=new Thickness(16,8,16,8),Background=Brush("#F3D9D9"),Foreground=Brush("#8E2020")};
        confirm.Click+=(s,e)=>DoClear();
        buttons.Children.Add(confirm);buttons.Children.Add(cancel);root.Children.Add(buttons);
        root.Children.Add(status);

        Refresh();
    }

    Notebook ReadBook() {
        if(!File.Exists(path))return new Notebook();
        return Storage.Read(path);
    }
    List<int> Selected() {
        var list=new List<int>();
        if(daily.IsChecked==true)list.Add(0);
        if(weekly.IsChecked==true)list.Add(1);
        if(monthly.IsChecked==true)list.Add(2);
        return list;
    }
    void Refresh() {
        var sections=Selected();
        if(sections.Count==0){summary.Text="请至少选择一项范围。";confirm.IsEnabled=false;return;}
        confirm.IsEnabled=true;
        var text=new System.Text.StringBuilder();
        text.AppendLine("将删除：");
        foreach(int section in sections) {
            string key=Periods.Key(section,day);
            List<Todo> bucket;
            int count=book.Section(section).TryGetValue(key,out bucket)?bucket.Count:0;
            int children=book.Section(section).TryGetValue(key,out bucket)?bucket.Sum(t=>t.Children.Count):0;
            text.AppendLine("· "+Periods.SectionName(section)+" "+key+"："+(count==0?"没有任务":count+" 个主任务、" +children+" 个子任务"));
        }
        int total=BatchOperations.Pending(book,sections,day);
        text.AppendLine();
        text.Append(total==0?"当前选择的范围里没有可删除的任务。":"合计 "+total+" 个主任务，备注与子任务会一并删除。");
        summary.Text=text.ToString();
        confirm.IsEnabled=total>0;
    }
    void DoClear() {
        var sections=Selected();
        if(sections.Count==0)return;
        int total=BatchOperations.Pending(book,sections,day);
        if(total==0){status.Text="没有可删除的任务。";return;}
        string what=string.Join("、",sections.Select(s=>Periods.SectionName(s)+" "+Periods.Key(s,day)));
        if(MessageBox.Show(this,"确认删除 "+what+" 的 "+total+" 个主任务？\n其子任务与备注会一并删除，删除前会自动备份。","确认清空",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try {
            // The snapshot must be written from the untouched notebook, before anything is
            // removed, and it must be on disk before the data file is replaced.
            string backup=Path.Combine(directory,"clear-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json");
            Storage.Save(backup,book);
            var updated=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));
            Validation.Normalize(updated);
            int removed=BatchOperations.Clear(updated,sections,day);
            Storage.Save(path,updated);
            book=updated;
            status.Text="已清空 "+removed+" 个主任务。\n清空前备份："+Path.GetFileName(backup)+"\n若窗口里还显示旧内容，重启今日清单即可同步。";
            Refresh();
        }catch(Exception ex){status.Text="清空失败，数据未改变："+ex.Message;}
    }
}

public class ClearProgram {
    [STAThread] public static int Main(string[] args) {
        string data=args.Length>0?args[0]:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data");
        try {
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application();
            var window=new ClearWindow(data);
            app.Run(window);
            return 0;
        }catch(Exception ex){MessageBox.Show("清空工具无法启动：\n"+ex.Message,"今日清单 · 清空");return 1;}
    }
}
