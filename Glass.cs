using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

public class WidgetSettings {
    public double Left=-99999,Top=-99999,Width=380,Height=640,Glass=0.72,ReflectionHeight=180;
    public bool OnTop=true,Compact=false;
    public double ExpandedWidth=380,ExpandedHeight=640,ExpandedReflectionHeight=180;
    public string NextCleanupReview="";
}
public static class Startup {
    public static string Link {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"今日清单 · 玻璃桌面.lnk");}}
    public static bool Enabled {get{return File.Exists(Link);}}
    public static void Set(bool enabled) {
        if(!enabled){if(File.Exists(Link))File.Delete(Link);return;}
        Type type=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(type);
        object shortcut=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{Link});
        Type st=shortcut.GetType();
        st.InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,shortcut,new object[]{System.Reflection.Assembly.GetExecutingAssembly().Location});
        st.InvokeMember("WorkingDirectory",System.Reflection.BindingFlags.SetProperty,null,shortcut,new object[]{AppDomain.CurrentDomain.BaseDirectory});
        st.InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,shortcut,null);
        System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
    }
}
public class NativeOwner:Forms.IWin32Window {public IntPtr Handle{get;private set;}public NativeOwner(Window w){Handle=new WindowInteropHelper(w).Handle;}}
public partial class GlassWidget:Window {
    readonly string directory,path,settingsPath;
    Notebook book;WidgetSettings settings=new WidgetSettings();DateTime day=DateTime.Today,lastToday=DateTime.Today;
    Border shell;StackPanel taskList;TextBlock dateLabel,countLabel,saveLabel;ProgressBar progress;
    DispatcherTimer saveTimer=new DispatcherTimer(),rollTimer=new DispatcherTimer();Forms.NotifyIcon tray;
    bool dirty=false,ready=false,testing=false,allowExit=false;
    // When window.json cannot be parsed the defaults must not be written back over the
    // user's original file, so saving is disabled until the file is fixed by hand.
    bool settingsReadOnly=false;string settingsProblem="";
    int section=0;Button dayTab,weekTab,monthTab,cleanupNotice,todayButton;
    string PeriodName {get{return section==0?"当天":section==1?"本周":"本月";}}
    DateTime NextReview {get{DateTime value;return DateTime.TryParse(settings.NextCleanupReview,out value)?value.Date:DateTime.Today.AddDays(30);}}
    static readonly Dictionary<string,Brush> BrushesCache=new Dictionary<string,Brush>();
    public static Brush Brush(string value){Brush brush;if(!BrushesCache.TryGetValue(value,out brush)){brush=(Brush)new BrushConverter().ConvertFromString(value);brush.Freeze();BrushesCache[value]=brush;}return brush;}
    const string Xaml=@"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Grid.Resources>
  <Style x:Key='KeyboardFocus' TargetType='Control'>
   <Setter Property='FocusVisualStyle'><Setter.Value><Style><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Border BorderBrush='#F2FFFFFF' BorderThickness='2' CornerRadius='10' Margin='-3' SnapsToDevicePixels='True'/></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter>
  </Style>
  <Style TargetType='Button'>
   <Setter Property='Foreground' Value='#F3F8FB'/><Setter Property='Background' Value='#16FFFFFF'/><Setter Property='BorderBrush' Value='#22FFFFFF'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Padding' Value='10,3'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FontSize' Value='12'/><Setter Property='FocusVisualStyle' Value='{StaticResource KeyboardFocus}'/>
   <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='B' CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#32FFFFFF'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='B' Property='Background' Value='#50FFFFFF'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='#B4E8D4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TextBox'><Setter Property='Foreground' Value='#F5FAFC'/><Setter Property='Background' Value='#10FFFFFF'/><Setter Property='CaretBrush' Value='White'/><Setter Property='BorderBrush' Value='#20FFFFFF'/><Setter Property='Padding' Value='10'/><Setter Property='SelectionBrush' Value='#5FAE99'/></Style>
  <Style TargetType='CheckBox'>
   <Setter Property='Cursor' Value='Hand'/><Setter Property='VerticalAlignment' Value='Top'/><Setter Property='FocusVisualStyle' Value='{StaticResource KeyboardFocus}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
    <Grid Width='24' Height='24' Background='Transparent'><Border x:Name='Box' Width='20' Height='20' CornerRadius='6' BorderThickness='1.2' BorderBrush='#90DCE6EC' Background='#12FFFFFF'/><Path x:Name='Tick' Data='M 6,12 L 10,16 L 18,7' Stroke='#193D35' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Visibility='Collapsed'/></Grid>
    <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='Box' Property='Background' Value='#ADE3CD'/><Setter TargetName='Box' Property='BorderBrush' Value='#ADE3CD'/><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='White'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='White'/></Trigger></ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
 </Grid.Resources>
 <Border x:Name='Shell' Margin='10' CornerRadius='22' BorderThickness='1' BorderBrush='#60FFFFFF'>
  <Grid x:Name='MainLayout' Margin='16,12,16,10'>
   <Grid.RowDefinitions><RowDefinition Height='40'/><RowDefinition Height='34'/><RowDefinition Height='32'/><RowDefinition Height='36'/><RowDefinition Height='30'/><RowDefinition Height='*'/><RowDefinition Height='10'/><RowDefinition Height='30'/><RowDefinition Height='180'/><RowDefinition Height='24'/></Grid.RowDefinitions>
   <Grid x:Name='DragHeader' Background='Transparent'>
    <StackPanel><TextBlock Text='今日清单' FontSize='22' FontWeight='SemiBold' Foreground='#F8FCFF' Margin='0,2,0,0'/></StackPanel>
    <Button x:Name='CompactToggle' Content='紧凑' Width='44' Height='28' Padding='3,2' FontSize='11' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,2,42,0' ToolTip='一键缩小窗口；再次点击恢复之前的尺寸'/>
    <Button x:Name='Options' Content='···' FontSize='22' Width='35' Height='32' Padding='0' HorizontalAlignment='Right' VerticalAlignment='Top' ToolTip='外观、备份与退出'/>
   </Grid>
   <UniformGrid Grid.Row='1' Columns='5' Margin='0,3,0,5'><Button x:Name='DayTab' Content='每日' Padding='3,3' Margin='0,0,2,0'/><Button x:Name='WeekTab' Content='每周' Padding='3,3' Margin='2,0,2,0'/><Button x:Name='MonthTab' Content='每月' Padding='3,3' Margin='2,0,2,0'/><Button x:Name='HabitTab' Content='打卡' Padding='3,3' Margin='2,0,2,0'/><Button x:Name='UnfinishedTab' Content='未完成' Padding='3,3' Margin='2,0,0,0' ToolTip='汇总所有被标记为未完成的任务'/></UniformGrid>
   <Grid Grid.Row='2'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='32'/><ColumnDefinition Width='32'/><ColumnDefinition Width='48'/></Grid.ColumnDefinitions>
    <Button x:Name='ChooseDate' HorizontalAlignment='Left' Background='Transparent' BorderThickness='0' Padding='0'><TextBlock x:Name='DateLabel' Foreground='#D4E3EA' FontSize='12'/></Button>
    <Button x:Name='Prev' Grid.Column='1' Content='‹' FontSize='18' Padding='0' Margin='0,2,4,2' ToolTip='前一天'/><Button x:Name='Next' Grid.Column='2' Content='›' FontSize='18' Padding='0' Margin='0,2,4,2' ToolTip='后一天'/><Button x:Name='Today' Grid.Column='3' Content='今天' Padding='3,0' Margin='0,2,0,2'/>
   </Grid>
   <Grid Grid.Row='3' Margin='0,6,0,4'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='*'/><ColumnDefinition Width='*'/><ColumnDefinition Width='56'/></Grid.ColumnDefinitions><Button x:Name='Add' Content='＋ 任务' Margin='0,0,4,0' Background='#2EADDCC8'/><Button x:Name='Import' Grid.Column='1' Content='粘贴导入' Margin='2,0,2,0'/><Button x:Name='CopyPrompt' Grid.Column='2' Content='复制模板' Margin='4,0,2,0'/><Button x:Name='Batch' Grid.Column='3' Content='批量' ToolTip='批量删除、批量改状态'/></Grid>
   <Grid Grid.Row='4'><TextBlock x:Name='Count' Foreground='#B8DCCF' FontSize='11' VerticalAlignment='Top' Margin='0,3,0,0' TextTrimming='CharacterEllipsis'/><ProgressBar x:Name='Progress' Height='3' Minimum='0' Maximum='100' VerticalAlignment='Bottom' Margin='0,0,0,7' BorderThickness='0' Background='#20FFFFFF' Foreground='#9BD8BE'><ProgressBar.Template><ControlTemplate TargetType='ProgressBar'><Grid><Border x:Name='PART_Track' Background='{TemplateBinding Background}'/><Border x:Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}'/></Grid></ControlTemplate></ProgressBar.Template></ProgressBar></Grid>
   <DockPanel Grid.Row='5'><Button x:Name='CleanupNotice' DockPanel.Dock='Top' Content='本月清理提醒 · 查看是否清理' Visibility='Collapsed' FontSize='11' Margin='0,0,0,6' Background='#35DBAE68'/><ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' PanningMode='VerticalOnly'><StackPanel x:Name='Tasks'/></ScrollViewer></DockPanel>
   <Thumb x:Name='ReflectionSplitter' Grid.Row='6' Cursor='SizeNS' ToolTip='上下拖动，调整任务区与复盘区的比例'><Thumb.Template><ControlTemplate><Grid Background='Transparent'><Border Height='3' CornerRadius='2' Width='54' Background='#668FB5C2' VerticalAlignment='Center'/></Grid></ControlTemplate></Thumb.Template></Thumb>
   <DockPanel x:Name='MonthlyHeader' Grid.Row='7' Margin='0,2,0,4' LastChildFill='False'><TextBlock DockPanel.Dock='Left' Text='每月复盘' FontSize='12' FontWeight='SemiBold' VerticalAlignment='Center' Margin='0,0,6,0'/><Button x:Name='ReflectionMore' DockPanel.Dock='Right' Content='···' Padding='0' Width='28' FontSize='18' ToolTip='编辑、复制模板、历史记录、清空本月'/><Button x:Name='ReflectionPaste' DockPanel.Dock='Right' Content='粘贴' Padding='4,3' Width='48' FontSize='11' Margin='0,0,4,0'/></DockPanel>
   <Grid x:Name='MonthlyBody' Grid.Row='8'><Grid.RowDefinitions><RowDefinition Height='24'/><RowDefinition Height='28'/><RowDefinition Height='*'/></Grid.RowDefinitions><Grid Margin='0,0,0,4'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='24'/><ColumnDefinition Width='24'/><ColumnDefinition Width='40'/></Grid.ColumnDefinitions><Button x:Name='ReflectionDate' HorizontalAlignment='Left' Background='Transparent' BorderThickness='0' Padding='0' FontSize='10'/><Button x:Name='ReflectionPrev' Grid.Column='1' Content='‹' Padding='0' Margin='0,0,3,0'/><Button x:Name='ReflectionNext' Grid.Column='2' Content='›' Padding='0' Margin='0,0,3,0'/><Button x:Name='ReflectionToday' Grid.Column='3' Content='本月' Padding='0' FontSize='10'/></Grid><Grid Grid.Row='1' Margin='0,0,0,5'><Button x:Name='ReflectionAction' Content='＋ 记录一条' FontSize='11' Padding='5,3'/></Grid><ScrollViewer x:Name='ReflectionScroll' Grid.Row='2' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' PanningMode='VerticalOnly'><StackPanel x:Name='ReflectionRows'/></ScrollViewer></Grid>
   <Grid Grid.Row='9'><TextBlock x:Name='Saved' Margin='0,0,150,0' TextTrimming='CharacterEllipsis' Text='本地自动保存' FontSize='10' Foreground='#9EB6C4' VerticalAlignment='Center'/><Thumb x:Name='HeightGrip' Width='82' Height='22' HorizontalAlignment='Center' VerticalAlignment='Bottom' Cursor='SizeNS' ToolTip='上下拖动，拉长或缩短整个小窗'><Thumb.Template><ControlTemplate><Grid Background='Transparent'><Border x:Name='Bar' Height='3' Width='54' CornerRadius='2' Background='#668FB5C2' VerticalAlignment='Center' HorizontalAlignment='Center'/><TextBlock Text='↕ 调整高度' FontSize='10' Foreground='#ABC9D5' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bar' Property='Background' Value='#CCE8F4F8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb><Thumb x:Name='ResizeGrip' Width='22' Height='22' HorizontalAlignment='Right' VerticalAlignment='Bottom' Cursor='SizeNWSE'><Thumb.Template><ControlTemplate><Grid Background='Transparent'><Path x:Name='Corner' Data='M 10,18 L 18,10 M 15,18 L 18,15' Stroke='#88C3D7E0' StrokeThickness='1.5'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Corner' Property='Stroke' Value='#F2FFFFFF'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Grid>
  </Grid>
 </Border>
 <Thumb x:Name='TopResize' Height='8' Margin='30,3,30,0' VerticalAlignment='Top' Cursor='SizeNS' ToolTip='拖动上边缘，调整窗口高度（保持底边不动）'><Thumb.Template><ControlTemplate><Grid Background='#01000000'><Border x:Name='Edge' Height='3' Width='120' CornerRadius='2' VerticalAlignment='Top' Background='#00FFFFFF'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Edge' Property='Background' Value='#99E8F4F8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb>
 <Thumb x:Name='BottomResize' Height='8' Margin='30,0,30,3' VerticalAlignment='Bottom' Cursor='SizeNS' ToolTip='拖动下边缘，调整窗口高度'><Thumb.Template><ControlTemplate><Grid Background='#01000000'><Border x:Name='Edge' Height='3' Width='120' CornerRadius='2' VerticalAlignment='Bottom' Background='#00FFFFFF'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Edge' Property='Background' Value='#99E8F4F8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb>
