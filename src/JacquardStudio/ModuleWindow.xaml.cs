using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using Microsoft.Win32;

namespace JacquardStudio;

public partial class ModuleWindow : Wpf.Ui.Controls.FluentWindow
{
    private ModuleGraph graph = new();
    private readonly Dictionary<Guid, Border> cards = new();
    private readonly Dictionary<Guid, Shape> nodeShapes = new();
    private readonly HashSet<Guid> failedNodes = new();
    private readonly HashSet<ModuleKind> favorites = new();
    private readonly HashSet<string> collapsedModuleGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid,(string? Payload,string? Reason)> imagePayloadValidationCache = new();
    private readonly List<FrameworkElement> inspectorResultItems = new();
    private const double NodeDiameter=124;
    private const double NodeVisualWidth=258;
    private const double NodeGlyphColumnWidth=96;
    private const double NodeIconScale=.8;
    private const double NodeIconSize=76*NodeIconScale;
    private const double WireInsertOffset=24;
    private const double WireRouteClearance=8;
    private const double WireCornerRadius=8;
    private const string SoftwareOwnerDisplay="میرخلیلی";
    private Rect? wireBounds;
    private enum WireSide { Left, Top, Right, Bottom }
    private readonly record struct WireAttachment(WireSide SourceSide,WireSide TargetSide,Point Start,Point End);
    private readonly record struct RoutedWire(PathGeometry Geometry,Point End,Vector EndTangent,Point InsertCenter);
    private static Rect NodeShapeBounds(ModuleNode node)=>new(node.X+(NodeGlyphColumnWidth-NodeIconSize)/2,node.Y+(NodeDiameter-NodeIconSize)/2,NodeIconSize,NodeIconSize);
    private static Rect NodeDescriptionBounds(ModuleNode node)=>new(node.X+NodeGlyphColumnWidth,node.Y,NodeVisualWidth-NodeGlyphColumnWidth,NodeDiameter);
    private static Rect NodeBounds(ModuleNode node)=>new(node.X,node.Y,NodeVisualWidth,NodeDiameter);
    private static double PortOffset(int index,int count)
    {
        if(count<=1)return 0;
        double flatHalfWidth=NodeIconSize/2-15*NodeIconScale;
        return (index-(count-1)/2.0)*(2*flatHalfWidth/(count-1));
    }
    private IReadOnlyDictionary<Guid,ModuleValue> results = new Dictionary<Guid,ModuleValue>();
    private Guid? selected, connecting, dragging;
    private ModuleEdge? selectedWire;
    private Point libraryDragStart;
    private bool panning; private Point panOrigin; private double panX, panY;
    private bool drawingFrame; private Point? frameStart; private Border? framePreview;
    private Point dragStart; private double dragX, dragY, zoom = 1;
    private bool dirty, busy, closing;
    private string? projectPath, projectPassword;
    private bool openedWithRecovery;
    private UserPreferences preferences = new();
    private string advisorEndpoint=AiDesignAdvisor.DefaultBaseUrl, advisorModel="";
    private string? advisorKey;
    private string? acceptedDrag;
    private readonly WeaveBank bank = new();
    private readonly WorkflowPresetStore workflowPresetStore = new();
    private static readonly (ModuleKind kind, string name, string subtitle)[] Types = {
        (ModuleKind.ExportData,"خروجی تصویر و جدول","ذخیرهٔ نقش و جدول رنگ"),
        (ModuleKind.BinaryLoad,"بارگذاری فایل ماشین","ورود نقشهٔ دودویی"),
        (ModuleKind.BinaryConvert,"تبدیل سیاه‌وسفید","ساخت نقشهٔ دودویی"),
        (ModuleKind.SeamCheck,"بررسی درز راپورت","تحلیل پیوستگی لبه‌ها"),
        (ModuleKind.Compare,"مقایسه دو طرح","نمایش اختلاف نسخه‌ها"),
        (ModuleKind.QualityCheck,"کنترل کیفیت نقشه","بازبینی پیش از خروجی"),
        (ModuleKind.Load,"طرح نقشه‌بیتی","ورود تصویر و صفحه"),
        (ModuleKind.VectorLoad,"بارگذاری طرح برداری","ورود SVG و PDF"),
        (ModuleKind.VectorDesign,"استودیو طراحی برداری","ویرایش مسیر و لایه"),
        (ModuleKind.MachineDefinition,"تعریف ماشین","پروفایل ماشین پروژه"),
        (ModuleKind.DesignIdentity,"شناسنامه طرح","مشخصات و یادداشت‌ها"),
        // Kept only to display and evaluate cached results in projects saved by older versions.
        (ModuleKind.AiEdit,"خروجی تصویری ذخیره‌شده","سازگاری با پروژه‌های قدیمی؛ بدون درخواست شبکه"),
        (ModuleKind.AiAdvisor,"مشاور هوشمند ژاکارد","پیشنهاد متنی با FCC محلی"),
        (ModuleKind.DesignEditor,"طراحی و ویرایش طرح","ویرایش پیکسلی و لایه‌ای"),
        (ModuleKind.Crop,"برش طرح","تنظیم قاب و راپورت"),
        (ModuleKind.Repeat,"راپورت‌بندی","تکرار و جابه‌جایی نقش"),
        (ModuleKind.Report,"گزارش","خلاصهٔ پروژه و خروجی PDF"),
        (ModuleKind.Resize,"تغییر اندازه","تنظیم ابعاد تصویر"),
        (ModuleKind.Colors,"مدیریت رنگ","ساخت و کاهش پالت"),
        (ModuleKind.Weaves,"بانک بافت پروژه","بافت‌های ذخیره‌شده"),
        (ModuleKind.CreateWeave,"ساخت بافت","رسم شبکهٔ تار و پود"),
        (ModuleKind.ApplyWeaves,"بافت‌ریزی رنگ‌ها","تخصیص بافت به پالت"),
        (ModuleKind.AutoWeaves,"بافت‌ریزی خودکار","نگاشت چندرنگ و بافت"),
        (ModuleKind.Selvedge,"کناره","تعریف بافت کناره‌ها"),
        (ModuleKind.Floats,"فلوت‌گیری","تحلیل طول شناوری"),
        (ModuleKind.Tension,"تحلیل کشش","نمایش اختلاف نسبی تار"),
        (ModuleKind.Weft,"پودگذاری","توالی و فرمان پود"),
        (ModuleKind.Simulation,"شبیه‌سازی پارچه","پیش‌نمایش نخ و بافت"),
        (ModuleKind.Machine,"خروجی ماشین","ساخت فایل نقشهٔ ماشین"),
        (ModuleKind.PeriodicFloats,"فلوت در راپورت مستقیم","تحلیل مرز تکرار"),
        (ModuleKind.MatchPalette,"تطبیق پالت مرجع","نگاشت رنگ به مرجع"),
        (ModuleKind.RectangleMask,"ماسک مستطیلی","ساخت محدودهٔ انتخاب"),
        (ModuleKind.ApplyMask,"اعمال ماسک","ترکیب ماسک و تصویر"),
        (ModuleKind.BlankDesign,"بوم طرح خالی","شروع طراحی از صفر")
    };
    private static readonly (ModuleKind kind, string name, string subtitle)[] AvailableTypes = Types.Where(type=>type.kind!=ModuleKind.AiEdit).ToArray();
    private static (ModuleKind kind, string name, string subtitle) Spec(ModuleKind kind) => Types.Single(t => t.kind == kind);
    private static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    private static Brush ResourceBrush(string key) => (Brush)Application.Current.FindResource(key);
    private static Brush NodeBackground(ModuleKind kind) => ResourceBrush(IsSource(kind) ? SourceBackgroundKey(kind) : "GraphNode");
    private static string SourceBackgroundKey(ModuleKind kind) => kind switch
    {
        ModuleKind.Load or ModuleKind.VectorLoad or ModuleKind.BinaryLoad => "GraphSourceImage",
        ModuleKind.Weaves or ModuleKind.CreateWeave => "GraphSourceWeave",
        ModuleKind.BlankDesign => "GraphSourceBlank",
        ModuleKind.VectorDesign => "GraphSourceDesign",
        ModuleKind.MachineDefinition => "GraphSourceMachine",
        _ => "GraphSourceDefault"
    };
    private static bool IsSource(ModuleKind kind) => ModuleGraph.Inputs(kind).Count == 0;
    private static string ModuleGroup(ModuleKind kind) => kind switch
    {
        ModuleKind.Load or ModuleKind.VectorLoad or ModuleKind.BinaryLoad or ModuleKind.BinaryConvert or ModuleKind.BlankDesign or ModuleKind.Resize or ModuleKind.Crop => "ورودی و آماده‌سازی",
        ModuleKind.DesignEditor or ModuleKind.VectorDesign or ModuleKind.AiEdit or ModuleKind.AiAdvisor or ModuleKind.Colors or ModuleKind.MatchPalette or ModuleKind.Compare or ModuleKind.Repeat or ModuleKind.RectangleMask or ModuleKind.ApplyMask => "طراحی و رنگ",
        ModuleKind.Weaves or ModuleKind.CreateWeave or ModuleKind.ApplyWeaves or ModuleKind.AutoWeaves or ModuleKind.Selvedge or ModuleKind.Weft => "ساخت و تنظیم بافت",
        ModuleKind.Floats or ModuleKind.PeriodicFloats or ModuleKind.Tension or ModuleKind.SeamCheck or ModuleKind.QualityCheck => "تحلیل و کنترل",
        _ => "ماشین و خروجی"
    };
    private static readonly string[] ModuleGroupOrder = { "ورودی و آماده‌سازی", "طراحی و رنگ", "ساخت و تنظیم بافت", "تحلیل و کنترل", "ماشین و خروجی" };
    private static Brush NodeForeground(ModuleKind kind) => ResourceBrush("PrimaryText");
    public ModuleWindow()
    {
        InitializeComponent();
        GraphScroll.SizeChanged+=(_,_)=>ResizeGraphCanvasToContent();
        ModuleLibraryScroll.SizeChanged+=(_,_)=>{UpdateModuleTileSizes();UpdateLibraryScrollButtons();};
        AlertAnimations.Click+=(_,_)=>RenderSelection();
        preferences=UserPreferences.Load();
        foreach(string item in preferences.FavoriteModules) if(Enum.TryParse(item,out ModuleKind kind) && Enum.IsDefined(kind))favorites.Add(kind);
        advisorEndpoint=preferences.AiAdvisorEndpoint; advisorModel=preferences.AiAdvisorModel;
        ThemeManager.Apply(preferences.Theme,false);
        RefreshWorkspaceToolIcons();
        BuildLibrary(); CreateDefaultGraph(); dirty = false; RenderGraph(); Inspect(); UpdateTitle();
        Loaded+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>{ResizeGraphCanvasToContent();UpdateNavigationScrollButtons();UpdateLibraryScrollButtons();}),System.Windows.Threading.DispatcherPriority.Loaded);
        ThemeManager.Changed += OnThemeChanged; Closed += (_,_) => ThemeManager.Changed -= OnThemeChanged;
    }
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left)return;
        if(e.ClickCount==2){ToggleMaximize();return;}
        if(e.ButtonState==MouseButtonState.Pressed)DragMove();
    }
    private void TitleBar_MouseRightButtonUp(object sender, MouseButtonEventArgs e) => SystemCommands.ShowSystemMenu(this,PointToScreen(e.GetPosition(this)));
    private void ToggleMaximize() { if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this); }
    private void CloseWindow_Click(object sender,RoutedEventArgs e) => SystemCommands.CloseWindow(this);
    private void MaximizeWindow_Click(object sender,RoutedEventArgs e) => ToggleMaximize();
    private void MinimizeWindow_Click(object sender,RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void NavigationRail_ScrollChanged(object sender,ScrollChangedEventArgs e) => UpdateNavigationScrollButtons();
    private void ModuleLibrary_ScrollChanged(object sender,ScrollChangedEventArgs e) => UpdateLibraryScrollButtons();
    private void GraphScroll_ScrollChanged(object sender,ScrollChangedEventArgs e) => ResizeGraphCanvasToContent();
    private void UpdateNavigationScrollButtons()
    {
        if(!IsInitialized)return;
        NavigationScrollUpButton.Visibility=NavigationScrollViewer.VerticalOffset>1 ? Visibility.Visible : Visibility.Hidden;
        NavigationScrollDownButton.Visibility=NavigationScrollViewer.VerticalOffset<NavigationScrollViewer.ScrollableHeight-1 ? Visibility.Visible : Visibility.Hidden;
    }
    private void UpdateLibraryScrollButtons()
    {
        if(!IsInitialized)return;
        UpdateModuleTileSizes();
        LibraryScrollUpButton.Visibility=ModuleLibraryScroll.VerticalOffset>1 ? Visibility.Visible : Visibility.Hidden;
        LibraryScrollDownButton.Visibility=ModuleLibraryScroll.VerticalOffset<ModuleLibraryScroll.ScrollableHeight-1 ? Visibility.Visible : Visibility.Hidden;
    }
    private void UpdateModuleTileSizes()
    {
        if(!IsInitialized)return;
        double available=ModuleLibraryScroll.ViewportWidth>1 ? ModuleLibraryScroll.ViewportWidth : ModuleLibraryScroll.ActualWidth;
        if(!double.IsFinite(available) || available<32)return;
        // Group headers span the library; module actions remain in evenly sized two-column tiles.
        double size=Math.Max(64,Math.Floor((available-16)/2));
        foreach(var card in Descendants(ModuleLibrary).OfType<Border>().Where(item=>Equals(item.Tag,"module-tile")))
        {
            if(Math.Abs(card.Width-size)>.5)card.Width=size;
            if(Math.Abs(card.Height-size)>.5)card.Height=size;
        }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var child=VisualTreeHelper.GetChild(root,i);
            yield return child;
            foreach(var nested in Descendants(child))yield return nested;
        }
    }
    private void NavigationScrollUp_Click(object sender,RoutedEventArgs e) => NavigationScrollViewer.ScrollToVerticalOffset(Math.Max(0,NavigationScrollViewer.VerticalOffset-96));
    private void NavigationScrollDown_Click(object sender,RoutedEventArgs e) => NavigationScrollViewer.ScrollToVerticalOffset(Math.Min(NavigationScrollViewer.ScrollableHeight,NavigationScrollViewer.VerticalOffset+96));
    private void LibraryScrollUp_Click(object sender,RoutedEventArgs e) => ModuleLibraryScroll.ScrollToVerticalOffset(Math.Max(0,ModuleLibraryScroll.VerticalOffset-280));
    private void LibraryScrollDown_Click(object sender,RoutedEventArgs e) => ModuleLibraryScroll.ScrollToVerticalOffset(Math.Min(ModuleLibraryScroll.ScrollableHeight,ModuleLibraryScroll.VerticalOffset+280));
    private void RefreshWorkspaceToolIcons()
    {
        void Set(Button button,string glyph,bool inverse=false)
        {
            var icon=StudioIconCatalog.CreateTool(glyph,20,ResourceBrush(inverse ? "AccentForeground" : "IconGlyph"));
            button.Content=icon;
            button.Foreground=ResourceBrush(inverse ? "AccentForeground" : "IconGlyph");
        }
        Set(NewRailButton,"new");Set(OpenRailButton,"open");Set(SaveRailButton,"save");Set(SaveAsRailButton,"save-as");
        Set(CheckUpdatesButton,"refresh");Set(RunRailButton,"run",true);Set(FitAllRailButton,"fit");Set(AddTextRailButton,"text");
        Set(AddFrameRailButton,"rect");Set(ArrangeRailButton,"grid");Set(PresetRailButton,"connect");
        Set(CustomPresetsRailButton,"favorites");Set(ClearAllRailButton,"delete");Set(ZoomOutRailButton,"zoom-out");
        Set(ZoomInRailButton,"zoom-in");Set(DeleteRailButton,"delete");Set(LibraryRailButton,"layers");Set(InspectorRailButton,"sliders");
        Set(SettingsRailButton,"settings");Set(HelpRailButton,"help");Set(AboutRailButton,"help");
        AlertAnimations.Content=StudioIconCatalog.CreateTool("warnings",19,ResourceBrush("IconGlyph"));
    }
    private void RefreshSettingsIcon() => RefreshWorkspaceToolIcons();
    private void Settings_Click(object sender,RoutedEventArgs e) { if(busy)return; var window=new SettingsWindow(preferences,AvailableTypes.Select(t=>(t.kind,t.name))) {Owner=this}; if(window.ShowDialog()==true) {preferences=window.Result;ThemeManager.Apply(preferences.Theme,true);BuildLibrary();} }
    private void Guide_Click(object sender,RoutedEventArgs e) { if(!busy) new GraphGuideWindow {Owner=this}.ShowDialog(); }
    private async void CheckUpdates_Click(object sender,RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled=false;
        try { await ReleaseUpdater.CheckForUpdatesAsync(this,manual:true); }
        finally { if(IsLoaded)CheckUpdatesButton.IsEnabled=true; }
    }
    private void About_Click(object sender,RoutedEventArgs e) => new AboutWindow(false) {Owner=this}.ShowDialog();
    private void LibraryToggle_Click(object sender,RoutedEventArgs e)
    {
        bool open=LibraryPanel.Visibility==Visibility.Visible;
        LibraryPanel.Visibility=open ? Visibility.Collapsed : Visibility.Visible;
        LibraryColumn.Width=new GridLength(open ? 0 : 300);
        ResizeGraphCanvasToContent();
    }
    private void InspectorToggle_Click(object sender,RoutedEventArgs e)
    {
        bool open=InspectorPanel.Visibility==Visibility.Visible;
        InspectorPanel.Visibility=open ? Visibility.Collapsed : Visibility.Visible;
        InspectorColumn.Width=new GridLength(open ? 0 : 350);
        ResizeGraphCanvasToContent();
    }
    private void FitAll_Click(object sender,RoutedEventArgs e)
    {
        if(graph.Nodes.Count==0)return; double left=graph.Nodes.Min(n=>n.X), top=graph.Nodes.Min(n=>n.Y), right=graph.Nodes.Max(n=>n.X+NodeVisualWidth), bottom=graph.Nodes.Max(n=>n.Y+NodeDiameter);
        if(wireBounds is Rect routedBounds){left=Math.Min(left,routedBounds.Left);top=Math.Min(top,routedBounds.Top);right=Math.Max(right,routedBounds.Right);bottom=Math.Max(bottom,routedBounds.Bottom);}
        double vw=GraphScroll.ViewportWidth, vh=GraphScroll.ViewportHeight; if(vw<=0 || vh<=0)return;
        SetZoom(Math.Min((vw-50)/Math.Max(1,right-left),(vh-50)/Math.Max(1,bottom-top))); GraphScroll.UpdateLayout(); GraphScroll.ScrollToHorizontalOffset(Math.Max(0,(left+right)*zoom/2-vw/2)); GraphScroll.ScrollToVerticalOffset(Math.Max(0,(top+bottom)*zoom/2-vh/2));
    }
    private void ResizeGraphCanvasToContent()
    {
        if(!IsInitialized)return;
        double viewportWidth=GraphScroll.ViewportWidth>0 ? GraphScroll.ViewportWidth : GraphScroll.ActualWidth;
        double viewportHeight=GraphScroll.ViewportHeight>0 ? GraphScroll.ViewportHeight : GraphScroll.ActualHeight;
        if(!double.IsFinite(viewportWidth) || viewportWidth<0)viewportWidth=0;
        if(!double.IsFinite(viewportHeight) || viewportHeight<0)viewportHeight=0;
        double right=graph.Nodes.Select(n=>n.X+NodeVisualWidth)
            .Concat(graph.Annotations.Select(a=>a.X+a.Width)).DefaultIfEmpty(0).Max();
        double bottom=graph.Nodes.Select(n=>n.Y+NodeDiameter)
            .Concat(graph.Annotations.Select(a=>a.Y+a.Height)).DefaultIfEmpty(0).Max();
        if(wireBounds is Rect routedBounds){right=Math.Max(right,routedBounds.Right);bottom=Math.Max(bottom,routedBounds.Bottom);}
        double width=Math.Max(1,Math.Max(right,viewportWidth/zoom));
        double height=Math.Max(1,Math.Max(bottom,viewportHeight/zoom));
        if(Math.Abs(GraphCanvas.Width-width)>.5)GraphCanvas.Width=width;
        if(Math.Abs(GraphCanvas.Height-height)>.5)GraphCanvas.Height=height;
        if(Math.Abs(NodeLayer.Width-width)>.5)NodeLayer.Width=width;
        if(Math.Abs(WireLayer.Width-width)>.5)WireLayer.Width=width;
        if(Math.Abs(AnnotationLayer.Width-width)>.5)AnnotationLayer.Width=width;
        if(Math.Abs(NodeLayer.Height-height)>.5)NodeLayer.Height=height;
        if(Math.Abs(WireLayer.Height-height)>.5)WireLayer.Height=height;
        if(Math.Abs(AnnotationLayer.Height-height)>.5)AnnotationLayer.Height=height;
    }
    private void ConfigureFcc()
    {
        var dialog=new Window
        {
            Title="اتصال هوش مصنوعی به FCC",
            Width=640,
            Height=650,
            MinWidth=560,
            MinHeight=520,
            Owner=this,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            FlowDirection=FlowDirection.RightToLeft
        };
        dialog.SetResourceReference(BackgroundProperty,"Surface");
        dialog.SetResourceReference(ForegroundProperty,"PrimaryText");
        var root=new DockPanel {Margin=new Thickness(18)};
        var footer=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,12,0,0)};
        var save=new Button {Content="ذخیرهٔ تنظیمات FCC",Padding=new Thickness(16,8,16,8),Margin=new Thickness(4),IsDefault=true};
        var cancel=new Button {Content="انصراف",Padding=new Thickness(16,8,16,8),Margin=new Thickness(4),IsCancel=true};
        footer.Children.Add(save);footer.Children.Add(cancel);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var form=new StackPanel {Margin=new Thickness(2)};
        TextBlock Note(string text) => new() {Text=text,TextWrapping=TextWrapping.Wrap,Foreground=ResourceBrush("Muted"),Margin=new Thickness(4,3,4,8),FontSize=11};
        TextBox TextField(string value,bool technical=false) => new()
        {
            Text=value,
            FlowDirection=technical ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
            Padding=new Thickness(8,6,8,6),
            Margin=new Thickness(3,3,3,8),
            MinHeight=36,
            HorizontalAlignment=HorizontalAlignment.Stretch
        };
        void AddField(string label,Control input)
        {
            form.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(5,5,5,0)});
            form.Children.Add(input);
        }

        form.Children.Add(new TextBlock {Text="مشاور طراحی ژاکارد · FCC محلی",FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(4,5,4,3)});
        form.Children.Add(Note("این برنامه فقط به FCC در حال اجرا روی همین رایانه وصل می‌شود؛ FCC باید جداگانه نصب و اجرا شود. نشانی پایهٔ پیش‌فرض http://127.0.0.1:8082/v1 است و اتصال به سرویس راه‌دور پذیرفته نمی‌شود."));
        var advisorEndpointField=TextField(advisorEndpoint,true);AddField("نشانی پایهٔ FCC محلی (مثلاً http://127.0.0.1:8082/v1)",advisorEndpointField);
        var advisorModelField=new ComboBox {IsEditable=true,Text=advisorModel,FlowDirection=FlowDirection.LeftToRight,Padding=new Thickness(7),Margin=new Thickness(3,3,3,8),MinHeight=36};
        AddField("شناسهٔ مدل",advisorModelField);
        var advisorKeyField=new PasswordBox {Padding=new Thickness(8,6,8,6),Margin=new Thickness(3,3,3,8),MinHeight=36,MaxLength=4096};
        AddField("کلید این اجرا (خالی = متغیر FCC_API_KEY یا FCC محلی بدون کلید)",advisorKeyField);
        var discoverRow=new DockPanel {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(3,0,3,6)};
        var discover=new Button {Content="آزمایش FCC و دریافت مدل‌ها",Padding=new Thickness(12,6,12,6),MinHeight=34};
        var discoveryStatus=new TextBlock {Text="با زدن دکمه، اتصال محلی و GET /models آزمایش می‌شود.",Foreground=ResourceBrush("Muted"),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,8,0)};
        DockPanel.SetDock(discover,Dock.Right);discoverRow.Children.Add(discover);discoverRow.Children.Add(discoveryStatus);form.Children.Add(discoverRow);
        discover.Click+=async (_,_)=>
        {
            discover.IsEnabled=false;discoveryStatus.Text="در حال دریافت فهرست مدل‌ها از FCC…";
            try
            {
                var models=await AiDesignAdvisor.ListModelsAsync(advisorEndpointField.Text,SecretOrEnvironment(advisorKeyField,"FCC_API_KEY"));
                advisorModelField.ItemsSource=models;
                if(string.IsNullOrWhiteSpace(advisorModelField.Text) && models.Count>0)advisorModelField.Text=models[0];
                discoveryStatus.Text=models.Count==0 ? "اتصال برقرار شد، اما FCC مدلی برنگرداند؛ شناسه را دستی وارد کنید." : $"اتصال موفق است؛ {models.Count} مدل در دسترس است.";
            }
            catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
            {
                discoveryStatus.Text="دریافت مدل‌ها ناموفق بود: "+ex.Message;
            }
            finally {discover.IsEnabled=true;}
        };
        form.Children.Add(Note("پرامپت، و در صورت اتصال، تصویر فقط پس از تأیید جداگانه به FCC محلی فرستاده می‌شوند. اگر FCC به provider ابری متصل باشد، آن provider ممکن است این داده‌ها را دریافت کند؛ سیاست داده و هزینهٔ FCC را بررسی کنید. خروجی پیشنهاد متنی است، نه فایل ماشین یا تأیید صنعتی."));
        var scroll=new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        root.Children.Add(scroll);dialog.Content=root;
        save.Click+=(_,_)=>
        {
            try
            {
                Uri endpoint=AiDesignAdvisor.ValidateBaseUrl(advisorEndpointField.Text);
                string advisorModelValue=advisorModelField.Text.Trim();
                if(advisorModelValue.Length>200)throw new ArgumentException("شناسهٔ مدل مشاور بیش از ۲۰۰ نویسه است.");
                advisorEndpoint=endpoint.ToString();advisorModel=advisorModelValue;advisorKey=string.IsNullOrWhiteSpace(advisorKeyField.Password)?null:advisorKeyField.Password;
                preferences.AiAdvisorEndpoint=advisorEndpoint;preferences.AiAdvisorModel=advisorModel;
                preferences.Save();
                dialog.DialogResult=true;
            }
            catch(Exception ex) when(ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                StudioDialogs.Show(dialog,ex.Message,"تنظیم FCC",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        };
        dialog.ShowDialog();
    }
    private static string? SecretOrEnvironment(PasswordBox control,string variable)
    {
        string secret=control.Password;
        return string.IsNullOrWhiteSpace(secret) ? Environment.GetEnvironmentVariable(variable) : secret;
    }
    private void OnThemeChanged(object? sender, EventArgs e) { RefreshSettingsIcon(); BuildLibrary(); RenderGraph(); }
    private void ModuleSearchBox_TextChanged(object sender,TextChangedEventArgs e) => BuildLibrary();
    private void BuildLibrary()
    {
        ModuleLibrary.Children.Clear();
        string query=ModuleSearchBox?.Text?.Trim() ?? "";
        var visibleTypes=AvailableTypes.Where(type=>!preferences.HiddenModules.Contains(type.kind.ToString()) &&
            (query.Length==0 || type.name.Contains(query,StringComparison.CurrentCultureIgnoreCase) || type.subtitle.Contains(query,StringComparison.OrdinalIgnoreCase) || ModuleGroup(type.kind).Contains(query,StringComparison.CurrentCultureIgnoreCase))).ToArray();
        if(visibleTypes.Length==0)
        {
            ModuleLibrary.Children.Add(new TextBlock
            {
                Text=query.Length==0 ? "همهٔ ماژول‌ها در تنظیمات پنهان شده‌اند." : "ماژولی با این جست‌وجو پیدا نشد.",
                TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Foreground=ResourceBrush("Muted"),
                Margin=new Thickness(12,22,12,12),FontSize=11
            });
        }
        else
        {
            var favoriteTypes=visibleTypes.Where(type=>favorites.Contains(type.kind)).ToArray();
            AddLibraryGroup("نشان‌شده‌ها",favoriteTypes,query);
            foreach(string group in ModuleGroupOrder)
            {
                var entries=visibleTypes.Where(type=>!favorites.Contains(type.kind) && ModuleGroup(type.kind)==group).ToArray();
                AddLibraryGroup(group,entries,query);
            }
        }
        Dispatcher.BeginInvoke(new Action(()=>{UpdateModuleTileSizes();UpdateLibraryScrollButtons();}),System.Windows.Threading.DispatcherPriority.Loaded);
    }
    private void AddLibraryGroup(string groupTitle,(ModuleKind kind,string name,string subtitle)[] entries,string query)
    {
        if(entries.Length==0)return;
        bool collapsed=query.Length==0 && collapsedModuleGroups.Contains(groupTitle);
        var title=new TextBlock
        {
            Text=groupTitle,
            FontSize=12,
            FontWeight=FontWeights.SemiBold,
            Foreground=ResourceBrush("PrimaryText"),
            VerticalAlignment=VerticalAlignment.Center
        };
        var count=new TextBlock
        {
            Text=entries.Length.ToString(),
            FontSize=10,
            Foreground=ResourceBrush("Muted"),
            VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(8,0,0,0)
        };
        var disclosure=new TextBlock
        {
            Text=collapsed ? "＋" : "−",
            FontSize=14,
            FontWeight=FontWeights.Bold,
            Foreground=ResourceBrush("Accent"),
            VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,5,0)
        };
        var headerContent=new DockPanel {FlowDirection=FlowDirection.RightToLeft};
        DockPanel.SetDock(disclosure,Dock.Right);headerContent.Children.Add(disclosure);
        DockPanel.SetDock(count,Dock.Left);headerContent.Children.Add(count);
        headerContent.Children.Add(title);
        var header=new Button
        {
            Content=headerContent,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Padding=new Thickness(9,7,9,7),
            Margin=new Thickness(2,8,2,3),
            MinHeight=36,
            Background=ResourceBrush("GraphHeader"),
            BorderBrush=ResourceBrush("Border"),
            BorderThickness=new Thickness(1),
            Cursor=Cursors.Hand,
            ToolTip="جمع یا بازکردن گروه ماژول‌ها"
        };
        System.Windows.Automation.AutomationProperties.SetName(header,"گروه "+groupTitle+"، "+entries.Length+" ماژول");
        header.Click+=(_,_)=>
        {
            if(collapsedModuleGroups.Contains(groupTitle))collapsedModuleGroups.Remove(groupTitle);
            else collapsedModuleGroups.Add(groupTitle);
            BuildLibrary();
        };
        ModuleLibrary.Children.Add(header);
        if(collapsed)return;
        var tiles=new UniformGrid {Columns=2,FlowDirection=FlowDirection.RightToLeft};
        foreach(var entry in entries)tiles.Children.Add(BuildLibraryTile(entry));
        ModuleLibrary.Children.Add(tiles);
    }
    private Border BuildLibraryTile((ModuleKind kind,string name,string subtitle) type)
    {
        ModuleKind kind=type.kind;
        bool wasDragged=false;
        bool isFavorite=favorites.Contains(kind);
        var tile=new Border
        {
            Tag="module-tile",
            Width=128,
            Height=128,
            Margin=new Thickness(4),
            Background=ResourceBrush("GraphNode"),
            BorderBrush=ResourceBrush("Border"),
            BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(12),
            ClipToBounds=true,
            SnapsToDevicePixels=true
        };
        var surface=new Grid {FlowDirection=FlowDirection.LeftToRight,ClipToBounds=true};
        var content=new StackPanel
        {
            VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Stretch,
            FlowDirection=FlowDirection.RightToLeft,
            IsHitTestVisible=false,
            Margin=new Thickness(3,10,3,3)
        };
        content.Children.Add(ModuleIcons.Create(kind,40));
        content.Children.Add(new TextBlock
        {
            Text=type.name,
            FontSize=12,
            FontWeight=FontWeights.SemiBold,
            Foreground=ResourceBrush("PrimaryText"),
            TextAlignment=TextAlignment.Center,
            TextWrapping=TextWrapping.Wrap,
            MaxHeight=40,
            TextTrimming=TextTrimming.CharacterEllipsis,
            Margin=new Thickness(1,6,1,0)
        });
        var addButton=new Button
        {
            Content=content,
            Style=(Style)FindResource("ModuleTileButton"),
            Background=Brushes.Transparent,
            BorderBrush=Brushes.Transparent,
            BorderThickness=new Thickness(0),
            FlowDirection=FlowDirection.LeftToRight,
            ToolTip="کلیک یا کشیدن برای افزودن «"+type.name+"» · "+type.subtitle,
            Tag=kind
        };
        System.Windows.Automation.AutomationProperties.SetName(addButton,"افزودن "+type.name);
        addButton.MouseEnter+=(_,_)=>{tile.Background=ResourceBrush("ButtonBackground");tile.BorderBrush=ResourceBrush("Accent");};
        addButton.MouseLeave+=(_,_)=>{tile.Background=ResourceBrush("GraphNode");tile.BorderBrush=ResourceBrush("Border");};
        addButton.Click+=(_,_)=>{if(wasDragged)return;if(!busy)AddModule(kind,60+(graph.Nodes.Count%4)*300,80+(graph.Nodes.Count/4)*170);};
        addButton.PreviewMouseLeftButtonDown+=(_,e)=>{wasDragged=false;libraryDragStart=e.GetPosition(addButton);};
        addButton.PreviewMouseMove+=(_,e)=>
        {
            if(busy || wasDragged || e.LeftButton!=MouseButtonState.Pressed)return;
            var p=e.GetPosition(addButton);
            if(Math.Abs(p.X-libraryDragStart.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-libraryDragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            wasDragged=true;addButton.ReleaseMouseCapture();
            var data=new DataObject("JacquardModuleKind",kind.ToString());data.SetData("JacquardDragToken",Guid.NewGuid().ToString());
            DragDrop.DoDragDrop(addButton,data,DragDropEffects.Copy);e.Handled=true;
        };
        surface.Children.Add(addButton);

        var help=new Button
        {
            Content=StudioIconCatalog.CreateTool("help",15,ResourceBrush("IconGlyph")),
            Style=(Style)FindResource("ModuleCornerButton"),
            Width=26,Height=26,Margin=new Thickness(5),
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            ToolTip="راهنمای "+type.name
        };
        System.Windows.Automation.AutomationProperties.SetName(help,"راهنمای "+type.name);
        help.Click+=(_,e)=>{e.Handled=true;ShowModuleHelp(kind);};
        Panel.SetZIndex(help,2);surface.Children.Add(help);

        var favorite=new Button
        {
            Content=StudioIconCatalog.CreateTool("favorites",15,ResourceBrush(isFavorite ? "Accent" : "Muted")),
            Style=(Style)FindResource("ModuleCornerButton"),
            Width=26,Height=26,Margin=new Thickness(5),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,
            Background=isFavorite ? ResourceBrush("GraphSelectedItem") : ResourceBrush("HeaderBackground"),
            ToolTip=isFavorite ? "حذف از نشان‌شده‌ها" : "افزودن به نشان‌شده‌ها"
        };
        System.Windows.Automation.AutomationProperties.SetName(favorite,isFavorite ? "حذف "+type.name+" از نشان‌شده‌ها" : "افزودن "+type.name+" به نشان‌شده‌ها");
        favorite.Click+=(_,e)=>{e.Handled=true;ToggleFavorite(kind);};
        Panel.SetZIndex(favorite,2);surface.Children.Add(favorite);

        if(kind==ModuleKind.AiAdvisor)
        {
            var configure=new Button
            {
                Content=StudioIconCatalog.CreateTool("settings",15,ResourceBrush("IconGlyph")),
                Style=(Style)FindResource("ModuleCornerButton"),
                Width=26,Height=26,Margin=new Thickness(5),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
                ToolTip="تنظیم اتصال FCC"
            };
            System.Windows.Automation.AutomationProperties.SetName(configure,"تنظیم اتصال FCC");
            configure.Click+=(_,e)=>{e.Handled=true;if(!busy)ConfigureFcc();};
            Panel.SetZIndex(configure,2);surface.Children.Add(configure);
        }
        tile.Child=surface;
        return tile;
    }
    private void ToggleFavorite(ModuleKind kind)
    {
        bool wasFavorite=favorites.Contains(kind);
        try
        {
            if(wasFavorite)favorites.Remove(kind);else favorites.Add(kind);
            preferences.FavoriteModules=favorites.Select(item=>item.ToString()).OrderBy(item=>item,StringComparer.Ordinal).ToList();
            preferences.Save();
            BuildLibrary();
            Status.Text=wasFavorite ? "ماژول از نشان‌شده‌ها حذف شد." : "ماژول به نشان‌شده‌ها افزوده شد.";
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            if(wasFavorite)favorites.Add(kind);else favorites.Remove(kind);
            preferences.FavoriteModules=favorites.Select(item=>item.ToString()).OrderBy(item=>item,StringComparer.Ordinal).ToList();
            BuildLibrary();
            StudioDialogs.Show(this,"ذخیرهٔ نشان‌شده‌ها ممکن نشد. "+ex.Message,"تنظیمات",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
    private void AddModule(ModuleKind kind, double x, double y)
    {
        try { var node=graph.Add(kind,Math.Clamp(x,0,10000),Math.Clamp(y,0,10000)); selected=node.Id; Changed(); RenderGraph(); Status.Text="ماژول افزوده شد؛ برای تنظیمات دوبار کلیک کنید."; }
        catch(ArgumentException ex) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); }
    }
    private void GraphCanvas_DragOver(object sender, DragEventArgs e) { e.Effects = !busy && e.Data.GetDataPresent("JacquardModuleKind") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled=true; }
    private void GraphCanvas_Drop(object sender, DragEventArgs e)
    {
        if (!busy && e.Data.GetData("JacquardModuleKind") is string text && Enum.TryParse<ModuleKind>(text,out var kind) && Enum.IsDefined(kind)) { string? token=e.Data.GetData("JacquardDragToken") as string; if(token is not null && token!=acceptedDrag) {acceptedDrag=token; var p=e.GetPosition(NodeLayer); AddModule(kind,p.X-NodeVisualWidth/2,p.Y-NodeDiameter/2);} } e.Handled=true;
    }
    private void ShowModuleHelp(ModuleKind kind)
    {
        string text = kind switch {
            ModuleKind.ExportData => "تصویر یا نقشه را متصل و به PNG، BMP یا TIFF صادر کنید؛ برای جدول CSV پالت را نیز وصل کنید.",
            ModuleKind.BinaryLoad => "تصویر مات سیاه‌وسفید یا JC5 پشتیبانی‌شده را بارگذاری و خروجی نقشه را به فلوت یا پودگذاری وصل کنید.",
            ModuleKind.BinaryConvert => "آستانه و وارونگی را تعیین و تصویر مات را به نقشه سیاه‌وسفید تبدیل کنید.",
            ModuleKind.SeamCheck => "لبه‌های مقابل تصویر را مقایسه می‌کند؛ اختلاف صفر تضمین زیبایی راپورت نیست.",
            ModuleKind.Compare => "دو تصویر یا دو نقشه هم‌اندازه را مقایسه و نقاط متفاوت را قرمز نمایش می‌دهد.",
            ModuleKind.QualityCheck => "دودویی بودن نقشه و در صورت اتصال، عرض ماشین را بررسی می‌کند؛ تأیید صنعتی نیست.",
            ModuleKind.Load => "تصویر نقشه‌بیتی از جمله TIFF و GIF را انتخاب کنید و در فایل چندصفحه‌ای صفحه مورد نظر را برگزینید.",
            ModuleKind.VectorLoad => "فایل SVG، PDF یا AI سازگار با PDF را انتخاب کنید؛ منبع برداری در پروژه حفظ و هنگام تغییر اندازه دوباره رسم می‌شود.",
            ModuleKind.VectorDesign => "استودیوی مستقل طراحی SVG را باز کنید؛ منحنی‌های بزیه و گره‌ها، لایه‌ها، شکل‌ها و خروجی PNG/SVG را ویرایش کنید.",
            ModuleKind.MachineDefinition => "تعداد زه و شروع طرح و پود را تعیین و خروجی را به ورودی ماشین پودگذاری وصل کنید. برند به تنهایی قالب و قطبیت دستگاه را مشخص نمی‌کند.",
            ModuleKind.DesignIdentity => "فیلدهای عنوان و متن دلخواه را وارد کرده و به گزارش متصل کنید.",
            ModuleKind.AiEdit => "این گرهٔ قدیمی فقط برای نمایش نتیجهٔ ذخیره‌شده در پروژه‌های قبلی باقی مانده است؛ تولید تصویر بیرونی غیرفعال است. برای پیشنهاد تازه از مشاور FCC استفاده کنید.",
            ModuleKind.AiAdvisor => "پرامپت قابل‌ویرایش است و تصویر ورودی اختیاری است؛ هر درخواست پس از تأیید به FCC محلی فرستاده می‌شود. پیشنهاد باید توسط طراح بازبینی شود و خروجی ماشین نیست.",
            ModuleKind.AutoWeaves => "چند رنگ و چند بافت را انتخاب کنید؛ به ترتیب فهرست، جفت‌های یک‌به‌یک اختصاص می‌یابند و رنگ‌های باقی‌مانده نمایش داده می‌شوند.",
            ModuleKind.BlankDesign => "یک بوم رنگی با عرض و ارتفاع انتخابی بسازید و به ویرایشگر طرح وصل کنید.",
            ModuleKind.DesignEditor => "ویرایش پیکسلی با لایه، قلم، اشکال، انتخاب آزاد و مستطیلی، کپی، جابه‌جایی، کانتور و تصویر مرجع برای Tracing. با تغییر ورودی ویرایش باید دوباره تأیید شود.",
            ModuleKind.Crop => "ابتدا جهت حذف را انتخاب کنید؛ با کلیک روی پیکسل مرزی بخش آن سمت حذف می‌شود و پیکسل انتخاب‌شده باقی می‌ماند. ورودی تصویر است.",
            ModuleKind.Repeat => "طرح با تعداد ستون و ردیف انتخابی تکرار می‌شود. نیم‌عرض ردیف‌ها را و نیم‌طول ستون‌ها را به اندازه نصف طرح جابه‌جا می‌کند.",
            ModuleKind.Report => "خروجی چند ماژول را به ورودی گزارش وصل کنید. پیش‌نمایش، چاپ و ذخیره PDF هر ماژول را نمایش می‌دهد. حداکثر ۱۶ ورودی.",
            ModuleKind.Resize => "تصویر ورودی را با اندازه انتخابی تغییر می‌دهد. خروجی آن را به مدیریت رنگ متصل کنید.",
            ModuleKind.Colors => "پالت رنگ تصویر را می‌سازد و برای بافت‌ریزی آماده می‌کند.",
            ModuleKind.CreateWeave => "در طراح کامل بافت رسم کنید، از ابزارهای قطر، سرژه، پاناما و ساتین، بازگشت و نمای سه‌بعدی استفاده کنید و اعمال را بزنید. خروجی به ورودی بافت‌ریزی متصل می‌شود.",
            ModuleKind.Weaves => "چند بافت از بانک انتخاب کنید یا در شبکه بافت بسازید. این مجموعه همراه پروژه است.",
            ModuleKind.ApplyWeaves => "ورودی پالت و مجموعه بافت را متصل و برای هر رنگ یک بافت انتخاب کنید. خروجی نقشه سیاه‌وسفید است.",
            ModuleKind.Selvedge => "کناره و بافت چپ و راست را پیش از پودگذاری به نقشه اضافه می‌کند.",
            ModuleKind.RectangleMask => "مستطیل با مختصات صفرمبنا تعریف و ماسک سفید/سیاه به خروجی می‌دهد. عرض یا ارتفاع صفر یعنی تا انتهای تصویر.",
            ModuleKind.ApplyMask => "تصویر و ماسک هم‌اندازه را وصل کنید؛ خارج انتخاب با رنگ تعیین‌شده جایگزین می‌شود. منبع تغییر نمی‌کند.",
            ModuleKind.MatchPalette => "پالت طرح و پالت مرجع را وصل کنید. نزدیک‌ترین رنگ با فاصله RGB انتخاب و رنگ‌های هم‌مقصد ادغام می‌شوند؛ تطبیق آزمایشگاهی نیست.",
            ModuleKind.PeriodicFloats => "در تکرار مستقیم، فلوت‌های دو سوی مرز یک فلوت شمرده می‌شوند. خطوط یک‌رنگ نامحدود گزارش می‌شوند. نتیجه نقشه را تغییر نمی‌دهد.",
            ModuleKind.Floats => "فلوت‌های تار یا پود را با حداقل طول مشخص بررسی و در صورت انتخاب اصلاح می‌کند.",
            ModuleKind.Tension => "شاخص نسبی اختلاف تارها را تحلیل می‌کند؛ اندازه‌گیری فیزیکی کشش نیست.",
            ModuleKind.Weft => "توالی و ستون‌های فرمان پود را به پارچه اضافه می‌کند؛ محل و قطبیت را روی دستگاه بررسی کنید.",
            ModuleKind.Simulation => "پیش‌نمایش تقریبی پارچه و نخ را می‌سازد؛ فایل ماشین را تغییر نمی‌دهد.",
            ModuleKind.Machine => "نقشه ورودی را بررسی و به JC5 آزمایشی صادر می‌کند. پیش از تولید روی دستگاه کنترل کنید.", _ => "" };
        StudioDialogs.Show(this,text + "\n\nبرای اتصال، نقطه خروجی و سپس ورودی سازگار را انتخاب کنید. برای تنظیم ماژول دوبار کلیک کنید.","راهنمای " + Spec(kind).name,MessageBoxButton.OK,MessageBoxImage.Information);
    }
    private void CreateDefaultGraph()
    {
        selectedWire=null; failedNodes.Clear(); graph = new ModuleGraph(); var load=graph.Add(ModuleKind.Load,50,100); var resize=graph.Add(ModuleKind.Resize,360,100); var colors=graph.Add(ModuleKind.Colors,670,100);
        var weaves=graph.Add(ModuleKind.Weaves,670,270); var apply=graph.Add(ModuleKind.ApplyWeaves,980,100); var floats=graph.Add(ModuleKind.Floats,1290,100); var tension=graph.Add(ModuleKind.Tension,1600,100);
        var weft=graph.Add(ModuleKind.Weft,1910,100); var machine=graph.Add(ModuleKind.Machine,2220,100); var simulation=graph.Add(ModuleKind.Simulation,2220,270);
        weft.Machine = new MachineSetup(AbsoluteLayout:true,BoxEnabled:true,DesignStart:"1",WeftStart:"0",WeftCount:"1");
        foreach (var (a,b,port) in new[] { (load,resize,"image"),(resize,colors,"image"),(colors,apply,"palette"),(weaves,apply,"weaves"),(apply,floats,"fabric"),(floats,tension,"fabric"),(tension,weft,"fabric"),(weft,machine,"fabric"),(weft,simulation,"fabric") }) graph.Connect(a.Id,b.Id,port);
        selected = load.Id; connecting = null; projectPath = null; results = new Dictionary<Guid,ModuleValue>();
    }
    private void Changed(Guid? changed=null)
    {
        dirty=true; Invalidate(changed ?? selected);
        foreach(var item in inspectorResultItems.ToArray()) if(item.Parent is Panel panel) panel.Children.Remove(item);
        inspectorResultItems.Clear(); UpdateTitle(); RenderSelection();
    }
    private void Invalidate(Guid? changed)
    {
        if(changed is not Guid id) return; var affected=new HashSet<Guid>(); var todo=new Stack<Guid>(); todo.Push(id);
        while(todo.Count>0) { var current=todo.Pop(); if(!affected.Add(current)) continue; foreach(var edge in graph.Edges.Where(e=>e.From==current)) todo.Push(edge.To); }
        results=results.Where(p=>!affected.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var n in graph.Nodes.Where(n=>affected.Contains(n.Id))) n.Configured=false;
        failedNodes.ExceptWith(affected);
    }
    private void MergeResults(IReadOnlyDictionary<Guid,ModuleValue> incoming) => results=results.Concat(incoming).GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>g.Last().Value);
    private void UpdateTitle()
    {
        Title = $"Jacquard Studio · {(projectPath is null ? "پروژه جدید" : System.IO.Path.GetFileName(projectPath))}{(dirty ? " *" : "")}";
        UpdateStatusMetadata();
    }
    private void UpdateStatusMetadata() => StatusMetadata.Text=$"نسخه {AppVersion.Display}  ·  ماژول‌ها: {graph.Nodes.Count}  ·  مالک: {SoftwareOwnerDisplay}";
    private static string PortName(string port) => port switch { "image" => "تصویر", "palette" => "رنگ‌ها", "weaves" => "بافت‌ها", "report" => "گزارش", "machine" => "ماشین", "first" => "اول", "second" => "دوم", "reference" => "مرجع", "mask" => "ماسک", _ => "پارچه" };
    private string? ImagePayloadInvalidReason(ModuleNode node)
    {
        string? payload=node.ImagePng;
        if(imagePayloadValidationCache.TryGetValue(node.Id,out var cached) && ReferenceEquals(cached.Payload,payload))return cached.Reason;
        string? reason=null;
        if(string.IsNullOrWhiteSpace(payload))reason="فایل ورودی انتخاب نشده است.";
        else
        {
            try
            {
                byte[] bytes=Convert.FromBase64String(payload);
                if(bytes.Length==0)reason="دادهٔ تصویر خالی است.";
                else if(bytes.LongLength>ImageLoader.MaxFileBytes)reason="فایل تصویر جاسازی‌شده بیش از حد بزرگ است.";
            }
            catch(FormatException){reason="دادهٔ تصویر جاسازی‌شده Base64 معتبر نیست.";}
        }
        imagePayloadValidationCache[node.Id]=(payload,reason);
        return reason;
    }
    private void RenderGraph()
    {
        NodeLayer.Children.Clear(); cards.Clear();
        var activeNodeIds=graph.Nodes.Select(n=>n.Id).ToHashSet();
        foreach(var id in imagePayloadValidationCache.Keys.Where(id=>!activeNodeIds.Contains(id)).ToArray())imagePayloadValidationCache.Remove(id);
        UpdateStatusMetadata();
        wireBounds=null;
        ResizeGraphCanvasToContent();
        DrawAnnotations();
        cards.Clear(); nodeShapes.Clear();
        foreach (var node in graph.Nodes)
        {
            var spec = Spec(node.Kind);
            var inputs = ModuleGraph.Inputs(node.Kind).ToArray();
            var card = new Border
            {
                Width = NodeVisualWidth,
                Height = NodeDiameter,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "انتخاب و جابه‌جایی ماژول؛ دوبار کلیک برای تنظیمات"
            };
            System.Windows.Automation.AutomationProperties.SetName(card, string.IsNullOrWhiteSpace(node.Label) ? spec.name : node.Label);

            var content = new Grid { FlowDirection = FlowDirection.LeftToRight, IsHitTestVisible = false };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NodeGlyphColumnWidth) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var glyphWell = new Grid { Width = NodeIconSize, Height = NodeIconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Shape shape;
            if (inputs.Length == 0)
                shape = new Ellipse { Width = NodeIconSize, Height = NodeIconSize };
            else if (inputs.Length > 1)
                shape = new Polygon
                {
                    Width = NodeIconSize,
                    Height = NodeIconSize,
                    Points = new PointCollection
                    {
                        new(15*NodeIconScale,0), new(61*NodeIconScale,0),
                        new(76*NodeIconScale,38*NodeIconScale), new(61*NodeIconScale,76*NodeIconScale),
                        new(15*NodeIconScale,76*NodeIconScale), new(0,38*NodeIconScale)
                    }
                };
            else
                shape = new System.Windows.Shapes.Path
                {
                    Width = NodeIconSize,
                    Height = NodeIconSize,
                    Data = new RectangleGeometry(new Rect(0,0,NodeIconSize,NodeIconSize), 16*NodeIconScale, 16*NodeIconScale),
                    Stretch = Stretch.Fill
                };
            shape.Fill = NodeBackground(node.Kind);
            shape.Stroke = ResourceBrush("Border");
            shape.StrokeThickness = 2*NodeIconScale;
            shape.SnapsToDevicePixels = true;
            glyphWell.Children.Add(shape);
            var icon = ModuleIcons.Create(node.Kind, 39*NodeIconScale);
            if(icon is Shape iconShape) iconShape.StrokeThickness*=NodeIconScale;
            glyphWell.Children.Add(icon);
            content.Children.Add(glyphWell);
            nodeShapes[node.Id] = shape;

            var title = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                FlowDirection = FlowDirection.RightToLeft,
                IsHitTestVisible = false,
                Margin = new Thickness(5, 0, 12, 0)
            };
            title.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(node.Label) ? spec.name : node.Label,
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 44,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = NodeForeground(node.Kind)
            });
            title.Children.Add(new TextBlock
            {
                Text = spec.subtitle,
                FlowDirection = FlowDirection.RightToLeft,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 32,
                FontSize = 9,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = ResourceBrush("Muted")
            });
            Grid.SetColumn(title, 1);
            content.Children.Add(title);

            var portLayer = new Canvas { Width = NodeVisualWidth, Height = NodeDiameter, IsHitTestVisible = false };
            void AddSocket(ModuleNode socketNode,ModuleData data,WireSide side,int portIndex,int portCount)
            {
                var socket=new Ellipse
                {
                    Width=12,Height=12,
                    Fill=Brush(SocketColor(data)),
                    Stroke=ResourceBrush("Surface"),
                    StrokeThickness=2,
                    SnapsToDevicePixels=true
                };
                PositionPortSocket(socket,socketNode,side,portIndex,portCount);
                portLayer.Children.Add(socket);
            }
            for (int portIndex = 0; portIndex < inputs.Length; portIndex++)
            {
                var incoming=graph.Edges.Where(edge=>edge.To==node.Id && edge.Port==inputs[portIndex].Key).ToArray();
                var sides=incoming.Length==0
                    ? new[]{WireSide.Left}
                    : incoming.Select(edge=>WireAttachmentFor(graph.Nodes.Single(candidate=>candidate.Id==edge.From),node,portIndex,inputs.Length).TargetSide).Distinct().ToArray();
                foreach(var side in sides)AddSocket(node,inputs[portIndex].Value,side,portIndex,inputs.Length);
            }
            var outgoing=graph.Edges.Where(edge=>edge.From==node.Id).ToArray();
            foreach(var side in outgoing.Select(edge=>
            {
                var target=graph.Nodes.Single(candidate=>candidate.Id==edge.To);
                var targetInputs=ModuleGraph.Inputs(target.Kind);
                int targetPortIndex=targetInputs.Keys.ToList().IndexOf(edge.Port);
                return WireAttachmentFor(node,target,targetPortIndex,targetInputs.Count).SourceSide;
            }).Distinct())AddSocket(node,ModuleGraph.Output(node.Kind),side,0,1);
            var visual = new Grid { Width = NodeVisualWidth, Height = NodeDiameter };
            visual.Children.Add(content);
            visual.Children.Add(portLayer);
            card.Child = visual;
            Canvas.SetLeft(card, node.X);
            Canvas.SetTop(card, node.Y);
            NodeLayer.Children.Add(card);
            cards[node.Id] = card;

            card.MouseLeftButtonDown += (_, e) =>
            {
                if (busy) return;
                if (connecting is Guid from && from != node.Id)
                {
                    connecting = null;
                    ConnectNodes(graph.Nodes.Single(n => n.Id == from), node, null);
                    e.Handled = true;
                    return;
                }
                selected = node.Id;
                if (selectedWire is not null) { selectedWire = null; DrawWires(); }
                if (e.ClickCount == 2) { dragging = null; RenderSelection(); _ = EditModuleAsync(node); e.Handled = true; return; }
                dragging = node.Id;
                dragStart = e.GetPosition(NodeLayer);
                dragX = node.X;
                dragY = node.Y;
                card.CaptureMouse();
                RenderSelection();
                Inspect();
                e.Handled = true;
            };
            card.MouseMove += (_, e) =>
            {
                if (dragging != node.Id || e.LeftButton != MouseButtonState.Pressed) return;
                var now = e.GetPosition(NodeLayer);
                var target = NodeAt(now, node.Id);
                if (target is null)
                {
                    node.X = Math.Clamp(dragX + now.X - dragStart.X, 0, Math.Max(0, GraphCanvas.Width - NodeVisualWidth));
                    node.Y = Math.Clamp(dragY + now.Y - dragStart.Y, 0, Math.Max(0, GraphCanvas.Height - NodeDiameter));
                }
                else { node.X = dragX; node.Y = dragY; }
                Canvas.SetLeft(card, node.X);
                Canvas.SetTop(card, node.Y);
                ResizeGraphCanvasToContent();
                DrawWires();
                if (target is not null)
                {
                    var line = new System.Windows.Shapes.Line
                    {
                        X1 = dragX + NodeVisualWidth / 2,
                        Y1 = dragY + NodeDiameter / 2,
                        X2 = now.X,
                        Y2 = now.Y,
                        Stroke = ResourceBrush("GraphSelection"),
                        StrokeThickness = 2,
                        StrokeDashArray = new DoubleCollection { 3, 3 },
                        IsHitTestVisible = false
                    };
                    WireLayer.Children.Add(line);
                }
            };
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (dragging != node.Id) return;
                var target = NodeAt(e.GetPosition(NodeLayer), node.Id);
                dragging = null;
                card.ReleaseMouseCapture();
                ResizeGraphCanvasToContent();
                if (target is not null)
                {
                    node.X = dragX;
                    node.Y = dragY;
                    Canvas.SetLeft(card, node.X);
                    Canvas.SetTop(card, node.Y);
                    DrawWires();
                    ConnectNodes(node, target, null);
                }
                else if (node.X != dragX || node.Y != dragY) { dirty = true; UpdateTitle(); }
                e.Handled = true;
            };
            card.LostMouseCapture += (_, _) => { dragging = null; };
            card.ContextMenu = new ContextMenu();
            var editAction = new MenuItem { Header = "تنظیمات ماژول" };
            editAction.Click += (_, _) => { if (!busy) { selected = node.Id; selectedWire = null; RenderSelection(); Inspect(); _ = EditModuleAsync(node); } };
            card.ContextMenu.Items.Add(editAction);
            var connectAction = new MenuItem { Header = "شروع اتصال؛ سپس گره مقصد را انتخاب کنید" };
            connectAction.Click += (_, _) => { if (busy) return; connecting = node.Id; Status.Text = "گره مقصد را انتخاب کنید."; };
            card.ContextMenu.Items.Add(connectAction);
            foreach (var edge in graph.Edges.Where(x => x.To == node.Id).ToArray())
            {
                var source = graph.Nodes.Single(n => n.Id == edge.From);
                var cut = new MenuItem { Header = "قطع ورودی " + PortName(edge.Port) + " از " + Spec(source.Kind).name };
                cut.Click += (_, _) => { if (busy) return; graph.Disconnect(edge.From, edge.To, edge.Port); Changed(node.Id); RenderGraph(); Inspect(); };
                card.ContextMenu.Items.Add(cut);
            }
            var delete = new MenuItem { Header = "حذف ماژول" };
            delete.Click += (_, _) => RemoveNode(node.Id);
            card.ContextMenu.Items.Add(delete);
        }
        RenderSelection(); DrawWires();
    }
    private static bool FindButton(DependencyObject? item) { while (item is not null) { if (item is Button || item is TextBox) return true; item = VisualTreeHelper.GetParent(item); } return false; }
    private static string SocketColor(ModuleData type) => type switch
    {
        ModuleData.Mask=>"#6A5078", ModuleData.Image=>"#8A6414", ModuleData.Palette=>"#8E6132",
        ModuleData.Weaves=>"#7651A5", ModuleData.Fabric=>"#426D8C", ModuleData.Preview=>"#467A54",
        ModuleData.Any or ModuleData.Report=>"#555555", _=>"#91C9A0"
    };
    private ModuleNode? NodeAt(Point point,Guid exclude) => graph.Nodes.LastOrDefault(n=>n.Id!=exclude && point.X>=n.X && point.X<=n.X+NodeVisualWidth && point.Y>=n.Y && point.Y<=n.Y+NodeDiameter);
    private bool ConnectNodes(ModuleNode source,ModuleNode target,string? requestedPort)
    {
        var ports=ModuleGraph.Inputs(target.Kind).Where(p=>ModuleGraph.Accepts(ModuleGraph.Output(source.Kind),p.Value)).Select(p=>p.Key).ToArray();
        if(source.Id==target.Id || ports.Length==0){Status.Text="ورودی سازگاری برای این اتصال وجود ندارد.";return false;}
        string? port=requestedPort;
        if(port is null && ports.Length==1)port=ports[0];
        else if(port is null)
        {
            var dialog=new Window {Title="انتخاب ورودی مقصد",Width=390,Height=250,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft};dialog.SetResourceReference(Window.BackgroundProperty,"Surface");dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText");
            var panel=new StackPanel {Margin=new Thickness(18)};panel.Children.Add(new TextBlock {Text="ورودی مقصد را انتخاب کنید:",Margin=new Thickness(0,0,0,8)});foreach(var choice in ports){var button=new Button {Content=PortName(choice),Margin=new Thickness(3)};button.Click+=(_,_)=>{port=choice;dialog.DialogResult=true;};panel.Children.Add(button);}dialog.Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};if(dialog.ShowDialog()!=true)return false;
        }
        if(port is null || !ports.Contains(port)){Status.Text="ورودی انتخاب‌شده سازگار نیست.";return false;}
        try{graph.Connect(source.Id,target.Id,port);connecting=null;selected=target.Id;selectedWire=null;Changed(target.Id);RenderGraph();Inspect();Status.Text="اتصال برقرار شد: "+PortName(port);return true;}catch(ArgumentException ex){Status.Text=ModuleErrors.Explain(ex);return false;}
    }
    private string? NodeInvalidReason(ModuleNode node) => NodeInvalidReason(node,new HashSet<Guid>(),new Dictionary<Guid,string?>());
    private string? NodeInvalidReason(ModuleNode node,HashSet<Guid> path,Dictionary<Guid,string?> cache)
    {
        if(cache.TryGetValue(node.Id,out var cached))return cached;
        if(failedNodes.Contains(node.Id)){cache[node.Id]="اجرای این ماژول ناموفق بود.";return cache[node.Id];}
        if(node.PendingInsertionPort is not null){cache[node.Id]="ماژول درج‌شده هنوز تأیید نشده است.";return cache[node.Id];}
        if(!path.Add(node.Id))return "اتصال چرخه‌ای معتبر نیست.";
        string? result;
        try { result=NodeInvalidReasonCore(node,path,cache); }
        finally { path.Remove(node.Id); }
        cache[node.Id]=result;return result;
    }
    private string? NodeInvalidReasonCore(ModuleNode node,HashSet<Guid> path,Dictionary<Guid,string?> cache)
    {
            var links=graph.Edges.Where(e=>e.To==node.Id).ToArray();
            var inputs=ModuleGraph.Inputs(node.Kind);
            bool Optional(string port) => port=="palette" && node.Kind==ModuleKind.ExportData || port=="machine" && (node.Kind is ModuleKind.QualityCheck or ModuleKind.Weft) || port=="image" && (node.Kind==ModuleKind.AiAdvisor || node.Kind==ModuleKind.DesignEditor && node.DesignStandalone);
            if(node.Kind==ModuleKind.DesignEditor && node.DesignStandalone && links.Any(e=>e.Port=="image"))return "بوم مستقل نمی‌تواند ورودی تصویر هم‌زمان داشته باشد.";
            if(node.Kind==ModuleKind.VectorDesign && links.Any(e=>e.Port=="image"))return "استودیوی برداری مستقل است و ورودی تصویر نمی‌پذیرد.";
            foreach(string port in inputs.Keys)
                if(!Optional(port) && !links.Any(e=>e.Port==port))return "ورودی «"+PortName(port)+"» متصل نیست.";
            if(node.Kind==ModuleKind.Report && !links.Any(e=>e.Port=="report"))return "حداقل یک ماژول را به گزارش متصل کنید.";

            bool NonNegative(string value,out int number) => NumberInput.TryInt(value,out number) && number>=0;
            string? settings=null;
            try
            {
                switch(node.Kind)
                {
                    case ModuleKind.Load:
                    case ModuleKind.VectorLoad:
                    case ModuleKind.BinaryLoad:
                        settings=ImagePayloadInvalidReason(node);
                        break;
                    case ModuleKind.VectorDesign:
                        if(string.IsNullOrEmpty(node.VectorSvgBase64) || !node.Configured)settings="در استودیوی طراحی برداری طرح بسازید و اعمال کنید.";
                        break;
                    case ModuleKind.BlankDesign:
                        new DesignBlankSettings(node.Width,node.Height,40,40).Validate();
                        var canvasColor=FabricSimulation.ParseColor(node.MaskFill); if(canvasColor.A!=255)settings="رنگ بوم باید مات باشد.";
                        break;
                    case ModuleKind.Resize:
                        if(node.Width<0 || node.Height<0 || node.Width>DesignProcessor.MaxPixels || node.Height>DesignProcessor.MaxPixels || node.Width>0 && node.Height>0 && (long)node.Width*node.Height>DesignProcessor.MaxPixels)settings="ابعاد تغییر اندازه معتبر نیست.";
                        break;
                    case ModuleKind.Colors:
                        if(node.ColorLimit is <1 or >256 || node.ColorDistance is <0 or >441)settings="محدودهٔ رنگ پالت معتبر نیست.";
                        break;
                    case ModuleKind.BinaryConvert:
                        if(node.Threshold is <0 or >255)settings="آستانه باید بین صفر و ۲۵۵ باشد.";
                        break;
                    case ModuleKind.Compare:
                        if(links.FirstOrDefault(e=>e.Port=="first") is { } firstEdge && links.FirstOrDefault(e=>e.Port=="second") is { } secondEdge && graph.Nodes.FirstOrDefault(n=>n.Id==firstEdge.From) is { } firstNode && graph.Nodes.FirstOrDefault(n=>n.Id==secondEdge.From) is { } secondNode && ModuleGraph.Output(firstNode.Kind)!=ModuleGraph.Output(secondNode.Kind))settings="هر دو ورودی باید از یک نوع تصویر یا نقشه باشند.";
                        break;
                    case ModuleKind.MachineDefinition:
                        MachineProfile.Validate(node.Machine,node.Manufacturer);
                        break;
                    case ModuleKind.DesignIdentity:
                        if(node.DesignFields.Count==0 || node.DesignFields.Any(f=>f is null || string.IsNullOrWhiteSpace(f.Title) || f.Title.Length>100 || f.Text is null || f.Text.Length>2000))settings="دست‌کم یک مشخصهٔ معتبر برای شناسنامه وارد کنید.";
                        break;
                    case ModuleKind.AiEdit:
                        if(string.IsNullOrWhiteSpace(node.AiResultPng) || node.AiInputHash is not {Length:64} || node.AiPromptHash!=ModuleGraph.LegacyAiPromptHash(node.AiPrompt) || !node.Configured)settings="این گرهٔ قدیمی نتیجهٔ تصویری ذخیره‌شده ندارد؛ برای پیشنهاد تازه از مشاور FCC استفاده کنید.";
                        else if(links.FirstOrDefault(e=>e.Port=="image") is { } aiInputEdge && results.TryGetValue(aiInputEdge.From,out var aiInputValue) && aiInputValue.Image is { } aiInputImage && node.AiInputHash!=ModuleExecutor.ImageFingerprint(aiInputImage))settings="تصویر ورودی تغییر کرده است؛ نتیجهٔ ذخیره‌شده با ورودی فعلی سازگار نیست.";
                        break;
                    case ModuleKind.AiAdvisor:
                        if(string.IsNullOrWhiteSpace(node.AiAdvice) || node.AiAdviceInputHash is not {Length:64} && node.AiAdvicePromptHash is not {Length:64})settings="پرامپت را بنویسید و درخواست را با تصویر اختیاری به FCC بفرستید.";
                        else if((node.AiAdvicePromptHash is not null && node.AiAdvicePromptHash!=AiDesignAdvisor.PromptFingerprint(node.AiPrompt)) || (node.AiAdvicePromptHash is null && !string.IsNullOrWhiteSpace(node.AiPrompt)))settings="پرامپت تغییر کرده است؛ پیشنهاد FCC را دوباره بسازید.";
                        else if(links.FirstOrDefault(e=>e.Port=="image") is { } advisorInputEdge && results.TryGetValue(advisorInputEdge.From,out var advisorInputValue) && advisorInputValue.Image is { } advisorInputImage && node.AiAdviceInputHash!=ModuleExecutor.ImageFingerprint(advisorInputImage))settings="تصویر ورودی تغییر کرده است؛ پیشنهاد FCC را دوباره بسازید.";
                        else if(!links.Any(e=>e.Port=="image") && node.AiAdviceInputHash is not null)settings="تصویر قبلی از اتصال حذف شده است؛ پیشنهاد FCC را دوباره بسازید.";
                        break;
                    case ModuleKind.DesignEditor:
                        if(node.DesignStandalone)
                        {
                            new DesignBlankSettings(node.DesignWidth,node.DesignHeight,node.DesignWarpDensity,node.DesignWeftDensity).Validate();
                            if(node.DesignEditDocument is null && node.DesignEditPng is null)settings="بوم مستقل را در ویرایشگر ایجاد و تأیید کنید.";
                        }
                        else if((node.DesignEditDocument is not null || node.DesignEditPng is not null) && node.DesignEditInputHash is not {Length:64})settings="ویرایش طرح هنوز معتبر نیست؛ آن را دوباره اعمال کنید.";
                        break;
                    case ModuleKind.Crop:
                        if(node.Crop is null)settings="ناحیهٔ برش را در پنجرهٔ تنظیمات انتخاب کنید.";
                        break;
                    case ModuleKind.Repeat:
                        if(node.RepeatColumns<1 || node.RepeatRows<1 || !Enum.IsDefined(node.RepeatMode))settings="تعداد تکرار یا الگوی راپورت معتبر نیست.";
                        break;
                    case ModuleKind.Weaves:
                    case ModuleKind.CreateWeave:
                        if(node.Weaves.Count==0 || node.WeaveNames.Count!=node.Weaves.Count)settings="دست‌کم یک بافت معتبر اضافه کنید.";
                        break;
                    case ModuleKind.ApplyWeaves:
                    case ModuleKind.AutoWeaves:
                        if(links.FirstOrDefault(e=>e.Port=="weaves") is not { } weaveEdge)settings="ورودی بافت‌ها متصل نیست.";
                        else if(graph.Nodes.FirstOrDefault(n=>n.Id==weaveEdge.From) is not { } weaveSource || weaveSource.Weaves.Count==0)settings="مجموعهٔ ورودی هنوز بافتی ندارد.";
                        else if(node.DefaultWeaveIndex>=weaveSource.Weaves.Count || node.WeaveAssignments.Values.Any(i=>(uint)i >= (uint)weaveSource.Weaves.Count))settings="بافت پیش‌فرض یا نگاشت‌شده در مجموعهٔ ورودی وجود ندارد.";
                        else if(node.DefaultWeaveIndex<0 && node.WeaveAssignments.Count==0 && node.CustomWeaves.Count==0)settings="نگاشت رنگ‌ها به بافت‌ها کامل نشده است.";
                        else if(node.DefaultWeaveIndex<0 && links.FirstOrDefault(e=>e.Port=="palette") is { } paletteEdge && results.TryGetValue(paletteEdge.From,out var paletteValue) && paletteValue.Palette is { } palette && palette.Colors.Any(c=>!node.CustomWeaves.ContainsKey(c) && (!node.WeaveAssignments.TryGetValue(c,out int weaveIndex) || (uint)weaveIndex >= (uint)weaveSource.Weaves.Count)))settings="برای بعضی رنگ‌ها هنوز بافتی انتخاب نشده است.";
                        break;
                    case ModuleKind.Selvedge:
                        if(!NonNegative(node.Machine.LeftWidth,out int left) || !NonNegative(node.Machine.RightWidth,out int right))settings="عرض کناره‌ها باید عددی نامنفی باشد.";
                        else if(left>0 && node.Machine.LeftPattern is null || right>0 && node.Machine.RightPattern is null)settings="برای کنارهٔ دارای عرض، بافت انتخاب کنید.";
                        break;
                    case ModuleKind.RectangleMask:
                        if(node.MaskX<0 || node.MaskY<0 || node.MaskWidth<0 || node.MaskHeight<0)settings="مختصات ماسک باید نامنفی باشند.";
                        break;
                    case ModuleKind.ApplyMask:
                        var fill=FabricSimulation.ParseColor(node.MaskFill); if(fill.A!=255)settings="رنگ بیرون انتخاب باید مات باشد.";
                        if(settings is null && links.FirstOrDefault(e=>e.Port=="image") is { } maskImageEdge && links.FirstOrDefault(e=>e.Port=="mask") is { } maskEdge && results.TryGetValue(maskImageEdge.From,out var maskImage) && results.TryGetValue(maskEdge.From,out var maskValue) && maskImage.Image is { } imageSource && maskValue.Image is { } maskSource && (imageSource.PixelWidth!=maskSource.PixelWidth || imageSource.PixelHeight!=maskSource.PixelHeight))settings="تصویر و ماسک باید هم‌اندازه باشند.";
                        break;
                    case ModuleKind.PeriodicFloats:
                    case ModuleKind.Floats:
                        if(node.FloatMinimum<1)settings="حداقل طول فلوت باید مثبت باشد.";
                        break;
                    case ModuleKind.Weft:
                        if(!NonNegative(node.Machine.WeftCount,out int count) || count>256)settings="تعداد پود باید بین صفر و ۲۵۶ باشد.";
                        else if(count>0)
                        {
                            if(!NonNegative(node.Machine.WeftStart,out int start) || start>=DesignProcessor.MaxPixels)settings="محل شروع پود معتبر نیست.";
                            else if(!string.IsNullOrWhiteSpace(node.Machine.Sequence) && MachineComposer.ParseNumericSequence(node.Machine.Sequence).Any(s=>!NumberInput.TryInt(s,out int value) || value<1 || value>count))settings="توالی پود باید فقط شامل شماره‌های موجود باشد.";
                        }
                        break;
                    case ModuleKind.Simulation:
                        FabricSimulation.Validate(node.Simulation);
                        break;
                    case ModuleKind.Machine:
                        if(node.MachineFormat is not (1 or 4 or 5))settings="قالب فایل ماشین معتبر نیست.";
                        break;
                }
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidDataException or FormatException or OverflowException or System.Text.Json.JsonException)
            {
                settings="تنظیمات نامعتبر است: "+ex.Message;
            }
            if(settings is not null)return settings;
            foreach(var edge in links)
            {
                var source=graph.Nodes.FirstOrDefault(n=>n.Id==edge.From);
                if(source is null)return "ماژول منبع ورودی پیدا نشد.";
                if(NodeInvalidReason(source,path,cache) is { } upstream)return "ورودی «"+PortName(edge.Port)+"» آماده نیست: "+upstream;
            }
            return null;
    }
    private void RenderSelection()
    {
        var validationCache=new Dictionary<Guid,string?>();
        foreach(var pair in cards)
        {
            var node=graph.Nodes.FirstOrDefault(n=>n.Id==pair.Key);if(node is null)continue;
            bool failed=failedNodes.Contains(node.Id);string? invalid=NodeInvalidReason(node,new HashSet<Guid>(),validationCache);bool hasError=failed || invalid is not null;
            bool isSelected=node.Id==selected;
            var frame=new SolidColorBrush(hasError ? Color.FromRgb(0xE5,0x4C,0x5E) : isSelected ? ((SolidColorBrush)ResourceBrush("GraphSelection")).Color : ((SolidColorBrush)ResourceBrush("Border")).Color);
            if(nodeShapes.TryGetValue(node.Id,out var shape))
            {
                shape.Stroke=frame;
                shape.StrokeThickness=isSelected ? 3.5 : 2;
                shape.Effect=isSelected ? new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color=((SolidColorBrush)ResourceBrush("GraphSelection")).Color,
                    BlurRadius=18,
                    ShadowDepth=0,
                    Opacity=.72,
                    RenderingBias=System.Windows.Media.Effects.RenderingBias.Performance
                } : null;
                if(hasError && AlertAnimations.IsChecked==true)frame.BeginAnimation(System.Windows.Media.Brush.OpacityProperty,new DoubleAnimation(.2,1,new Duration(TimeSpan.FromMilliseconds(850))) {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            }
            string state=failed ? "اجرای ماژول ناموفق بود؛ جزئیات در پیام خطا آمده است." : invalid ?? "تنظیمات و ورودی‌های این ماژول معتبر است.";
            pair.Value.ToolTip=state+" · دوبار کلیک برای تنظیمات";System.Windows.Automation.AutomationProperties.SetHelpText(pair.Value,state);
        }
    }
    private static Point WireBoundaryPoint(ModuleNode node,WireSide side,int portIndex,int portCount)
    {
        var shape=NodeShapeBounds(node);double offset=PortOffset(portIndex,portCount),centerX=shape.Left+shape.Width/2,centerY=shape.Top+shape.Height/2;
        int inputCount=ModuleGraph.Inputs(node.Kind).Count;
        if(inputCount==0)
        {
            double rx=shape.Width/2,ry=shape.Height/2;
            return side switch
            {
                WireSide.Left=>new Point(centerX-rx*Math.Sqrt(Math.Max(0,1-offset*offset/(ry*ry))),centerY+offset),
                WireSide.Right=>new Point(centerX+rx*Math.Sqrt(Math.Max(0,1-offset*offset/(ry*ry))),centerY+offset),
                WireSide.Top=>new Point(centerX+offset,centerY-ry*Math.Sqrt(Math.Max(0,1-offset*offset/(rx*rx)))),
                WireSide.Bottom=>new Point(centerX+offset,centerY+ry*Math.Sqrt(Math.Max(0,1-offset*offset/(rx*rx)))),
                _=>throw new ArgumentOutOfRangeException(nameof(side))
            };
        }
        if(inputCount>1)
        {
            double shoulder=15*NodeIconScale,halfHeight=shape.Height/2;
            return side switch
            {
                WireSide.Left=>new Point(shape.Left+shoulder*Math.Abs(offset)/halfHeight,centerY+offset),
                WireSide.Right=>new Point(shape.Right-shoulder*Math.Abs(offset)/halfHeight,centerY+offset),
                WireSide.Top=>new Point(centerX+offset,shape.Top),
                WireSide.Bottom=>new Point(centerX+offset,shape.Bottom),
                _=>throw new ArgumentOutOfRangeException(nameof(side))
            };
        }
        return side switch
        {
            WireSide.Left=>new Point(shape.Left,centerY+offset),
            WireSide.Right=>new Point(shape.Right,centerY+offset),
            WireSide.Top=>new Point(centerX+offset,shape.Top),
            WireSide.Bottom=>new Point(centerX+offset,shape.Bottom),
            _=>throw new ArgumentOutOfRangeException(nameof(side))
        };
    }
    private static void PositionPortSocket(Ellipse socket,ModuleNode node,WireSide side,int portIndex,int portCount)
    {
        Point boundary=WireBoundaryPoint(node,side,portIndex,portCount);
        Canvas.SetLeft(socket,boundary.X-node.X-socket.Width/2);
        Canvas.SetTop(socket,boundary.Y-node.Y-socket.Height/2);
    }
    private static WireAttachment WireAttachmentFor(ModuleNode source,ModuleNode target,int portIndex,int portCount)
    {
        var sourceShape=NodeShapeBounds(source);var targetShape=NodeShapeBounds(target);
        var sourceCenter=new Point(sourceShape.Left+sourceShape.Width/2,sourceShape.Top+sourceShape.Height/2);
        var targetCenter=new Point(targetShape.Left+targetShape.Width/2,targetShape.Top+targetShape.Height/2);
        Vector direction=targetCenter-sourceCenter;if(direction.Length<.001)direction=new Vector(1,0);else direction.Normalize();
        var attachableSides=new[]{WireSide.Top,WireSide.Bottom,WireSide.Left};
        WireSide BestSide(Vector outward)=>attachableSides.OrderByDescending(side=>WireSideNormal(side).X*outward.X+WireSideNormal(side).Y*outward.Y).First();
        WireSide sourceSide=BestSide(direction),targetSide=BestSide(-direction);
        return new WireAttachment(sourceSide,targetSide,WireBoundaryPoint(source,sourceSide,0,1),WireBoundaryPoint(target,targetSide,portIndex,portCount));
    }
    private static PathGeometry CreateBezierGeometry(Point start,Point control1,Point control2,Point end)
    {
        var figure=new PathFigure {StartPoint=start};figure.Segments.Add(new BezierSegment(control1,control2,end,true));
        return new PathGeometry(new[]{figure});
    }
    private static Point BezierPoint(Point start,Point control1,Point control2,Point end,double t)
    {
        double u=1-t,u2=u*u,t2=t*t;
        return new Point(u2*u*start.X+3*u2*t*control1.X+3*u*t2*control2.X+t2*t*end.X,u2*u*start.Y+3*u2*t*control1.Y+3*u*t2*control2.Y+t2*t*end.Y);
    }
    private static Vector BezierTangent(Point start,Point control1,Point control2,Point end,double t)
    {
        double u=1-t;
        return new Vector(3*(u*u*(control1.X-start.X)+2*u*t*(control2.X-control1.X)+t*t*(end.X-control2.X)),3*(u*u*(control1.Y-start.Y)+2*u*t*(control2.Y-control1.Y)+t*t*(end.Y-control2.Y)));
    }
    private static List<Point> SampleBezier(Point start,Point control1,Point control2,Point end,int steps=64)
    {
        var points=new List<Point>(steps+1);for(int i=0;i<=steps;i++)points.Add(BezierPoint(start,control1,control2,end,(double)i/steps));return points;
    }
    private static bool StrictlyContains(Rect rect,Point point,double inset=.25)=>point.X>rect.Left+inset && point.X<rect.Right-inset && point.Y>rect.Top+inset && point.Y<rect.Bottom-inset;
    private static bool SegmentIntersectsRect(Point a,Point b,Rect rect)
    {
        double dx=b.X-a.X,dy=b.Y-a.Y,t0=0,t1=1;
        static bool Clip(double p,double q,ref double min,ref double max)
        {
            if(Math.Abs(p)<1e-12)return q>=0;
            double ratio=q/p;
            if(p<0){if(ratio>max)return false;if(ratio>min)min=ratio;}
            else{if(ratio<min)return false;if(ratio<max)max=ratio;}
            return true;
        }
        return Clip(-dx,a.X-rect.Left,ref t0,ref t1) && Clip(dx,rect.Right-a.X,ref t0,ref t1) && Clip(-dy,a.Y-rect.Top,ref t0,ref t1) && Clip(dy,rect.Bottom-a.Y,ref t0,ref t1) && t0<=t1;
    }
    private bool CurveIsClear(Point start,Point control1,Point control2,Point end,ModuleNode source,ModuleNode target,IReadOnlyList<Point> samples)
    {
        var sourceShape=NodeShapeBounds(source);var targetShape=NodeShapeBounds(target);
        for(int i=1;i<samples.Count-1;i++)if(StrictlyContains(sourceShape,samples[i]) || StrictlyContains(targetShape,samples[i]))return false;
        var geometryBounds=new Rect(start,end);geometryBounds.Union(control1);geometryBounds.Union(control2);
        foreach(var description in new[]{NodeDescriptionBounds(source),NodeDescriptionBounds(target)})
        {
            if(!geometryBounds.IntersectsWith(description))continue;
            for(int i=1;i<samples.Count;i++)if(SegmentIntersectsRect(samples[i-1],samples[i],description))return false;
        }
        foreach(var node in graph.Nodes)
        {
            if(node.Id==source.Id || node.Id==target.Id)continue;
            var obstacle=NodeBounds(node);obstacle.Inflate(WireRouteClearance,WireRouteClearance);
            if(!geometryBounds.IntersectsWith(obstacle))continue;
            for(int i=1;i<samples.Count;i++)if(SegmentIntersectsRect(samples[i-1],samples[i],obstacle))return false;
        }
        return true;
    }
    private static double DistanceToSegment(Point point,Point start,Point end)
    {
        var segment=end-start;double lengthSquared=segment.LengthSquared;
        if(lengthSquared<1e-12)return (point-start).Length;
        double t=Math.Clamp(((point-start).X*segment.X+(point-start).Y*segment.Y)/lengthSquared,0,1);
        return (point-(start+segment*t)).Length;
    }
    private static double DistanceToPolyline(Point point,IReadOnlyList<Point> route)
    {
        double distance=double.PositiveInfinity;for(int i=1;i<route.Count;i++)distance=Math.Min(distance,DistanceToSegment(point,route[i-1],route[i]));return distance;
    }
    private bool CanPlaceWireButton(Point center,IReadOnlyList<Point> route,IReadOnlyList<Rect> occupiedButtons)
    {
        var bounds=new Rect(center.X-11,center.Y-11,22,22);if(bounds.Left<0 || bounds.Top<0)return false;
        foreach(var node in graph.Nodes){var card=NodeBounds(node);card.Inflate(1.5,1.5);if(bounds.IntersectsWith(card))return false;}
        if(occupiedButtons.Any(occupied=>bounds.IntersectsWith(occupied)) || DistanceToPolyline(center,route)<13)return false;
        return true;
    }
    private bool TryPlaceWireButton(Point midpoint,Vector tangent,IReadOnlyList<Point> route,IReadOnlyList<Rect> occupiedButtons,out Point center)
    {
        if(tangent.Length<.001)tangent=new Vector(1,0);tangent.Normalize();var normal=new Vector(-tangent.Y,tangent.X);
        foreach(double offset in new[]{WireInsertOffset,22d,20d,18d,16d,14d})
            foreach(double sign in new[]{1d,-1d})
            {
                var candidate=midpoint+normal*(offset*sign);
                if(!CanPlaceWireButton(candidate,route,occupiedButtons))continue;
                center=candidate;return true;
            }
        center=default;return false;
    }
    private bool TryPlaceCurveButton(Point start,Point control1,Point control2,Point end,IReadOnlyList<Point> samples,IReadOnlyList<Rect> occupiedButtons,out Point center)
        =>TryPlaceWireButton(BezierPoint(start,control1,control2,end,.5),BezierTangent(start,control1,control2,end,.5),samples,occupiedButtons,out center);
    private static List<Point> SimplifyOrthogonalPoints(IEnumerable<Point> source)
    {
        var result=new List<Point>();
        foreach(var point in source)
        {
            if(result.Count>0 && (point-result[^1]).Length<.01)continue;
            if(result.Count>1)
            {
                var a=result[^1]-result[^2];var b=point-result[^1];
                if(Math.Abs(a.X*b.Y-a.Y*b.X)<.01 && a.X*b.X+a.Y*b.Y>=0)result.RemoveAt(result.Count-1);
            }
            result.Add(point);
        }
        return result;
    }
    private static Vector WireSideNormal(WireSide side)=>side switch
    {
        WireSide.Left=>new Vector(-1,0),WireSide.Top=>new Vector(0,-1),WireSide.Right=>new Vector(1,0),WireSide.Bottom=>new Vector(0,1),_=>throw new ArgumentOutOfRangeException(nameof(side))
    };
    private static bool LeavesWireSide(Point start,Point next,WireSide side)
    {
        var delta=next-start;
        return side switch
        {
            WireSide.Left=>delta.X<-.01 && Math.Abs(delta.Y)<.01,WireSide.Right=>delta.X>.01 && Math.Abs(delta.Y)<.01,
            WireSide.Top=>delta.Y<-.01 && Math.Abs(delta.X)<.01,WireSide.Bottom=>delta.Y>.01 && Math.Abs(delta.X)<.01,_=>false
        };
    }
    private static bool ApproachesWireSide(Point previous,Point end,WireSide side)
    {
        var delta=end-previous;
        return side switch
        {
            WireSide.Left=>delta.X>.01 && Math.Abs(delta.Y)<.01,WireSide.Right=>delta.X<-.01 && Math.Abs(delta.Y)<.01,
            WireSide.Top=>delta.Y>.01 && Math.Abs(delta.X)<.01,WireSide.Bottom=>delta.Y<-.01 && Math.Abs(delta.X)<.01,_=>false
        };
    }
    private bool OrthogonalRouteIsClear(IReadOnlyList<Point> points,WireAttachment attachment,ModuleNode source,ModuleNode target)
    {
        if(points.Count<2 || !LeavesWireSide(points[0],points[1],attachment.SourceSide) || !ApproachesWireSide(points[^2],points[^1],attachment.TargetSide))return false;
        int lastSegment=points.Count-2;
        for(int segment=0;segment<=lastSegment;segment++)
            foreach(var node in graph.Nodes)
            {
                if(node.Id==source.Id && segment==0 || node.Id==target.Id && segment==lastSegment)continue;
                var obstacle=NodeBounds(node);obstacle.Inflate(WireRouteClearance,WireRouteClearance);
                if(SegmentIntersectsRect(points[segment],points[segment+1],obstacle))return false;
            }
        return true;
    }
    private List<Point>? FindOrthogonalGridRoute(Point start,Point end,IReadOnlyList<Rect> obstacles)
    {
        static List<(double Start,double End)> MergeIntervals(IEnumerable<(double Start,double End)> intervals)
        {
            var merged=new List<(double Start,double End)>();
            foreach(var interval in intervals.OrderBy(value=>value.Start).ThenBy(value=>value.End))
            {
                if(merged.Count==0 || interval.Start>merged[^1].End+.001)merged.Add(interval);
                else merged[^1]=(merged[^1].Start,Math.Max(merged[^1].End,interval.End));
            }
            return merged;
        }
        static bool Inside(Rect rect,Point point)=>point.X>=rect.Left-.001 && point.X<=rect.Right+.001 && point.Y>=rect.Top-.001 && point.Y<=rect.Bottom+.001;
        if(obstacles.Any(rect=>Inside(rect,start) || Inside(rect,end)))return null;
        var xValues=new SortedSet<double>{start.X,end.X};var yValues=new SortedSet<double>{start.Y,end.Y};
        foreach(var obstacle in obstacles)
        {
            xValues.Add(obstacle.Left-2);xValues.Add(obstacle.Right+2);yValues.Add(obstacle.Top-2);yValues.Add(obstacle.Bottom+2);
        }
        var xs=xValues.ToArray();var ys=yValues.ToArray();int width=xs.Length,height=ys.Length;
        int startX=Array.BinarySearch(xs,start.X),startY=Array.BinarySearch(ys,start.Y),endX=Array.BinarySearch(xs,end.X),endY=Array.BinarySearch(ys,end.Y);
        if(startX<0 || startY<0 || endX<0 || endY<0)return null;
        var horizontalClear=new bool[height,Math.Max(0,width-1)];
        for(int row=0;row<height;row++)
        {
            double y=ys[row];var blocked=MergeIntervals(obstacles.Where(rect=>y>=rect.Top && y<=rect.Bottom).Select(rect=>(rect.Left,rect.Right)));int blockIndex=0;
            for(int column=0;column<width-1;column++)
            {
                while(blockIndex<blocked.Count && blocked[blockIndex].End<xs[column]-.001)blockIndex++;
                horizontalClear[row,column]=blockIndex>=blocked.Count || blocked[blockIndex].Start>xs[column+1]+.001;
            }
        }
        var verticalClear=new bool[width,Math.Max(0,height-1)];
        for(int column=0;column<width;column++)
        {
            double x=xs[column];var blocked=MergeIntervals(obstacles.Where(rect=>x>=rect.Left && x<=rect.Right).Select(rect=>(rect.Top,rect.Bottom)));int blockIndex=0;
            for(int row=0;row<height-1;row++)
            {
                while(blockIndex<blocked.Count && blocked[blockIndex].End<ys[row]-.001)blockIndex++;
                verticalClear[column,row]=blockIndex>=blocked.Count || blocked[blockIndex].Start>ys[row+1]+.001;
            }
        }
        int cellCount=width*height,startCell=startY*width+startX,endCell=endY*width+endX,startState=cellCount*2;
        var distance=Enumerable.Repeat(double.PositiveInfinity,startState+1).ToArray();var previous=Enumerable.Repeat(-1,startState+1).ToArray();var pending=new PriorityQueue<int,double>();
        distance[startState]=0;pending.Enqueue(startState,Math.Abs(start.X-end.X)+Math.Abs(start.Y-end.Y));int found=-1;
        while(pending.TryDequeue(out int state,out double priority))
        {
            double currentCost=distance[state];int cell=state==startState?startCell:state/2;
            int column=cell%width,row=cell/width;double heuristic=Math.Abs(xs[column]-end.X)+Math.Abs(ys[row]-end.Y);
            if(priority>currentCost+heuristic+.001)continue;
            if(cell==endCell){found=state;break;}
            int previousDirection=state==startState?-1:state%2;
            void Visit(int nextCell,int direction,double segmentLength)
            {
                int nextState=nextCell*2+direction;double nextCost=currentCost+segmentLength+(previousDirection>=0 && previousDirection!=direction?18:0);
                if(nextCost+.001>=distance[nextState])return;
                distance[nextState]=nextCost;previous[nextState]=state;int nextColumn=nextCell%width,nextRow=nextCell/width;
                double estimate=nextCost+Math.Abs(xs[nextColumn]-end.X)+Math.Abs(ys[nextRow]-end.Y);pending.Enqueue(nextState,estimate);
            }
            if(column>0 && horizontalClear[row,column-1])Visit(cell-1,0,xs[column]-xs[column-1]);
            if(column+1<width && horizontalClear[row,column])Visit(cell+1,0,xs[column+1]-xs[column]);
            if(row>0 && verticalClear[column,row-1])Visit(cell-width,1,ys[row]-ys[row-1]);
            if(row+1<height && verticalClear[column,row])Visit(cell+width,1,ys[row+1]-ys[row]);
        }
        if(found<0)return null;
        var route=new List<Point>();int cursor=found;
        while(cursor!=startState)
        {
            int cell=cursor/2;route.Add(new Point(xs[cell%width],ys[cell/width]));cursor=previous[cursor];if(cursor<0)return null;
        }
        route.Add(start);route.Reverse();return route;
    }
    private static PathGeometry CreateRoundedOrthogonalGeometry(IReadOnlyList<Point> points,out Vector endTangent)
    {
        var figure=new PathFigure {StartPoint=points[0]};Point current=points[0];
        for(int i=1;i<points.Count-1;i++)
        {
            Point beforeCorner=points[i-1],corner=points[i],afterCorner=points[i+1];var incoming=corner-beforeCorner;var outgoing=afterCorner-corner;
            double incomingLength=incoming.Length,outgoingLength=outgoing.Length;double radius=Math.Min(WireCornerRadius,Math.Min(incomingLength/2,outgoingLength/2));
            if(radius<.5){figure.Segments.Add(new LineSegment(corner,true));current=corner;continue;}
            incoming.Normalize();outgoing.Normalize();var before=corner-incoming*radius;var after=corner+outgoing*radius;
            if((before-current).Length>.01)figure.Segments.Add(new LineSegment(before,true));
            figure.Segments.Add(new QuadraticBezierSegment(corner,after,true));current=after;
        }
        Point end=points[^1];if((end-current).Length>.01)figure.Segments.Add(new LineSegment(end,true));
        endTangent=end-points[^2];if(endTangent.Length<.001)endTangent=new Vector(1,0);endTangent.Normalize();
        return new PathGeometry(new[]{figure});
    }
    private bool TryPlacePolylineButton(IReadOnlyList<Point> points,IReadOnlyList<Rect> occupiedButtons,out Point center)
    {
        foreach(int index in Enumerable.Range(0,points.Count-1).OrderByDescending(index=>(points[index+1]-points[index]).Length))
        {
            var start=points[index];var end=points[index+1];if((end-start).Length<26)continue;
            if(TryPlaceWireButton(start+(end-start)*.5,end-start,points,occupiedButtons,out center))return true;
        }
        center=default;return false;
    }
    private static Point WireEscapePoint(ModuleNode node,WireSide side,Point anchor,double clearance)
    {
        var card=NodeBounds(node);
        return side switch
        {
            WireSide.Left=>new Point(card.Left-clearance,anchor.Y),
            WireSide.Right=>new Point(card.Right+clearance,anchor.Y),
            WireSide.Top=>new Point(anchor.X,card.Top-clearance),
            WireSide.Bottom=>new Point(anchor.X,card.Bottom+clearance),
            _=>throw new ArgumentOutOfRangeException(nameof(side))
        };
    }
    private RoutedWire? FindOrthogonalWire(WireAttachment attachment,ModuleNode source,ModuleNode target,IReadOnlyList<Rect> occupiedButtons)
    {
        double stub=WireRouteClearance+2;
        Point sourceExit=WireEscapePoint(source,attachment.SourceSide,attachment.Start,stub);
        Point targetEntry=WireEscapePoint(target,attachment.TargetSide,attachment.End,stub);
        var obstacles=graph.Nodes.Select(node=>{var bounds=NodeBounds(node);bounds.Inflate(WireRouteClearance,WireRouteClearance);return bounds;}).ToArray();
        if(FindOrthogonalGridRoute(sourceExit,targetEntry,obstacles) is not { } centerRoute)return null;
        var points=SimplifyOrthogonalPoints(new[]{attachment.Start}.Concat(centerRoute).Append(attachment.End));
        if(points.Count<2 || !OrthogonalRouteIsClear(points,attachment,source,target) || !TryPlacePolylineButton(points,occupiedButtons,out var insertCenter))return null;
        var geometry=CreateRoundedOrthogonalGeometry(points,out var endTangent);
        return new RoutedWire(geometry,attachment.End,endTangent,insertCenter);
    }
    private RoutedWire RouteWire(ModuleNode source,ModuleNode target,int portIndex,int portCount,IReadOnlyList<Rect> occupiedButtons)
    {
        var attachment=WireAttachmentFor(source,target,portIndex,portCount);
        // Orthogonal, rounded routes are easier to follow and remain clear of card titles and other nodes.
        if(FindOrthogonalWire(attachment,source,target,occupiedButtons) is { } routed)return routed;
        double distance=(attachment.End-attachment.Start).Length;
        double bend=Math.Min(80,Math.Max(24,distance*.4));
        Point control1=attachment.Start+WireSideNormal(attachment.SourceSide)*bend;
        Point control2=attachment.End+WireSideNormal(attachment.TargetSide)*bend;
        var geometry=CreateBezierGeometry(attachment.Start,control1,control2,attachment.End);var samples=SampleBezier(attachment.Start,control1,control2,attachment.End);Point insertCenter;
        if(CurveIsClear(attachment.Start,control1,control2,attachment.End,source,target,samples) && TryPlaceCurveButton(attachment.Start,control1,control2,attachment.End,samples,occupiedButtons,out insertCenter))
            return new RoutedWire(geometry,attachment.End,BezierTangent(attachment.Start,control1,control2,attachment.End,1),insertCenter);
        // Keep the connector and insertion action available even for intentionally overlapping cards.
        var tangent=BezierTangent(attachment.Start,control1,control2,attachment.End,1);
        if(!TryPlaceCurveButton(attachment.Start,control1,control2,attachment.End,samples,occupiedButtons,out insertCenter))
        {
            tangent=BezierTangent(attachment.Start,control1,control2,attachment.End,.5);if(tangent.Length<.001)tangent=new Vector(1,0);tangent.Normalize();
            var normal=new Vector(-tangent.Y,tangent.X);insertCenter=BezierPoint(attachment.Start,control1,control2,attachment.End,.5)+normal*WireInsertOffset;
        }
        return new RoutedWire(geometry,attachment.End,BezierTangent(attachment.Start,control1,control2,attachment.End,1),insertCenter);
    }
    private void IncludeWireBounds(Rect bounds)
    {
        if(bounds.IsEmpty)return;bounds.Inflate(2,2);
        if(wireBounds is Rect existing){existing.Union(bounds);wireBounds=existing;}else wireBounds=bounds;
    }
    private static List<Point> FlattenWireGeometry(PathGeometry geometry)
    {
        var flattened=geometry.GetFlattenedPathGeometry(.5,ToleranceType.Absolute);
        var points=new List<Point>();
        foreach(var figure in flattened.Figures)
        {
            if(points.Count==0 || (points[^1]-figure.StartPoint).Length>.01)points.Add(figure.StartPoint);
            foreach(var segment in figure.Segments)
            {
                if(segment is LineSegment line)points.Add(line.Point);
                else if(segment is PolyLineSegment polyline)points.AddRange(polyline.Points);
            }
        }
        return points;
    }
    private Border? CreateWireLabel(string text,IReadOnlyList<Point> route,IReadOnlyList<Rect> occupiedButtons,IReadOnlyList<Rect> occupiedLabels,out Rect bounds)
    {
        bounds=Rect.Empty;
        if(route.Count<2)return null;
        var label=new Border
        {
            Tag="wire-label",Background=ResourceBrush("GraphBackground"),BorderBrush=ResourceBrush("Border"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(6,3,6,3),
            Child=new TextBlock {Text=text,FontSize=9.5,FontWeight=FontWeights.SemiBold,Foreground=ResourceBrush("PrimaryText"),FlowDirection=FlowDirection.RightToLeft,TextAlignment=TextAlignment.Center},
            IsHitTestVisible=false,SnapsToDevicePixels=true,ToolTip="نام ورودی این اتصال"
        };
        System.Windows.Automation.AutomationProperties.SetName(label,"برچسب اتصال · "+text);
        label.Measure(new Size(180,40));
        Size labelSize=label.DesiredSize;
        if(labelSize.Width<=0 || labelSize.Height<=0)return null;
        var segments=Enumerable.Range(0,route.Count-1)
            .Select(index=>(Start:route[index],End:route[index+1],Length:(route[index+1]-route[index]).Length))
            .Where(segment=>segment.Length>=Math.Max(30,Math.Min(labelSize.Width,58)))
            .OrderByDescending(segment=>segment.Length);
        foreach(var segment in segments)
        {
            Vector tangent=segment.End-segment.Start;tangent.Normalize();var normal=new Vector(-tangent.Y,tangent.X);
            foreach(double fraction in new[]{.5,.34,.66})
                foreach(double extra in new[]{0d,6d,12d})
                    foreach(double sign in new[]{1d,-1d})
                    {
                        Point center=segment.Start+(segment.End-segment.Start)*fraction+normal*((labelSize.Height/2+7+extra)*sign);
                        var candidate=new Rect(center.X-labelSize.Width/2,center.Y-labelSize.Height/2,labelSize.Width,labelSize.Height);
                        if(candidate.Left<0 || candidate.Top<0)continue;
                        if(graph.Nodes.Any(node=>{var card=NodeBounds(node);card.Inflate(3,3);return candidate.IntersectsWith(card);}) || occupiedButtons.Any(candidate.IntersectsWith) || occupiedLabels.Any(candidate.IntersectsWith))continue;
                        var padded=candidate;padded.Inflate(2,2);
                        if(Enumerable.Range(0,route.Count-1).Any(index=>SegmentIntersectsRect(route[index],route[index+1],padded)))continue;
                        bounds=candidate;return label;
                    }
        }
        return null;
    }
    private static PathGeometry CreateArrowGeometry(Point tip,Vector tangent)
    {
        if(tangent.Length<.001)tangent=new Vector(1,0);tangent.Normalize();var normal=new Vector(-tangent.Y,tangent.X);var baseCenter=tip-tangent*10;
        var figure=new PathFigure {StartPoint=tip,IsClosed=true,IsFilled=true};figure.Segments.Add(new LineSegment(baseCenter+normal*5,true));figure.Segments.Add(new LineSegment(baseCenter-normal*5,true));
        return new PathGeometry(new[]{figure});
    }
    private void DrawWires()
    {
        WireLayer.Children.Clear();wireBounds=null;var occupiedButtons=new List<Rect>();var occupiedLabels=new List<Rect>();
        foreach(var edge in graph.Edges)
        {
            var from=graph.Nodes.Single(node=>node.Id==edge.From);var to=graph.Nodes.Single(node=>node.Id==edge.To);var inputPorts=ModuleGraph.Inputs(to.Kind);int port=inputPorts.Keys.ToList().IndexOf(edge.Port);
            var route=RouteWire(from,to,port,inputPorts.Count,occupiedButtons);var geometry=route.Geometry;
            var wire=new System.Windows.Shapes.Path {Data=geometry,Stroke=edge==selectedWire?ResourceBrush("GraphSelection"):Brush(SocketColor(ModuleGraph.Output(from.Kind))),StrokeThickness=edge==selectedWire?4:2.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Opacity=.9,IsHitTestVisible=false};
            if(edge.Port=="report")wire.StrokeDashArray=new DoubleCollection {4,3};WireLayer.Children.Add(wire);
            var arrow=new System.Windows.Shapes.Path {Data=CreateArrowGeometry(route.End,route.EndTangent),Fill=wire.Stroke,IsHitTestVisible=false};WireLayer.Children.Add(arrow);
            var hit=new System.Windows.Shapes.Path {Data=geometry,Stroke=Brushes.Transparent,StrokeThickness=16,Cursor=Cursors.Hand,ToolTip=$"{Spec(from.Kind).name} ← {Spec(to.Kind).name} · ورودی {PortName(edge.Port)} · انتخاب و Delete برای حذف"};
            hit.MouseLeftButtonDown+=(_,e)=>{if(busy)return;selectedWire=edge;selected=null;connecting=null;Focus();DrawWires();RenderSelection();Inspect();Status.Text="اتصال انتخاب شد؛ کلید Delete را برای حذف بزنید.";e.Handled=true;};WireLayer.Children.Add(hit);
            var add=new Button {Content="+",Width=22,Height=22,Padding=new Thickness(0),FontSize=15,FontWeight=FontWeights.Bold,ToolTip="درج ماژول سازگار در این اتصال",Background=ResourceBrush("Surface"),Foreground=ResourceBrush("PrimaryText"),BorderBrush=ResourceBrush("Border")};
            Canvas.SetLeft(add,route.InsertCenter.X-add.Width/2);Canvas.SetTop(add,route.InsertCenter.Y-add.Height/2);add.Click+=(_,e)=>{e.Handled=true;if(!busy)InsertOnWire(edge);};WireLayer.Children.Add(add);
            var buttonBounds=new Rect(route.InsertCenter.X-add.Width/2,route.InsertCenter.Y-add.Height/2,add.Width,add.Height);
            occupiedButtons.Add(buttonBounds);IncludeWireBounds(geometry.Bounds);IncludeWireBounds(((PathGeometry)arrow.Data).Bounds);IncludeWireBounds(buttonBounds);
            if(inputPorts.Count>1 && CreateWireLabel(PortName(edge.Port),FlattenWireGeometry(geometry),occupiedButtons,occupiedLabels,out var labelBounds) is { } label)
            {
                Canvas.SetLeft(label,labelBounds.Left);Canvas.SetTop(label,labelBounds.Top);WireLayer.Children.Add(label);occupiedLabels.Add(labelBounds);IncludeWireBounds(labelBounds);
            }
        }
        ResizeGraphCanvasToContent();
    }
    private void InsertOnWire(ModuleEdge edge)
    {
        var dialog=new Window {Title="درج ماژول در اتصال",Width=580,Height=500,MinWidth=400,MinHeight=300,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft};
        dialog.SetResourceReference(Window.BackgroundProperty,"Surface");dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText");
        var root=new DockPanel {Margin=new Thickness(16)};var note=new TextBlock {Text="ماژول سازگار را انتخاب کنید. تا تأیید تنظیمات، داده قبلی بدون تغییر عبور می‌کند. ماژول‌های چندورودی پس از اتصال ورودی‌های دیگر قابل تأییدند.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(note,Dock.Top);root.Children.Add(note);
        var grid=new WrapPanel();root.Children.Add(new ScrollViewer {Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});dialog.Content=root;
        foreach(var spec in AvailableTypes) foreach(var port in graph.InsertionPorts(edge,spec.kind))
        {
            var icon=ModuleIcons.Create(spec.kind,36);
            var button=new Button {Content=icon,Width=68,Height=60,Margin=new Thickness(5),ToolTip=spec.name+" · ورودی "+PortName(port)};System.Windows.Automation.AutomationProperties.SetName(button,spec.name+" · "+PortName(port));
            button.Click+=(_,_)=>{try {var from=graph.Nodes.Single(n=>n.Id==edge.From);var to=graph.Nodes.Single(n=>n.Id==edge.To);var node=graph.InsertBetween(edge,spec.kind,port,Math.Clamp((from.X+to.X)/2,0,10000),Math.Clamp((from.Y+to.Y)/2+155,0,10000));selected=node.Id;selectedWire=null;Changed(node.Id);RenderGraph();Inspect();Status.Text="ماژول درج شد؛ تا تأیید تنظیمات در حالت عبور مستقیم است.";dialog.DialogResult=true;}catch(ArgumentException ex){StudioDialogs.Show(dialog,ex.Message);}};grid.Children.Add(button);
        }
        if(grid.Children.Count==0)grid.Children.Add(new TextBlock {Text="ماژول سازگاری برای این اتصال وجود ندارد.",TextWrapping=TextWrapping.Wrap});dialog.ShowDialog();
    }
    private void AddText_Click(object sender,RoutedEventArgs e)=>AddAnnotation(false);
    private void AddFrame_Click(object sender,RoutedEventArgs e) {if(busy)return;if(graph.Annotations.Count>=256){StudioDialogs.Show(this,"حداکثر ۲۵۶ یادداشت مجاز است.");return;} drawingFrame=true;GraphScroll.Cursor=Cursors.Cross;Status.Text="برای رسم کادر روی فضای کار بکشید؛ Escape برای لغو.";}
    private void AddAnnotation(bool frame)
    {
        if(busy)return;if(graph.Annotations.Count>=256){StudioDialogs.Show(this,"حداکثر ۲۵۶ یادداشت مجاز است.");return;}
        var item=new GraphAnnotation {IsFrame=frame,X=Math.Clamp(GraphScroll.HorizontalOffset/zoom+60,0,10000),Y=Math.Clamp(GraphScroll.VerticalOffset/zoom+60,0,10000),Width=frame?350:210,Height=frame?200:65,Text=frame?"گروه ماژول‌ها":"یادداشت"};
        if(EditAnnotation(item)){graph.Annotations.Add(item);dirty=true;UpdateTitle();RenderGraph();}
    }
    private bool EditAnnotation(GraphAnnotation item)
    {
        var dialog=new Window {Title=item.IsFrame?"کادر رنگی":"متن فضای کاری",Width=410,Height=450,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft};dialog.SetResourceReference(Window.BackgroundProperty,"Surface");dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText");
        var panel=new StackPanel {Margin=new Thickness(18)};dialog.Content=panel;
        TextBox Field(string label,string value) {panel.Children.Add(new TextBlock {Text=label,Margin=new Thickness(0,5,0,2)});var field=new TextBox {Text=value,Margin=new Thickness(0,0,0,4)};panel.Children.Add(field);return field;}
        var text=Field("متن",item.Text);text.MaxLength=300;var width=Field("عرض",item.Width.ToString("0"));var height=Field("ارتفاع",item.Height.ToString("0"));var color=Field("رنگ #RRGGBB",item.Color);color.FlowDirection=FlowDirection.LeftToRight;
        var choose=new Button {Content="انتخاب رنگ",Margin=new Thickness(0,6,0,0)};choose.Click+=(_,_)=>{var chosen=ColorChooser.Pick(dialog,color.Text);if(chosen is not null)color.Text=chosen;};panel.Children.Add(choose);
        var ok=new Button {Content="ثبت",Margin=new Thickness(0,10,0,0)};panel.Children.Add(ok);ok.Click+=(_,_)=>{try{int w=Parse(width.Text,0),h=Parse(height.Text,0);string c=color.Text.Trim();if(w is <40 or >2000 || h is <30 or >2000 || c.Length!=7 || c[0]!='#' || !c.Skip(1).All(Uri.IsHexDigit))throw new ArgumentException("ابعاد یا رنگ معتبر نیست.");item.Width=w;item.Height=h;item.Text=text.Text;item.Color=c;dialog.DialogResult=true;}catch(ArgumentException ex){StudioDialogs.Show(dialog,ex.Message);}};return dialog.ShowDialog()==true;
    }
    private void DrawAnnotations()
    {
        AnnotationLayer.Children.Clear();foreach(var item in graph.Annotations)
        {
            var label=new TextBlock {Text=item.Text,Foreground=Brush(item.Color),Margin=new Thickness(8),TextWrapping=TextWrapping.Wrap,FontSize=item.IsFrame?13:15,FontWeight=FontWeights.SemiBold,IsHitTestVisible=false};
            var frame=new Border {Width=item.Width,Height=item.Height,BorderBrush=Brush(item.Color),BorderThickness=new Thickness(item.IsFrame?2:1),CornerRadius=new CornerRadius(item.IsFrame?8:5),Background=item.IsFrame?null:ResourceBrush("GraphSurface"),Child=label,Cursor=Cursors.SizeAll,ToolTip="بکشید برای جابه‌جایی؛ راست‌کلیک برای ویرایش"};
            Canvas.SetLeft(frame,item.X);Canvas.SetTop(frame,item.Y);AnnotationLayer.Children.Add(frame);
            Point anchor=default;double oldX=0,oldY=0;bool moving=false;
            frame.MouseLeftButtonDown+=(_,e)=>{if(busy)return;if(e.ClickCount==2){if(EditAnnotation(item)){dirty=true;UpdateTitle();RenderGraph();}e.Handled=true;return;}moving=true;anchor=e.GetPosition(AnnotationLayer);oldX=item.X;oldY=item.Y;frame.CaptureMouse();e.Handled=true;};
            frame.MouseMove+=(_,e)=>{if(!moving || e.LeftButton!=MouseButtonState.Pressed)return;var p=e.GetPosition(AnnotationLayer);item.X=Math.Clamp(oldX+p.X-anchor.X,0,10000);item.Y=Math.Clamp(oldY+p.Y-anchor.Y,0,10000);Canvas.SetLeft(frame,item.X);Canvas.SetTop(frame,item.Y);ResizeGraphCanvasToContent();};
            frame.MouseLeftButtonUp+=(_,e)=>{if(!moving)return;moving=false;frame.ReleaseMouseCapture();if(item.X!=oldX || item.Y!=oldY){dirty=true;UpdateTitle();}e.Handled=true;};frame.LostMouseCapture+=(_,_)=>moving=false;
            frame.ContextMenu=new ContextMenu();var edit=new MenuItem {Header="ویرایش"};edit.Click+=(_,_)=>{if(!busy && EditAnnotation(item)){dirty=true;UpdateTitle();RenderGraph();}};frame.ContextMenu.Items.Add(edit);var remove=new MenuItem {Header="حذف"};remove.Click+=(_,_)=>{if(busy)return;graph.Annotations.Remove(item);dirty=true;UpdateTitle();RenderGraph();};frame.ContextMenu.Items.Add(remove);
        }
    }
    private void RemoveNode(Guid id) { if (busy) return; Invalidate(id); failedNodes.Remove(id); if(!graph.RemovePendingSplice(id)) graph.Remove(id); if (selected==id) selected=null; if (selectedWire is { } wire && (wire.From==id || wire.To==id)) selectedWire=null; if (connecting==id) connecting=null; Changed(); RenderGraph(); Inspect(); }
    private void Arrange_Click(object sender,RoutedEventArgs e)
    {
        if(busy || graph.Nodes.Count==0) return;
        var dialog=new Window { Title="چیدمان ماژول‌ها", Width=360,Height=240,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft }; dialog.SetResourceReference(Window.BackgroundProperty,"Surface");
        var root=new StackPanel { Margin=new Thickness(20) }; root.Children.Add(new TextBlock { Text=$"تعداد ماژول‌ها: {graph.Nodes.Count}" });
        var row=new TextBox { Text=Math.Ceiling(graph.Nodes.Count/4d).ToString(),Margin=new Thickness(0,5,0,5) }; var col=new TextBox { Text="4",Margin=new Thickness(0,5,0,5) }; root.Children.Add(new TextBlock { Text="ردیف" }); root.Children.Add(row); root.Children.Add(new TextBlock { Text="ستون" }); root.Children.Add(col);
        var apply=new Button { Content="چیدمان",Margin=new Thickness(0,8,0,0) }; root.Children.Add(apply); apply.Click+=(_,_)=>{ try { graph.Arrange(Parse(row.Text,0),Parse(col.Text,0)); dirty=true; UpdateTitle(); RenderGraph(); dialog.DialogResult=true; } catch(ArgumentException ex) { ModuleErrors.Show(dialog,ex); } }; dialog.Content=root; dialog.ShowDialog();
    }
    private void ClearAll_Click(object sender,RoutedEventArgs e)
    {
        if(busy || graph.Nodes.Count==0 || StudioDialogs.Show(this,"همه ماژول‌ها و اتصال‌ها از پروژه حذف شوند؟","حذف همه",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
        graph=new ModuleGraph {Annotations=graph.Annotations}; failedNodes.Clear(); selected=connecting=null; selectedWire=null; Changed(); RenderGraph(); Inspect(); Status.Text="همه ماژول‌ها حذف شدند.";
    }
    private void Preset_Click(object sender,RoutedEventArgs e)
    {
        if(busy || graph.Nodes.Count>0 && StudioDialogs.Show(this,"زنجیره عمومی جایگزین تمام ماژول‌های فعلی شود؟","زنجیره عمومی",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
        var savedPath=projectPath; var notes=graph.Annotations; CreateDefaultGraph(); graph.Annotations=notes; projectPath=savedPath; Changed(); RenderGraph(); Inspect(); Status.Text="زنجیره عمومی ساخته شد.";
    }
    private void CustomPresets_Click(object sender,RoutedEventArgs e)
    {
        if(busy)return;
        var dialog=new Window {Title="زنجیره‌های سفارشی",Width=680,Height=610,MinWidth=520,MinHeight=420,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft};
        dialog.SetResourceReference(Window.BackgroundProperty,"Surface");dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText");
        var root=new Grid {Margin=new Thickness(18)};root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        var top=new StackPanel {Margin=new Thickness(0,0,0,12)};Grid.SetRow(top,0);root.Children.Add(top);
        top.Children.Add(new TextBlock {Text="گراف فعلی را با نام ذخیره کنید؛ زنجیره‌های ذخیره‌شده را می‌توانید بعداً دوباره روی بوم بارگذاری کنید.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        top.Children.Add(new TextBlock {Text="این نسخه‌ها فقط در پوشهٔ محلی حساب ویندوز شما ذخیره می‌شوند و به وب‌سایت ارسال نمی‌شوند. گراف می‌تواند شامل تصویرهای جاسازی‌شده و تنظیمات شما باشد.",TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,0,0,10)});
        top.Children.Add(new TextBlock {Text="نام زنجیرهٔ سفارشی:",Margin=new Thickness(0,0,0,4)});
        var saveRow=new DockPanel {LastChildFill=true};var save=new Button {Content="ذخیرهٔ گراف فعلی",Padding=new Thickness(12,7,12,7),Margin=new Thickness(8,0,0,0)};DockPanel.SetDock(save,Dock.Left);saveRow.Children.Add(save);
        var name=new TextBox {MaxLength=80,Padding=new Thickness(7),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="نام زنجیرهٔ سفارشی"};saveRow.Children.Add(name);top.Children.Add(saveRow);
        var list=new StackPanel();var listScroll=new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetRow(listScroll,1);root.Children.Add(listScroll);
        var close=new Button {Content="بستن",Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,12,0,0),IsCancel=true};Grid.SetRow(close,2);root.Children.Add(close);dialog.Content=root;
        void RefreshList()
        {
            list.Children.Clear();
            try
            {
                var presets=workflowPresetStore.List();
                if(presets.Count==0){list.Children.Add(new TextBlock {Text="هنوز زنجیره‌ای ذخیره نشده است.",Margin=new Thickness(6,12,6,6)});return;}
                foreach(var preset in presets)
                {
                    var row=new Grid {Margin=new Thickness(2,4,2,4),FlowDirection=FlowDirection.RightToLeft};row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});row.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
                    var label=new TextBlock {Text=preset.Name+"  ·  "+preset.SavedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8),TextTrimming=TextTrimming.CharacterEllipsis};row.Children.Add(label);
                    var use=new Button {Content="استفاده",Padding=new Thickness(12,6,12,6),Margin=new Thickness(4)};Grid.SetColumn(use,1);row.Children.Add(use);
                    var remove=new Button {Content="حذف",Padding=new Thickness(12,6,12,6),Margin=new Thickness(4)};remove.SetResourceReference(Control.BackgroundProperty,"DangerBackground");remove.SetResourceReference(Control.ForegroundProperty,"PrimaryText");Grid.SetColumn(remove,2);row.Children.Add(remove);
                    use.Click+=(_,_)=>
                    {
                        if((graph.Nodes.Count>0 || graph.Annotations.Count>0) && StudioDialogs.Show(dialog,"زنجیرهٔ انتخاب‌شده جایگزین گراف فعلی می‌شود. ادامه می‌دهید؟","بارگذاری زنجیره",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
                        try
                        {
                            graph=workflowPresetStore.Load(preset.Id);failedNodes.Clear();selected=graph.Nodes.FirstOrDefault()?.Id;selectedWire=null;connecting=null;results=new Dictionary<Guid,ModuleValue>();
                            projectPath=null;projectPassword=null;openedWithRecovery=false;dirty=true;UpdateTitle();RenderGraph();Inspect();Status.Text="زنجیرهٔ سفارشی بارگذاری شد.";dialog.Close();
                        }
                        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException){ModuleErrors.Show(dialog,ex,"بارگذاری زنجیره");}
                    };
                    remove.Click+=(_,_)=>
                    {
                        if(StudioDialogs.Show(dialog,$"زنجیرهٔ «{preset.Name}» حذف شود؟","حذف زنجیره",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
                        try{workflowPresetStore.Delete(preset.Id);RefreshList();Status.Text="زنجیرهٔ سفارشی حذف شد.";}
                        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){ModuleErrors.Show(dialog,ex,"حذف زنجیره");}
                    };
                    list.Children.Add(row);
                }
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException){list.Children.Add(new TextBlock {Text="خواندن زنجیره‌ها ممکن نشد: "+ex.Message,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,12,6,6)});}
        }
        save.Click+=(_,_)=>
        {
            try{workflowPresetStore.Save(name.Text,graph);name.Clear();RefreshList();Status.Text="زنجیرهٔ فعلی به‌صورت محلی ذخیره شد.";}
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){ModuleErrors.Show(dialog,ex,"ذخیرهٔ زنجیره");}
        };
        RefreshList();dialog.ShowDialog();
    }
    private void Delete_Click(object sender,RoutedEventArgs e) => DeleteSelection();
    private void DeleteSelection() { if(busy)return; if(selectedWire is { } edge) { graph.Disconnect(edge.From,edge.To,edge.Port); selectedWire=null; Changed(edge.To); RenderGraph(); Inspect(); Status.Text="اتصال حذف شد."; } else if(selected is Guid id) RemoveNode(id); }
    private void Workspace_KeyDown(object sender,KeyEventArgs e) { if(e.Key==Key.Escape && drawingFrame) {CancelFrame();e.Handled=true;return;} if(e.Key==Key.F1 && !busy) { Guide_Click(sender,e); e.Handled=true; return; } if(e.Key==Key.Delete && e.OriginalSource is not TextBox && e.OriginalSource is not PasswordBox) { DeleteSelection(); e.Handled=true; } }
    private void ZoomIn_Click(object sender,RoutedEventArgs e) => SetZoom(zoom*1.25);
    private void ZoomOut_Click(object sender,RoutedEventArgs e) => SetZoom(zoom/1.25);
    private void SetZoom(double value) { zoom=Math.Clamp(value,.01,2); GraphCanvas.LayoutTransform=new ScaleTransform(zoom,zoom); ResizeGraphCanvasToContent(); ZoomInRailButton.ToolTip=$"بزرگ‌نمایی · {zoom*100:0}%"; ZoomOutRailButton.ToolTip=$"کوچک‌نمایی · {zoom*100:0}%"; }
    private void CancelFrame() {drawingFrame=false;frameStart=null;if(framePreview is not null)AnnotationLayer.Children.Remove(framePreview);framePreview=null;GraphScroll.ReleaseMouseCapture();GraphScroll.Cursor=null;}
    private void GraphScroll_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if(busy)return;
        if(drawingFrame && e.ChangedButton==MouseButton.Left)
        {
            var p=e.GetPosition(GraphCanvas);if(p.X<0 || p.Y<0 || p.X>10000 || p.Y>10000)return;frameStart=p;framePreview=new Border {BorderBrush=ResourceBrush("Accent"),BorderThickness=new Thickness(2),IsHitTestVisible=false};AnnotationLayer.Children.Add(framePreview);Canvas.SetLeft(framePreview,p.X);Canvas.SetTop(framePreview,p.Y);GraphScroll.CaptureMouse();e.Handled=true;return;
        }
        if (e.ChangedButton != MouseButton.Middle) return;
        panning=true; panOrigin=e.GetPosition(GraphScroll); panX=GraphScroll.HorizontalOffset; panY=GraphScroll.VerticalOffset; GraphScroll.CaptureMouse(); GraphScroll.Cursor=Cursors.ScrollAll; e.Handled=true;
    }
    private void GraphScroll_MouseMove(object sender, MouseEventArgs e)
    {
        if(drawingFrame && frameStart is Point start && framePreview is not null && e.LeftButton==MouseButtonState.Pressed)
        {var p=e.GetPosition(GraphCanvas);double x=Math.Clamp(p.X,0,10000),y=Math.Clamp(p.Y,0,10000);Canvas.SetLeft(framePreview,Math.Min(start.X,x));Canvas.SetTop(framePreview,Math.Min(start.Y,y));framePreview.Width=Math.Min(2000,Math.Abs(x-start.X));framePreview.Height=Math.Min(2000,Math.Abs(y-start.Y));e.Handled=true;return;}
        if (!panning || e.MiddleButton != MouseButtonState.Pressed) return;
        var point=e.GetPosition(GraphScroll); GraphScroll.ScrollToHorizontalOffset(panX + panOrigin.X-point.X); GraphScroll.ScrollToVerticalOffset(panY + panOrigin.Y-point.Y); e.Handled=true;
    }
    private void GraphScroll_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if(drawingFrame && frameStart is not null && framePreview is not null && e.ChangedButton==MouseButton.Left)
        {var item=new GraphAnnotation {IsFrame=true,X=Canvas.GetLeft(framePreview),Y=Canvas.GetTop(framePreview),Width=framePreview.Width,Height=framePreview.Height,Text="گروه ماژول‌ها"};CancelFrame();if(item.Width>=40 && item.Height>=30 && EditAnnotation(item)){graph.Annotations.Add(item);dirty=true;UpdateTitle();RenderGraph();}else Status.Text="رسم کادر لغو شد یا اندازه آن خیلی کوچک بود.";e.Handled=true;return;}
        if (!panning || e.ChangedButton != MouseButton.Middle) return;
        panning=false; GraphScroll.ReleaseMouseCapture(); GraphScroll.Cursor=null; e.Handled=true;
    }
    private void GraphScroll_LostMouseCapture(object sender, MouseEventArgs e) { if (e.OriginalSource==GraphScroll) { panning=false; if(drawingFrame){drawingFrame=false;frameStart=null;if(framePreview is not null)AnnotationLayer.Children.Remove(framePreview);framePreview=null;} GraphScroll.Cursor=null; } }
    private void GraphScroll_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (busy || (Keyboard.Modifiers & ModifierKeys.Control)==0) return;
        var anchor=e.GetPosition(GraphCanvas); var pointer=e.GetPosition(GraphScroll); SetZoom(zoom*(e.Delta>0 ? 1.25 : 0.8)); GraphScroll.UpdateLayout();
        GraphScroll.ScrollToHorizontalOffset(anchor.X*zoom-pointer.X); GraphScroll.ScrollToVerticalOffset(anchor.Y*zoom-pointer.Y); e.Handled=true;
    }
    private ModuleNode? Current => selected is Guid id ? graph.Nodes.FirstOrDefault(n=>n.Id==id) : null;
    private void Inspect()
    {
        Inspector.Children.Clear(); inspectorResultItems.Clear(); var node=Current;
        if(LibraryHint is not null) LibraryHint.Text=node is null ? "برای مشاهدهٔ تنظیمات، یک ماژول را انتخاب کنید." : "انتخاب‌شده: "+Spec(node.Kind).name+" · برای ویرایش دوبار کلیک کنید.";
        if (node is null) { Inspector.Children.Add(Note("برای دیدن تنظیمات، یک گره را انتخاب کنید.")); return; }
        var spec=Spec(node.Kind);
        Inspector.Children.Add(BuildModuleSummary(node,spec));
        var pages=new Dictionary<string,StackPanel>(StringComparer.Ordinal); var pageOrder=new List<string>(); string activeCategory="تنظیمات";
        StackPanel Page(string name)
        {
            if(!pages.TryGetValue(name,out var page)) { page=new StackPanel {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(0,5,0,8),Tag="module-options"}; pages[name]=page; pageOrder.Add(name); }
            return page;
        }
        void AddInspector(UIElement item,string? category=null)
        {
            if(item is ComboBox combo) { combo.HorizontalAlignment=HorizontalAlignment.Stretch; combo.MinHeight=Math.Max(combo.MinHeight,36); }
            if(item is CheckBox check) check.HorizontalAlignment=HorizontalAlignment.Stretch;
            Page(category ?? activeCategory).Children.Add(item);
        }
        void Category(string name) => activeCategory=name;
        void Field(string label,string value,Action<string> assign)
        {
            var row=new Grid {FlowDirection=FlowDirection.RightToLeft,MinHeight=44};row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(2,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(3,GridUnitType.Star)});
            row.Children.Add(new TextBlock {Text=label,FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(6,0,10,0),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Foreground=ResourceBrush("Muted")});
            var input=new TextBox {Text=value,Padding=new Thickness(9,6,9,6),Margin=new Thickness(4),MinHeight=36,FlowDirection=FlowDirection.LeftToRight,VerticalContentAlignment=VerticalAlignment.Center};Grid.SetColumn(input,1);row.Children.Add(input);
            input.LostKeyboardFocus += (_,_) => { if (input.Text!=value) { try { assign(input.Text); Changed(); value=input.Text; } catch (ArgumentException ex) { input.Text=value; ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); } } };
            var card=new Border {Padding=new Thickness(10,7,10,7),Margin=new Thickness(4,4,4,7),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Stretch,Child=row};
            card.SetResourceReference(Border.BackgroundProperty,"GraphSurface");card.SetResourceReference(Border.BorderBrushProperty,"Border");AddInspector(card);
        }
        void Button(string text,Action action)
        {
            var b=new Button {Content=text,Margin=new Thickness(4,6,4,6),Padding=new Thickness(14,8,14,8),MinWidth=160,MinHeight=38,HorizontalAlignment=HorizontalAlignment.Right,FontWeight=FontWeights.SemiBold};
            System.Windows.Automation.AutomationProperties.SetName(b,text);b.Click+=(_,_)=>action();AddInspector(b);
        }
        void Choice(string label,ComboBox combo)
        {
            combo.HorizontalAlignment=HorizontalAlignment.Stretch;combo.MinHeight=Math.Max(combo.MinHeight,38);combo.Margin=new Thickness(4,3,4,4);
            var body=new StackPanel {FlowDirection=FlowDirection.RightToLeft};
            body.Children.Add(new TextBlock {Text=label,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=ResourceBrush("Muted"),Margin=new Thickness(6,2,6,4)});
            body.Children.Add(combo);
            var card=new Border {Background=ResourceBrush("GraphSurface"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(10,7,10,7),Margin=new Thickness(4,4,4,7),HorizontalAlignment=HorizontalAlignment.Stretch,Child=body};
            AddInspector(card);
        }
        switch (node.Kind)
        {
            case ModuleKind.Load:
            case ModuleKind.VectorLoad:
            case ModuleKind.BinaryLoad:
                Category("منبع و بارگذاری");
                AddInspector(BuildImageSourceCard(node)); break;
            case ModuleKind.VectorDesign:
                Category("استودیوی برداری");
                AddInspector(Note(node.VectorSvgBase64 is null
                    ? "یک سند مستقل بسازید یا SVG را از داخل استودیو باز کنید. ابزار قلم بزیه با کلیک و کشیدن دسته‌ها منحنی می‌سازد؛ خروجی SVG قابل ویرایش می‌ماند."
                    : "سند SVG در پروژه جاسازی شده است؛ برای ویرایش گره‌ها، منحنی‌های بزیه، شکل‌ها و لایه‌ها استودیو را باز کنید."));
                Button(node.VectorSvgBase64 is null ? "بازکردن استودیو و ساخت SVG" : "ویرایش سند برداری", async () => await EditVectorDesignAsync(node));
                if (node.VectorSvgBase64 is not null) Button("اجرای سند برداری", async () => await ExecuteAsync(node));
                break;
            case ModuleKind.BlankDesign:
                Category("ابعاد و رنگ بوم");
                AddInspector(Note("برای شروع طراحی از صفر، بوم را با ابعاد و رنگ دلخواه بسازید. سقف چهار میلیون پیکسل است."));
                Field("عرض بوم (پیکسل)",node.Width.ToString(),s=>{int n=Parse(s,0);if(n<1 || (long)n*node.Height>DesignProcessor.MaxPixels)throw new ArgumentException("ابعاد بوم معتبر نیست.");node.Width=n;});
                Field("ارتفاع بوم (پیکسل)",node.Height.ToString(),s=>{int n=Parse(s,0);if(n<1 || (long)n*node.Width>DesignProcessor.MaxPixels)throw new ArgumentException("ابعاد بوم معتبر نیست.");node.Height=n;});
                Field("رنگ پس‌زمینه (#RRGGBB)",node.MaskFill,s=>{var c=FabricSimulation.ParseColor(s);if(c.A!=255)throw new ArgumentException("رنگ پس‌زمینه باید مات باشد.");node.MaskFill=s;});break;
            case ModuleKind.ExportData:
                Category("خروجی‌ها");
                AddInspector(Note("تصویر یا نقشه را وصل و اجرا کنید. برای جدول، خروجی مدیریت رنگ را نیز به پالت وصل کنید."));
                Button("ذخیره تصویر",()=>ExportGraphImage(node)); Button("ذخیره جدول پالت CSV",()=>ExportGraphPalette(node)); break;
            case ModuleKind.BinaryConvert:
                Category("تبدیل تصویر");
                Field("آستانه روشنایی (۰ تا ۲۵۵)",node.Threshold.ToString(),s=>{int n=Parse(s,0);if(n is < 0 or > 255)throw new ArgumentException("آستانه باید بین صفر و ۲۵۵ باشد.");node.Threshold=n;}); var invert=new CheckBox {Content="معکوس کردن سیاه و سفید",IsChecked=node.InvertBinary,Margin=new Thickness(0,8,0,0)};invert.Click+=(_,_)=>{node.InvertBinary=invert.IsChecked==true;Changed(node.Id);};AddInspector(invert);break;
            case ModuleKind.SeamCheck: AddInspector(Note("لبه‌های مقابل مقایسه می‌شوند؛ اختلاف صفر تضمین کیفیت بصری نیست."));break;
            case ModuleKind.Compare: AddInspector(Note("دو تصویر یا دو نقشهٔ پارچه با ابعاد یکسان وصل کنید؛ تفاوت‌ها قرمز می‌شوند."));break;
            case ModuleKind.QualityCheck: AddInspector(Note("دودویی بودن و عرض بررسی می‌شوند. ورودی ماشین اختیاری است؛ این کنترل تأیید دستگاه واقعی نیست."));break;
            case ModuleKind.MachineDefinition:
                Category("ابعاد ماشین");
                AddInspector(Note("شماره زه‌ها در این پنجره از ۱ آغاز می‌شود. نوع سازنده صرفاً مشخصات پروژه است و قالب یا قطبیت خروجی را تأیید نمی‌کند."));
                Field("تعداد کل زه",node.Machine.TotalHooks,s=>node.Machine=node.Machine with { AbsoluteLayout=true, TotalHooks=s });
                Field("زه شروع طرح (از ۱)",PositionNumbers.ToDisplay(node.Machine.DesignStart),s=>node.Machine=node.Machine with { AbsoluteLayout=true, DesignStart=PositionNumbers.ToStored(s) });
                Field("زه شروع پودگذاری (از ۱)",PositionNumbers.ToDisplay(node.Machine.WeftStart),s=>node.Machine=node.Machine with { AbsoluteLayout=true, WeftStart=PositionNumbers.ToStored(s) });
                Category("سازنده و فایل ماشین");
                var maker=new ComboBox { ItemsSource=new[]{"Bonas","Stäubli","Vamatex","Other"}, SelectedItem=node.Manufacturer, Margin=new Thickness(0,10,0,0) };
                var brand=new Image { Height=55,Stretch=Stretch.Uniform,Margin=new Thickness(10) }; var brandFrame=new Border { Child=brand,Background=Brushes.White,Margin=new Thickness(0,8,0,0),CornerRadius=new CornerRadius(4) };
                void ShowBrand(string name) { string? file=name switch { "Bonas"=>"bonas.gif", "Stäubli"=>"staubli.png", _=>null }; brand.Source=file is null ? null : new BitmapImage(new Uri("pack://application:,,,/JacquardStudio;component/Assets/Brands/"+file)); brandFrame.Visibility=file is null ? Visibility.Collapsed : Visibility.Visible; }
                maker.SelectionChanged+=(_,_)=>{if(maker.SelectedItem is string m) { node.Manufacturer=m; ShowBrand(m); Changed(node.Id); }}; Choice("سازندهٔ دستگاه",maker); AddInspector(brandFrame); ShowBrand(node.Manufacturer);
                Button("ذخیره تعریف ماشین (.samm)",()=>SaveMachineProfile(node)); Button("بارگذاری تعریف ماشین (.samm)",()=>LoadMachineProfile(node)); break;
            case ModuleKind.DesignIdentity:
                Category("مشخصات طرح");
                AddInspector(Note("برای هر مشخصه عنوان و متن وارد کنید. خروجی شناسنامه را می‌توان به گزارش متصل کرد."));
                for(int i=0;i<node.DesignFields.Count;i++) { int index=i; var f=node.DesignFields[i]; Field("عنوان",f.Title,s=>node.DesignFields[index]=node.DesignFields[index] with { Title=s }); Field("متن",f.Text,s=>node.DesignFields[index]=node.DesignFields[index] with { Text=s }); Button("حذف این فیلد",()=>{node.DesignFields.RemoveAt(index); Changed(); Inspect();}); }
                Button("افزودن فیلد",()=>{if(node.DesignFields.Count>=50) {StudioDialogs.Show(this,"حداکثر ۵۰ فیلد مجاز است.");return;} node.DesignFields.Add(new DesignField("عنوان جدید", "")); Changed(); Inspect();}); break;
            case ModuleKind.AiAdvisor:
                Category("پرسش و پاسخ · FCC");
                AddInspector(Note($"مدل فعلی: {(string.IsNullOrWhiteSpace(advisorModel)?"انتخاب نشده":advisorModel)}\nFCC محلی: {advisorEndpoint}\nتصویر اختیاری است؛ می‌توانید فقط با متن پرسش کنید. متن و تصویرِ متصل، پس از تأیید به FCC فرستاده می‌شوند. اگر FCC از provider ابری استفاده کند، ممکن است داده را به آن منتقل کند."));
                Button("تنظیم FCC و انتخاب مدل",ConfigureFcc);
                AddInspector(new TextBlock {Text="پرامپت / پرسش",FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=ResourceBrush("Muted"),Margin=new Thickness(6,8,6,2)});
                var advisorPrompt=new TextBox {Text=string.IsNullOrWhiteSpace(node.AiPrompt)?AiDesignAdvisor.DefaultPrompt:node.AiPrompt,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=96,MaxHeight=220,MaxLength=4000,Padding=new Thickness(10),Margin=new Thickness(4)};
                advisorPrompt.TextChanged+=(_,_)=>{if(node.AiPrompt!=advisorPrompt.Text){node.AiPrompt=advisorPrompt.Text;Changed(node.Id);}};
                AddInspector(advisorPrompt);
                Button("ارسال پرسش به FCC",async ()=>await GenerateAdvisorAsync(node));
                if(!string.IsNullOrWhiteSpace(node.AiAdvice))
                {
                    var adviceBox=new TextBox {Text=node.AiAdvice,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=160,MaxHeight=380,Padding=new Thickness(10),Margin=new Thickness(4)};
                    AddInspector(adviceBox);
                    Button("پاک‌کردن پیشنهاد ذخیره‌شده",()=>{node.AiAdvice=null;node.AiAdviceInputHash=null;node.AiAdvicePromptHash=null;Changed(node.Id);Inspect();});
                }
                AddInspector(Note("پیشنهاد در فایل پروژه ذخیره می‌شود و به گزارش متصل‌شده افزوده می‌شود؛ خروجی صرفاً راهنمای متنی است و ماشین‌آماده نیست."));
                break;
            case ModuleKind.AiEdit:
                Category("ماژول هوش مصنوعی قدیمی");
                AddInspector(Note("ویرایش تصویر بیرونی در این نسخه حذف شده است. این گره فقط برای سازگاری با پروژه‌های قدیمی باقی مانده و در صورت داشتن نتیجهٔ معتبرِ ذخیره‌شده، آن را بدون درخواست شبکه نمایش می‌دهد. برای پیشنهاد جدید از ماژول مشاور FCC استفاده کنید."));
                break;
            case ModuleKind.Repeat:
                Category("راپورت و تکرار");
                AddInspector(Note("خروجی مستطیلی و پیوسته است؛ بخش‌های بیرون قاب از سمت مقابل تکرار می‌شوند. ابعاد فرد با نصفِ رو به پایین جابه‌جا می‌شوند."));
                Field("تعداد ستون",node.RepeatColumns.ToString(),s=>{ int n=Parse(s,1); if(n<1) throw new ArgumentException("تعداد ستون باید مثبت باشد."); node.RepeatColumns=n; });
                Field("تعداد ردیف",node.RepeatRows.ToString(),s=>{ int n=Parse(s,1); if(n<1) throw new ArgumentException("تعداد ردیف باید مثبت باشد."); node.RepeatRows=n; });
                var repeat=new ComboBox { ItemsSource=new[]{"مستقیم", "۱/۲ عرضی (ردیف‌های متناوب)", "۱/۲ طولی (ستون‌های متناوب)"}, SelectedIndex=(int)node.RepeatMode }; repeat.SelectionChanged+=(_,_)=>{if(repeat.SelectedIndex>=0) { node.RepeatMode=(RepeatMode)repeat.SelectedIndex; Changed(); }}; Choice("الگوی تکرار",repeat); break;
            case ModuleKind.Report:
                Category("گزارش");
                AddInspector(Note($"{graph.Edges.Count(e=>e.To==node.Id && e.Port=="report")} ماژول به گزارش متصل است. هر خروجی را جداگانه به همین ورودی متصل کنید."));
                Button("نمایش و ذخیره گزارش PDF",async ()=> { if(await ExecuteAsync(node) && results.TryGetValue(node.Id,out var report) && report.ReportItems is { } items) { try { var pages=GraphReport.Render(items); new ReportWindow(pages,"graph",new[]{projectPath}.OfType<string>(),false) { Owner=Window.GetWindow(Inspector) ?? this }.ShowDialog(); } catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or IOException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); } } }); break;
            case ModuleKind.Resize:
                Category("ابعاد تصویر");
                Field("عرض (۰ = عرض ورودی)",node.Width.ToString(),s => node.Width=Parse(s,0)); Field("ارتفاع (۰ = ارتفاع ورودی)",node.Height.ToString(),s => node.Height=Parse(s,0)); break;
            case ModuleKind.Colors:
                Category("مدیریت پالت");
                Field("حداکثر رنگ ۱ تا ۲۵۶",node.ColorLimit.ToString(),s=>node.ColorLimit=Parse(s,0)); break;
            case ModuleKind.Weaves:
                Category("بانک بافت پروژه");
                AddInspector(Note($"{node.Weaves.Count} بافت در این ماژول پروژه ذخیره شده است."));
                for(int i=0;i<node.Weaves.Count;i++) { int index=i; var row=new DockPanel { Margin=new Thickness(0,4,0,0) }; var del=new Button { Content="×", Padding=new Thickness(6,1,6,1) };del.SetResourceReference(Control.BackgroundProperty,"DangerBackground");del.SetResourceReference(Control.ForegroundProperty,"PrimaryText"); DockPanel.SetDock(del,Dock.Left); row.Children.Add(del); del.Click+=(_,_)=> { node.Weaves.RemoveAt(index); node.WeaveNames.RemoveAt(index); foreach(var edge in graph.Edges.Where(e=>e.From==node.Id && e.Port=="weaves")) { var target=graph.Nodes.Single(n=>n.Id==edge.To); foreach(int key in target.WeaveAssignments.Keys.ToArray()) { int old=target.WeaveAssignments[key]; target.WeaveAssignments[key] = old == index ? -1 : old > index ? old-1 : old; } int d=target.DefaultWeaveIndex; target.DefaultWeaveIndex=d==index ? -1 : d>index ? d-1 : d; } Changed(); Inspect(); }; var image=new Image { Source=Fabric3DWindow.PatternBitmap(node.Weaves[i]), Width=36, Height=36, Margin=new Thickness(5), Stretch=Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor); DockPanel.SetDock(image,Dock.Right); row.Children.Add(image); row.Children.Add(new TextBlock { Text=$"{i+1}. {node.WeaveNames[i]} · {node.Weaves[i].Width}×{node.Weaves[i].Height}", VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis }); AddInspector(row); }
                Button("افزودن از بانک بافت",()=>ChooseWeaves(node)); Button("ایجاد بافت جدید",()=>CreateWeave(node)); break;
            case ModuleKind.ApplyWeaves:
                Category("نگاشت رنگ و بافت");
                AddInspector(Note("هر رنگ به بافت انتخابی متصل می‌شود؛ پیش‌فرض، بافت نخست است. پس از اتصال ورودی‌ها اجرا کنید."));
                if (graph.Edges.FirstOrDefault(e=>e.To==node.Id && e.Port=="palette") is { } pe && graph.Edges.FirstOrDefault(e=>e.To==node.Id && e.Port=="weaves") is { } we && results.TryGetValue(pe.From,out var pv) && results.TryGetValue(we.From,out var wv))
                {
                    var weaveNode=graph.Nodes.Single(n=>n.Id==we.From);
                    foreach (int color in pv.Palette!.Colors)
                    {
                        int c=color; var row=new DockPanel {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(4)}; var swatch=new Border {Width=26,Height=26,Background=Brush($"#{c:X6}"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Margin=new Thickness(4)}; DockPanel.SetDock(swatch,Dock.Right);row.Children.Add(swatch);
                        var colorName=new TextBlock {Text=$"#{c:X6}",FontFamily=new FontFamily("Consolas"),FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};DockPanel.SetDock(colorName,Dock.Right);row.Children.Add(colorName);
                        var combo=new ComboBox {ItemsSource=weaveNode.WeaveNames,SelectedIndex=Math.Clamp(node.WeaveAssignments.GetValueOrDefault(c,node.DefaultWeaveIndex),-1,wv.Weaves!.Count-1),MinWidth=120,MinHeight=36,Margin=new Thickness(4)};combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0){node.WeaveAssignments[c]=combo.SelectedIndex;Changed();}};row.Children.Add(combo);
                        AddInspector(new Border {Background=ResourceBrush("GraphSurface"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(6),Margin=new Thickness(4,3,4,6),HorizontalAlignment=HorizontalAlignment.Stretch,Child=row});
                    }
                } break;
            case ModuleKind.Selvedge:
                Category("کناره‌های پارچه");
                Field("عرض کناره چپ",node.Machine.LeftWidth,s=>node.Machine=node.Machine with { LeftWidth=s, LeftPattern=node.Machine.LeftPattern ?? PatternLibrary.Presets[0].Pattern });
                Field("عرض کناره راست",node.Machine.RightWidth,s=>node.Machine=node.Machine with { RightWidth=s, RightPattern=node.Machine.RightPattern ?? PatternLibrary.Presets[0].Pattern }); Button("انتخاب بافت کناره چپ",()=>ChooseSelvedge(node,true)); Button("انتخاب بافت کناره راست",()=>ChooseSelvedge(node,false)); break;
            case ModuleKind.RectangleMask:
                Category("ناحیهٔ ماسک");
                AddInspector(Note("مختصات از گوشه بالا-چپ و صفرمبنا هستند. صفر برای عرض یا ارتفاع یعنی تا انتهای تصویر. سفید انتخاب است."));
                Field("X شروع",node.MaskX.ToString(),s=>node.MaskX=Parse(s,0));Field("Y شروع",node.MaskY.ToString(),s=>node.MaskY=Parse(s,0));Field("عرض ناحیه",node.MaskWidth.ToString(),s=>node.MaskWidth=Parse(s,0));Field("ارتفاع ناحیه",node.MaskHeight.ToString(),s=>node.MaskHeight=Parse(s,0));break;
            case ModuleKind.ApplyMask:
                Category("اعمال ماسک");
                AddInspector(Note("تصویر و ماسک باید هم‌اندازه باشند. فقط خروجی تغییر می‌کند. بیرون انتخاب با رنگ مات جایگزین می‌شود."));
                Field("رنگ بیرون انتخاب #RRGGBB",node.MaskFill,s=>{_=FabricSimulation.ParseColor(s);node.MaskFill=s;});var inverse=new CheckBox {Content="انتخاب معکوس (سیاه حفظ شود)",IsChecked=node.MaskInvert,Margin=new Thickness(0,8,0,0)};inverse.Click+=(_,_)=>{node.MaskInvert=inverse.IsChecked==true;Changed(node.Id);};AddInspector(inverse);break;
            case ModuleKind.MatchPalette:
                Category("تطبیق پالت مرجع");
                AddInspector(Note("پالت طرح و پالت مرجع را وصل کنید. هر رنگ با نزدیک‌ترین رنگ مرجع جایگزین و رنگ‌های هم‌مقصد ادغام می‌شوند. فاصله RGB است و تطبیق آزمایشگاهی نیست. در فاصله برابر، رنگ زودتر در پالت مرجع انتخاب می‌شود."));break;
            case ModuleKind.PeriodicFloats:
                Category("پارامترهای تحلیل");
                AddInspector(Note("تشخیص در راپورت مستقیم؛ بدون اصلاح نقشه. برای بررسی تار و پود از دو ماژول استفاده کنید."));
                Field("حداقل طول فلوت (شامل خود مقدار)",node.FloatMinimum.ToString(),s=>{int n=Parse(s,0);if(n<1)throw new ArgumentException("حداقل طول باید مثبت باشد.");node.FloatMinimum=n;});
                var periodicDir=new ComboBox {ItemsSource=new[]{"تار / عمودی","پود / افقی"},SelectedIndex=node.FloatWarp?0:1};periodicDir.SelectionChanged+=(_,_)=>{node.FloatWarp=periodicDir.SelectedIndex==0;Changed(node.Id);};Choice("جهت بررسی",periodicDir);break;
            case ModuleKind.Floats:
                Category("تحلیل و اصلاح فلوت");
                Field("حداقل طول فلوت",node.FloatMinimum.ToString(),s=>node.FloatMinimum=Parse(s,0));
                var dir=new ComboBox { ItemsSource=new[]{"تار / Warp","پود / Weft"},SelectedIndex=node.FloatWarp?0:1}; dir.SelectionChanged+=(_,_)=>{node.FloatWarp=dir.SelectedIndex==0;Changed();}; Choice("محور بررسی",dir);
                var check=new CheckBox { Content="اصلاح خودکار مرکز فلوت‌ها", IsChecked=node.AutoCorrect, Margin=new Thickness(0,10,0,0) }; check.Click+=(_,_)=>{node.AutoCorrect=check.IsChecked==true;Changed();}; AddInspector(check); break;
            case ModuleKind.Tension: Category("تحلیل کشش"); AddInspector(Note("تحلیل نسبی تار؛ مقدار فیزیکی کشش نیست. خروجی پارچه بدون تغییر ادامه می‌یابد.")); break;
            case ModuleKind.Weft:
                Category("پارامترهای پودگذاری");
                Field("تعداد پود (۰ = بدون فرمان)",node.Machine.WeftCount,s=>{ int count=Parse(s,0); if (count is < 0 or > 256) throw new ArgumentException("تعداد پود باید بین ۰ تا ۲۵۶ باشد."); node.Machine=node.Machine with { AbsoluteLayout=true,BoxEnabled=count>0,WeftCount=s }; });
                Field("توالی پودها",node.Machine.Sequence,s=>node.Machine=node.Machine with { Sequence=s }); AddInspector(Note("برای مشخصات زه‌ها، خروجی ماژول تعریف ماشین را به ورودی ماشین این ماژول متصل کنید."));
                var bottom=new CheckBox { Content="توالی از پایین شروع شود",IsChecked=node.Machine.StartFromBottom,Margin=new Thickness(0,10,0,0) }; bottom.Click+=(_,_)=>{node.Machine=node.Machine with { StartFromBottom=bottom.IsChecked==true };Changed();}; AddInspector(bottom); AddInspector(Note("قلاب‌ها و قطبیت باید مستقل روی دستگاه بررسی شوند.")); break;
            case ModuleKind.Simulation:
                Category("رنگ و نوع نخ");
                Field("رنگ تار #RRGGBB",node.Simulation.WarpColor,s=>node.Simulation=node.Simulation with { WarpColor=s }); Field("رنگ پود #RRGGBB",node.Simulation.WeftColor,s=>node.Simulation=node.Simulation with { WeftColor=s });
                var warpYarn=new ComboBox { ItemsSource=FabricSimulation.YarnNames,SelectedIndex=node.Simulation.WarpYarn,ToolTip="نوع نخ تار" }; warpYarn.SelectionChanged+=(_,_)=>{node.Simulation=node.Simulation with { WarpYarn=warpYarn.SelectedIndex };Changed();}; Choice("نوع نخ تار",warpYarn);
                var weftYarn=new ComboBox { ItemsSource=FabricSimulation.YarnNames,SelectedIndex=node.Simulation.WeftYarn,ToolTip="نوع نخ پود" }; weftYarn.SelectionChanged+=(_,_)=>{node.Simulation=node.Simulation with { WeftYarn=weftYarn.SelectedIndex };Changed();}; Choice("نوع نخ پود",weftYarn);
                Category("تراکم و نمایش");
                Field("نمره نخ تار",node.Simulation.WarpCount,s=>node.Simulation=node.Simulation with { WarpCount=s }); Field("تراکم تار / سانتی‌متر",node.Simulation.WarpDensity,s=>node.Simulation=node.Simulation with { WarpDensity=s }); Field("تراکم پود / سانتی‌متر",node.Simulation.WeftDensity,s=>node.Simulation=node.Simulation with { WeftDensity=s }); Field("چگالی مؤثر نخ",node.Simulation.MaterialDensity,s=>node.Simulation=node.Simulation with { MaterialDensity=s });
                var mode=new ComboBox { ItemsSource=new[]{"معمولی","پرز نخ"},SelectedIndex=Math.Clamp(node.Simulation.Mode,0,1) }; mode.SelectionChanged+=(_,_)=>{node.Simulation=node.Simulation with { Mode=mode.SelectedIndex };Changed();}; Choice("حالت نمایش",mode); break;
            case ModuleKind.Machine:
                Category("قالب خروجی ماشین");
                AddInspector(Note("خروجی آزمایشی. ابتدا ماژول را اجرا و نقشه را بررسی کنید."));
                var format=new ComboBox { ItemsSource=new[]{"JC5","JC6 (نام شامل 6)","Bonas JC5"}, SelectedIndex=node.MachineFormat==4 ? 1 : node.MachineFormat==5 ? 2 : 0 }; format.SelectionChanged+=(_,_)=>{node.MachineFormat=format.SelectedIndex==1 ? 4 : format.SelectedIndex==2 ? 5 : 1;Changed();}; Choice("قالب فایل",format);
                Button("ذخیره فایل ماشین JC5",()=>ExportMachine(node)); break;
        }
        if (results.TryGetValue(node.Id,out var value))
        {
            var resultPanel = new StackPanel { Tag = "module-result" }; AddInspector(resultPanel,"نتیجه"); inspectorResultItems.Add(resultPanel);
            resultPanel.Children.Add(new TextBlock { Text="پیش‌نمایش خروجی",FontSize=13,FontWeight=FontWeights.Bold,Margin=new Thickness(0,18,0,6) });
            if (value.Image is not null) { var image=new Image { Source=value.Image,MaxHeight=220,Stretch=Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor); var preview=new Border {Padding=new Thickness(8),CornerRadius=new CornerRadius(8),Child=image};preview.SetResourceReference(Border.BackgroundProperty,"GraphPreview");resultPanel.Children.Add(preview); }
            if(value.QualityNotes is { } notes) foreach(var note in notes) resultPanel.Children.Add(Note(note));
            if (value.Palette is not null) resultPanel.Children.Add(Note($"{value.Palette.Width} × {value.Palette.Height} · {value.Palette.Colors.Length} رنگ"));
            if (node.Kind==ModuleKind.Floats) resultPanel.Children.Add(Note($"تعداد فلوت‌های یافته‌شده: {value.FloatCount}"));
            if (node.Kind==ModuleKind.Tension && value.Analysis is { } analysis) resultPanel.Children.Add(Note($"میانگین: {analysis.Mean:0.##} · دامنه انحراف: {analysis.DeviationPercent.Min():0.#}% تا {analysis.DeviationPercent.Max():0.#}%"));
        }
        var populatedPages=pageOrder.Where(name=>pages[name].Children.Count>0).ToArray();
        if(populatedPages.Length==0)Inspector.Children.Add(Note("این ماژول در حال حاضر تنظیم جداگانه‌ای ندارد."));
        else if(populatedPages.Length==1)Inspector.Children.Add(pages[populatedPages[0]]);
        else
        {
            var tabs=new TabControl {FlowDirection=FlowDirection.RightToLeft,Background=ResourceBrush("Surface"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),Tag="module-category-tabs",Margin=new Thickness(4,4,4,8)};
            foreach(string name in populatedPages)tabs.Items.Add(new TabItem {Header=name,Content=pages[name],Padding=new Thickness(12,7,12,7)});
            int preferredPage=Array.IndexOf(populatedPages,activeCategory);tabs.SelectedIndex=preferredPage>=0?preferredPage:0;Inspector.Children.Add(tabs);
        }
    }
    private Border Note(string text)
    {
        var note=new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(2),LineHeight=18};
        note.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        var card=new Border {Background=ResourceBrush("GraphSurface"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(12),Margin=new Thickness(4,5,4,8),HorizontalAlignment=HorizontalAlignment.Stretch,Child=note};
        return card;
    }
    private Border BuildModuleSummary(ModuleNode node,(ModuleKind kind,string name,string subtitle) spec)
    {
        var content=new Grid {FlowDirection=FlowDirection.RightToLeft};
        content.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        content.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
        var iconFrame=new Border {Width=58,Height=58,CornerRadius=new CornerRadius(12),Background=ResourceBrush("GraphNode"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),Child=ModuleIcons.Create(node.Kind,42),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,14,0)};
        content.Children.Add(iconFrame);
        var details=new StackPanel {FlowDirection=FlowDirection.RightToLeft,VerticalAlignment=VerticalAlignment.Center};
        details.Children.Add(new TextBlock {Text=string.IsNullOrWhiteSpace(node.Label)?spec.name:node.Label,FontSize=18,FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,2)});
        details.Children.Add(new TextBlock {Text=spec.name,FontSize=11,Foreground=ResourceBrush("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)});
        details.Children.Add(new TextBlock {Text=spec.subtitle,FontSize=9,FontWeight=FontWeights.SemiBold,Foreground=ResourceBrush("Accent"),FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(0,0,0,8)});
        var inputs=ModuleGraph.Inputs(node.Kind);
        var badges=new WrapPanel {FlowDirection=FlowDirection.RightToLeft};
        if(inputs.Count==0)badges.Children.Add(InputBadge("بدون ورودی · منبع مستقل",true));
        else foreach(string port in inputs.Keys)badges.Children.Add(InputBadge(PortName(port),graph.Edges.Any(edge=>edge.To==node.Id && edge.Port==port)));
        details.Children.Add(badges);
        Grid.SetColumn(details,1);content.Children.Add(details);
        return new Border {Tag="module-summary",Background=ResourceBrush("GraphSurface"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(14),Margin=new Thickness(4,4,4,8),HorizontalAlignment=HorizontalAlignment.Stretch,Child=content};
    }
    private Border InputBadge(string label,bool connected)
    {
        var text=new TextBlock {Text=(connected?"✓  ":"○  ")+label,FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=ResourceBrush(connected?"Accent":"Muted"),VerticalAlignment=VerticalAlignment.Center};
        return new Border {Background=ResourceBrush(connected?"GraphSelectedItem":"GraphBackground"),BorderBrush=ResourceBrush(connected?"Accent":"Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,6,2),Child=text};
    }
    private Border BuildImageSourceCard(ModuleNode node)
    {
        bool loaded=!string.IsNullOrWhiteSpace(node.ImagePng);
        var body=new StackPanel {FlowDirection=FlowDirection.RightToLeft};
        var heading=new Grid {FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(0,0,0,10)};
        heading.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        heading.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
        var mark=new Border {Width=46,Height=46,CornerRadius=new CornerRadius(10),Background=ResourceBrush("GraphSelectedItem"),Child=ModuleIcons.Create(node.Kind,34),Margin=new Thickness(0,0,12,0)};
        heading.Children.Add(mark);
        var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        text.Children.Add(new TextBlock {Text=loaded?"منبع تصویر آماده است":"هنوز فایلی انتخاب نشده",FontSize=15,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,3)});
        text.Children.Add(new TextBlock {Text=loaded?(string.IsNullOrWhiteSpace(node.Label)?"تصویر درون پروژه":"فایل: "+node.Label):"یک فایل انتخاب کنید تا پیش‌نمایش و ادامهٔ زنجیرهٔ ماژول‌ها آماده شود.",Foreground=ResourceBrush("Muted"),FontSize=12,TextWrapping=TextWrapping.Wrap});
        if(loaded)text.Children.Add(new TextBlock {Text=$"صفحهٔ {node.SourcePage+1} · تصویر در پروژه ذخیره می‌شود",Foreground=ResourceBrush("Accent"),FontSize=11,Margin=new Thickness(0,5,0,0)});
        Grid.SetColumn(text,1);heading.Children.Add(text);body.Children.Add(heading);
        if(loaded)
        {
            var preview=DecodeModulePreview(node.ImagePng);
            if(preview is not null)
            {
                var picture=new Image {Source=preview,Stretch=Stretch.Uniform,MaxWidth=480,MaxHeight=220,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);
                var frame=new Border {Background=ResourceBrush("GraphBackground"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(8),Margin=new Thickness(0,2,0,12),HorizontalAlignment=HorizontalAlignment.Stretch,Child=picture};
                body.Children.Add(frame);
                body.Children.Add(new TextBlock {Text=$"ابعاد تصویر: {preview.PixelWidth} × {preview.PixelHeight} پیکسل",FlowDirection=FlowDirection.LeftToRight,FontSize=11,Foreground=ResourceBrush("Muted"),Margin=new Thickness(2,0,2,8)});
            }
            else body.Children.Add(Note("پیش‌نمایش این فایل در دسترس نیست؛ می‌توانید فایل یا صفحهٔ دیگری انتخاب کنید."));
        }
        var actions=new StackPanel {Orientation=Orientation.Horizontal,FlowDirection=FlowDirection.RightToLeft,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,4,0,0)};
        var choose=new Button {Content=loaded?"تغییر فایل و صفحه":"انتخاب فایل و صفحه",MinWidth=190,MinHeight=42,Padding=new Thickness(16,8,16,8),FontWeight=FontWeights.SemiBold};
        choose.SetResourceReference(Control.BackgroundProperty,"ActionBackground");choose.SetResourceReference(Control.ForegroundProperty,"AccentForeground");choose.SetResourceReference(Control.BorderBrushProperty,"Accent");
        System.Windows.Automation.AutomationProperties.SetName(choose,loaded?"تغییر فایل و صفحه":"انتخاب فایل و صفحه");
        choose.Click+=async (_,_)=>await ChooseImage(node);actions.Children.Add(choose);body.Children.Add(actions);
        return new Border {Tag="module-source-card",Background=ResourceBrush("ListBackground"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(18),Margin=new Thickness(4,5,4,8),HorizontalAlignment=HorizontalAlignment.Stretch,Child=body};
    }
    private static BitmapSource? DecodeModulePreview(string? payload)
    {
        if(string.IsNullOrWhiteSpace(payload))return null;
        try
        {
            byte[] bytes=Convert.FromBase64String(payload);
            if(bytes.Length==0 || bytes.LongLength>ImageLoader.MaxFileBytes)return null;
            using var stream=new MemoryStream(bytes);
            var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();return frame;
        }
        catch(Exception ex) when(ex is FormatException or IOException or InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException){return null;}
    }
    private static int Parse(string text,int fallback) => NumberInput.TryInt(text,out int n) ? n : throw new ArgumentException("عدد واردشده معتبر نیست.");
    private async Task ChooseImage(ModuleNode node)
    {
        bool vector=node.Kind==ModuleKind.VectorLoad, binary=node.Kind==ModuleKind.BinaryLoad;
        var picker=new OpenFileDialog { Filter=vector ? "SVG، PDF یا AI سازگار با PDF|*.svg;*.pdf;*.ai" : binary ? "نقشه سیاه‌وسفید یا JC5|*.bmp;*.tif;*.tiff;*.png;*.jc5" : "طرح نقشه‌بیتی|*.bmp;*.tif;*.tiff;*.png;*.jpg;*.jpeg;*.gif;*.webp;*.ico;*.wdp;*.jxr", CheckFileExists=true };
        var owner=Window.GetWindow(Inspector) ?? this; if(picker.ShowDialog(owner)!=true) return;
        string ext=System.IO.Path.GetExtension(picker.FileName).ToLowerInvariant(); if(vector ? ext is not (".pdf" or ".ai" or ".svg") : binary ? ext is not (".bmp" or ".tif" or ".tiff" or ".png" or ".jc5") : ext is not (".bmp" or ".tif" or ".tiff" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".ico" or ".wdp" or ".jxr")) { StudioDialogs.Show(owner,"پسوند فایل با نوع ماژول سازگار نیست."); return; }
        bool limitRaster=!binary && !vector;
        try
        {
            busy=true; Status.Text="در حال بارگذاری طرح…"; var first=await Task.Run(()=>ext==".jc5" ? new ImageResult(Jc5Codec.Load(picker.FileName),1,0,"JC5") : ImageLoader.Load(picker.FileName,0,limitRaster,limitRaster)); busy=false;
            ImageResult chosen=first; if(ext!=".jc5") { var pages=new SourcePageWindow(picker.FileName,first,limitRaster,limitRaster) { Owner=owner }; if(pages.ShowDialog()!=true || pages.Result is not { } selectedPage) return; chosen=selectedPage; } if(binary) await Task.Run(()=> {if((long)chosen.Image.PixelWidth*chosen.Image.PixelHeight>DesignProcessor.MaxPixels)throw new InvalidDataException("نقشه باید حداکثر چهار میلیون پیکسل باشد."); _=DesignAnalysis.ReadBinary(chosen.Image);});
            busy=true; var png=await Task.Run(()=>ModuleExecutor.EmbedImage(chosen.Image)); node.ImagePng=png;
            node.VectorPdfBase64=chosen.Vector is { SvgMarkup: null } pdfVector ? Convert.ToBase64String(pdfVector.PdfBytes) : null;
            node.VectorSvgBase64=chosen.Vector?.SvgMarkup is { } svgMarkup ? Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svgMarkup)) : null;
            node.SourcePage=chosen.PageIndex; node.Label=System.IO.Path.GetFileName(picker.FileName); Changed(node.Id); RenderGraph(); Inspect(); Status.Text=$"صفحه {chosen.PageIndex+1} از {chosen.PageCount} انتخاب شد." + (chosen.OriginalWidth>0 ? $" عرض از {chosen.OriginalWidth} به {chosen.Image.PixelWidth} پیکسل کاهش یافت." : "") + (chosen.ColorLimitApplied ? " پالت ورودی حداکثر ۲۵۶ رنگ دارد." : "");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { ModuleErrors.Show(owner,ex); }
        finally { busy=false; }
    }
    private void SaveMachineProfile(ModuleNode node)
    {
        var owner=Window.GetWindow(Inspector) ?? this; var file=new SaveFileDialog { Filter="Machine profile (*.samm)|*.samm",DefaultExt=".samm",AddExtension=true,FileName="machine.samm" }; if(file.ShowDialog(owner)!=true)return;
        try { MachineProfile.Save(file.FileName,node.Machine,node.Manufacturer); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { ModuleErrors.Show(owner,ex); }
    }
    private void LoadMachineProfile(ModuleNode node)
    {
        var owner=Window.GetWindow(Inspector) ?? this; var file=new OpenFileDialog { Filter="Machine profile (*.samm)|*.samm" }; if(file.ShowDialog(owner)!=true)return;
        try { var data=MachineProfile.Load(file.FileName); node.Machine=data.Setup; node.Manufacturer=data.Manufacturer; Changed(); Inspect(); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException) { ModuleErrors.Show(owner,ex); }
    }
    private async Task GenerateAdvisorAsync(ModuleNode node)
    {
        var owner=Window.GetWindow(Inspector) ?? this;
        if(string.IsNullOrWhiteSpace(advisorModel))
        {
            StudioDialogs.Show(owner,"ابتدا در تنظیم FCC فهرست مدل‌ها را بخوانید یا شناسهٔ مدل را وارد کنید.","مدل مشاور انتخاب نشده است",MessageBoxButton.OK,MessageBoxImage.Information);
            ConfigureFcc();
            return;
        }
        Uri endpoint;
        try {endpoint=AiDesignAdvisor.ValidateBaseUrl(advisorEndpoint);}
        catch(ArgumentException ex){ModuleErrors.Show(owner,ex);return;}
        string prompt=string.IsNullOrWhiteSpace(node.AiPrompt)?AiDesignAdvisor.DefaultPrompt:node.AiPrompt.Trim();
        if(prompt.Length>4000){StudioDialogs.Show(owner,"پرامپت نباید بیش از ۴۰۰۰ نویسه باشد.");return;}
        var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="image");
        string? key=advisorKey ?? Environment.GetEnvironmentVariable("FCC_API_KEY");
        string payloadDescription=edge is null ? "متن پرسش" : "متن پرسش و تصویر متصل";
        var consent=StudioDialogs.Show(owner,
            $"{payloadDescription} به FCC محلی روی همین رایانه فرستاده می‌شود:{Environment.NewLine}{endpoint}{Environment.NewLine}{Environment.NewLine}اگر FCC از provider ابری استفاده کند، ممکن است متن و تصویر را به آن provider منتقل کند. سیاست داده و هزینهٔ FCC را بررسی کنید. ادامه می‌دهید؟",
            "رضایت برای ارسال درخواست به FCC",MessageBoxButton.YesNo,MessageBoxImage.Warning);
        if(consent!=MessageBoxResult.Yes)return;
        try
        {
            busy=true;Inspector.IsEnabled=false;GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false;
            Status.Text="در حال دریافت پاسخ از FCC…";
            BitmapSource? image=null;
            if(edge is not null)
            {
                var inputs=await Task.Run(()=>ModuleExecutor.Run(graph,edge.From));
                image=inputs[edge.From].Image ?? throw new InvalidOperationException("تصویر ورودی آماده نیست.");
            }
            string advice=await AiDesignAdvisor.SuggestAsync(image,prompt,advisorModel,endpoint.ToString(),key);
            string? imageHash=image is null ? null : await Task.Run(()=>ModuleExecutor.ImageFingerprint(image));
            node.AiPrompt=prompt;node.AiAdvice=advice;node.AiAdviceInputHash=imageHash;node.AiAdvicePromptHash=AiDesignAdvisor.PromptFingerprint(prompt);
            Changed(node.Id);
            var evaluated=await Task.Run(()=>ModuleExecutor.Run(graph,node.Id));
            MergeResults(evaluated);
            foreach(var evaluatedNode in graph.Nodes.Where(item=>evaluated.ContainsKey(item.Id) && item.PendingInsertionPort is null))evaluatedNode.Configured=true;
            failedNodes.ExceptWith(evaluated.Keys);dirty=true;UpdateTitle();RenderGraph();Inspect();
            Status.Text="پاسخ ذخیره شد؛ آن را پیش از استفاده بازبینی کنید.";
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            node.Configured=false;failedNodes.Add(node.Id);RenderSelection();ModuleErrors.Show(owner,ex);
        }
        finally {busy=false;Inspector.IsEnabled=true;GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true;}
    }
    private static ListBox WeaveGallery(IEnumerable<BankItem> items, bool multiple)
    {
        var list=new ListBox { ItemsSource=items, SelectionMode=multiple ? SelectionMode.Multiple : SelectionMode.Single, ItemsPanel=(ItemsPanelTemplate)Application.Current.FindResource("WeaveGalleryPanel"), ItemTemplate=(DataTemplate)Application.Current.FindResource("WeaveGalleryItem"), ItemContainerStyle=(Style)Application.Current.FindResource("WeaveGalleryListItem") };
        list.SetResourceReference(Control.BackgroundProperty,"ListBackground"); list.SetResourceReference(Control.ForegroundProperty,"PrimaryText"); ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled); return list;
    }
    private void ChooseWeaves(ModuleNode node)
    {
        try
        {
            var items=bank.Load(out int skipped); var dialog=new Window { Title="انتخاب بافت از بانک",Width=450,Height=580,Owner=Window.GetWindow(Inspector) ?? this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft,Background=ResourceBrush("Surface"), Foreground=ResourceBrush("PrimaryText") };
            var root=new DockPanel { Margin=new Thickness(15) }; var hint=new TextBlock { Text="برای انتخاب چند بافت از Ctrl یا Shift استفاده کنید.", TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,10) }; DockPanel.SetDock(hint,Dock.Top); root.Children.Add(hint); var confirm=new Button { Content="افزودن بافت‌های انتخاب‌شده",Margin=new Thickness(0,10,0,0) }; DockPanel.SetDock(confirm,Dock.Bottom); root.Children.Add(confirm);
            var list=WeaveGallery(items, true); root.Children.Add(list); dialog.SetResourceReference(Window.BackgroundProperty,"Surface"); dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText"); dialog.Content=root;
            confirm.Click+=(_,_)=>{ var chosen=list.SelectedItems.OfType<BankItem>().ToArray(); if (node.Weaves.Count+chosen.Length>256) { StudioDialogs.Show(dialog,"حداکثر ۲۵۶ بافت مجاز است."); return; } foreach(var item in chosen) { node.Weaves.Add(new WeavePattern(item.Pattern.Width,item.Pattern.Height,(byte[])item.Pattern.Values.Clone(),WeaveBank.CopyColors(item.Pattern.WeftColors))); node.WeaveNames.Add(item.Name); } if(chosen.Length>0) Changed(); dialog.DialogResult=true; };
            dialog.ShowDialog(); Inspect(); if(skipped>0) Status.Text=$"{skipped} بافت نامعتبر بانک نادیده گرفته شد.";
        } catch (Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); }
    }
    private void ChooseSelvedge(ModuleNode node, bool left)
    {
        try
        {
            var items=bank.Load(out _); var dialog=new Window { Title=left ? "بافت کناره چپ" : "بافت کناره راست",Width=420,Height=540,Owner=Window.GetWindow(Inspector) ?? this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft,Background=ResourceBrush("Surface"), Foreground=ResourceBrush("PrimaryText") };
            var root=new DockPanel { Margin=new Thickness(15) }; var confirm=new Button { Content="انتخاب بافت",Margin=new Thickness(0,10,0,0) }; DockPanel.SetDock(confirm,Dock.Bottom); root.Children.Add(confirm);
            var list=WeaveGallery(items, false); root.Children.Add(list); dialog.SetResourceReference(Window.BackgroundProperty,"Surface"); dialog.SetResourceReference(Window.ForegroundProperty,"PrimaryText"); dialog.Content=root;
            confirm.Click+=(_,_)=>{ if(list.SelectedItem is not BankItem item)return; var p=new WeavePattern(item.Pattern.Width,item.Pattern.Height,(byte[])item.Pattern.Values.Clone(),WeaveBank.CopyColors(item.Pattern.WeftColors)); node.Machine=left ? node.Machine with { LeftPattern=p,LeftName=item.Name } : node.Machine with { RightPattern=p,RightName=item.Name }; Changed(); dialog.DialogResult=true; };
            dialog.ShowDialog(); Inspect();
        } catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); }
    }
    private void CreateWeave(ModuleNode node)
    {
        if(node.Weaves.Count>=256) { StudioDialogs.Show(this,"حداکثر ۲۵۶ بافت مجاز است."); return; }
        var dialog=new MainWindow { Owner=Window.GetWindow(Inspector) ?? this }; dialog.ConfigureWeaveModuleEditor(null,null);
        if(dialog.ShowDialog()==true && dialog.ModuleWeaveResult is { } pattern) { node.Weaves.Add(pattern); node.WeaveNames.Add(dialog.ModuleWeaveName); Changed(); Inspect(); }
    }
    private async Task EditWeaveDesignerAsync(ModuleNode node)
    {
        var dialog=new MainWindow { Owner=this }; dialog.ConfigureWeaveModuleEditor(node.Weaves.FirstOrDefault(), node.WeaveNames.FirstOrDefault());
        if(dialog.ShowDialog()!=true || dialog.ModuleWeaveResult is not { } pattern) return;
        node.Weaves.Clear(); node.WeaveNames.Clear(); node.Weaves.Add(pattern); node.WeaveNames.Add(dialog.ModuleWeaveName); Changed(); await ExecuteAsync(node); RenderGraph();
    }
    private async Task<bool> ExecuteAsync(ModuleNode node, bool applyPending=false, bool previewPending=false)
    {
        if(busy) return false;
        try { busy=true; ModuleLibrary.IsEnabled=false; GraphScroll.IsEnabled=false; Inspector.IsEnabled=false; Status.Text="در حال اجرای مسیر متصل…"; var evaluated=await Task.Run(()=>ModuleExecutor.Run(graph,node.Id,(applyPending || previewPending) ? node.Id : null)); if(applyPending && node.PendingInsertionPort is not null) { node.PendingInsertionPort=null; Invalidate(node.Id); } if(!previewPending || node.PendingInsertionPort is null) MergeResults(evaluated); foreach(var n in graph.Nodes.Where(n=>evaluated.ContainsKey(n.Id) && n.PendingInsertionPort is null)) n.Configured=true; failedNodes.ExceptWith(evaluated.Keys); dirty=true; UpdateTitle(); Status.Text="اجرای مسیر انتخاب‌شده کامل شد."; RenderGraph(); Inspect(); return true; }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or UnauthorizedAccessException) { node.Configured=false;failedNodes.Add(node.Id);RenderSelection();Status.Text="اجرای ماژول ناموفق بود."; ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); return false; }
        finally { busy=false; ModuleLibrary.IsEnabled=true; GraphScroll.IsEnabled=true; Inspector.IsEnabled=true; }
    }
    private async void Run_Click(object sender,RoutedEventArgs e) { if(Current is { } node) await ExecuteAsync(node); }
    private async Task EditModuleAsync(ModuleNode node)
    {
        if(busy) return;
        if (node.Kind == ModuleKind.Simulation) { await EditSimulationAsync(node); return; }
        if (node.Kind is ModuleKind.Floats or ModuleKind.Tension) { await EditFabricAsync(node); return; }
        if (node.Kind == ModuleKind.ApplyWeaves) { await EditWeaveMappingAsync(node); return; }
        if (node.Kind == ModuleKind.AutoWeaves) { await EditAutoWeavesAsync(node); return; }
        if (node.Kind == ModuleKind.Crop) { await EditCropAsync(node); return; }
        if (node.Kind == ModuleKind.VectorDesign) { await EditVectorDesignAsync(node); return; }
        if (node.Kind == ModuleKind.DesignEditor) { await EditDesignAsync(node); return; }
        if (node.Kind == ModuleKind.CreateWeave) { await EditWeaveDesignerAsync(node); return; }
        if (node.Kind is ModuleKind.Resize or ModuleKind.Colors) { await EditLegacyModuleAsync(node); return; }
        int index=graph.Nodes.FindIndex(n=>n.Id==node.Id); var backup=System.Text.Json.JsonSerializer.Deserialize<ModuleNode>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(node))!;
        var assignments=graph.Nodes.ToDictionary(n=>n.Id,n=>(new Dictionary<int,int>(n.WeaveAssignments), n.DefaultWeaveIndex, n.Configured)); var oldResults=results; bool wasDirty=dirty;
        // Prime connected inputs so weave mappings and current output are visible in the dialog.
        try { busy=true; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false; if (ModuleGraph.Inputs(node.Kind).Count > 0 && ModuleGraph.Inputs(node.Kind).Keys.Where(port=>port!="machine" && !(node.Kind==ModuleKind.ExportData && port=="palette")).All(port=>graph.Edges.Any(e=>e.To==node.Id && e.Port==port))) MergeResults(await Task.Run(()=>ModuleExecutor.Run(graph,node.Id))); } catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) { Status.Text=ModuleErrors.Explain(ex); } finally { busy=false; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true; }
        InspectorHost.Content=null; Inspector.Orientation=Orientation.Vertical; Inspect();
        var dialog=new Window { Title=Spec(node.Kind).name,Width=920,Height=760,MinWidth=680,MinHeight=540,Owner=this,Icon=this.Icon,WindowStartupLocation=WindowStartupLocation.CenterOwner,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.CanResizeWithGrip,FlowDirection=FlowDirection.RightToLeft,Background=ResourceBrush("AppBackground"),Foreground=ResourceBrush("PrimaryText"),ShowInTaskbar=false };
        WindowChrome.SetWindowChrome(dialog,new WindowChrome {CaptionHeight=42,ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        var root=new DockPanel {LastChildFill=true,Background=ResourceBrush("AppBackground")};
        var titleBar=new Border {Height=42,Background=ResourceBrush("HeaderBackground"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(0,0,0,1),Tag="module-editor-titlebar"};
        var titleGrid=new Grid {Margin=new Thickness(10,0,4,0),FlowDirection=FlowDirection.LeftToRight};
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});titleGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});titleGrid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        var titleIcon=ModuleIcons.Create(node.Kind,24);titleIcon.Margin=new Thickness(2,0,9,0);Grid.SetColumn(titleIcon,0);titleGrid.Children.Add(titleIcon);
        var titleText=new TextBlock {Text=Spec(node.Kind).name,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,FlowDirection=FlowDirection.RightToLeft};Grid.SetColumn(titleText,1);titleGrid.Children.Add(titleText);
        var close=new Button {Content="✕",Width=42,Height=34,MinHeight=30,Padding=new Thickness(0),Margin=new Thickness(0,0,2,0),Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,ToolTip="بستن پنجره"};
        System.Windows.Automation.AutomationProperties.SetName(close,"بستن پنجره تنظیمات");System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(close,true);Grid.SetColumn(close,2);titleGrid.Children.Add(close);titleBar.Child=titleGrid;
        titleBar.MouseLeftButtonDown+=(_,e)=>
        {
            if(e.ChangedButton!=MouseButton.Left)return;
            if(e.ClickCount==2){dialog.WindowState=dialog.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;e.Handled=true;return;}
            if(e.ButtonState==MouseButtonState.Pressed){try{dialog.DragMove();}catch(InvalidOperationException){}}
        };
        DockPanel.SetDock(titleBar,Dock.Top);root.Children.Add(titleBar);
        var footer=new Border {Tag="module-editor-footer",Background=ResourceBrush("HeaderBackground"),BorderBrush=ResourceBrush("Border"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(18,10,18,10)};
        var footerLayout=new Grid {FlowDirection=FlowDirection.LeftToRight};footerLayout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});footerLayout.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        var footerHint=new TextBlock {Text="تغییرات پیش‌نویس هستند؛ برای ثبت نهایی «اعمال» را بزنید.",FlowDirection=FlowDirection.RightToLeft,TextAlignment=TextAlignment.Left,Foreground=ResourceBrush("Muted"),FontSize=11,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,12,0)};Grid.SetColumn(footerHint,0);footerLayout.Children.Add(footerHint);
        var actions=new StackPanel {Orientation=Orientation.Horizontal,FlowDirection=FlowDirection.RightToLeft,HorizontalAlignment=HorizontalAlignment.Left};
        var apply=new Button {Name="ModuleSettingsApplyButton",Content="اعمال تنظیمات و بستن",Margin=new Thickness(4),Padding=new Thickness(14,8,14,8),MinWidth=158,MinHeight=40,IsDefault=true,FontWeight=FontWeights.SemiBold};
        var cancel=new Button {Name="ModuleSettingsCancelButton",Content="انصراف",Margin=new Thickness(4),Padding=new Thickness(14,8,14,8),MinWidth=108,MinHeight=40,IsCancel=true};
        var run=new Button {Name="ModulePreviewButton",Content="به‌روزرسانی پیش‌نمایش",Margin=new Thickness(4),Padding=new Thickness(14,8,14,8),MinWidth=158,MinHeight=40,ToolTip="اجرای مسیر ماژول و تازه‌کردن پیش‌نمایش"};
        apply.SetResourceReference(Control.BackgroundProperty,"ActionBackground");apply.SetResourceReference(Control.ForegroundProperty,"AccentForeground");apply.SetResourceReference(Control.BorderBrushProperty,"Accent");
        run.SetResourceReference(Control.BackgroundProperty,"ButtonBackground");run.SetResourceReference(Control.BorderBrushProperty,"Border");
        actions.Children.Add(apply);actions.Children.Add(cancel);actions.Children.Add(run);Grid.SetColumn(actions,1);footerLayout.Children.Add(actions);footer.Child=footerLayout;
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        InspectorScrollHost.Margin=new Thickness(20,16,20,14);InspectorScrollHost.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;InspectorScrollHost.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;InspectorScrollHost.CanContentScroll=false;root.Children.Add(InspectorScrollHost);
        dialog.Content=root;
        close.Click+=(_,_)=>{if(!busy)dialog.DialogResult=false;};
        apply.Click+=async (_,_)=>{if(await ExecuteAsync(node,applyPending:true))dialog.DialogResult=true;};
        run.Click+=async (_,_)=>await ExecuteAsync(node,previewPending:true);
        cancel.Click+=(_,_)=>{if(!busy)dialog.DialogResult=false;};
        dialog.Closing+=(_,e)=>{if(busy)e.Cancel=true;};
        bool accepted=dialog.ShowDialog()==true;
        root.Children.Remove(InspectorScrollHost);Inspector.Orientation=Orientation.Vertical;InspectorScrollHost.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;InspectorHost.Content=InspectorScrollHost;
        if (!accepted) { graph.Nodes[index]=backup; foreach(var n in graph.Nodes) if(assignments.TryGetValue(n.Id,out var saved)) { n.WeaveAssignments=saved.Item1; n.DefaultWeaveIndex=saved.Item2; n.Configured=saved.Item3; } results=oldResults; dirty=wasDirty; UpdateTitle(); }
        else { dirty=true; UpdateTitle(); }
        RenderGraph(); Inspect();
    }
    private async Task EditSimulationAsync(ModuleNode node)
    {
        var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="fabric");if(edge is null){StudioDialogs.Show(this,"ابتدا ورودی پارچه را وصل کنید.");return;}
        IReadOnlyDictionary<Guid,ModuleValue> inputs;BitmapSource fabric; string[] rows;
        try {busy=true;GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false;inputs=await Task.Run(()=>ModuleExecutor.Run(graph,edge.From));var input=inputs[edge.From];fabric=input.Composition is null ? input.Image! : CompositionView.Fabric(input.Composition);rows=input.Composition?.RowWefts ?? Array.Empty<string>();}
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException){ModuleErrors.Show(this,ex,"خطای ورودی شبیه‌سازی");return;}
        finally {busy=false;GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true;}
        try {var editor=new SimulationEditorWindow(fabric,rows,node.Simulation,projectPath) {Owner=this};if(editor.ShowDialog()!=true || editor.Result is not { } settings)return;node.Simulation=settings;Changed(node.Id);MergeResults(inputs);await ExecuteAsync(node,applyPending:true);}
        catch(Exception ex) when(ex is ArgumentException or InvalidDataException or InvalidOperationException){ModuleErrors.Show(this,ex,"خطای شبیه‌سازی");}
    }
    private async Task EditFabricAsync(ModuleNode node)
    {
        var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="fabric"); if(edge is null) {StudioDialogs.Show(this,"ابتدا ورودی پارچه را متصل کنید.");return;}
        IReadOnlyDictionary<Guid,ModuleValue> inputs; BitmapSource fabric; WorkflowSession prepared; string hash; int left,right;
        try
        {
            busy=true; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false; inputs=await Task.Run(()=>ModuleExecutor.Run(graph,edge.From)); var input=inputs[edge.From];
            fabric=input.Composition is null ? input.Image! : CompositionView.Fabric(input.Composition); left=input.Composition?.LeftWidth ?? 0; right=input.Composition?.RightWidth ?? 0;
            hash=await Task.Run(()=>ModuleExecutor.ImageFingerprint(fabric));
            if(node.Kind==ModuleKind.Floats && node.FloatImagePng is not null && node.FloatInputHash!=hash && StudioDialogs.Show(this,"ورودی تغییر کرده است؛ اصلاح قبلی فلوت بازنشانی شود؟","فلوت",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            if(node.Kind==ModuleKind.Floats && node.FloatImagePng is not null && node.FloatInputHash==hash) { var edited=await Task.Run(()=>ModuleExecutor.ApplyFloatEdit(input,node.FloatImagePng)); fabric=edited.Composition is null ? edited.Image! : CompositionView.Fabric(edited.Composition); }
            var source=fabric; prepared=await Task.Run(()=> { _=DesignAnalysis.ReadBinary(source); var p=DesignProcessor.Prepare(source,source.PixelWidth,source.PixelHeight,2); var patterns=p.Colors.Select(c=>(WeavePattern?)new WeavePattern(1,1,new[]{c==0 ? (byte)0 : (byte)255})).ToArray(); return WorkflowSession.Restore(source,source,p,2,patterns); });
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) {ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex);return;}
        finally {busy=false; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true;}
        var dialog=new MainWindow { Owner=this }; dialog.ConfigureBinaryModuleEditor(node.Kind,prepared,node.FloatMinimum,node.FloatWarp,left,right); if(dialog.ShowDialog()!=true || dialog.ModuleEditorResult is not { } output)return;
        if(node.Kind==ModuleKind.Floats) { node.FloatImagePng=await Task.Run(()=>ModuleExecutor.EmbedImage(output.PatternPreview!)); node.FloatInputHash=hash; node.FloatMinimum=dialog.EditedFloatMinimum; node.FloatWarp=dialog.EditedFloatWarp; node.AutoCorrect=false; }
        Changed(); MergeResults(inputs); await ExecuteAsync(node,applyPending:true); RenderGraph();
    }
    private static bool SameWeave(WeavePattern a,WeavePattern b) => a.Width==b.Width && a.Height==b.Height && a.Values.SequenceEqual(b.Values) && ((a.WeftColors is null && b.WeftColors is null) || (a.WeftColors is not null && b.WeftColors is not null && a.WeftColors.SequenceEqual(b.WeftColors)));
    private async Task EditWeaveMappingAsync(ModuleNode node)
    {
        var paletteEdge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="palette"); var weaveEdge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="weaves");
        if(paletteEdge is null || weaveEdge is null) {StudioDialogs.Show(this,"ابتدا ورودی رنگ و بافت را متصل کنید.");return;}
        IReadOnlyDictionary<Guid,ModuleValue> colors, weaves; WorkflowSession prepared; BankItem[] choices;
        try
        {
            busy=true; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false;
            colors=await Task.Run(()=>ModuleExecutor.Run(graph,paletteEdge.From)); weaves=await Task.Run(()=>ModuleExecutor.Run(graph,weaveEdge.From));
            var palette=colors[paletteEdge.From].Palette ?? throw new InvalidOperationException("پالت آماده نیست."); var source=colors[paletteEdge.From].Image!; var available=weaves[weaveEdge.From].Weaves ?? throw new InvalidOperationException("بافت‌ها آماده نیستند."); var weaveNode=graph.Nodes.Single(n=>n.Id==weaveEdge.From);
            choices=available.Select((p,i)=>new BankItem { Name=weaveNode.WeaveNames[i],Pattern=p }).ToArray();
            var patterns=palette.Colors.Select(c=>{if(node.CustomWeaves.TryGetValue(c,out var custom))return custom; int k=node.WeaveAssignments.GetValueOrDefault(c,node.DefaultWeaveIndex); return k>=0 && k<available.Count ? available[k] : null;}).ToArray();
            prepared=await Task.Run(()=>WorkflowSession.Restore(source,source,palette,palette.Colors.Length,patterns));
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex);return; }
        finally { busy=false; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true; }
        var dialog=new MainWindow { Owner=this }; dialog.ConfigureModuleEditor(ModuleKind.ApplyWeaves,prepared,choices); if(dialog.ShowDialog()!=true || dialog.ModuleEditorResult is not { } result)return;
        var assignments=new Dictionary<int,int>(); var custom=new Dictionary<int,WeavePattern>();
        for(int i=0;i<result.Palette!.Colors.Length;i++) { var pattern=result.Patterns[i]!; int index=Array.FindIndex(choices,item=>SameWeave(item.Pattern,pattern)); int color=result.Palette.Colors[i]; if(index>=0) assignments[color]=index; else custom[color]=pattern; }
        node.WeaveAssignments=assignments; node.DefaultWeaveIndex=-1; node.CustomWeaves=custom; Changed(); MergeResults(colors); MergeResults(weaves); await ExecuteAsync(node,applyPending:true); RenderGraph();
    }
    private async Task EditAutoWeavesAsync(ModuleNode node)
    {
        var pe=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="palette"); var we=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="weaves");
        if(pe is null || we is null) {StudioDialogs.Show(this,"ابتدا پالت رنگ و بانک بافت را متصل کنید.");return;}
        IReadOnlyDictionary<Guid,ModuleValue> colors, patterns;
        try { busy=true; colors=await Task.Run(()=>ModuleExecutor.Run(graph,pe.From)); patterns=await Task.Run(()=>ModuleExecutor.Run(graph,we.From)); }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) {ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex);return;}
        finally {busy=false;}
        var palette=colors[pe.From].Palette!; var available=patterns[we.From].Weaves!; var source=graph.Nodes.Single(n=>n.Id==we.From);
        var draft=new Dictionary<int,int>(node.WeaveAssignments); var custom=new Dictionary<int,WeavePattern>(node.CustomWeaves);
        var dialog=new Window { Title="بافت‌ریزی خودکار", Width=900,Height=650,MinWidth=600,MinHeight=450,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft }; dialog.SetResourceReference(Window.BackgroundProperty,"Surface");
        var root=new DockPanel { Margin=new Thickness(16) }; var actions=new WrapPanel(); DockPanel.SetDock(actions,Dock.Top); root.Children.Add(actions);
        var apply=new Button { Content="اعمال تنظیمات و بستن",Margin=new Thickness(4) }; apply.SetResourceReference(Control.BackgroundProperty,"ActionBackground");apply.SetResourceReference(Control.ForegroundProperty,"AccentForeground"); actions.Children.Add(apply);
        var cancel=new Button { Content="انصراف",Margin=new Thickness(4),IsCancel=true }; actions.Children.Add(cancel);
        var assign=new Button { Content="اختصاص جفت‌های انتخاب‌شده",Margin=new Thickness(4) }; actions.Children.Add(assign);
        var note=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,5,4,10) }; DockPanel.SetDock(note,Dock.Bottom); root.Children.Add(note);
        var columns=new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition()); columns.ColumnDefinitions.Add(new ColumnDefinition()); root.Children.Add(columns);
        var colorList=new ListBox { SelectionMode=SelectionMode.Extended,Margin=new Thickness(5) }; var weaveList=new ListBox { SelectionMode=SelectionMode.Extended,Margin=new Thickness(5) }; Grid.SetColumn(weaveList,1); columns.Children.Add(colorList); columns.Children.Add(weaveList);
        for(int i=0;i<palette.Colors.Length;i++) { int c=palette.Colors[i]; colorList.Items.Add(new ListBoxItem { Tag=i,Content=$"رنگ {i+1} · #{c:X6}" }); }
        for(int i=0;i<available.Count;i++) weaveList.Items.Add(new ListBoxItem { Tag=i,Content=$"{i+1} · {source.WeaveNames[i]}" });
        void Refresh() { var remaining=Enumerable.Range(0,palette.Colors.Length).Where(i=>!custom.ContainsKey(palette.Colors[i]) && (!draft.TryGetValue(palette.Colors[i],out var j) || j<0 || j>=available.Count)).ToArray(); note.Text="رنگ‌های بدون بافت: " + (remaining.Length==0 ? "هیچ‌کدام" : string.Join("، ",remaining.Select(i=>$"{i+1} (#{palette.Colors[i]:X6})"))); }
        assign.Click+=(_,_)=>{ var cs=colorList.SelectedItems.Cast<ListBoxItem>().Select(x=>(int)x.Tag).Order().ToArray(); var ws=weaveList.SelectedItems.Cast<ListBoxItem>().Select(x=>(int)x.Tag).Order().ToArray(); if(cs.Length==0 || ws.Length==0) { StudioDialogs.Show(dialog,"رنگ و بافت را انتخاب کنید.");return; } draft=AutoWeaveAssignments.Pair(palette.Colors,available.Count,cs,ws,draft).ToDictionary(x=>x.Key,x=>x.Value); for(int i=0;i<Math.Min(cs.Length,ws.Length);i++) custom.Remove(palette.Colors[cs[i]]); Refresh(); };
        apply.Click+=(_,_)=>dialog.DialogResult=true; dialog.Content=root; Refresh();
        if(dialog.ShowDialog()!=true)return;
        node.WeaveAssignments=draft; node.CustomWeaves=custom; node.DefaultWeaveIndex=-1; Changed(node.Id); MergeResults(colors); MergeResults(patterns);
        if(palette.Colors.All(c=>custom.ContainsKey(c) || draft.TryGetValue(c,out int index) && index>=0 && index<available.Count)) await ExecuteAsync(node,applyPending:true); else { Status.Text="رنگ‌های بدون بافت را در ماژول مشخص کنید؛ خروجی تا تکمیل آماده نیست."; RenderGraph(); }
    }
    private async Task EditDesignAsync(ModuleNode node)
    {
        var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="image"); bool standalone=edge is null;
        var settings=new DesignBlankSettings(node.DesignWidth,node.DesignHeight,node.DesignWarpDensity,node.DesignWeftDensity);
        if(standalone) { var setup=new DesignBlankWindow(settings){Owner=this};if(setup.ShowDialog()!=true || setup.Result is null)return;settings=setup.Result; }
        IReadOnlyDictionary<Guid,ModuleValue> inputs=new Dictionary<Guid,ModuleValue>(); BitmapSource source; string hash;
        try { busy=true; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false; if(standalone)source=await Task.Run(()=>DesignCanvas.Blank(settings.Width,settings.Height,Colors.White));else {inputs=await Task.Run(()=>ModuleExecutor.Run(graph,edge!.From));source=inputs[edge!.From].Image ?? throw new InvalidOperationException("تصویر ورودی آماده نیست.");} hash=await Task.Run(()=>ModuleExecutor.ImageFingerprint(source)); }
        catch(Exception ex) when(ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) {ModuleErrors.Show(this,ex);return;}
        finally {busy=false;GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true;}
        bool compatible=node.DesignEditInputHash==hash && node.DesignStandalone==standalone;
        if((node.DesignEditPng is not null || node.DesignEditDocument is not null) && !compatible && StudioDialogs.Show(this,"ورودی یا ابعاد تغییر کرده است. ویرایش قبلی کنار گذاشته شود؟","طراحی",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
        try
        {
            BitmapSource initial=source;
            if(node.DesignEditDocument is null && node.DesignEditPng is not null && compatible)
            {
                byte[] bytes=Convert.FromBase64String(node.DesignEditPng); if(bytes.Length>ImageLoader.MaxFileBytes) throw new InvalidDataException("تصویر بیش از حد بزرگ است.");
                using var stream=new MemoryStream(bytes); var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                if(frame.PixelWidth!=source.PixelWidth || frame.PixelHeight!=source.PixelHeight) throw new InvalidDataException("ابعاد تصویر طراحی معتبر نیست."); frame.Freeze(); initial=frame;
            }
            var editor=new DesignEditorWindow(initial,compatible ? node.DesignEditDocument : null,standalone ? settings : null) {Owner=this}; if(editor.ShowDialog()!=true || editor.Result is null || editor.Document is null)return;
            string encoded=await Task.Run(()=>ModuleExecutor.EmbedImage(editor.Result)); node.DesignEditPng=encoded;node.DesignEditDocument=editor.Document;node.DesignEditInputHash=hash;node.DesignStandalone=standalone;
            if(standalone){node.DesignWidth=settings.Width;node.DesignHeight=settings.Height;node.DesignWarpDensity=settings.WarpDensity;node.DesignWeftDensity=settings.WeftDensity;}
            Changed(node.Id);MergeResults(inputs);await ExecuteAsync(node,applyPending:true);RenderGraph();
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) {ModuleErrors.Show(this,ex);}
    }
    private async Task EditVectorDesignAsync(ModuleNode node)
    {
        try
        {
            VectorDesignDocument? initial = null;
            if (!string.IsNullOrEmpty(node.VectorSvgBase64))
            {
                if (node.VectorSvgBase64.Length > ImageLoader.MaxFileBytes * 2) throw new InvalidDataException("سند SVG جاسازی‌شده بیش از حد بزرگ است.");
                byte[] bytes = Convert.FromBase64String(node.VectorSvgBase64);
                if (bytes.Length > ImageLoader.MaxFileBytes) throw new InvalidDataException("سند SVG جاسازی‌شده بیش از حد بزرگ است.");
                string markup = new System.Text.UTF8Encoding(false, true).GetString(bytes);
                initial = VectorDesignDocument.FromSvg(markup);
            }

            var editor = new VectorEditorWindow(initial) { Owner = this };
            if (editor.ShowDialog() != true || editor.ResultSvg is not { } svg) return;
            byte[] svgBytes = System.Text.Encoding.UTF8.GetBytes(svg);
            if (svgBytes.Length > ImageLoader.MaxFileBytes) throw new InvalidDataException("سند SVG بیش از سقف ۱۲۸ مگابایت است.");
            node.VectorSvgBase64 = Convert.ToBase64String(svgBytes);
            node.VectorPdfBase64 = null;
            node.SourcePage = 0;
            Changed(node.Id);
            await ExecuteAsync(node, applyPending: true);
            RenderGraph();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException)
        {
            ModuleErrors.Show(Window.GetWindow(Inspector) ?? this, ex, "خطای سند SVG");
        }
    }
    private async Task EditCropAsync(ModuleNode node)
    {
        IReadOnlyDictionary<Guid,ModuleValue>? input=null;
        var dialog=new GraphCropWindow(async ()=>{
            var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="image") ?? throw new InvalidOperationException("ابتدا خروجی تصویر را به ورودی این ماژول متصل کنید.");
            IReadOnlyDictionary<Guid,ModuleValue> evaluated; BitmapSource image; string hash;
            try { busy=true; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=false; evaluated=await Task.Run(()=>ModuleExecutor.Run(graph,edge.From)); image=evaluated[edge.From].Image ?? throw new InvalidOperationException("تصویر ورودی آماده نیست."); hash=await Task.Run(()=>ModuleExecutor.ImageFingerprint(image)); }
            finally { busy=false; GraphScroll.IsEnabled=ModuleLibrary.IsEnabled=true; }
            if(node.Crop is { } prior && prior.InputHash!=hash && StudioDialogs.Show(this,"تصویر ورودی عوض شده است؛ برش قبلی بازنشانی شود؟","برش",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) throw new InvalidOperationException("برش قبلی حفظ شد؛ ورودی قبلی را بازگردانید.");
            input=evaluated; return (image,node.Crop?.InputHash==hash ? node.Crop : null,hash);
        }) { Owner=this };
        if(dialog.ShowDialog()!=true || dialog.Result is not { } crop || input is null) return;
        node.Crop=crop; Changed(node.Id); MergeResults(input); await ExecuteAsync(node,applyPending:true); RenderGraph();
    }
    private async Task EditLegacyModuleAsync(ModuleNode node)
    {
        var edge=graph.Edges.SingleOrDefault(e=>e.To==node.Id && e.Port=="image"); if(edge is null) { StudioDialogs.Show(this,"ابتدا ورودی تصویر این ماژول را متصل کنید."); return; }
        BitmapSource source; IReadOnlyDictionary<Guid,ModuleValue> inputs; WorkflowSession prepared; string hash;
        try
        {
            busy=true; ModuleLibrary.IsEnabled=false; GraphScroll.IsEnabled=false; Status.Text="در حال آماده‌سازی ورودی ماژول…";
            inputs=await Task.Run(()=>ModuleExecutor.Run(graph,edge.From)); source=inputs[edge.From].Image ?? throw new InvalidOperationException("ورودی تصویر آماده نیست."); hash=await Task.Run(()=>ModuleExecutor.ImageFingerprint(source));
            if (node.Kind==ModuleKind.Colors && node.ColorEdit is { } prior && prior.InputHash!=hash && StudioDialogs.Show(this,"ورودی تصویر تغییر کرده است. ویرایش رنگ قبلی با پالت جدید جایگزین شود؟","ورودی تغییر کرده",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            prepared=await Task.Run(()=> {
                if(node.Kind==ModuleKind.Resize) { var s=new WorkflowSession(source,inputs[edge.From].Vector); s.ApplySize(node.Width==0 ? source.PixelWidth : node.Width,node.Height==0 ? source.PixelHeight : node.Height); return s; }
                var edit=node.ColorEdit; var raw=DesignProcessor.Prepare(source,source.PixelWidth,source.PixelHeight,node.ColorDistance>0 ? 256 : node.ColorLimit); var palette=edit is not null && edit.InputHash==hash ? edit.Palette : PaletteSimilarity.Reduce(raw,new bool[raw.Colors.Length],node.ColorLimit,node.ColorDistance).Palette;
                return WorkflowSession.Restore(source,source,palette,node.ColorLimit,new WeavePattern?[palette.Colors.Length],lockedColors:edit is not null && edit.InputHash==hash ? edit.Locks : null,colorDistance:node.ColorDistance);
            });
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex,"خطای ورودی ماژول"); return; }
        finally { busy=false; ModuleLibrary.IsEnabled=true; GraphScroll.IsEnabled=true; }
        var dialog=new MainWindow { Owner=this }; dialog.ConfigureModuleEditor(node.Kind,prepared);
        if(dialog.ShowDialog()!=true || dialog.ModuleEditorResult is not { } output) return;
        if(node.Kind==ModuleKind.Resize) { node.Width=output.Resized!.PixelWidth; node.Height=output.Resized.PixelHeight; }
        else { node.ColorLimit=output.AppliedColorLimit!.Value; node.ColorDistance=output.AppliedColorDistance; node.ColorEdit=new ModuleColorEdit(hash,output.Palette!, (bool[])output.LockedColors.Clone()); }
        Changed(); MergeResults(inputs); await ExecuteAsync(node,applyPending:true); RenderGraph();
    }
    private void ExportGraphImage(ModuleNode node)
    {
        var owner=Window.GetWindow(Inspector) ?? this; if(!results.TryGetValue(node.Id,out var result) || result.Image is null) {StudioDialogs.Show(owner,"ابتدا ماژول خروجی را اجرا کنید.");return;}
        var dialog=new SaveFileDialog {Filter="PNG (*.png)|*.png|BMP (*.bmp)|*.bmp|TIFF (*.tif)|*.tif",AddExtension=true,FileName="export.png"}; if(dialog.ShowDialog(owner)!=true)return;
        try {GraphExports.SaveImage(result.Image,dialog.FileName,new[]{projectPath}.OfType<string>());Status.Text="تصویر ذخیره شد.";} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) {ModuleErrors.Show(owner,ex,"خطای خروجی تصویر");}
    }
    private void ExportGraphPalette(ModuleNode node)
    {
        var owner=Window.GetWindow(Inspector) ?? this; if(!results.TryGetValue(node.Id,out var result) || result.Palette is null) {StudioDialogs.Show(owner,"پالت را وصل و ماژول خروجی را اجرا کنید.");return;}
        var dialog=new SaveFileDialog {Filter="CSV (*.csv)|*.csv",AddExtension=true,FileName="palette.csv"};if(dialog.ShowDialog(owner)!=true)return;
        try {GraphExports.SavePalette(result.Palette,dialog.FileName,new[]{projectPath}.OfType<string>());Status.Text="جدول پالت ذخیره شد.";} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or InvalidDataException) {ModuleErrors.Show(owner,ex,"خطای خروجی جدول");}
    }
    private void ExportMachine(ModuleNode node)
    {
        if(!results.TryGetValue(node.Id,out var value) || value.Image is null) { StudioDialogs.Show(this,"ابتدا ماژول ماشین را اجرا کنید."); return; }
        var dialog=new SaveFileDialog { Filter="JC5 (*.jc5)|*.jc5",FileName=MachineFileNaming.SuggestedName(node.MachineFormat),AddExtension=true }; if(dialog.ShowDialog(this)!=true) return;
        if (!MachineFileNaming.ValidDestination(dialog.FileName,node.MachineFormat)) { StudioDialogs.Show(this,"نام یا پسوند فایل برای قالب انتخاب‌شده معتبر نیست."); return; }
        try { Jc5Codec.Save(value.Image,dialog.FileName,new[]{projectPath}.OfType<string>()); Status.Text="فایل آزمایشی ماشین ذخیره شد؛ پیش از تولید آن را بررسی کنید."; } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { ModuleErrors.Show(Window.GetWindow(Inspector) ?? this,ex); }
    }
    private bool ConfirmDiscard() { if(!dirty)return true; var result=StudioDialogs.Show(this,"تغییرات پروژه ذخیره نشده‌اند. ذخیره شوند؟","پروژه",MessageBoxButton.YesNoCancel,MessageBoxImage.Warning); return result==MessageBoxResult.No || result==MessageBoxResult.Yes && SaveGraph(false); }
    private void Legacy_Click(object sender,RoutedEventArgs e) { if(!busy) new MainWindow().Show(); }
    private void New_Click(object sender,RoutedEventArgs e) { if(busy || !ConfirmDiscard())return; CreateDefaultGraph(); projectPassword=null; openedWithRecovery=false; dirty=false; UpdateTitle(); RenderGraph(); Inspect(); }
    private void Open_Click(object sender,RoutedEventArgs e)
    {
        if(busy)return; var dialog=new OpenFileDialog { Filter="SAM projects (*.sam)|*.sam|Graph project (*.jgw)|*.jgw" }; if(dialog.ShowDialog(this)!=true || !ConfirmDiscard())return;
        try
        {
            if(!ModuleProjectFile.IsGraph(dialog.FileName)) { if(!dialog.FileName.EndsWith(".sam",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("پروژه گراف معتبر نیست."); var legacy=new MainWindow(); legacy.Show(); legacy.OpenLegacyProject(dialog.FileName); Status.Text="پروژه SAM قدیمی در محیط سازگار باز شد."; return; }
            bool encrypted=ModuleProjectFile.IsEncrypted(dialog.FileName); string? password=null; ModuleGraph loaded;
            if(encrypted) {var prompt=new PasswordPrompt("بازکردن پروژه","رمز پروژه را وارد کنید.") {Owner=this}; if(prompt.ShowDialog()!=true)return; password=prompt.Password; loaded=ModuleProjectFile.LoadEncrypted(dialog.FileName,password);}
            else loaded=ModuleProjectFile.Load(dialog.FileName);
            graph=loaded; failedNodes.Clear(); projectPath=dialog.FileName; projectPassword=password; openedWithRecovery=password is not null && EncryptedProject.IsRecoveryPassword(password); selected=graph.Nodes.FirstOrDefault()?.Id; selectedWire=null; connecting=null; results=new Dictionary<Guid,ModuleValue>(); dirty=false; UpdateTitle(); RenderGraph(); Inspect();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Text.Json.JsonException or NotSupportedException) { ModuleErrors.Show(this,ex,"خطای بازکردن پروژه"); }
    }
    private bool SaveGraph(bool saveAs)
    {
        string? target=projectPath, password=projectPassword; bool recovery=openedWithRecovery;
        if(saveAs || target is null || !target.EndsWith(".sam",StringComparison.OrdinalIgnoreCase))
        {
            var dialog=new SaveFileDialog { Filter="SAM graph project (*.sam)|*.sam",FileName=target is null ? "project.sam" : System.IO.Path.GetFileNameWithoutExtension(target)+".sam",AddExtension=true,DefaultExt=".sam" }; if(dialog.ShowDialog(this)!=true)return false; target=dialog.FileName;
        }
        if(password is null)
        {
            var prompt=new PasswordPrompt("رمز پروژه","برای ذخیره، رمز پروژه (حداقل ۸ نویسه) را وارد و تکرار کنید. رمز بازیابی مشترک در همه نسخه‌ها قابل استخراج است و محرمانگی را محدود می‌کند.",true) {Owner=this}; if(prompt.ShowDialog()!=true)return false; password=prompt.Password;
        }
        else if(saveAs)
        {
            var prompt=new PasswordPrompt("رمز پروژه","برای نسخهٔ جدید رمز را وارد و تکرار کنید. رمز بازیابی مشترک قابل استخراج است و محرمانگی را محدود می‌کند.",true) {Owner=this}; if(prompt.ShowDialog()!=true)return false; password=prompt.Password; recovery=false;
        }
        if(recovery) { var prompt=new PasswordPrompt("تعیین رمز جدید","پروژه با رمز بازیابی باز شده است. برای ذخیره، یک رمز جدید تعیین کنید؛ رمز قبلی دیگر معتبر نخواهد بود.",true) {Owner=this}; if(prompt.ShowDialog()!=true)return false; password=prompt.Password; recovery=false; }
        try {if(password is null) ModuleProjectFile.Save(target!,graph); else ModuleProjectFile.SaveEncrypted(target!,graph,password); projectPassword=password;openedWithRecovery=recovery;projectPath=target; dirty=false; UpdateTitle(); Status.Text="پروژه ماژولی ذخیره شد."; StudioNotifications.Show(this,"ذخیره شد","پروژه ماژولی ذخیره شد."); return true; } catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { ModuleErrors.Show(this,ex,"خطای ذخیره پروژه"); return false; }
    }
    private void Save_Click(object sender,RoutedEventArgs e) { if(!busy) SaveGraph(false); }
    private void SaveAs_Click(object sender,RoutedEventArgs e) { if(!busy) SaveGraph(true); }
    private void Window_Closing(object sender,System.ComponentModel.CancelEventArgs e) { if(closing)return; if(busy || !ConfirmDiscard()) { e.Cancel=true; return; } closing=true; }
}
