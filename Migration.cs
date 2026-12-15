using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

// ===================================================================
//  Migration.cs
//  The migration package UI, split out of the old Reflections.cs when daily
//  and weekly reflections were removed. Data format handling itself lives in
//  Data.cs (class MigrationPackage); this file is only the window.
// ===================================================================

public partial class GlassWidget {
    void ShowMigration() {
        BuildMigrationDialog().ShowDialog();
    }
    Window BuildMigrationDialog() {
        var dialog=Dialog("数据迁移与规划偏好",590,600);dialog.ResizeMode=ResizeMode.CanResize;dialog.MinWidth=440;dialog.MinHeight=450;
        var dock=new DockPanel {Margin=new Thickness(20)};dialog.Content=dock;
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        header.Children.Add(new TextBlock {Text="换账号后仍可使用这份本地数据",FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        header.Children.Add(new TextBlock {Text="迁移包包含任务、备注、打卡、复盘及完整模板。\n下方填写你的目标、固定安排、时间偏好和优先级，会自动加入复制模板与交接说明。",TextWrapping=TextWrapping.Wrap,LineHeight=23,Margin=new Thickness(0,0,0,15)});
        var footer=new StackPanel {Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var feedback=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};footer.Children.Add(feedback);var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(buttons);
        var profile=new TextBox {Text=book.PlanningProfile,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10)};dock.Children.Add(profile);
        Func<bool> save=()=>{if(!SaveBook())return false;try{var updated=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));updated.PlanningProfile=profile.Text;Storage.Save(path,updated);book=updated;dirty=false;RenderTasks();feedback.Text="规划偏好已保存；下次复制模板会自动带上。";return true;}catch(Exception ex){feedback.Text="保存失败："+ex.Message;return false;}};
        var saveButton=PlainButton("保存偏好");saveButton.Click+=(s,e)=>save();buttons.Children.Add(saveButton);
        var copy=PlainButton("复制交接说明");copy.Click+=(s,e)=>{if(save()){CopyText(MigrationPackage.Handoff(book,DateTime.Today),"已复制新账号交接说明");feedback.Text="交接说明已复制。";}};buttons.Children.Add(copy);
        var export=PlainButton("导出迁移包");export.Click+=(s,e)=>{if(save())ExportMigration(dialog);};buttons.Children.Add(export);return dialog;
    }
    void ExportMigration(Window owner) {
        if(!SaveBook())return;
        var file=new Microsoft.Win32.SaveFileDialog {Filter="完整迁移包 (*.zip)|*.zip",FileName="今日清单-迁移包-"+DateTime.Now.ToString("yyyyMMdd")+".zip",InitialDirectory=directory};
        if(file.ShowDialog(owner)!=true)return;
        try{MigrationPackage.Write(file.FileName,book,DateTime.Today);saveLabel.Text="完整迁移包已导出";MessageBox.Show(owner,"迁移包已保存。它包含完整数据和可直接用于新账号的说明、模板。","导出成功");}catch(Exception ex){MessageBox.Show(owner,ex.Message,"导出失败");}
    }
    bool RestoreNotebook(Notebook restored) {
        if(!SaveBook())return false;
        MonthlyReflectionRules.Validate(restored,null);
        Storage.Save(Path.Combine(directory,"before-restore.json"),book);
        Storage.Save(path,restored);book=restored;dirty=false;saveTimer.Stop();RenderTasks();saveLabel.Text="全部数据已恢复 · 恢复前备份已保留";return true;
    }
}