</Grid>";
    public GlassWidget(string dataDirectory,bool test) {
        directory=dataDirectory;testing=test;path=Path.Combine(directory,"tasks.json");settingsPath=Path.Combine(directory,"window.json");
        Directory.CreateDirectory(directory);book=ReadBook();if(HabitRules.Seed(book,DateTime.Today))dirty=true;if(book.DroppedLegacyReflections&&!test)dirty=true;
        try{if(File.Exists(settingsPath))settings=Storage.Json.Deserialize<WidgetSettings>(File.ReadAllText(settingsPath))??new WidgetSettings();}catch(Exception ex){settings=new WidgetSettings();settingsReadOnly=true;settingsProblem=ex.Message;}
        Title="今日清单 · 玻璃桌面";WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        // Alt+Tab and the taskbar use the window icon, which otherwise stays the default.
        try{Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(AppIcon().Handle,System.Windows.Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());}catch{}
        UseLayoutRounding=true;SnapsToDevicePixels=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
        ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=settings.OnTop;FontFamily=new FontFamily("Microsoft YaHei UI");
        Width=Clamp(settings.Width,320,1000);Height=Clamp(settings.Height,460,1600);MinWidth=320;MinHeight=460;
        WindowStartupLocation=WindowStartupLocation.Manual;
        var area=SystemParameters.WorkArea;
        Left=settings.Left < -90000?area.Right-Width-24:settings.Left;Top=settings.Top < -90000?area.Top+65:settings.Top;
        if(!Forms.Screen.AllScreens.Any(s=> {var source=PresentationSource.FromVisual(this);return new Rect(s.WorkingArea.X,s.WorkingArea.Y,s.WorkingArea.Width,s.WorkingArea.Height).IntersectsWith(new Rect(Left,Top,Width,Height));})) {Left=area.Right-Width-24;Top=area.Top+40;}
        Content=XamlReader.Parse(Xaml);var root=(FrameworkElement)Content;
        shell=(Border)root.FindName("Shell");taskList=(StackPanel)root.FindName("Tasks");dateLabel=(TextBlock)root.FindName("DateLabel");countLabel=(TextBlock)root.FindName("Count");saveLabel=(TextBlock)root.FindName("Saved");progress=(ProgressBar)root.FindName("Progress");
        ((Button)root.FindName("Add")).Click+=(s,e)=>{if(section==3)EditHabit(null);else EditTask(null);};
        ((Button)root.FindName("Import")).Click+=(s,e)=>{if(section==3)ShowHabitHistory();else Import();};
        ((Button)root.FindName("CopyPrompt")).Click+=(s,e)=>{if(section==3)ManageHabits();else CopyPrompt();};
        ((Button)root.FindName("Options")).Click+=(s,e)=>ShowOptions((Button)s);
        ((Button)root.FindName("Prev")).Click+=(s,e)=>Navigate(-1);
        ((Button)root.FindName("Next")).Click+=(s,e)=>Navigate(1);
        todayButton=(Button)root.FindName("Today");todayButton.Click+=(s,e)=>SwitchDay(DateTime.Today);
        dayTab=(Button)root.FindName("DayTab");weekTab=(Button)root.FindName("WeekTab");monthTab=(Button)root.FindName("MonthTab");
        dayTab.Click+=(s,e)=>SwitchSection(0);weekTab.Click+=(s,e)=>SwitchSection(1);monthTab.Click+=(s,e)=>SwitchSection(2);((Button)root.FindName("HabitTab")).Click+=(s,e)=>SwitchSection(3);((Button)root.FindName("UnfinishedTab")).Click+=(s,e)=>SwitchSection(4);((Button)root.FindName("Batch")).Click+=(s,e)=>ShowBatchDialog();
        InitializeReflectionFooter(root);
        EnsureMonthlyReview();
        cleanupNotice=(Button)root.FindName("CleanupNotice");cleanupNotice.Click+=(s,e)=>ReviewCleanup();
        if(string.IsNullOrEmpty(settings.NextCleanupReview))settings.NextCleanupReview=DateTime.Today.AddDays(30).ToString("yyyy-MM-dd");
        ((Button)root.FindName("ChooseDate")).Click+=(s,e)=>PickDate();
        ((Grid)root.FindName("DragHeader")).MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource is TextBlock || e.OriginalSource==s){DragMove();SaveSettings();}};
        InitializeWidgetSizing(root);
        InitializeExternalWatch(root);



        saveTimer.Interval=TimeSpan.FromMilliseconds(500);saveTimer.Tick+=(s,e)=>{saveTimer.Stop();SaveBook();};
        rollTimer.Interval=TimeSpan.FromSeconds(30);rollTimer.Tick+=(s,e)=>{if(lastToday!=DateTime.Today){GoToReflectionMonthToday();if(day==lastToday)SwitchDay(DateTime.Today);lastToday=DateTime.Today;}RefreshCleanupNotice();};
        Closing+=(s,e)=>{if(!allowExit&&!testing){e.Cancel=true;return;}if(!SaveBook()){e.Cancel=true;return;}SaveSettings();};
        Closed+=(s,e)=>{saveTimer.Stop();rollTimer.Stop();if(tray!=null)tray.Dispose();};
        Loaded+=(s,e)=>{ready=true;ApplyGlass(settings.Glass);RefreshCleanupNotice();if(!testing){SetupTray();rollTimer.Start();SaveBook();SaveSettings();}ReportLoadWarnings();ReportSettingsProblem();};
        RenderTasks();
    }
    static double Clamp(double v,double min,double max){return double.IsNaN(v)||double.IsInfinity(v)?min:Math.Max(min,Math.Min(max,v));}
    Notebook ReadBook() {
        if(!File.Exists(path))return new Notebook();
        try{return Storage.Read(path);}catch(Exception first){
            try{var recovered=Storage.Read(path+".bak");File.Copy(path,path+".unreadable-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));dirty=true;MessageBox.Show("主数据无法读取，已从上次备份恢复。原文件已保留。","数据恢复");return recovered;}
            catch{throw new Exception("无法读取数据。原文件已保留，请先检查 data 文件夹中的备份。\n"+first.Message);}
        }
    }
    Dictionary<string,List<Todo>> CurrentSection {get{return book.Section(section);}}
    string PeriodKey {get{return Periods.Key(section,day);}}
    List<Todo> Items {get{var collection=CurrentSection;string key=PeriodKey;if(!collection.ContainsKey(key))collection[key]=new List<Todo>();return collection[key];}}
    void Navigate(int direction){SwitchDay(section==2?day.AddMonths(direction):day.AddDays(direction*(section==1?7:1)));}
    void SwitchSection(int value){section=value;UpdateReflectionAreaVisibility();RenderTasks();}
    void SwitchDay(DateTime value){day=value.Date;RenderTasks();}
    string Schedule(Todo item){return section==0?item.Time:item.Date;}
    string ScheduleDisplay(Todo item){string s=Schedule(item);if(string.IsNullOrWhiteSpace(s))return "待定";if(section==0)return s.Replace("–","\n– ");return string.Join("\n– ",s.Split('~').Select(x=>{DateTime d;return DateTime.TryParseExact(x,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out d)?d.ToString("MM.dd"):x;}));}
    void RenderTasks() { ConfigureHabitToolbar();RenderReflections();if(section==3){RenderHabits();return;}if(section==4){RenderUnfinished();return;}
        dateLabel.Text=section==0?day.ToString("MM 月 dd 日 · dddd"):section==1?Periods.Monday(day).ToString("yyyy · MM.dd")+" — "+Periods.Monday(day).AddDays(6).ToString("MM.dd"):day.ToString("yyyy 年 MM 月");
        todayButton.Content=section==0?"今天":section==1?"本周":"本月";
        dayTab.Background=Brush(section==0?"#5098C7B5":"#16FFFFFF");weekTab.Background=Brush(section==1?"#5098C7B5":"#16FFFFFF");monthTab.Background=Brush(section==2?"#5098C7B5":"#16FFFFFF");
        taskList.Children.Clear();var items=Items;
        if(items.Count>0){var headings=new Grid {Margin=new Thickness(10,2,8,8)};headings.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(29)});headings.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(67)});headings.ColumnDefinitions.Add(new ColumnDefinition());var timeHead=new TextBlock {Text=section==0?"时间":"日期",FontSize=10,Foreground=Brush("#A4C1D0")};Grid.SetColumn(timeHead,1);headings.Children.Add(timeHead);var taskHead=new TextBlock {Text="待办事项",FontSize=10,Foreground=Brush("#A4C1D0")};Grid.SetColumn(taskHead,2);headings.Children.Add(taskHead);taskList.Children.Add(headings);}
        if(items.Count==0)taskList.Children.Add(new TextBlock {Text="给计划留一点方向。\n\n添加任务，或粘贴 ChatGPT 生成的计划。",Foreground=Brush("#AAC3D3"),FontSize=12,LineHeight=23,Margin=new Thickness(6,30,4,20),TextWrapping=TextWrapping.Wrap});
        foreach(var item in items) {
            var card=new Border {CornerRadius=new CornerRadius(12),BorderBrush=Brush("#15FFFFFF"),BorderThickness=new Thickness(1),Padding=new Thickness(10,11,6,8),Margin=new Thickness(0,0,0,7)};
            var body=new StackPanel();card.Child=body;
            var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(29)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(67)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(23)});body.Children.Add(row);
            var check=new CheckBox {Margin=new Thickness(0,1,0,0),ToolTip="完成主任务时同步勾选全部子任务"};System.Windows.Automation.AutomationProperties.SetName(check,"完成："+item.Title);row.Children.Add(check);
            var clock=new TextBlock {Text=ScheduleDisplay(item),FontSize=11,LineHeight=18,Margin=new Thickness(0,2,3,0),Cursor=Cursors.Hand,ToolTip=(section==0?"时间：":"日期：")+Schedule(item)+"（双击修改）"};Grid.SetColumn(clock,1);row.Children.Add(clock);clock.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)EditTask(item);};
            var words=new StackPanel {Margin=new Thickness(0,0,5,0),Cursor=Cursors.Hand};Grid.SetColumn(words,2);row.Children.Add(words);
            var title=new TextBlock {Text=item.Title,FontSize=13,TextWrapping=TextWrapping.Wrap,LineHeight=21};words.Children.Add(title);
            if(!string.IsNullOrWhiteSpace(item.Note))words.Children.Add(new TextBlock {Text=item.Note,FontSize=11,Foreground=Brush("#A4BCCA"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0),LineHeight=17});
            var status=NewStatusButton(item.Title);words.Children.Add(status);
            words.ToolTip="双击修改任务和备注";words.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2&&e.Source!=status)EditTask(item);};
            var more=new Button {Content="⋮",FontSize=17,Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Height=25,VerticalAlignment=VerticalAlignment.Top,ToolTip="编辑、添加子任务、排序、删除"};Grid.SetColumn(more,3);row.Children.Add(more);more.Click+=(s,e)=>TaskMenu(more,item);
            var childPaint=new List<Action>();var childSummary=new TextBlock {FontSize=10,Foreground=Brush("#A4C1D0"),Margin=new Thickness(30,8,0,4)};if(item.Children.Count>0)body.Children.Add(childSummary);
            Action repaint=()=>{var state=TaskStates.Get(item);check.IsChecked=item.Done;title.Foreground=Brush(item.Done?"#9BB6C4":"#F2F8FB");title.TextDecorations=item.Done?TextDecorations.Strikethrough:null;clock.Foreground=Brush(item.Done?"#8BA9B9":"#B7E4D3");card.Background=Brush(state==TaskState.NotCompleted?"#26E3A34B":item.Done?"#09FFFFFF":"#15FFFFFF");PaintStatus(status,state);childSummary.Text="子任务 "+item.Children.Count(c=>c.Done)+" / "+item.Children.Count;foreach(var paint in childPaint)paint();};
            status.Click+=(s,e)=>ShowStatusMenu(status,TaskStates.Get(item),value=>ChangeTaskState(item,value,repaint));
            foreach(var child in item.Children){
                var childRow=new Grid {Margin=new Thickness(28,3,0,4)};childRow.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(28)});childRow.ColumnDefinitions.Add(new ColumnDefinition());childRow.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(23)});body.Children.Add(childRow);
                var childCheck=new CheckBox {LayoutTransform=new ScaleTransform(.8,.8),Margin=new Thickness(0,1,0,0)};System.Windows.Automation.AutomationProperties.SetName(childCheck,"子任务："+child.Title);childRow.Children.Add(childCheck);
                var childWords=new StackPanel {Cursor=Cursors.Hand};Grid.SetColumn(childWords,1);childRow.Children.Add(childWords);
                var childTitle=new TextBlock {Text=child.Title,FontSize=12,TextWrapping=TextWrapping.Wrap,LineHeight=19};childWords.Children.Add(childTitle);
                if(!string.IsNullOrWhiteSpace(child.Note))childWords.Children.Add(new TextBlock {Text=child.Note,FontSize=10,Foreground=Brush("#A4BCCA"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0)});
                var childStatus=NewStatusButton(child.Title);childWords.Children.Add(childStatus);
                childWords.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2&&e.Source!=childStatus)EditSubtask(item,child);};
                var childMore=new Button {Content="⋮",FontSize=15,Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Height=23,VerticalAlignment=VerticalAlignment.Top};Grid.SetColumn(childMore,2);childRow.Children.Add(childMore);childMore.Click+=(s,e)=>ChildMenu(childMore,item,child);
                childPaint.Add(()=>{childCheck.IsChecked=child.Done;childTitle.Foreground=Brush(child.Done?"#8BA9B9":"#DCECF4");childTitle.TextDecorations=child.Done?TextDecorations.Strikethrough:null;PaintStatus(childStatus,TaskStates.Get(child));});
                childStatus.Click+=(s,e)=>ShowStatusMenu(childStatus,TaskStates.Get(child),value=>ChangeChildState(item,child,value,repaint));
                childCheck.Click+=(s,e)=>ChangeChildState(item,child,childCheck.IsChecked==true?TaskState.Completed:TaskState.Pending,repaint);
            }
            var addChild=new Button {Content="＋ 子任务",FontSize=10,HorizontalAlignment=HorizontalAlignment.Left,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(4,3,6,3),Margin=new Thickness(27,5,0,0),Foreground=Brush("#B5D8CC")};addChild.Click+=(s,e)=>EditSubtask(item,null);body.Children.Add(addChild);
            check.Click+=(s,e)=>ChangeTaskState(item,check.IsChecked==true?TaskState.Completed:TaskState.Pending,repaint);repaint();taskList.Children.Add(card);
        }
        UpdateCount();
    }

    void UpdateCount(){var items=Items;int done=items.Count(t=>t.Done),unfinished=items.Count(t=>TaskStates.Get(t)==TaskState.NotCompleted),pending=items.Count-done-unfinished;countLabel.Text=items.Count==0?"从一件小事开始":string.Format("{0}/{1} 已完成 · {2} 待办 · {3} 未完成",done,items.Count,pending,unfinished);countLabel.ToolTip=countLabel.Text;progress.Value=items.Count==0?0:done*100.0/items.Count;
    }
    void MarkDirty(){dirty=true;SetDirtyMarker();saveLabel.Text="正在保存…";saveTimer.Stop();saveTimer.Start();}
    bool SaveBook(){if(!dirty)return true;try{Storage.Save(path,book);dirty=false;ClearDirtyMarker();lastSeenWrite=File.Exists(path)?File.GetLastWriteTimeUtc(path):DateTime.MinValue;saveLabel.Text="已保存 · "+DateTime.Now.ToString("HH:mm");return true;}catch(Exception ex){saveLabel.Text="保存失败 · 请导出备份";MessageBox.Show(this,"保存失败，请从右上角菜单导出备份。\n"+ex.Message,"保存失败");return false;}}
    void SaveSettings(){if(!ready)return;if(settingsReadOnly){saveLabel.Text="窗口设置未保存 · 原文件保留";saveLabel.ToolTip="window.json 无法解析，已停止写入以免覆盖：\n"+settingsProblem;return;}try{settings.Left=Left;settings.Top=Top;settings.Width=Width;settings.Height=Height;settings.OnTop=Topmost;string temp=settingsPath+".tmp";File.WriteAllText(temp,Storage.Json.Serialize(settings));if(File.Exists(settingsPath))File.Replace(temp,settingsPath,null);else File.Move(temp,settingsPath);}catch(Exception ex){saveLabel.Text="窗口设置未保存";saveLabel.ToolTip=ex.Message;}}
    void ApplyGlass(double opacity){settings.Glass=Clamp(opacity,.35,.95);byte a=(byte)(settings.Glass*255);shell.Background=new LinearGradientBrush(Color.FromArgb(a,50,70,87),Color.FromArgb((byte)Math.Min(255,a+18),20,35,52),90);}
    // Every dialog now matches the main window instead of being a light card: the same dark
    // panel, the same light text, and field controls that stay readable on it. One place to change
    // so a new dialog cannot drift back to the old look.
    Window Dialog(string title,double width,double height) {
        var window=new Window {
            Title=title,Owner=testing?null:this,Width=width,Height=height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
            Background=DialogBrush,Foreground=DialogText,
            FontFamily=FontFamily,FontSize=13,ShowInTaskbar=false };
        ApplyDialogTheme(window);
        return window;
    }
    static readonly Brush DialogBrush=Brush("#22323F");
    static readonly Brush DialogText=Brush("#E4F1F6");
    static readonly Brush DialogMuted=Brush("#9EB6C4");
    static readonly Brush DialogField=Brush("#18253006");
    static void ApplyDialogTheme(Window window) {
        var field=new SolidColorBrush(Color.FromRgb(0x18,0x25,0x30));
        var border=Brush("#3C5568");
        var accent=Brush("#2E5F6B");

        var textBlock=new Style(typeof(TextBlock));
        textBlock.Setters.Add(new Setter(TextBlock.ForegroundProperty,DialogText));
        window.Resources[typeof(TextBlock)]=textBlock;

        var textBox=new Style(typeof(TextBox));
        textBox.Setters.Add(new Setter(TextBox.BackgroundProperty,field));
        textBox.Setters.Add(new Setter(TextBox.ForegroundProperty,DialogText));
        textBox.Setters.Add(new Setter(TextBox.BorderBrushProperty,border));
        textBox.Setters.Add(new Setter(TextBox.CaretBrushProperty,DialogText));
        textBox.Setters.Add(new Setter(TextBox.PaddingProperty,new Thickness(8)));
        window.Resources[typeof(TextBox)]=textBox;

        var checkBox=new Style(typeof(CheckBox));
        checkBox.Setters.Add(new Setter(CheckBox.ForegroundProperty,DialogText));
        window.Resources[typeof(CheckBox)]=checkBox;

        var radio=new Style(typeof(RadioButton));
        radio.Setters.Add(new Setter(RadioButton.ForegroundProperty,DialogText));
        window.Resources[typeof(RadioButton)]=radio;

        var button=new Style(typeof(Button));
        button.Setters.Add(new Setter(Button.BackgroundProperty,accent));
        button.Setters.Add(new Setter(Button.ForegroundProperty,DialogText));
        button.Setters.Add(new Setter(Button.BorderBrushProperty,border));
        button.Setters.Add(new Setter(Button.PaddingProperty,new Thickness(12,6,12,6)));
        window.Resources[typeof(Button)]=button;

        var combo=new Style(typeof(ComboBox));
        combo.Setters.Add(new Setter(ComboBox.BackgroundProperty,field));
        combo.Setters.Add(new Setter(ComboBox.ForegroundProperty,DialogText));
        combo.Setters.Add(new Setter(ComboBox.BorderBrushProperty,border));
        window.Resources[typeof(ComboBox)]=combo;

        var picker=new Style(typeof(System.Windows.Controls.DatePicker));
        picker.Setters.Add(new Setter(System.Windows.Controls.DatePicker.BackgroundProperty,field));
        picker.Setters.Add(new Setter(System.Windows.Controls.DatePicker.ForegroundProperty,DialogText));
        picker.Setters.Add(new Setter(System.Windows.Controls.DatePicker.BorderBrushProperty,border));
        window.Resources[typeof(System.Windows.Controls.DatePicker)]=picker;

        var expander=new Style(typeof(Expander));
        expander.Setters.Add(new Setter(Expander.ForegroundProperty,DialogText));
        window.Resources[typeof(Expander)]=expander;

        var separator=new Style(typeof(Separator));
        separator.Setters.Add(new Setter(Separator.BackgroundProperty,border));
        window.Resources[typeof(Separator)]=separator;
    }
    static Button PlainButton(string title){return new Button {Content=title,Padding=new Thickness(14,7,14,7),Margin=new Thickness(6,0,0,0),MinWidth=74};}
    void EditTask(Todo item) {
        var dialog=Dialog(item==null?"添加"+PeriodName+"任务":"修改任务与备注",440,440);var root=new StackPanel {Margin=new Thickness(20)};dialog.Content=root;
        root.Children.Add(new TextBlock {Text=section==0?"时间（可留空，如 09:00 或 09:00–10:00）":"日期（可留空；右侧结束日期可选）",Margin=new Thickness(0,0,0,8)});
        var time=new TextBox {Text=item==null?"":item.Time,Padding=new Thickness(8),Margin=new Thickness(0,0,0,12)};
        var startDate=new DatePicker {Width=174,SelectedDateFormat=DatePickerFormat.Short};var endDate=new DatePicker {Width=174,SelectedDateFormat=DatePickerFormat.Short};
        if(section==0)root.Children.Add(time);else{var dates=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,12)};dates.Children.Add(startDate);dates.Children.Add(new TextBlock {Text=" — ",VerticalAlignment=VerticalAlignment.Center});dates.Children.Add(endDate);root.Children.Add(dates);if(item!=null&&!string.IsNullOrEmpty(item.Date)){var parts=item.Date.Split('~');DateTime d;if(DateTime.TryParse(parts[0],out d))startDate.SelectedDate=d;if(parts.Length>1&&DateTime.TryParse(parts[1],out d))endDate.SelectedDate=d;}}
        root.Children.Add(new TextBlock {Text="要做什么",Margin=new Thickness(0,0,0,8)});var title=new TextBox {Text=item==null?"":item.Title,Padding=new Thickness(8),TextWrapping=TextWrapping.Wrap,Height=58,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(title);
        root.Children.Add(new TextBlock {Text="备注（可选）",Margin=new Thickness(0,14,0,8)});var note=new TextBox {Text=item==null?"":item.Note,Padding=new Thickness(8),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Height=84,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(note);
        var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};var cancel=PlainButton("取消");cancel.IsCancel=true;var save=PlainButton("保存");buttons.Children.Add(cancel);buttons.Children.Add(save);root.Children.Add(buttons);
        save.Click+=(s,e)=>{if(string.IsNullOrWhiteSpace(title.Text)){title.Focus();return;}if(section==0&&!Storage.ValidTime(time.Text)){MessageBox.Show(dialog,"请输入 09:00 或 09:00–10:00 这样的时间，或者留空。","时间格式");time.Focus();return;}if(section>0&&endDate.SelectedDate.HasValue&&(!startDate.SelectedDate.HasValue||endDate.SelectedDate<startDate.SelectedDate)){MessageBox.Show(dialog,"请先选择开始日期，结束日期不能早于开始日期。");return;}
            Todo target=item??new Todo();target.Title=title.Text.Trim();target.Note=note.Text;
            if(section==0)target.Time=Storage.NormalizeTime(time.Text);else target.Date=startDate.SelectedDate.HasValue?startDate.SelectedDate.Value.ToString("yyyy-MM-dd")+(endDate.SelectedDate.HasValue?"~"+endDate.SelectedDate.Value.ToString("yyyy-MM-dd"):""):"";
            if(item==null)Items.Add(target);MarkDirty();SaveBook();RenderTasks();dialog.DialogResult=true;};
        dialog.Loaded+=(s,e)=>{title.Focus();title.SelectAll();};dialog.ShowDialog();
    }
    MenuItem Menu(string label,Action action){var item=new MenuItem {Header=label};item.Click+=(s,e)=>action();return item;}
    void EditSubtask(Todo parent,Subtask item){
        var dialog=Dialog(item==null?"添加子任务":"修改子任务",420,340);var root=new StackPanel {Margin=new Thickness(20)};dialog.Content=root;
        root.Children.Add(new TextBlock {Text="所属任务："+parent.Title,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,12)});
        var title=new TextBox {Text=item==null?"":item.Title,Padding=new Thickness(8),TextWrapping=TextWrapping.Wrap,Height=54};root.Children.Add(title);
        root.Children.Add(new TextBlock {Text="子任务备注（可选）",Margin=new Thickness(0,12,0,6)});var note=new TextBox {Text=item==null?"":item.Note,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(8),Height=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(note);
        var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};root.Children.Add(buttons);var cancel=PlainButton("取消");cancel.IsCancel=true;buttons.Children.Add(cancel);var save=PlainButton("保存");buttons.Children.Add(save);
        save.Click+=(s,e)=>{if(string.IsNullOrWhiteSpace(title.Text)){title.Focus();return;}if(item==null)parent.Children.Add(new Subtask {Title=title.Text.Trim(),Note=note.Text});else{item.Title=title.Text.Trim();item.Note=note.Text;}TaskStates.RefreshParent(parent,false);MarkDirty();SaveBook();RenderTasks();dialog.DialogResult=true;};dialog.Loaded+=(s,e)=>title.Focus();dialog.ShowDialog();
    }
    void ChildMenu(Button button,Todo parent,Subtask child){var menu=new ContextMenu();AddStatusChoices(menu,TaskStates.Get(child),value=>ChangeChildState(parent,child,value,RenderTasks));menu.Items.Add(new Separator());menu.Items.Add(Menu("修改子任务 / 备注",()=>EditSubtask(parent,child)));menu.Items.Add(Menu("上移",()=>MoveChild(parent,child,-1)));menu.Items.Add(Menu("下移",()=>MoveChild(parent,child,1)));menu.Items.Add(Menu("删除子任务",()=>{if(MessageBox.Show(this,"删除子任务“"+child.Title+"”？","删除子任务",MessageBoxButton.YesNo)==MessageBoxResult.Yes){parent.Children.Remove(child);TaskStates.RefreshParent(parent,false);MarkDirty();SaveBook();RenderTasks();}}));menu.PlacementTarget=button;menu.IsOpen=true;}
    void MoveChild(Todo parent,Subtask child,int direction){int old=parent.Children.IndexOf(child),next=old+direction;if(next<0||next>=parent.Children.Count)return;parent.Children.RemoveAt(old);parent.Children.Insert(next,child);MarkDirty();SaveBook();RenderTasks();}
    void TaskMenu(Button button,Todo item) {var menu=new ContextMenu();AddStatusChoices(menu,TaskStates.Get(item),value=>ChangeTaskState(item,value,RenderTasks));menu.Items.Add(new Separator());menu.Items.Add(Menu("修改任务 / 备注",()=>EditTask(item)));menu.Items.Add(Menu("添加子任务",()=>EditSubtask(item,null)));menu.Items.Add(Menu("上移",()=>Reorder(item,-1)));menu.Items.Add(Menu("下移",()=>Reorder(item,1)));menu.Items.Add(new Separator());menu.Items.Add(Menu("删除任务",()=>{if(MessageBox.Show(this,"删除“"+item.Title+"”及其 "+item.Children.Count+" 个子任务？","删除任务",MessageBoxButton.YesNo)==MessageBoxResult.Yes){Items.Remove(item);MarkDirty();SaveBook();RenderTasks();}}));menu.PlacementTarget=button;menu.IsOpen=true;}
    void Reorder(Todo item,int offset){int index=Items.IndexOf(item),next=index+offset;if(next<0||next>=Items.Count)return;Items.RemoveAt(index);Items.Insert(next,item);MarkDirty();SaveBook();RenderTasks();}
    void Import(){using(var form=new ImportDialog(section,day,book.PlanningProfile))if(form.ShowDialog(new NativeOwner(this))==Forms.DialogResult.OK){
        if(form.Replace&&form.Plan.TaskCount>0&&MessageBox.Show(this,"将替换以下归档的全部主任务和子任务：\n"+string.Join("\n",form.Plan.Groups.Where(g=>g.Tasks.Count>0).Select(g=>g.Label))+"\n继续？","替换确认",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        PlannerImport.Apply(book,form.Plan,form.Replace);var first=form.Plan.Groups.FirstOrDefault(g=>g.Tasks.Count>0);if(first!=null){section=first.Section;day=first.Anchor;}MarkDirty();SaveBook();RenderTasks();}}
    // Clipboard writes go through the shared retry helper: another process holding the
    // clipboard makes a plain SetText throw CLIPBRD_E_CANT_OPEN (0x800401D0) even when the text
    // is fine, which is what the "复制本周" button used to report as a raw error.
    void SetClipboard(string text){ClipboardText.Set(text);}
    void CopyPrompt(){try{SetClipboard(PlannerImport.Prompt(section,day,book.PlanningProfile));saveLabel.Text="已复制完整日程模板 · 含规划偏好";}catch(Exception ex){MessageBox.Show(this,ex.Message,"复制失败");}}
    void PickDate(){var d=Dialog("选择日期",290,365);var p=new StackPanel {Margin=new Thickness(15)};d.Content=p;var calendar=new Calendar {SelectedDate=day};p.Children.Add(calendar);var b=PlainButton("查看这一天");p.Children.Add(b);b.Click+=(s,e)=>{if(calendar.SelectedDate.HasValue)SwitchDay(calendar.SelectedDate.Value);d.Close();};d.ShowDialog();}
    void ShowOptions(Button target){var menu=new ContextMenu();var pin=new MenuItem {Header="始终置顶（其他窗口前也可见）",IsCheckable=true,IsChecked=Topmost};pin.Click+=(s,e)=>{Topmost=pin.IsChecked;SaveSettings();};menu.Items.Add(pin);
        var startup=new MenuItem {Header="登录 Windows 后自动显示",IsCheckable=true,IsChecked=Startup.Enabled};startup.Click+=(s,e)=>{try{Startup.Set(startup.IsChecked);}catch(Exception ex){MessageBox.Show(this,"未能更改开机启动：\n"+ex.Message);}};menu.Items.Add(startup);
        menu.Items.Add(Menu("调整玻璃透明度",()=>Appearance()));if(section<3)menu.Items.Add(Menu(section==0?"按时间排序当前任务":"按日期排序当前任务",()=>{var sorted=Items.OrderBy(t=>string.IsNullOrEmpty(Schedule(t))?"9999":Schedule(t),StringComparer.Ordinal).ToList();CurrentSection[PeriodKey]=sorted;MarkDirty();SaveBook();RenderTasks();}));menu.Items.Add(new Separator());menu.Items.Add(Menu("存储用量 / 每月清理",()=>ReviewCleanup()));menu.Items.Add(Menu("数据迁移 / 规划偏好",()=>ShowMigration()));menu.Items.Add(Menu("导出全部备份",()=>Export()));menu.Items.Add(Menu("恢复备份（JSON / 迁移包）",()=>Restore()));menu.Items.Add(new Separator());menu.Items.Add(Menu("退出小窗",()=>ExitWidget()));menu.PlacementTarget=target;menu.IsOpen=true;}
    void RefreshCleanupNotice(){cleanupNotice.Visibility=DateTime.Today>=NextReview?Visibility.Visible:Visibility.Collapsed;}
    void PostponeCleanup(){settings.NextCleanupReview=DateTime.Today.AddDays(30).ToString("yyyy-MM-dd");SaveSettings();RefreshCleanupNotice();}
    void ReviewCleanup(){BuildCleanupDialog().ShowDialog();}
    Window BuildCleanupDialog(){
        var plan=Periods.Plan(book,DateTime.Today);var dialog=Dialog("存储用量与每月清理",440,550);var root=new StackPanel {Margin=new Thickness(22)};dialog.Content=root;
        long bytes=Directory.GetFiles(directory).Sum(f=>new FileInfo(f).Length);double memory=System.Diagnostics.Process.GetCurrentProcess().WorkingSet64/1048576.0;
        root.Children.Add(new TextBlock {Text=string.Format("本地数据与备份：{0:0.0} KB\n当前运行内存约：{1:0} MB",bytes/1024.0,memory),FontSize=14,Margin=new Thickness(0,0,0,15)});
        root.Children.Add(new TextBlock {Text="每隔约 30 天提醒一次，未经确认不会删除。\n下次提醒："+NextReview.ToString("yyyy-MM-dd"),TextWrapping=TextWrapping.Wrap,LineHeight=23,Margin=new Thickness(0,0,0,14)});
        root.Children.Add(new TextBlock {Text=string.Format("本次可清理：{0} 天、{1} 周，共 {2} 项任务\n其中 {3} 项尚未完成。\n\n另有 {4} 条 30 天前的打卡记录。\n\n确认后清理以上内容，并保留一份清理前备份。\n每月任务、打卡项目、规划偏好及每月复盘保留。",plan.Days.Count,plan.Weeks.Count,plan.Tasks,plan.Unfinished,plan.HabitRecords),TextWrapping=TextWrapping.Wrap,LineHeight=23});
        var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,20,0,0)};root.Children.Add(row);
        var later=PlainButton("下月再提醒");later.Click+=(s,e)=>{PostponeCleanup();dialog.Close();};row.Children.Add(later);
        var clean=PlainButton("确认清理");clean.IsEnabled=plan.Days.Count+plan.Weeks.Count+plan.HabitRecords>0;row.Children.Add(clean);
        clean.Click+=(s,e)=>{
            if(!SaveBook())return;
            try{
                var cleanBook=Storage.Json.Deserialize<Notebook>(Storage.Json.Serialize(book));Periods.Clean(cleanBook,plan);
                string backup=Path.Combine(directory,"before-cleanup.json");File.WriteAllText(backup+".tmp",Storage.Json.Serialize(book));if(File.Exists(backup))File.Replace(backup+".tmp",backup,null);else File.Move(backup+".tmp",backup);
                Storage.Save(path,cleanBook);book=cleanBook;dirty=false;PostponeCleanup();RenderTasks();saveLabel.Text="已清理 · 每周复盘和每月任务已保留";dialog.Close();
            }catch(Exception ex){MessageBox.Show(dialog,"清理未完成，数据已保留。\n"+ex.Message,"清理失败");}
        };
        return dialog;
    }
    void ExitWidget(){allowExit=true;Close();allowExit=false;}
    void Appearance(){var d=Dialog("玻璃透明度",340,170);var p=new StackPanel {Margin=new Thickness(22)};d.Content=p;p.Children.Add(new TextBlock {Text="更通透                                      更清晰"});var slider=new Slider {Minimum=35,Maximum=95,Value=settings.Glass*100,Margin=new Thickness(0,18,0,0),TickFrequency=5,IsSnapToTickEnabled=true};p.Children.Add(slider);slider.ValueChanged+=(s,e)=>ApplyGlass(slider.Value/100);d.Closed+=(s,e)=>SaveSettings();d.ShowDialog();}
    void Export(){var d=new Microsoft.Win32.SaveFileDialog {Filter="清单备份 (*.json)|*.json",FileName="清单备份-"+DateTime.Now.ToString("yyyyMMdd")+".json",InitialDirectory=directory};if(d.ShowDialog(this)==true)try{File.WriteAllText(d.FileName,Storage.Json.Serialize(book));saveLabel.Text="已导出任务、打卡、日周复盘与历史存档";}catch(Exception ex){MessageBox.Show(this,ex.Message,"导出失败");}}
    void Restore(){var d=new Microsoft.Win32.OpenFileDialog {Filter="完整备份或迁移包|*.json;*.zip|JSON 备份|*.json|ZIP 迁移包|*.zip",InitialDirectory=directory};if(d.ShowDialog(this)!=true)return;try{var restored=MigrationPackage.Read(d.FileName);if(MessageBox.Show(this,"这会替换全部任务、备注、打卡、每月复盘、历史存档和规划偏好。\n选中的备份含 "+restored.MonthlyReflections.Count+" 条每月复盘；当前数据会先另存恢复前备份。\n继续恢复？","恢复确认",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;RestoreNotebook(restored);}catch(Exception ex){MessageBox.Show(this,ex.Message,"恢复失败");}}
    // The application icon is embedded in the executable by /win32icon, so both the window and
    // the tray can read it back from there. The tray keeps a fallback so a missing icon can
    // never stop the program from starting.
    static System.Drawing.Icon AppIcon(){
        try{return System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);}
        catch{try{return System.Drawing.SystemIcons.Application;}catch{return null;}}
    }
    void SetupTray(){tray=new Forms.NotifyIcon {Text="今日清单 · 玻璃桌面",Icon=AppIcon(),Visible=true};var menu=new Forms.ContextMenuStrip();menu.Items.Add("显示清单",null,(s,e)=>{Show();WindowState=WindowState.Normal;Activate();});menu.Items.Add("退出",null,(s,e)=>ExitWidget());tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>{Show();WindowState=WindowState.Normal;Activate();};}
    public void Verify(){
        if(!AllowsTransparency||Background!=Brushes.Transparent||!Topmost||Width>410||ShowInTaskbar)throw new Exception("小窗配置错误");
        SwitchDay(new DateTime(2026,9,13));Items.Clear();Items.AddRange(Storage.Parse("# 今天\n- [ ] 9:00-10:00 完成报告初稿\n- [x] 散步 20 分钟\n1. 阅读 30 分钟"));Items[0].Note="先列出三个要点，再补充细节";RenderTasks();
        if(Items[0].Time!="09:00–10:00"||Items[0].Title!="完成报告初稿"||Storage.ValidTime("25:00"))throw new Exception("时间解析或校验失败");
        var check=(CheckBox)((Grid)((StackPanel)((Border)taskList.Children[1]).Child).Children[0]).Children[0];check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if(!Items[0].Done)throw new Exception("直接打勾失败");Reorder(Items[0],1);book.Memo="历史备忘存档";MarkDirty();SaveBook();SwitchDay(new DateTime(2026,9,14));if(Items.Count!=0)throw new Exception("日期隔离失败");SwitchDay(new DateTime(2026,9,13));if(!Items[1].Done||Items[1].Note!="先列出三个要点，再补充细节")throw new Exception("排序或备注失败");
        var stableCard=taskList.Children[1];var stableCheck=(CheckBox)((Grid)((StackPanel)((Border)stableCard).Child).Children[0]).Children[0];stableCheck.IsChecked=false;stableCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));if(!object.ReferenceEquals(stableCard,taskList.Children[1]))throw new Exception("打勾仍在重建整个列表");stableCheck.IsChecked=true;stableCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));if(!Brush("#9BB6C4").IsFrozen)throw new Exception("画刷未复用冻结");
        var read=Storage.Read(path);if(read.Days["2026-09-13"].Count!=3||read.Memo!=book.Memo||!File.Exists(path+".bak"))throw new Exception("数据保存失败");
        ApplyGlass(.55);SaveSettings();if(Storage.Json.Deserialize<WidgetSettings>(File.ReadAllText(settingsPath)).Glass!=.55)throw new Exception("设置保存失败");ApplyGlass(.72);SaveSettings();
        SwitchSection(1);Items.Add(new Todo {Title="本周总结",Time="18:00",Note="",Done=false});SwitchDay(new DateTime(2026,9,7));if(Items.Count!=1)throw new Exception("同周归档错误");Navigate(1);if(Items.Count!=0)throw new Exception("周切换失败");
        SwitchSection(2);Items.Add(new Todo {Title="月度计划",Time="",Note="",Done=false});SwitchDay(new DateTime(2026,9,30));if(Items.Count!=1)throw new Exception("同月归档错误");Navigate(1);if(Items.Count!=0)throw new Exception("月切换失败");
        book.Days["2026-07-01"]=new List<Todo>{new Todo {Title="旧每日",Done=false}};book.Weeks["2026-08-03"]=new List<Todo>{new Todo {Title="旧每周",Done=true}};book.Weeks["2026-08-10"]=new List<Todo>{new Todo {Title="边界周",Done=false}};book.Days["2026-08-14"]=new List<Todo>{new Todo {Title="边界日",Done=false}};book.Months["2025-01"]=new List<Todo>{new Todo {Title="历史月份",Done=true}};
        var plan=Periods.Plan(book,new DateTime(2026,9,13));if(!book.Days.ContainsKey("2026-07-01"))throw new Exception("未经确认清理了数据");
        if(plan.Tasks!=2||plan.Unfinished!=1)throw new Exception("清理范围不正确");Periods.Clean(book,plan);
        if(book.Days.ContainsKey("2026-07-01")||book.Weeks.ContainsKey("2026-08-03")||!book.Weeks.ContainsKey("2026-08-10")||!book.Days.ContainsKey("2026-08-14")||!book.Months.ContainsKey("2025-01"))throw new Exception("清理边界或月任务保护失败");
        if(Periods.Monday(new DateTime(2027,1,1))!=new DateTime(2026,12,28))throw new Exception("跨年周错误");
        PostponeCleanup();if(NextReview!=DateTime.Today.AddDays(30))throw new Exception("清理提醒延期失败");settings.NextCleanupReview=DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");RefreshCleanupNotice();if(cleanupNotice.Visibility!=Visibility.Visible)throw new Exception("到期提醒未显示");PostponeCleanup();
        MarkDirty();SaveBook();read=Storage.Read(path);if(read.Months["2025-01"].Count!=1||read.Weeks.Count!=3)throw new Exception("每周或每月保存失败");
        SwitchSection(0);SwitchDay(new DateTime(2026,9,13));
        FeatureTests.Run(directory);
        VerifyHabitFeatures();VerifyStatusFeatures();VerifyReflectionFeatures();VerifyUnfinishedFeatures();VerifyExternalReload();VerifyBatchFeatures();
        var parent=Items[1];parent.Children.Add(new Subtask {Title="收集资料",Note="优先使用可靠来源",Done=false});parent.Children.Add(new Subtask {Title="完成初稿",Done=true});parent.Done=false;RenderTasks();
        var subCard=(Border)taskList.Children[2];var subBody=(StackPanel)subCard.Child;var subCheck=(CheckBox)((Grid)subBody.Children[2]).Children[0];subCheck.IsChecked=true;subCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));if(!parent.Done||!parent.Children.All(c=>c.Done))throw new Exception("子任务完成未联动主任务");
        var parentCheck=(CheckBox)((Grid)subBody.Children[0]).Children[0];parentCheck.IsChecked=false;parentCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));if(parent.Children.Any(c=>c.Done)||!object.ReferenceEquals(subCard,taskList.Children[2]))throw new Exception("主任务同步或原位更新失败");
        MoveChild(parent,parent.Children[0],1);if(parent.Children[1].Title!="收集资料")throw new Exception("子任务排序失败");MarkDirty();SaveBook();var nested=Storage.Read(path);if(nested.Days["2026-09-13"][1].Children[1].Note!="优先使用可靠来源")throw new Exception("子任务备注未保存");
        SwitchSection(1);SwitchDay(new DateTime(2026,9,16));Items.Clear();Items.Add(new Todo {Title="推进项目方案",Date="2026-09-16~2026-09-18",Note="周五前提交",Children=new List<Subtask>{new Subtask {Title="整理调研结论"},new Subtask {Title="完成草图"}}});RenderTasks();if(ScheduleDisplay(Items[0])!="09.16\n– 09.18")throw new Exception("周任务日期显示错误");SavePreview("weekly-preview.png");
        SwitchSection(0);SwitchDay(new DateTime(2026,9,13));RenderTasks();
        SavePreview("preview.png");
    }
    void SavePreview(string filename){TestRendering.Capture(this,Path.Combine(directory,filename));}
    public void VerifyHeadless(){ready=true;ApplyGlass(settings.Glass);SaveSettings();Verify();saveTimer.Stop();rollTimer.Stop();}
}
public class Program {
    [STAThread] public static int Main(string[] args){
        bool test=args.Length>0&&args[0]=="--self-test",preview=args.Length>0&&(args[0]=="--preview"||args[0]=="--bench");
        bool testDir=test&&args.Length>1&&args[1].StartsWith("--test-dir=",StringComparison.Ordinal);
        string data=test
            ?(testDir?args[1].Substring("--test-dir=".Length):Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data","selftest"))
            :(preview?args[1]:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data"));
        try{
            // A self-test writes dozens of throwaway files, including a before-batch.json that
            // would overwrite the real "undo" snapshot. Refuse to run next to a live notebook:
            // the check covers both "data\tasks.json" and "tasks.json" beside the program, so
            // a test can never be pointed at the folder that holds the real data.
            if(test&&!testDir) {
                string beside=AppDomain.CurrentDomain.BaseDirectory;
                string[] live={Path.Combine(beside,"data","tasks.json"),Path.Combine(beside,"tasks.json")};
                foreach(string candidate in live) if(File.Exists(candidate)) {
                    Console.Error.WriteLine("检测到真实数据，已停止自测以免覆盖："+candidate);
                    return 2;
                }
            }
            bool created;using(var mutex=new System.Threading.Mutex(true,test||preview?"Local\\GlassTodoTest":"Local\\GlassTodoDesktop-761A44",out created)){
                if(!created){Forms.MessageBox.Show("玻璃清单已经运行，可从右下角托盘图标显示。");return 0;}
                System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;Forms.Application.EnableVisualStyles();var app=new Application();var window=new GlassWidget(data,test||preview);if(preview)window.ShowInTaskbar=true;
                if(test){try{window.VerifyHeadless();File.WriteAllText(Path.Combine(data,"test-result.txt"),"PASS: fault-tolerant loading (malformed date keys isolated with original text kept in a recovery dossier, missing titles repaired, unrelated JSON still refused); aggregated unfinished view across daily/weekly/monthly with jump-back and empty state; task import with one-level subtasks and notes; three-state status on daily/weekly/monthly; period clearing used by the standalone 清空 tool; habits; monthly cleanup that trims tasks and check-ins only; monthly reflection (one entry per yyyy-MM, per-point editing, month navigation, pasted heading filing, permanent across cleanup, never touched by the cleanup plan); clipboard writes retried against a locked clipboard; compact layout and restore; top/bottom and divider drag resizing with restart persistence; complete ZIP and JSON migration; detached UI layout. No desktop window activated.");}catch(Exception ex){File.WriteAllText(Path.Combine(data,"test-result.txt"),ex.ToString());Environment.ExitCode=1;}window.Close();return Environment.ExitCode;}
                if(args.Length>0&&args[0]=="--bench")window.Loaded+=(s,e)=>{var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(15)};timer.Tick+=(a,b)=>{timer.Stop();var p=System.Diagnostics.Process.GetCurrentProcess();File.WriteAllText(Path.Combine(data,"metrics.json"),Storage.Json.Serialize(new {WorkingMB=p.WorkingSet64/1048576.0,PrivateMB=p.PrivateMemorySize64/1048576.0,CPUSeconds=p.TotalProcessorTime.TotalSeconds}));window.Close();};timer.Start();};
                app.Run(window);return Environment.ExitCode;
            }
        }catch(Exception ex){if(test){Directory.CreateDirectory(data);File.WriteAllText(Path.Combine(data,"test-result.txt"),ex.ToString());}else Forms.MessageBox.Show(ex.Message,"今日清单无法启动");return 1;}
    }
}
