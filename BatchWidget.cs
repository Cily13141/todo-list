using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// ===================================================================
//  BatchWidget.cs
//
//  Selective bulk editing: tick the tasks you want, then delete them or set their state in one go.
//  This is deliberately different from 清空清单 (the standalone tool), which wipes an entire period.
//  Here nothing is removed unless it was ticked, which is what makes it safe to use on the working
//  list rather than on a whole day.
//
//  The edit itself is computed by BatchOperations in Storage.cs - that code already had a
//  non-interactive core and its own tests; this file is only the window around it.
// ===================================================================

public partial class GlassWidget {
    // Only the three task sections have a list to batch-edit. 打卡 and 未完成 do not.
    bool BatchAvailable { get { return section < 3; } }

    void ConfigureBatchButton() {
        var button=(Button)((FrameworkElement)Content).FindName("Batch");
        if(button==null) return;
        button.IsEnabled=BatchAvailable;
        button.Opacity=BatchAvailable?1.0:0.4;
        button.ToolTip=BatchAvailable?"批量删除、批量改状态":"打卡和未完成视图不支持批量处理";
    }

    void ShowBatchDialog() {
        if(!BatchAvailable) return;
        if(!SaveBook()) return;
        BuildBatchDialog().ShowDialog();
    }

    Window BuildBatchDialog() {
        string key=PeriodKey;
        var items=Items;
        var sectionName=Periods.SectionName(section);
        var dialog=Dialog("批量处理 · "+sectionName+" "+key,520,600);
        dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=420;dialog.MinHeight=380;
        var dock=new DockPanel { Margin=new Thickness(18) };dialog.Content=dock;

        // ---- header ----
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        header.Children.Add(new TextBlock {
            Text="勾选要处理的任务，再选择动作。只影响勾选的内容。",
            TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,0,0,8) });
        var selectRow=new WrapPanel { Margin=new Thickness(0,0,0,10) };
        header.Children.Add(selectRow);

        // ---- footer: actions ----
        var footer=new StackPanel { Margin=new Thickness(0,12,0,0) };DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var feedback=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10) };footer.Children.Add(feedback);
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };footer.Children.Add(buttons);

        // ---- rows of checkboxes ----
        var rows=new StackPanel();
        var boxes=new List<Tuple<BatchTarget,CheckBox>>();
        dock.Children.Add(new ScrollViewer {
            Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });

        Action rebuild=null;
        rebuild=()=>{
            rows.Children.Clear();boxes.Clear();
            if(items.Count==0) {
                rows.Children.Add(new TextBlock { Text="这一"+sectionName.Substring(0,1)+"还没有任务。",Foreground=Brush("#7F95A4"),Margin=new Thickness(2,8,2,8) });
                return;
            }
            for(int i=0;i<items.Count;i++) {
                int parentIndex=i;var task=items[i];
                var check=new CheckBox {
                    Content=(string.IsNullOrWhiteSpace(task.Time)?task.Title:task.Time+"  "+task.Title),
                    Margin=new Thickness(0,4,0,4),FontSize=12.5,
                    Foreground=Brush(TaskStates.Get(task)==TaskState.Completed?"#7F95A4":"#E4F1F6") };
                boxes.Add(Tuple.Create(new BatchTarget { ParentIndex=parentIndex },check));
                rows.Children.Add(check);
                foreach(var child in task.Children) {
                    int childIndex=task.Children.IndexOf(child);
                    var childBox=new CheckBox {
                        Content="    └ "+child.Title,Margin=new Thickness(14,2,0,2),FontSize=12,
                        Foreground=Brush("#AFC4D2") };
                    boxes.Add(Tuple.Create(new BatchTarget { ParentIndex=parentIndex, ChildIndex=childIndex },childBox));
                    rows.Children.Add(childBox);
                }
            }
        };
        rebuild();

        // ---- select all / none ----
        var all=new Button { Content="全选",Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,6,0) };
        all.Click+=(s,e)=>{foreach(var pair in boxes)pair.Item2.IsChecked=true;};
        var none=new Button { Content="全不选",Padding=new Thickness(10,4,10,4) };
        none.Click+=(s,e)=>{foreach(var pair in boxes)pair.Item2.IsChecked=false;};
        selectRow.Children.Add(all);selectRow.Children.Add(none);

        // ---- one action ----
        Action<BatchAction,string> run=(action,label)=>{
            var selected=boxes.Where(b=>b.Item2.IsChecked==true).Select(b=>b.Item1).ToList();
            if(selected.Count==0) { feedback.Text="请先勾选要"+label+"的任务。";return; }
            if(action==BatchAction.Delete && MessageBox.Show(dialog,
                "删除 "+selected.Count+" 项？\n被勾选的任务连同子任务一起删除，操作前会保留一份备份。",
                "确认删除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            try {
                var updated=BatchOperations.Build(book,section,key,selected,action);
                // Snapshot before writing, matching the old batch window's behaviour: the undo file
                // is what "恢复备份" picks up if the wrong rows were ticked.
                Storage.Save(Path.Combine(directory,"before-batch.json"),book);
                Storage.Save(path,updated);
                book=updated;dirty=false;saveTimer.Stop();
                RenderTasks();
                saveLabel.Text="批量"+label+" · "+selected.Count+" 项";
                dialog.Close();
            } catch(Exception ex) {
                feedback.Text="未能完成："+ex.Message;
            }
        };

        var deleteButton=PlainButton("删除");
        deleteButton.Click+=(s,e)=>run(BatchAction.Delete,"删除");
        var completeButton=PlainButton("标记完成");
        completeButton.Click+=(s,e)=>run(BatchAction.Complete,"标记完成");
        var incompleteButton=PlainButton("标记未完成");
        incompleteButton.Click+=(s,e)=>run(BatchAction.MarkIncomplete,"标记未完成");
        var reopenButton=PlainButton("改回待办");
        reopenButton.Click+=(s,e)=>run(BatchAction.Reopen,"改回待办");
        var cancel=PlainButton("取消");cancel.IsCancel=true;cancel.Click+=(s,e)=>dialog.Close();

        buttons.Children.Add(deleteButton);buttons.Children.Add(completeButton);
        buttons.Children.Add(incompleteButton);buttons.Children.Add(reopenButton);
        buttons.Children.Add(cancel);
        return dialog;
    }
}
