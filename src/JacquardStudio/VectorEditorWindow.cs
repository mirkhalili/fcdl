using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;

namespace JacquardStudio;

/// <summary>Inkscape-inspired, theme-aware SVG workspace with editable Bézier paths and layers.</summary>
public sealed class VectorEditorWindow : Window
{
    private enum Tool { Select, Nodes, Bezier, Curve, ConvertLineToBezier, Pencil, SmoothPath, Rectangle, Ellipse, Star, Spiral, Stamp, Line, Text, Dropper, Pan, Zoom }
    private static readonly (Tool Tool, string Name, string Shortcut, string Glyph)[] ToolSpecs =
    {
        (Tool.Select, "انتخاب و جابه‌جایی", "S / F1", "M5,3 L19,15 12,15 9,21 Z"),
        (Tool.Nodes, "ویرایش گره‌ها و دسته‌ها", "N", "M4,4 H20 V20 H4 Z M4,4 L20,20 M20,4 L4,20"),
        (Tool.Curve, "منحنی سه‌مرحله‌ای؛ آغاز، پایان، قوس؛ Shift برای تقارن", "C", "M3,17 C7,2 17,2 21,17 M3,17 L21,17 M12,4 V2"),
        (Tool.Bezier, "قلم بزیه؛ کلیک برای گوشه و کشیدن برای منحنی", "B", "M4,19 C4,5 20,5 20,19 M4,19 H20 M4,19 L4,16 M20,19 L20,16"),
        (Tool.ConvertLineToBezier, "تبدیل پاره‌خط مستقیم به منحنی بزیه", "G", "M4,19 L20,5 M4,19 L8,19 M20,5 L16,5 M11,12 L8,9 M13,12 L16,15"),
        (Tool.Pencil, "مداد آزاد", "P", "M4,20 L6,14 16,4 20,8 10,18 Z M6,14 L10,18"),
        (Tool.SmoothPath, "هموارسازی خط آزاد به منحنی بزیهٔ استاندارد", "K", "M3,18 C6,18 6,6 10,9 C13,12 14,17 17,10 C19,6 20,5 21,5"),
        (Tool.Rectangle, "مستطیل و مربع", "R", "M4,5 H20 V19 H4 Z"),
        (Tool.Ellipse, "بیضی و دایره", "E", "M12,4 C17,4 20,7 20,12 C20,17 17,20 12,20 C7,20 4,17 4,12 C4,7 7,4 12,4 Z"),
        (Tool.Star, "ستاره و چندضلعی", "Y", "M12,3 L14.5,9 21,9.5 16,14 17.5,21 12,17.5 6.5,21 8,14 3,9.5 9.5,9 Z"),
        (Tool.Spiral, "مارپیچ اسلیمی", "I", "M12,12 C12,9 15,9 16,11 C18,15 13,18 9,16 C4,13 6,6 12,5 C18,4 21,9 20,14"),
        (Tool.Stamp, "مهر موتیف‌های پارچه", "M", "M12,3 C7,8 5,13 8,17 C10,20 15,20 17,16 C20,11 15,6 12,3 Z M7,20 H17"),
        (Tool.Line, "خط مستقیم", "L", "M4,20 L20,4 M4,20 H8 M20,4 V8"),
        (Tool.Text, "متن برداری", "T", "M4,5 H20 M12,5 V20 M8,20 H16"),
        (Tool.Dropper, "قطره‌چکان رنگ", "D", "M5,19 L15,9 M13,5 L19,11 M4,20 L8,19 5,16 Z"),
        (Tool.Pan, "جابه‌جایی بوم", "H / Space", "M12,3 V21 M3,12 H21 M12,3 L9,6 M12,3 L15,6 M21,12 L18,9 M21,12 L18,15 M12,21 L9,18 M12,21 L15,18 M3,12 L6,9 M3,12 L6,15"),
        (Tool.Zoom, "بزرگ‌نمایی؛ Shift برای کوچک‌نمایی", "Z", "M10,4 A6,6 0 1 0 10,16 A6,6 0 1 0 10,4 M15,15 L21,21")
    };
    private static readonly string[] Swatches = { "#171717", "#FFFFFF", "#C9A58B", "#D9A441", "#7CC5B7", "#6CA0D9", "#A981C5", "#D9726C", "#506276", "#A9B1B9", "#2F755A", "#E7B5A9", "#E8E1D9", "#60514A", "#91A66E", "#3C4652" };
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private VectorDesignDocument document;
    private readonly DrawingSurface surface;
    private readonly ScrollViewer drawingScroll;
    private readonly TextBlock statusText;
    private readonly TextBlock zoomText;
    private readonly Button undoButton;
    private readonly Button redoButton;
    private readonly Button finishPathButton;
    private readonly Button cancelPathButton;
    private readonly List<ToggleButton> toolButtons = new();
    private readonly List<Button> repeatButtons = new();
    private readonly List<VectorDesignDocument> undo = new(), redo = new();
    private readonly ListBox layerList = new() { SelectionMode = SelectionMode.Single, MinHeight = 76, MaxHeight = 140, Margin = new Thickness(0, 4, 0, 6) };
    private readonly ListBox objectList = new() { SelectionMode = SelectionMode.Extended, MinHeight = 120, MaxHeight = 270, Margin = new Thickness(0, 4, 0, 6) };
    private readonly StackPanel colorwayPanel = new();
    private readonly StackPanel separationPanel = new();
    private readonly TextBlock objectCountText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock separationCountText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock fabricOpacityValue = new() { MinWidth = 38, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    private readonly CheckBox symmetryQuickEnabled = new() { Content = "تقارن", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 6, 0) };
    private readonly CheckBox symmetryEnabled = new() { Content = "ترسیم قرینه فعال", Margin = new Thickness(1, 2, 1, 4) };
    private readonly CheckBox symmetryGuides = new() { Content = "نمایش خطوط راهنمای تقسیم‌بندی", Margin = new Thickness(1, 2, 1, 4) };
    private readonly CheckBox showFrame = new() { Content = "نمایش کادر راپورت", Margin = new Thickness(1, 2, 1, 4) };
    private readonly CheckBox showGrid = new() { Content = "نمایش شبکهٔ بوم", Margin = new Thickness(1, 2, 1, 4) };
    private readonly ComboBox repeatModeSelector = new() { MinWidth = 130, Margin = new Thickness(2) };
    private readonly ComboBox quickSymmetryMode = new() { MinWidth = 118, Margin = new Thickness(2) };
    private readonly ComboBox quickSymmetrySegments = new() { Width = 68, Margin = new Thickness(2) };
    private readonly ComboBox symmetryModeSelector = new() { MinWidth = 150, Margin = new Thickness(2) };
    private readonly ComboBox fabricTextureSelector = new() { MinWidth = 150, Margin = new Thickness(2) };
    private readonly TextBox symmetrySegmentsText = new() { Width = 74, Text = "4", FlowDirection = FlowDirection.LeftToRight };
    private readonly ColorSwatch backgroundSwatch = new("#F7F5F0", "رنگ زمینهٔ پارچه");
    private readonly Slider fabricOpacitySlider = new() { Minimum = 0, Maximum = 100, Value = 30, TickFrequency = 5, IsSnapToTickEnabled = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly Slider starInnerRatioSlider = new() { Minimum = .2, Maximum = .8, Value = .46, TickFrequency = .02, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly Slider roundnessSlider = new() { Minimum = 0, Maximum = 30, Value = 6, TickFrequency = 1, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly Slider spiralTurnsSlider = new() { Minimum = 1, Maximum = 8, Value = 3, TickFrequency = 1, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly Slider stampScaleSlider = new() { Minimum = .25, Maximum = 3, Value = 1, TickFrequency = .25, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly Slider textSizeSlider = new() { Minimum = 10, Maximum = 96, Value = 28, TickFrequency = 2, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly CheckBox starPolygonCheck = new() { Content = "چندضلعی (بدون فرورفتگی)", Margin = new Thickness(1, 3, 1, 2) };
    private readonly ComboBox stampSelector = new() { MinWidth = 150, Margin = new Thickness(2) };
    private readonly VectorRuler horizontalRuler = new() { Orientation = Orientation.Horizontal, Height = 22 };
    private readonly VectorRuler verticalRuler = new() { Orientation = Orientation.Vertical, Width = 22 };
    private VectorMockupSurface mockupSurface = new();
    private Window? mockupWindow;
    private readonly TextBox pageWidth = new() { Width = 82, Text = "640", FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBox pageHeight = new() { Width = 82, Text = "480", FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBox fillOpacityText = new() { Width = 55, Text = "100", FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBox strokeWidthText = new() { Width = 66, Text = "2", FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBox layerNameText = new() { Margin = new Thickness(0, 3, 0, 4) };
    private readonly TextBox objectNameText = new() { Margin = new Thickness(0, 3, 0, 4) };
    private readonly TextBox objectText = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 52, MaxHeight = 90, Margin = new Thickness(0, 3, 0, 4) };
    private readonly ColorSwatch fillSwatch = new("#C9A58B", "رنگ داخل");
    private readonly ColorSwatch strokeSwatch = new("#242424", "رنگ دورخط");
    private readonly TextBlock selectionInfo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 4, 1, 3) };
    private readonly StackPanel textObjectPanel = new() { Visibility = Visibility.Collapsed };
    private readonly Slider starPointsSlider = new() { Minimum = 3, Maximum = 16, Value = 6, TickFrequency = 1, IsSnapToTickEnabled = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(2, 4, 2, 2) };
    private readonly TextBlock starPointsValue = new() { Text = "۶", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
    private readonly Slider curveFitToleranceSlider = new() { Name = "BezierFitTolerance", Minimum = 0.5, Maximum = 12, Value = 2, TickFrequency = 0.5, IsSnapToTickEnabled = false, Width = 86, FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(3, 4, 3, 2), ToolTip = "تلرانس برازش به پیکسل؛ مقدار کمتر شکل را دقیق‌تر و با گره‌های بیشتر حفظ می‌کند." };
    private readonly TextBlock curveFitToleranceValue = new() { Text = "2 px", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 5, 0), MinWidth = 35 };
    private BitmapSource? referenceImage;
    private string fillValue = "#C9A58B";
    private string strokeValue = "#242424";
    private string stampId = "boteh";
    private bool fillEnabled = true;
    private bool strokeEnabled = true;
    private double zoom = 1;
    private Tool tool = Tool.Select;
    private Guid? selectedObjectId;
    private readonly List<Guid> selectedObjectIds = new();
    private string? isolatedColor;
    private VectorDesignDocument? featureSliderOrigin;
    private bool updatingUi;
    private bool dirty;
    private bool accepted;
    private bool skipClosePrompt;
    private string? currentFile;
    private VectorDesignPath? bezierDraft;
    private VectorDesignDocument? bezierOrigin;
    private int pendingBezierNode = -1;
    private Point bezierAnchorDown;
    private VectorDesignPath? curveDraft;
    private int curveStage;
    private List<Point>? freehandPoints;
    private Point? gestureStart;
    private Point pointer;
    private bool pointerInside;
    private VectorDesignObject? previewObject;
    private VectorDesignDocument? gestureOrigin;
    private VectorDesignObject? gestureObjectOrigin;
    private bool movingObject;
    private bool resizingObject;
    private bool movingNode;
    private bool gestureChanged;
    private int resizeHandle = -1;
    private Rect resizeBounds;
    private Point resizeOpposite;
    private Point gesturePoint;
    private int selectedNodePath = -1;
    private int selectedNodeIndex = -1;
    private int selectedHandle = -1; // 0 anchor, 1 incoming, 2 outgoing
    private int movingPathIndex = -1;
    private int movingNodeIndex = -1;
    private int movingHandleKind;
    private bool constrainAspect;
    private bool panning;
    private Point panStart;
    private double panStartHorizontalOffset;
    private double panStartVerticalOffset;

    public string? ResultSvg { get; private set; }
    public BitmapSource? ResultImage { get; private set; }
    public VectorDesignDocument? ResultDocument { get; private set; }

    public VectorEditorWindow(VectorDesignDocument? initial = null, BitmapSource? reference = null)
    {
        document = initial?.Clone() ?? new VectorDesignDocument();
        document.Validate();
        referenceImage = reference;
        Title = "Jacquard Studio · استودیو طراحی برداری";
        Width = 1560; Height = 960; MinWidth = 1100; MinHeight = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
        FlowDirection = FlowDirection.LeftToRight;
        SetResourceReference(BackgroundProperty, "AppBackground");
        SetResourceReference(ForegroundProperty, "PrimaryText");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });

        surface = new DrawingSurface();
        drawingScroll = new ScrollViewer { Name = "VectorCanvasScrollViewer", Background = Brush("GraphBackground"), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, CanContentScroll = false, Padding = new Thickness(0) };
        statusText = new TextBlock { Text = "آماده · B قلم بزیه · C منحنی سه‌مرحله‌ای · Shift قوس متقارن", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 8, 0), FontSize = 11 };
        zoomText = new TextBlock { Text = "100٪", VerticalAlignment = VerticalAlignment.Center, MinWidth = 54, TextAlignment = TextAlignment.Center, Foreground = Brush("Accent"), FontWeight = FontWeights.Bold };
        undoButton = ToolbarButton("↶", "بازگشت (Ctrl+Z)", Undo);
        redoButton = ToolbarButton("↷", "بازانجام (Ctrl+Y)", Redo);
        finishPathButton = ToolbarButton("✓ پایان مسیر", "پایان مسیر جاری (Enter)", FinishActivePath);
        cancelPathButton = ToolbarButton("× لغو مسیر", "لغو مسیر جاری (Escape)", CancelActivePath, danger: true);
        InitializeStudioSelectors();

        Content = BuildShell();
        PreviewKeyDown += Window_KeyDown;
        Closing += Window_Closing;
        Loaded += (_, _) => { FitPage(); RefreshRulers(); surface.Focus(); };
        fillSwatch.ColorChanged += (_, _) => { fillValue = fillSwatch.Value; fillEnabled = true; ApplyStyle(); };
        strokeSwatch.ColorChanged += (_, _) => { strokeValue = strokeSwatch.Value; strokeEnabled = true; ApplyStyle(); };
        backgroundSwatch.ColorChanged += (_, _) => { if (!updatingUi) Mutate(() => document.Studio.BackgroundColor = backgroundSwatch.Value); };
        layerList.SelectionChanged += LayerSelection_Changed;
        objectList.SelectionChanged += ObjectSelection_Changed;
        repeatModeSelector.SelectionChanged += RepeatMode_Changed;
        quickSymmetryMode.SelectionChanged += SymmetryMode_Changed;
        symmetryModeSelector.SelectionChanged += SymmetryMode_Changed;
        quickSymmetrySegments.SelectionChanged += SymmetrySegments_Changed;
        fabricTextureSelector.SelectionChanged += FabricTexture_Changed;
        stampSelector.SelectionChanged += (_, _) => { if (!updatingUi && stampSelector.SelectedValue is string value) stampId = value; };
        symmetrySegmentsText.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplySymmetrySegments(); e.Handled = true; } };
        symmetrySegmentsText.LostKeyboardFocus += (_, _) => ApplySymmetrySegments();
        symmetryQuickEnabled.Checked += SymmetryToggle_Changed; symmetryQuickEnabled.Unchecked += SymmetryToggle_Changed;
        symmetryEnabled.Checked += SymmetryToggle_Changed; symmetryEnabled.Unchecked += SymmetryToggle_Changed;
        symmetryGuides.Checked += SymmetryGuides_Changed; symmetryGuides.Unchecked += SymmetryGuides_Changed;
        showFrame.Checked += FrameToggle_Changed; showFrame.Unchecked += FrameToggle_Changed;
        showGrid.Checked += GridToggle_Changed; showGrid.Unchecked += GridToggle_Changed;
        starPolygonCheck.Checked += (_, _) => RefreshSurface(); starPolygonCheck.Unchecked += (_, _) => RefreshSurface();
        starPointsSlider.ValueChanged += (_, _) => { starPointsValue.Text = ((int)Math.Round(starPointsSlider.Value)).ToString(Invariant); RefreshSurface(); };
        starInnerRatioSlider.ValueChanged += (_, _) => RefreshSurface();
        roundnessSlider.ValueChanged += (_, _) => RefreshSurface();
        spiralTurnsSlider.ValueChanged += (_, _) => RefreshSurface();
        stampScaleSlider.ValueChanged += (_, _) => RefreshSurface();
        textSizeSlider.ValueChanged += (_, _) => RefreshSurface();
        fabricOpacitySlider.PreviewMouseLeftButtonDown += (_, _) => featureSliderOrigin ??= document.Clone();
        fabricOpacitySlider.PreviewMouseLeftButtonUp += (_, _) => FinishFabricOpacityGesture();
        fabricOpacitySlider.KeyDown += (_, _) => featureSliderOrigin ??= document.Clone();
        fabricOpacitySlider.KeyUp += (_, _) => FinishFabricOpacityGesture();
        fabricOpacitySlider.ValueChanged += FabricOpacity_Changed;
        curveFitToleranceSlider.ValueChanged += (_, _) => curveFitToleranceValue.Text = curveFitToleranceSlider.Value.ToString("0.#", Invariant) + " px";
        drawingScroll.ScrollChanged += (_, _) => { RefreshRulers(); surface.InvalidateVisual(); };
        AutomationProperties.SetName(curveFitToleranceSlider, "تلرانس حفظ شکل در هموارسازی بزیه به پیکسل");
        AutomationProperties.SetName(fabricOpacitySlider, "شفافیت بافت پارچه");
        RefreshAll();
    }

    private void InitializeStudioSelectors()
    {
        repeatModeSelector.SelectedValuePath = nameof(ComboBoxItem.Tag);
        (VectorRepeatMode Mode, string Label)[] repeats =
        {
            (VectorRepeatMode.Off, "تک‌تایل"), (VectorRepeatMode.Grid, "ساده · Grid"), (VectorRepeatMode.HalfDrop, "نیم‌سقوط · Half-Drop"),
            (VectorRepeatMode.Brick, "آجری · Brick"), (VectorRepeatMode.Mirror, "آینه‌ای · Mirror")
        };
        foreach (var (mode, label) in repeats) repeatModeSelector.Items.Add(new ComboBoxItem { Content = label, Tag = mode });
        quickSymmetryMode.SelectedValuePath = nameof(ComboBoxItem.Tag);
        symmetryModeSelector.SelectedValuePath = nameof(ComboBoxItem.Tag);
        foreach (var (mode, label) in new[] { (VectorSymmetryMode.Mirror, "قرینه آینه‌ای"), (VectorSymmetryMode.Rotate, "چرخشی غیرقرینه") })
        {
            quickSymmetryMode.Items.Add(new ComboBoxItem { Content = label, Tag = mode });
            symmetryModeSelector.Items.Add(new ComboBoxItem { Content = label, Tag = mode });
        }
        quickSymmetrySegments.SelectedValuePath = nameof(ComboBoxItem.Tag);
        foreach (int count in Enumerable.Range(2, 23)) quickSymmetrySegments.Items.Add(new ComboBoxItem { Content = $"{count} بخش", Tag = count });
        fabricTextureSelector.SelectedValuePath = nameof(ComboBoxItem.Tag);
        foreach (var (texture, label) in new[]
        {
            (VectorFabricTexture.None, "بدون بافت"), (VectorFabricTexture.Linen, "کتان"), (VectorFabricTexture.Silk, "ابریشم"),
            (VectorFabricTexture.Twill, "توییل"), (VectorFabricTexture.Crepe, "کرپ")
        }) fabricTextureSelector.Items.Add(new ComboBoxItem { Content = label, Tag = texture });
        stampSelector.SelectedValuePath = nameof(ComboBoxItem.Tag);
        foreach (var (id, label) in new[] { ("boteh", "بته‌جقه"), ("shahabbasi", "گل شاه‌عباسی"), ("leaf", "برگ گیاهی"), ("eslimi", "اسلیمی") })
            stampSelector.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        foreach (ComboBox combo in new[] { repeatModeSelector, quickSymmetryMode, quickSymmetrySegments, symmetryModeSelector, fabricTextureSelector, stampSelector })
        {
            combo.Background = Brush("ButtonBackground"); combo.Foreground = Brush("PrimaryText"); combo.BorderBrush = Brush("ButtonBorder"); combo.Padding = new Thickness(4, 2, 4, 2);
        }
    }

    private Grid BuildShell()
    {
        var shell = new Grid { Background = Brush("AppBackground") };
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        var titleBar = BuildTitleBar(); Grid.SetRow(titleBar, 0); shell.Children.Add(titleBar);
        var toolbar = BuildToolbar(); Grid.SetRow(toolbar, 1); shell.Children.Add(toolbar);
        var quickControls = BuildQuickControls(); Grid.SetRow(quickControls, 2); shell.Children.Add(quickControls);

        var body = new Grid { FlowDirection = FlowDirection.LeftToRight };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(316) });
        var toolRail = BuildToolRail(); Grid.SetColumn(toolRail, 0); body.Children.Add(toolRail);
        var workspace = BuildWorkspace(); Grid.SetColumn(workspace, 1); body.Children.Add(workspace);
        var inspector = BuildInspector(); Grid.SetColumn(inspector, 2); body.Children.Add(inspector);
        Grid.SetRow(body, 3); shell.Children.Add(body);

        var footer = new Border { Background = Brush("HeaderBackground"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 1, 0, 0) };
        var footerGrid = new Grid { FlowDirection = FlowDirection.LeftToRight };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footerGrid.Children.Add(statusText);
        var safety = new TextBlock { Text = "SVG · خروجی تصویر پیکسلی است؛ فایل ماشین نیاز به کنترل جداگانه دارد", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(12, 0, 12, 0) };
        Grid.SetColumn(safety, 1); footerGrid.Children.Add(safety); footer.Child = footerGrid;
        Grid.SetRow(footer, 4); shell.Children.Add(footer);
        return shell;
    }

    private UIElement BuildTitleBar()
    {
        var titleBar = new Border { Background = Brush("HeaderBackground"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 0, 1) };
        titleBar.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) ToggleMaximize(); else if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        var grid = new Grid { Margin = new Thickness(10, 0, 4, 0), FlowDirection = FlowDirection.LeftToRight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = ModuleIcons.Create(ModuleKind.VectorDesign,23); logo.Margin=new Thickness(2,0,9,0); logo.VerticalAlignment=VerticalAlignment.Center;
        Grid.SetColumn(logo, 0); grid.Children.Add(logo);
        var title = new TextBlock { Text = "JACQUARD  /  VECTOR DESIGN", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, FlowDirection = FlowDirection.LeftToRight };
        Grid.SetColumn(title, 1); grid.Children.Add(title);
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(WindowButton("−", "کمینه کردن", () => SystemCommands.MinimizeWindow(this)));
        controls.Children.Add(WindowButton("□", "بزرگ‌نمایی / بازگردانی", ToggleMaximize));
        controls.Children.Add(WindowButton("✕", "بستن", () => CancelDialog(), danger: true));
        Grid.SetColumn(controls, 2); grid.Children.Add(controls);
        titleBar.Child = grid;
        return titleBar;
    }

    private Button WindowButton(string label, string tip, Action action, bool danger = false)
    {
        var button = new Button { Content = label, ToolTip = tip, Width = 42, Height = 32, MinHeight = 32, Padding = new Thickness(0), Margin = new Thickness(0), Background = danger ? Brush("DangerBackground") : Brushes.Transparent, BorderBrush = Brushes.Transparent };
        button.Click += (_, _) => action();
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }

    private UIElement BuildToolbar()
    {
        var border = new Border { Background = Brush("HeaderBackground"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 4, 8, 4) };
        var rail = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        AddToolbarButton(rail, "جدید", "صفحهٔ برداری خالی", NewDocument);
        AddToolbarButton(rail, "الگوی آماده", "بارگذاری الگوی نمونهٔ پارچه", LoadDefaultPattern);
        AddToolbarButton(rail, "پاکسازی", "پاک‌کردن اشیای تمام لایه‌ها", ClearCanvas, danger: true);
        AddToolbarButton(rail, "بازکردن", "بازکردن SVG یا تصویر مرجع (Ctrl+O)", OpenDocument);
        AddToolbarButton(rail, "ذخیره SVG", "ذخیره سند SVG قابل‌ویرایش (Ctrl+S)", SaveSvg);
        AddToolbarSeparator(rail);
        AddToolbarButton(rail, "موکاپ پارچه", "پیش‌نمایش زندهٔ تکرار، بافت و چین پارچه", OpenMockup);
        AddToolbarButton(rail, "خروجی چاپ", "خروجی SVG یا PNG با محدوده و کیفیت دلخواه", OpenExportDialog, accent: true);
        AddToolbarButton(rail, "PNG سریع", "ذخیرهٔ تک‌تایل PNG با تنظیمات فعلی", ExportPng);
        AddToolbarSeparator(rail);
        rail.Children.Add(undoButton); rail.Children.Add(redoButton);
        AddToolbarSeparator(rail);
        AddToolbarButton(rail, "−", "کوچک‌نمایی", () => SetZoom(zoom / 1.2));
        rail.Children.Add(zoomText);
        AddToolbarButton(rail, "+", "بزرگ‌نمایی", () => SetZoom(zoom * 1.2));
        AddToolbarButton(rail, "برازش", "جای‌دادن تکرار در فضای کاری", FitPage);
        AddToolbarSeparator(rail);
        rail.Children.Add(new TextBlock { Text = "دقت منحنی", ToolTip = "تلرانس هموارسازی به پیکسل؛ کمتر یعنی حفظ شکل دقیق‌تر و گره‌های بیشتر.", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 1, 0), FontSize = 11 });
        rail.Children.Add(curveFitToleranceSlider);
        rail.Children.Add(curveFitToleranceValue);
        AddToolbarSeparator(rail);
        rail.Children.Add(finishPathButton); rail.Children.Add(cancelPathButton);
        AddToolbarSeparator(rail);
        AddToolbarButton(rail, "انصراف", "بستن و کنارگذاشتن تغییرات", CancelDialog, danger: true);
        AddToolbarButton(rail, "اعمال در پروژه", "اعمال تایل SVG و تصویر بافته‌شده به گردش‌کار طراحی", ApplyToProject, accent: true);
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = rail, FlowDirection = FlowDirection.RightToLeft, CanContentScroll = false };
        border.Child = scroll;
        return border;
    }

    private UIElement BuildQuickControls()
    {
        var border = new Border { Background = Brush("Surface"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(7, 3, 7, 3) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new TextBlock { Text = "راپورت", Foreground = Brush("Muted"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 3, 0) });
        foreach (var (mode, label) in new[]
        {
            (VectorRepeatMode.Off, "تک‌تایل"), (VectorRepeatMode.Grid, "ساده"), (VectorRepeatMode.HalfDrop, "نیم‌سقوط"),
            (VectorRepeatMode.Brick, "آجری"), (VectorRepeatMode.Mirror, "آینه‌ای")
        })
        {
            var button = SmallButton(label, "انتخاب راپورت " + label, () => SetRepeatMode(mode));
            button.Padding = new Thickness(9, 3, 9, 3); button.MinHeight = 27; button.Margin = new Thickness(2, 0, 2, 0); button.Tag = mode;
            repeatButtons.Add(button); row.Children.Add(button);
        }
        row.Children.Add(AddToolbarSeparatorElement());
        row.Children.Add(symmetryQuickEnabled);
        row.Children.Add(quickSymmetryMode);
        row.Children.Add(quickSymmetrySegments);
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = row, CanContentScroll = false };
        border.Child = scroll;
        return border;
    }

    private static Border AddToolbarSeparatorElement() => new() { Width = 1, Height = 25, Background = Brush("Border"), Margin = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center };

    private static Button ToolbarButton(string text, string tooltip, Action action, bool danger = false)
    {
        var button = new Button { Content = text, ToolTip = tooltip, Margin = new Thickness(3, 1, 3, 1), Padding = new Thickness(9, 5, 9, 5), MinHeight = 32, Background = Brush(danger ? "DangerBackground" : "ButtonBackground"), BorderBrush = Brush("ButtonBorder"), Cursor = Cursors.Hand };
        button.Click += (_, _) => action();
        AutomationProperties.SetName(button, tooltip);
        return button;
    }

    private void AddToolbarButton(Panel panel, string text, string tooltip, Action action, bool accent = false, bool danger = false)
    {
        var button = ToolbarButton(text, tooltip, action, danger);
        if (accent) { button.Background = Brush("ActionBackground"); button.Foreground = Brush("AccentForeground"); button.BorderBrush = Brush("Accent"); button.FontWeight = FontWeights.SemiBold; }
        panel.Children.Add(button);
    }

    private static void AddToolbarSeparator(Panel panel) => panel.Children.Add(new Border { Width = 1, Height = 28, Background = Brush("Border"), Margin = new Thickness(7, 3, 7, 3), VerticalAlignment = VerticalAlignment.Center });

    private UIElement BuildToolRail()
    {
        var stack = new StackPanel { Margin = new Thickness(4, 7, 4, 7), HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = "ابزار", HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brush("Muted"), FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        for (int i = 0; i < ToolSpecs.Length; i++)
        {
            int index = i;
            var spec = ToolSpecs[i];
            var glyph = new System.Windows.Shapes.Path { Data = Geometry.Parse(spec.Glyph), Width = 21, Height = 21, Stretch = Stretch.Uniform, Stroke = Brush(spec.Tool == tool ? "Accent" : "PrimaryText"), StrokeThickness = 1.7, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var button = new ToggleButton { Name = "VectorTool_" + spec.Tool, Content = glyph, Width = 44, Height = 42, Margin = new Thickness(1, 2, 1, 2), Padding = new Thickness(4), Background = Brush(spec.Tool == tool ? "GraphSelectedItem" : "GraphHeader"), BorderBrush = Brush(spec.Tool == tool ? "Accent" : "Border"), BorderThickness = new Thickness(1), IsChecked = spec.Tool == tool, ToolTip = $"{spec.Name} ({spec.Shortcut})", Cursor = Cursors.Hand };
            AutomationProperties.SetName(button, spec.Name);
            button.Click += (_, _) => SelectTool(ToolSpecs[index].Tool);
            toolButtons.Add(button); stack.Children.Add(button);
        }
        var rail = new ScrollViewer { Background = Brush("GraphHeader"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack };
        var border = new Border { Background = Brush("GraphHeader"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 1, 0), Child = rail };
        return border;
    }

    private UIElement BuildWorkspace()
    {
        surface.Document = document;
        surface.Zoom = zoom;
        surface.ReferenceImage = referenceImage;
        surface.Focusable = true;
        surface.MouseLeftButtonDown += Surface_MouseLeftButtonDown;
        surface.MouseMove += Surface_MouseMove;
        surface.MouseLeave += (_, _) => { pointerInside = false; RefreshSurface(); RefreshRulers(); };
        surface.MouseLeftButtonUp += Surface_MouseLeftButtonUp;
        surface.MouseRightButtonDown += Surface_MouseRightButtonDown;
        surface.MouseWheel += Surface_MouseWheel;
        surface.MouseDown += Surface_MouseDown;
        surface.MouseUp += Surface_MouseUp;
        surface.LostMouseCapture += (_, _) => { if (pendingBezierNode >= 0) pendingBezierNode = -1; panning = false; };
        var page = new Border { Name = "VectorPageFrame", Margin = new Thickness(42), Padding = new Thickness(1), Background = Brush("GraphBackground"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = surface, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = .28 } };
        drawingScroll.Content = page;
        drawingScroll.PreviewMouseWheel += (_, e) => { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { SetZoom(zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1)); e.Handled = true; } };
        var workspace = new Grid { Background = Brush("GraphBackground"), ClipToBounds = true };
        workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var corner = new Border { Width = 22, Height = 22, Background = Brush("GraphHeader"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 1, 1), Child = new TextBlock { Text = "px", FontSize = 9, Foreground = Brush("Muted"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Grid.SetRow(corner, 0); Grid.SetColumn(corner, 0); workspace.Children.Add(corner);
        Grid.SetRow(horizontalRuler, 0); Grid.SetColumn(horizontalRuler, 1); workspace.Children.Add(horizontalRuler);
        Grid.SetRow(verticalRuler, 1); Grid.SetColumn(verticalRuler, 0); workspace.Children.Add(verticalRuler);
        Grid.SetRow(drawingScroll, 1); Grid.SetColumn(drawingScroll, 1); workspace.Children.Add(drawingScroll);
        UpdateSurfaceExtent();
        return workspace;
    }

    private UIElement BuildInspector()
    {
        var tabs = new TabControl { FlowDirection = FlowDirection.RightToLeft, Background = Brush("AppBackground"), BorderBrush = Brush("Border"), Padding = new Thickness(5) };
        var rapport = InspectorStack(); rapport.Children.Add(BuildPageSection()); rapport.Children.Add(BuildRepeatSection()); rapport.Children.Add(BuildSymmetrySection()); rapport.Children.Add(BuildFabricSection());
        var layers = InspectorStack(); layers.Children.Add(BuildObjectListSection()); layers.Children.Add(BuildObjectSection()); layers.Children.Add(BuildShapeSection()); layers.Children.Add(BuildLayerSection());
        layers.Children.Add(new TextBlock { Text = "راهنما: S انتخاب · N گره · B بزیه · C منحنی · G تبدیل خط · P مداد · K هموارسازی · M مهر · D قطره‌چکان · H/Space جابه‌جایی · Z بزرگ‌نمایی · Ctrl+D تکثیر", Foreground = Brush("Muted"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5, 8, 5, 10) });
        var colors = InspectorStack(); colors.Children.Add(BuildStyleSection()); colors.Children.Add(BuildColorwaysSection()); colors.Children.Add(BuildSeparationsSection());
        tabs.Items.Add(new TabItem { Header = "راپورت", Content = ScrollInspector(rapport) });
        tabs.Items.Add(new TabItem { Header = "لایه‌ها", Content = ScrollInspector(layers) });
        tabs.Items.Add(new TabItem { Header = "رنگ و چاپ", Content = ScrollInspector(colors) });
        return new Border { Background = Brush("AppBackground"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1, 0, 0, 0), Child = tabs };
    }

    private static StackPanel InspectorStack() => new() { Margin = new Thickness(7, 7, 7, 8), FlowDirection = FlowDirection.RightToLeft };
    private static ScrollViewer ScrollInspector(UIElement content) => new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content };

    private Border Section(string title, UIElement content)
    {
        var inner = new StackPanel();
        inner.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, Foreground = Brush("Accent"), FontSize = 12, Margin = new Thickness(1, 0, 1, 6) });
        inner.Children.Add(content);
        return new Border { Background = Brush("Surface"), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9), Margin = new Thickness(1, 0, 1, 7), Child = inner };
    }

    private UIElement BuildPageSection()
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "اندازه صفحه (px)", Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(1, 1, 1, 3) });
        var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
        StyleInput(pageWidth); StyleInput(pageHeight);
        row.Children.Add(new TextBlock { Text = "W", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("Muted"), Margin = new Thickness(2) }); row.Children.Add(pageWidth);
        row.Children.Add(new TextBlock { Text = "H", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("Muted"), Margin = new Thickness(8, 2, 2, 2) }); row.Children.Add(pageHeight);
        body.Children.Add(row);
        var apply = SmallButton("اعمال اندازه", "تغییر اندازه صفحه SVG", ApplyPageSize); apply.Margin = new Thickness(0, 5, 0, 1); body.Children.Add(apply);
        return Section("صفحه SVG", body);
    }

    private UIElement BuildRepeatSection()
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "نوع تکرار راپورت بدون درز", Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 1, 2, 1) });
        body.Children.Add(repeatModeSelector);
        body.Children.Add(showFrame);
        body.Children.Add(showGrid);
        body.Children.Add(new TextBlock { Text = "تایل مرکزی قابل ویرایش است؛ همسایه‌ها برای بررسی اتصال طرح نمایش داده می‌شوند.", Foreground = Brush("Muted"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 3, 2, 1) });
        return Section("تکرار و تقسیم‌بندی", body);
    }

    private UIElement BuildSymmetrySection()
    {
        var body = new StackPanel();
        body.Children.Add(symmetryEnabled);
        var mode = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        mode.Children.Add(new TextBlock { Text = "حالت", Width = 46, VerticalAlignment = VerticalAlignment.Center }); mode.Children.Add(symmetryModeSelector); body.Children.Add(mode);
        var count = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 2) };
        count.Children.Add(new TextBlock { Text = "بخش‌ها (۲ تا ۲۴)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }); StyleInput(symmetrySegmentsText); count.Children.Add(symmetrySegmentsText); body.Children.Add(count);
        body.Children.Add(symmetryGuides);
        body.Children.Add(SmallButton("تکرار قرینه روی انتخاب‌شده", "ساخت نسخه‌های آینه‌ای یا چرخشی از شکل‌های انتخاب‌شده", ApplySymmetryToSelected, accent: true));
        return Section("تقارن و راهنما", body);
    }

    private UIElement BuildFabricSection()
    {
        var body = new StackPanel();
        var ground = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        ground.Children.Add(new TextBlock { Text = "رنگ زمینهٔ پارچه", Width = 110, VerticalAlignment = VerticalAlignment.Center }); ground.Children.Add(backgroundSwatch); body.Children.Add(ground);
        var texture = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        texture.Children.Add(new TextBlock { Text = "نوع بافت", Width = 72, VerticalAlignment = VerticalAlignment.Center }); texture.Children.Add(fabricTextureSelector); body.Children.Add(texture);
        var opacity = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        opacity.Children.Add(new TextBlock { Text = "شدت بافت", VerticalAlignment = VerticalAlignment.Center }); fabricOpacitySlider.Width = 140; opacity.Children.Add(fabricOpacitySlider); opacity.Children.Add(fabricOpacityValue); body.Children.Add(opacity);
        body.Children.Add(new TextBlock { Text = "بافت پیش‌نمایش روی صفحه و خروجی PNG اعمال می‌شود؛ SVG ویرایشی تنظیمات را نگه می‌دارد.", Foreground = Brush("Muted"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 2, 1) });
        return Section("موکاپ و بافت", body);
    }

    private UIElement BuildObjectListSection()
    {
        objectList.Background = Brush("ListBackground"); objectList.Foreground = Brush("PrimaryText"); objectList.BorderBrush = Brush("Border");
        var body = new StackPanel();
        var header = new DockPanel();
        objectCountText.Foreground = Brush("Muted"); objectCountText.FontSize = 10; DockPanel.SetDock(objectCountText, Dock.Right); header.Children.Add(objectCountText);
        header.Children.Add(new TextBlock { Text = "انتخاب چندگانه با Shift یا Ctrl", FontSize = 10, Foreground = Brush("Muted"), VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(header); body.Children.Add(objectList);
        return Section("اشیا و ترتیب نقاشی", body);
    }

    private UIElement BuildColorwaysSection()
    {
        colorwayPanel.Margin = new Thickness(0, 2, 0, 2);
        foreach (VectorColorway colorway in VectorStudioAlgorithms.Colorways)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(1, 2, 1, 2) };
            var preview = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) };
            foreach (string color in new[] { colorway.Ground }.Concat(colorway.Palette))
                preview.Children.Add(new Border { Width = 13, Height = 13, Margin = new Thickness(1), Background = BrushFromHex(color), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7) });
            DockPanel.SetDock(preview, Dock.Right); row.Children.Add(preview);
            var button = SmallButton(colorway.Name, "اعمال کالروی «" + colorway.Name + "»", () => ApplyColorway(colorway));
            button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Margin = new Thickness(0, 1, 0, 1); row.Children.Add(button);
            colorwayPanel.Children.Add(row);
        }
        return Section("کالروی‌های آماده", colorwayPanel);
    }

    private UIElement BuildSeparationsSection()
    {
        var body = new StackPanel();
        var header = new DockPanel();
        separationCountText.Foreground = Brush("Accent"); separationCountText.FontWeight = FontWeights.SemiBold; DockPanel.SetDock(separationCountText, Dock.Right); header.Children.Add(separationCountText);
        header.Children.Add(new TextBlock { Text = "ایزوله‌سازی کانال چاپ", Foreground = Brush("Muted"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(header);
        body.Children.Add(separationPanel);
        body.Children.Add(SmallButton("نمایش همهٔ رنگ‌ها", "لغو ایزوله‌سازی کانال رنگ", ClearColorIsolation));
        return Section("تفکیک رنگ چاپ سیلک", body);
    }

    private UIElement BuildStyleSection()
    {
        var body = new StackPanel();
        var fillRow = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        fillRow.Children.Add(new TextBlock { Text = "پرکردن", Width = 74, VerticalAlignment = VerticalAlignment.Center }); fillRow.Children.Add(fillSwatch);
        var noFill = SmallButton("×", "بدون پرکردن", () => { fillEnabled = false; ApplyStyle(); }); noFill.Width = 32; noFill.Margin = new Thickness(3, 0, 0, 0); fillRow.Children.Add(noFill);
        body.Children.Add(fillRow);
        var strokeRow = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 2) };
        strokeRow.Children.Add(new TextBlock { Text = "دورخط", Width = 74, VerticalAlignment = VerticalAlignment.Center }); strokeRow.Children.Add(strokeSwatch);
        var noStroke = SmallButton("×", "بدون دورخط", () => { strokeEnabled = false; ApplyStyle(); }); noStroke.Width = 32; noStroke.Margin = new Thickness(3, 0, 0, 0); strokeRow.Children.Add(noStroke);
        body.Children.Add(strokeRow);
        var widthRow = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(0, 4, 0, 0) };
        widthRow.Children.Add(new TextBlock { Text = "ضخامت دورخط", Width = 100, VerticalAlignment = VerticalAlignment.Center }); StyleInput(strokeWidthText); widthRow.Children.Add(strokeWidthText); body.Children.Add(widthRow);
        var opacityRow = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(0, 4, 0, 4) };
        opacityRow.Children.Add(new TextBlock { Text = "شفافیت ٪", Width = 100, VerticalAlignment = VerticalAlignment.Center }); StyleInput(fillOpacityText); opacityRow.Children.Add(fillOpacityText); body.Children.Add(opacityRow);
        var palette = new UniformGrid { Columns = 8, Rows = 3, Margin = new Thickness(0, 3, 0, 4) };
        var transparent = SmallButton("∅", "کلیک: بدون پرکردن · Shift+کلیک: بدون دورخط", () =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { strokeEnabled = false; ApplyStyle(); }
            else { fillEnabled = false; ApplyStyle(); }
        });
        transparent.Width = 25; transparent.Height = 24; transparent.Padding = new Thickness(0); transparent.Margin = new Thickness(2); palette.Children.Add(transparent);
        foreach (string color in Swatches)
        {
            string selected = color;
            var swatch = new Button { Width = 25, Height = 24, Padding = new Thickness(0), Margin = new Thickness(2), Background = BrushFromHex(color), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), ToolTip = color + " · Shift+کلیک برای دورخط" };
            swatch.Click += (_, _) =>
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { strokeValue = selected; strokeEnabled = true; strokeSwatch.Value = selected; }
                else { fillValue = selected; fillEnabled = true; fillSwatch.Value = selected; }
                ApplyStyle();
            };
            AutomationProperties.SetName(swatch, "رنگ " + color); palette.Children.Add(swatch);
        }
        body.Children.Add(palette);
        body.Children.Add(new TextBlock { Text = "Shift+کلیک روی رنگ، رنگ دورخط را تغییر می‌دهد.", Foreground = Brush("Muted"), FontSize = 9, Margin = new Thickness(2) });
        body.Children.Add(SmallButton("اعمال رنگ و خط", "اعمال مشخصات ظاهری روی اشیای انتخاب‌شده", ApplyStyle));
        return Section("رنگ و دورخط", body);
    }

    private UIElement BuildShapeSection()
    {
        var body = new StackPanel();
        void AddSlider(string label, Slider slider, string? unit = null)
        {
            body.Children.Add(new TextBlock { Text = label, Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 3, 2, 0) });
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
            slider.Width = 215; row.Children.Add(slider);
            if (ReferenceEquals(slider, starPointsSlider)) row.Children.Add(starPointsValue);
            if (unit is not null) row.Children.Add(new TextBlock { Text = unit, Foreground = Brush("Muted"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) });
            body.Children.Add(row);
        }
        AddSlider("تعداد پره‌های ستاره / چندضلعی", starPointsSlider, "گره");
        body.Children.Add(starPolygonCheck);
        AddSlider("نسبت فرورفتگی ستاره", starInnerRatioSlider);
        AddSlider("گردی گوشه‌های مستطیل", roundnessSlider, "px");
        AddSlider("تعداد دور مارپیچ", spiralTurnsSlider, "دور");
        var stampRow = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        stampRow.Children.Add(new TextBlock { Text = "مهر", Width = 42, VerticalAlignment = VerticalAlignment.Center }); stampRow.Children.Add(stampSelector); body.Children.Add(stampRow);
        AddSlider("مقیاس مهر", stampScaleSlider, "×");
        AddSlider("اندازهٔ قلم متن", textSizeSlider, "px");
        return Section("پارامترهای ابزار ترسیم", body);
    }

    private UIElement BuildObjectSection()
    {
        var body = new StackPanel();
        selectionInfo.Foreground = Brush("Muted"); selectionInfo.FontSize = 10;
        body.Children.Add(selectionInfo);
        body.Children.Add(new TextBlock { Text = "نام شیء", Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 4, 2, 1) });
        StyleInput(objectNameText); body.Children.Add(objectNameText);
        objectNameText.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyObjectText(); };
        textObjectPanel.Children.Add(new TextBlock { Text = "متن برداری", Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 4, 2, 1) });
        StyleInput(objectText); textObjectPanel.Children.Add(objectText);
        textObjectPanel.Children.Add(SmallButton("اعمال متن", "به‌روزرسانی متن انتخاب‌شده", ApplyObjectText));
        body.Children.Add(textObjectPanel);
        var actions = new UniformGrid { Columns = 2 };
        actions.Children.Add(SmallButton("تکثیر", "تکثیر انتخاب‌شده (Ctrl+D)", DuplicateSelection));
        actions.Children.Add(SmallButton("تبدیل به مسیر", "تبدیل متن به مسیر گره‌دار؛ شکل‌ها از ابتدا مسیر ویرایشی‌اند", ConvertSelectionToPath));
        actions.Children.Add(SmallButton("هموارسازی منحنی", "کاهش لرزش و برازش منحنی بزیه برای مسیرهای انتخاب‌شده", SmoothSelectedPaths));
        actions.Children.Add(SmallButton("↑ جلو", "بالا بردن ترتیب نقاشی شیء", () => MoveObjectOrder(1)));
        actions.Children.Add(SmallButton("↓ عقب", "پایین بردن ترتیب نقاشی شیء", () => MoveObjectOrder(-1)));
        body.Children.Add(actions);
        body.Children.Add(SmallButton("حذف انتخاب‌شده", "حذف اشیای انتخاب‌شده (Delete)", DeleteSelection, danger: true));
        return Section("ویژگی‌ها و مسیرها", body);
    }

    private UIElement BuildLayerSection()
    {
        var body = new StackPanel();
        layerList.Background = Brush("ListBackground"); layerList.Foreground = Brush("PrimaryText"); layerList.BorderBrush = Brush("Border");
        body.Children.Add(layerList);
        StyleInput(layerNameText); body.Children.Add(layerNameText);
        layerNameText.KeyDown += (_, e) => { if (e.Key == Key.Enter) RenameLayer(); };
        var firstRow = new UniformGrid { Columns = 2 };
        firstRow.Children.Add(SmallButton("＋ لایه", "افزودن لایه", AddLayer));
        firstRow.Children.Add(SmallButton("حذف لایه", "حذف لایه فعال", DeleteLayer, danger: true));
        body.Children.Add(firstRow);
        var secondRow = new UniformGrid { Columns = 2 };
        secondRow.Children.Add(SmallButton("↑ بالا", "انتقال لایه به بالا", () => MoveLayer(1)));
        secondRow.Children.Add(SmallButton("↓ پایین", "انتقال لایه به پایین", () => MoveLayer(-1)));
        body.Children.Add(secondRow);
        var thirdRow = new UniformGrid { Columns = 2 };
        thirdRow.Children.Add(SmallButton("◉ نمایش", "نمایش یا پنهان‌کردن لایه", ToggleLayerVisibility));
        thirdRow.Children.Add(SmallButton("▣ قفل", "قفل یا بازکردن لایه", ToggleLayerLock));
        body.Children.Add(thirdRow);
        return Section("لایه‌ها · ترتیب SVG", body);
    }

    private static void StyleInput(TextBox input)
    {
        input.Padding = new Thickness(5, 3, 5, 3); input.Margin = new Thickness(2); input.MinHeight = 28;
        input.Background = Brush("ButtonBackground"); input.Foreground = Brush("PrimaryText"); input.BorderBrush = Brush("ButtonBorder");
    }

    private static Button SmallButton(string label, string tooltip, Action action, bool danger = false, bool accent = false)
    {
        var button = new Button { Content = label, ToolTip = tooltip, Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(2), MinHeight = 29, Background = Brush(accent ? "ActionBackground" : danger ? "DangerBackground" : "ButtonBackground"), BorderBrush = Brush(accent ? "Accent" : "ButtonBorder"), Cursor = Cursors.Hand };
        if (accent) { button.Foreground = Brush("AccentForeground"); button.FontWeight = FontWeights.SemiBold; }
        button.Click += (_, _) => action(); AutomationProperties.SetName(button, tooltip); return button;
    }

    private static SolidColorBrush BrushFromHex(string value)
    {
        var brush = new SolidColorBrush(VectorDesignDocument.ParseColor(value)); brush.Freeze(); return brush;
    }

    private static SolidColorBrush Brush(string key) => (SolidColorBrush)(Application.Current?.FindResource(key) ?? new SolidColorBrush(Colors.Gray));

    private void SelectTool(Tool next)
    {
        if (bezierDraft is not null && next != Tool.Bezier) FinishBezier(false);
        if (curveStage > 0 && next != Tool.Curve) CancelCurve();
        tool = next;
        for (int i = 0; i < toolButtons.Count; i++)
        {
            bool active = ToolSpecs[i].Tool == tool;
            toolButtons[i].IsChecked = active;
            toolButtons[i].Background = Brush(active ? "GraphSelectedItem" : "GraphHeader");
            toolButtons[i].BorderBrush = Brush(active ? "Accent" : "Border");
            if (toolButtons[i].Content is System.Windows.Shapes.Path icon) icon.Stroke = Brush(active ? "Accent" : "PrimaryText");
        }
        surface.Cursor = tool switch { Tool.Select => Cursors.Arrow, Tool.Text => Cursors.IBeam, Tool.Pan => Cursors.Hand, Tool.Zoom => Cursors.Cross, _ => Cursors.Cross };
        RefreshSurface(); UpdateStatus(); surface.Focus();
    }

    private void RefreshAll()
    {
        updatingUi = true;
        pageWidth.Text = document.Width.ToString(Invariant); pageHeight.Text = document.Height.ToString(Invariant);
        UpdateStudioControls();
        updatingUi = false;
        UpdateSurfaceExtent();
        mockupSurface.Document = document; mockupSurface.InvalidateVisual();
        RefreshLayers(); RefreshObjectList(); RefreshProperties(); RefreshColorSeparations(); RefreshSurface(); RefreshRulers(); UpdateStatus();
        undoButton.IsEnabled = undo.Count > 0; redoButton.IsEnabled = redo.Count > 0;
        finishPathButton.IsEnabled = bezierDraft is { Nodes.Count: >= 2 } || curveStage == 2;
        cancelPathButton.IsEnabled = bezierDraft is not null || curveStage > 0;
    }

    private void UpdateStudioControls()
    {
        repeatModeSelector.SelectedValue = document.Studio.RepeatMode;
        symmetryQuickEnabled.IsChecked = symmetryEnabled.IsChecked = document.Studio.SymmetryEnabled;
        quickSymmetryMode.SelectedValue = symmetryModeSelector.SelectedValue = document.Studio.SymmetryMode;
        quickSymmetrySegments.SelectedValue = document.Studio.SymmetrySegments;
        symmetrySegmentsText.Text = document.Studio.SymmetrySegments.ToString(Invariant);
        symmetryGuides.IsChecked = document.Studio.ShowSymmetryGuides;
        showFrame.IsChecked = document.Studio.ShowFrame;
        showGrid.IsChecked = document.Studio.ShowGrid;
        fabricTextureSelector.SelectedValue = document.Studio.FabricTexture;
        backgroundSwatch.Value = SafeSwatch(document.Studio.BackgroundColor);
        fabricOpacitySlider.Value = Math.Round(document.Studio.FabricOpacity * 100);
        fabricOpacityValue.Text = $"{Math.Round(document.Studio.FabricOpacity * 100):0}%";
        starPointsValue.Text = ((int)Math.Round(starPointsSlider.Value)).ToString(Invariant);
        stampSelector.SelectedValue = stampId;
        foreach (Button button in repeatButtons)
        {
            bool active = button.Tag is VectorRepeatMode mode && mode == document.Studio.RepeatMode;
            button.Background = Brush(active ? "GraphSelectedItem" : "ButtonBackground");
            button.BorderBrush = Brush(active ? "Accent" : "ButtonBorder");
            button.Foreground = Brush(active ? "Accent" : "PrimaryText");
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private bool HasRepeatedPreview => document.Studio.RepeatMode != VectorRepeatMode.Off;

    private void RepeatMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi || repeatModeSelector.SelectedValue is not VectorRepeatMode mode) return;
        SetRepeatMode(mode);
    }

    private void SetRepeatMode(VectorRepeatMode mode)
    {
        if (document.Studio.RepeatMode == mode) return;
        Mutate(() => document.Studio.RepeatMode = mode);
        FitPage();
    }

    private void SymmetryToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (updatingUi || sender is not CheckBox checkBox) return;
        bool enabled = checkBox.IsChecked == true;
        if (document.Studio.SymmetryEnabled == enabled) return;
        Mutate(() => document.Studio.SymmetryEnabled = enabled);
    }

    private void SymmetryMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi) return;
        object? value = ReferenceEquals(sender, quickSymmetryMode) ? quickSymmetryMode.SelectedValue : symmetryModeSelector.SelectedValue;
        if (value is not VectorSymmetryMode mode || document.Studio.SymmetryMode == mode) return;
        Mutate(() => document.Studio.SymmetryMode = mode);
    }

    private void SymmetrySegments_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi || quickSymmetrySegments.SelectedValue is not int segments || document.Studio.SymmetrySegments == segments) return;
        symmetrySegmentsText.Text = segments.ToString(Invariant);
        Mutate(() => document.Studio.SymmetrySegments = segments);
    }

    private void ApplySymmetrySegments()
    {
        if (updatingUi) return;
        if (!NumberInput.TryInt(symmetrySegmentsText.Text, out int segments) || segments is < 2 or > 24)
        {
            StudioDialogs.Show(this, "تعداد بخش‌های تقارن باید عددی بین ۲ تا ۲۴ باشد.", "تقارن");
            symmetrySegmentsText.Text = document.Studio.SymmetrySegments.ToString(Invariant); return;
        }
        if (document.Studio.SymmetrySegments != segments) Mutate(() => document.Studio.SymmetrySegments = segments);
    }

    private void SymmetryGuides_Changed(object sender, RoutedEventArgs e)
    {
        if (updatingUi || document.Studio.ShowSymmetryGuides == (symmetryGuides.IsChecked == true)) return;
        Mutate(() => document.Studio.ShowSymmetryGuides = symmetryGuides.IsChecked == true);
    }

    private void FrameToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (updatingUi || document.Studio.ShowFrame == (showFrame.IsChecked == true)) return;
        Mutate(() => document.Studio.ShowFrame = showFrame.IsChecked == true);
    }

    private void GridToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (updatingUi || document.Studio.ShowGrid == (showGrid.IsChecked == true)) return;
        Mutate(() => document.Studio.ShowGrid = showGrid.IsChecked == true);
    }

    private void FabricTexture_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi || fabricTextureSelector.SelectedValue is not VectorFabricTexture texture || document.Studio.FabricTexture == texture) return;
        Mutate(() => document.Studio.FabricTexture = texture);
    }

    private void FabricOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updatingUi) return;
        featureSliderOrigin ??= document.Clone();
        document.Studio.FabricOpacity = Math.Clamp(fabricOpacitySlider.Value / 100, 0, 1);
        fabricOpacityValue.Text = $"{fabricOpacitySlider.Value:0}%";
        RefreshSurface(); mockupSurface.Document = document; mockupSurface.InvalidateVisual();
    }

    private void FinishFabricOpacityGesture()
    {
        if (featureSliderOrigin is not { } before) return;
        featureSliderOrigin = null;
        if (Math.Abs(before.Studio.FabricOpacity - document.Studio.FabricOpacity) > 1e-9) Record(before);
        RefreshAll();
    }

    private void RefreshRulers()
    {
        horizontalRuler.Zoom = verticalRuler.Zoom = zoom;
        horizontalRuler.ScrollOffset = drawingScroll.HorizontalOffset; verticalRuler.ScrollOffset = drawingScroll.VerticalOffset;
        horizontalRuler.PageInset = verticalRuler.PageInset = 44;
        horizontalRuler.TileOrigin = surface.TileOriginX; verticalRuler.TileOrigin = surface.TileOriginY;
        horizontalRuler.DocumentLength = document.Width; verticalRuler.DocumentLength = document.Height;
        horizontalRuler.PointerValue = verticalRuler.PointerValue = double.NaN;
        if (pointerInside) { horizontalRuler.PointerValue = pointer.X; verticalRuler.PointerValue = pointer.Y; }
        horizontalRuler.InvalidateVisual(); verticalRuler.InvalidateVisual();
    }

    private void UpdateSurfaceExtent()
    {
        bool repeated = HasRepeatedPreview;
        surface.TileOriginX = repeated ? document.Width : 0; surface.TileOriginY = repeated ? document.Height : 0;
        surface.Width = document.Width * (repeated ? 3 : 1) * zoom;
        surface.Height = document.Height * (repeated ? 3 : 1) * zoom;
    }

    private void RefreshSurface()
    {
        surface.Document = document; surface.Zoom = zoom; surface.SelectedObjectId = selectedObjectId;
        surface.SelectedObjectIds = selectedObjectIds.ToArray(); surface.IsolatedColor = isolatedColor;
        surface.TileOriginX = HasRepeatedPreview ? document.Width : 0; surface.TileOriginY = HasRepeatedPreview ? document.Height : 0;
        surface.RepeatedPreview = HasRepeatedPreview;
        surface.ActivePath = CurvePreview() ?? BezierPreview(); surface.ShapePreview = previewObject;
        surface.Pointer = pointer; surface.PointerInside = pointerInside;
        surface.EditorTool = tool; surface.SelectedNodePath = selectedNodePath; surface.SelectedNodeIndex = selectedNodeIndex; surface.SelectedHandle = selectedHandle;
        surface.InvalidateVisual();
        if (mockupWindow is { IsVisible: true }) { mockupSurface.Document = document; mockupSurface.InvalidateVisual(); }
    }

    private VectorDesignPath? BezierPreview()
    {
        if (bezierDraft is null) return null;
        var preview = bezierDraft.Clone();
        if (pointerInside && preview.Nodes.Count > 0)
        {
            var from = preview.Nodes[^1];
            from.CurveToNext = from.HasOut;
            preview.Nodes.Add(VectorDesignDocument.Node(pointer.X, pointer.Y));
        }
        return preview;
    }

    private VectorDesignPath? CurvePreview()
    {
        if (curveStage == 0 || curveDraft is null) return null;
        if (curveStage == 2) return curveDraft.Clone();
        var preview = curveDraft.Clone();
        if (pointerInside) preview.Nodes.Add(VectorDesignDocument.Node(pointer.X, pointer.Y));
        return preview;
    }

    private void RefreshLayers()
    {
        updatingUi = true;
        layerList.Items.Clear();
        for (int i = document.Layers.Count - 1; i >= 0; i--)
        {
            var layer = document.Layers[i];
            string icon = layer.Locked ? "▣" : layer.Visible ? "◉" : "○";
            layerList.Items.Add($"{icon}  {layer.Name}  ·  {layer.Objects.Count}");
        }
        layerList.SelectedIndex = document.Layers.Count - 1 - document.ActiveLayer;
        layerNameText.Text = document.CurrentLayer.Name;
        updatingUi = false;
    }

    private void RefreshObjectList()
    {
        updatingUi = true;
        objectList.Items.Clear();
        int count = document.Layers.Sum(layer => layer.Objects.Count);
        objectCountText.Text = $"{count} شیء";
        for (int layerIndex = document.Layers.Count - 1; layerIndex >= 0; layerIndex--)
        {
            VectorDesignLayer layer = document.Layers[layerIndex];
            for (int objectIndex = layer.Objects.Count - 1; objectIndex >= 0; objectIndex--)
            {
                VectorDesignObject item = layer.Objects[objectIndex];
                Guid id = item.Id;
                var listItem = new ListBoxItem { Tag = id, Padding = new Thickness(3, 2, 3, 2), ToolTip = $"{item.Name} · {layer.Name}", HorizontalContentAlignment = HorizontalAlignment.Stretch };
                var row = new Grid { FlowDirection = FlowDirection.RightToLeft };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string color = item.Fill is "none" or "transparent" ? item.Stroke : item.Fill;
                Brush dot = color is "none" or "transparent" ? Brush("Muted") : BrushFromHex(color);
                var colorDot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = dot, BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) };
                var text = new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 10, Foreground = Brush("PrimaryText") };
                var title = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft };
                title.Children.Add(colorDot); title.Children.Add(text); Grid.SetColumn(title, 0); row.Children.Add(title);
                var visibility = SmallButton(item.Visible ? "◉" : "○", item.Visible ? "پنهان‌کردن شیء" : "نمایش شیء", () => Mutate(() => item.Visible = !item.Visible));
                visibility.Width = 28; visibility.Height = 25; visibility.MinHeight = 25; visibility.Padding = new Thickness(2); visibility.Margin = new Thickness(1);
                visibility.Opacity = item.Visible ? 1 : .55; Grid.SetColumn(visibility, 1); row.Children.Add(visibility);
                var delete = SmallButton("×", "حذف شیء", () => DeleteObject(id), danger: true);
                delete.Width = 25; delete.Height = 25; delete.MinHeight = 25; delete.Padding = new Thickness(1); delete.Margin = new Thickness(1);
                Grid.SetColumn(delete, 2); row.Children.Add(delete);
                listItem.Content = row;
                visibility.Click += (_, e) => e.Handled = true;
                delete.Click += (_, e) => e.Handled = true;
                objectList.Items.Add(listItem);
                if (selectedObjectIds.Contains(id)) objectList.SelectedItems.Add(listItem);
            }
        }
        updatingUi = false;
    }

    private void ObjectSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi) return;
        selectedObjectIds.Clear();
        selectedObjectIds.AddRange(objectList.SelectedItems.OfType<ListBoxItem>().Select(item => item.Tag).OfType<Guid>());
        selectedObjectId = selectedObjectIds.LastOrDefault();
        if (selectedObjectId == Guid.Empty) selectedObjectId = null;
        if (selectedObjectId is Guid id && FindObject(id, out int layer, out _) is not null) document.ActiveLayer = layer;
        selectedNodePath = selectedNodeIndex = -1;
        RefreshLayers(); RefreshProperties(); RefreshSurface(); UpdateStatus();
    }

    private void RefreshProperties()
    {
        var selected = FindObject(selectedObjectId, out _, out _);
        if (selected is not null)
        {
            fillEnabled = !selected.Fill.Equals("none", StringComparison.OrdinalIgnoreCase);
            strokeEnabled = !selected.Stroke.Equals("none", StringComparison.OrdinalIgnoreCase);
            if (fillEnabled) fillValue = selected.Fill;
            if (strokeEnabled) strokeValue = selected.Stroke;
            fillSwatch.Value = SafeSwatch(fillValue); strokeSwatch.Value = SafeSwatch(strokeValue);
            strokeWidthText.Text = selected.StrokeWidth.ToString("0.##", Invariant);
            fillOpacityText.Text = (selected.Opacity * 100).ToString("0", Invariant);
            objectNameText.Text = selected.Name;
            textObjectPanel.Visibility = selected.Text is null ? Visibility.Collapsed : Visibility.Visible;
            if (selected.Text is not null) objectText.Text = selected.Text;
            Rect bounds = ObjectBounds(selected);
            selectionInfo.Text = selected.Text is null
                ? $"مسیر · {selected.Paths.Sum(path => path.Nodes.Count)} گره · X {bounds.X:0.#}, Y {bounds.Y:0.#} · {bounds.Width:0.#} × {bounds.Height:0.#}"
                : $"متن برداری · {selected.FontSize:0.#} px · X {selected.TextX:0.#}, Y {selected.TextY:0.#}";
        }
        else
        {
            fillSwatch.Value = SafeSwatch(fillValue); strokeSwatch.Value = SafeSwatch(strokeValue);
            strokeWidthText.Text = "2"; fillOpacityText.Text = "100";
            objectNameText.Text = ""; objectText.Text = ""; textObjectPanel.Visibility = Visibility.Collapsed;
            selectionInfo.Text = "شیئی انتخاب نشده است. ابزار رسم را انتخاب کنید یا روی یک شیء کلیک کنید.";
        }
    }

    private void RefreshColorSeparations()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (VectorDesignLayer layer in document.Layers)
        {
            if (!layer.Visible) continue;
            foreach (VectorDesignObject item in layer.Objects)
            {
                if (!item.Visible || item.Opacity <= 0) continue;
                if (item.Opacity * item.FillOpacity > 0) AddPaint(item.Fill);
                if (item.Opacity * item.StrokeOpacity > 0) AddPaint(item.Stroke);
            }
        }

        separationPanel.Children.Clear();
        var channels = counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        separationCountText.Text = isolatedColor is null ? $"{channels.Length} رنگ" : $"ایزوله: {isolatedColor}";
        if (channels.Length == 0)
        {
            separationPanel.Children.Add(new TextBlock { Text = "رنگ قابل چاپی در اشیای نمایان وجود ندارد.", Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 4, 2, 4) });
            return;
        }

        foreach (var (color, count) in channels.Take(24))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2) };
            row.Children.Add(new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(9), Background = BrushFromHex(color), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), Margin = new Thickness(2, 0, 6, 0) });
            row.Children.Add(new TextBlock { Text = $"{color}  ·  {count}", VerticalAlignment = VerticalAlignment.Center, FontSize = 10 });
            var button = new Button
            {
                Content = row, Tag = color, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = StringComparer.OrdinalIgnoreCase.Equals(isolatedColor, color) ? Brush("GraphSelectedItem") : Brush("ButtonBackground"),
                BorderBrush = StringComparer.OrdinalIgnoreCase.Equals(isolatedColor, color) ? Brush("Accent") : Brush("ButtonBorder")
            };
            button.ToolTip = $"نمایش فقط کانال {color} ({count} ویژگی رنگی)";
            button.Click += (_, _) =>
            {
                isolatedColor = StringComparer.OrdinalIgnoreCase.Equals(isolatedColor, color) ? null : color;
                RefreshColorSeparations(); RefreshSurface(); UpdateStatus();
            };
            AutomationProperties.SetName(button, button.ToolTip.ToString());
            separationPanel.Children.Add(button);
        }
        if (channels.Length > 24)
            separationPanel.Children.Add(new TextBlock { Text = $"و {channels.Length - 24} رنگ دیگر…", Foreground = Brush("Muted"), FontSize = 9, Margin = new Thickness(4) });

        void AddPaint(string paint)
        {
            if (paint is "none" or "transparent") return;
            try
            {
                Color color = VectorDesignDocument.ParseColor(paint);
                if (color.A == 0) return;
                string token = color.A == 255
                    ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
                    : $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}";
                counts[token] = counts.GetValueOrDefault(token) + 1;
            }
            catch (InvalidDataException) { }
        }
    }

    private void ApplyColorway(VectorColorway colorway)
    {
        if (colorway.Palette.Count == 0) return;
        if (document.Layers.Any(layer => layer.Locked && layer.Objects.Count > 0))
        {
            StudioDialogs.Show(this, "برای اعمال کالروی روی کل طرح، ابتدا لایه‌های قفل‌شده را باز کنید.", "کالروی آماده");
            return;
        }
        string? previousIsolation = isolatedColor;
        bool success = Mutate(() =>
        {
            var mapped = new Dictionary<Color, string>();
            int nextColor = 0;
            string Recolor(string paint)
            {
                if (paint is "none" or "transparent") return paint;
                Color source = VectorDesignDocument.ParseColor(paint);
                if (!mapped.TryGetValue(source, out string? target))
                {
                    target = colorway.Palette[nextColor++ % colorway.Palette.Count];
                    if (source.A < 255)
                    {
                        Color paletteColor = VectorDesignDocument.ParseColor(target);
                        target = $"#{paletteColor.R:X2}{paletteColor.G:X2}{paletteColor.B:X2}{source.A:X2}";
                    }
                    mapped[source] = target;
                }
                return target;
            }
            foreach (VectorDesignLayer layer in document.Layers)
                foreach (VectorDesignObject item in layer.Objects)
                {
                    item.Fill = Recolor(item.Fill); item.Stroke = Recolor(item.Stroke);
                }
            document.Studio.BackgroundColor = colorway.Ground;
            isolatedColor = null;
        });
        if (!success) { isolatedColor = previousIsolation; RefreshColorSeparations(); return; }
        fillValue = colorway.Palette[0];
        strokeValue = colorway.Palette.Count > 1 ? colorway.Palette[1] : colorway.Palette[0];
        fillEnabled = strokeEnabled = true;
        fillSwatch.Value = fillValue; strokeSwatch.Value = strokeValue;
        RefreshProperties(); RefreshColorSeparations(); RefreshSurface();
        statusText.Text = $"کالروی «{colorway.Name}» روی طرح اعمال شد.";
    }

    private void ClearColorIsolation()
    {
        if (isolatedColor is null) return;
        isolatedColor = null; RefreshColorSeparations(); RefreshSurface(); UpdateStatus();
    }

    private static string SafeSwatch(string paint)
    {
        if (paint is "none" or "transparent") return "#FFFFFF";
        try
        {
            Color color = VectorDesignDocument.ParseColor(paint);
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }
        catch (InvalidDataException) { return "#FFFFFF"; }
    }

    private void UpdateStatus()
    {
        string toolName = ToolSpecs.First(item => item.Tool == tool).Name;
        string suffix = tool == Tool.SmoothPath
            ? $" · روی خط آزاد کلیک کنید تا بزیهٔ کم‌گره و قابل ویرایش ساخته شود · تلرانس {curveFitToleranceSlider.Value:0.#} px"
            : tool == Tool.Dropper
                ? $" · نمونهٔ فعال: {(IsShiftDown() ? strokeValue : fillValue)} · Shift برای نمونه‌برداری دورخط"
                : curveStage switch
                {
                    1 => " · منحنی: نقطه آغاز ثبت شد؛ روی نقطه پایان کلیک کنید",
                    2 => $" · منحنی: حرکت نشانگر برای قوس · {(Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift) ? "قوس متقارن" : "Shift برای تقارن")} · برای تکمیل کلیک کنید",
                    _ => bezierDraft is null ? "" : $" · مسیر ناتمام: {bezierDraft.Nodes.Count} گره · Enter پایان / Esc لغو"
                };
        if (isolatedColor is not null) suffix += $" · جداسازی رنگ {isolatedColor}";
        statusText.Text = $"{document.Width} × {document.Height} px  ·  {zoom * 100:0}%  ·  {document.Layers.Sum(layer => layer.Objects.Count)} شیء  ·  لایه: {document.CurrentLayer.Name}  ·  {toolName}{suffix}";
        zoomText.Text = $"{zoom * 100:0}%";
        undoButton.IsEnabled = undo.Count > 0; redoButton.IsEnabled = redo.Count > 0;
        finishPathButton.IsEnabled = bezierDraft is { Nodes.Count: >= 2 } || curveStage == 2;
        cancelPathButton.IsEnabled = bezierDraft is not null || curveStage > 0;
    }

    private void SampleColor(Point point)
    {
        bool targetStroke = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        string? sampled = null;
        for (int layerIndex = document.Layers.Count - 1; layerIndex >= 0 && sampled is null; layerIndex--)
        {
            VectorDesignLayer layer = document.Layers[layerIndex];
            if (!layer.Visible) continue;
            for (int objectIndex = layer.Objects.Count - 1; objectIndex >= 0 && sampled is null; objectIndex--)
            {
                VectorDesignObject item = layer.Objects[objectIndex];
                if (!item.Visible || item.Opacity <= 0) continue;
                if (item.Text is { } text)
                {
                    if (!string.IsNullOrEmpty(text) && ObjectBounds(item).Contains(point) && !targetStroke) sampled = item.Fill;
                    continue;
                }
                Geometry? geometry = VectorDesignDocument.GeometryFor(item.Paths);
                if (geometry is null) continue;
                if (!targetStroke && item.Fill is not ("none" or "transparent") && item.FillOpacity > 0 && geometry.FillContains(point))
                    sampled = item.Fill;
                else if (item.Stroke is not ("none" or "transparent") && item.StrokeOpacity > 0 && item.StrokeWidth > 0)
                {
                    var pen = new Pen(Brushes.Black, Math.Max(item.StrokeWidth, 8 / zoom));
                    if (geometry.GetWidenedPathGeometry(pen).FillContains(point)) sampled = item.Stroke;
                }
            }
        }
        sampled ??= document.Studio.BackgroundColor;
        if (sampled is "none" or "transparent") sampled = document.Studio.BackgroundColor;
        if (targetStroke)
        {
            strokeValue = sampled; strokeEnabled = true; strokeSwatch.Value = SafeSwatch(sampled);
        }
        else
        {
            fillValue = sampled; fillEnabled = true; fillSwatch.Value = SafeSwatch(sampled);
        }
        statusText.Text = $"قطره‌چکان: {sampled} به‌عنوان {(targetStroke ? "دورخط" : "رنگ داخل")} انتخاب شد؛ Shift برای نمونه‌برداری دورخط.";
    }

    private void Surface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        surface.Focus();
        if (tool == Tool.Pan || Keyboard.IsKeyDown(Key.Space))
        {
            BeginPan(e.GetPosition(drawingScroll)); e.Handled = true; return;
        }
        Point surfacePoint = e.GetPosition(surface);
        if (!IsInsideMasterTile(surfacePoint))
        {
            pointerInside = false;
            statusText.Text = "برای ویرایش روی تایل مرکزی کلیک کنید؛ تایل‌های کناری فقط پیش‌نمایش تکرارند.";
            RefreshSurface(); e.Handled = true; return;
        }
        Point point = DocumentPoint(surfacePoint); pointer = point; pointerInside = true;
        if ((tool is Tool.Bezier or Tool.Curve or Tool.Pencil or Tool.Rectangle or Tool.Ellipse or Tool.Star or Tool.Spiral or Tool.Stamp or Tool.Line or Tool.Text) && document.CurrentLayer.Locked)
        {
            statusText.Text = "لایه فعال قفل است؛ پیش از ترسیم آن را باز کنید."; return;
        }
        switch (tool)
        {
            case Tool.Select: SelectDown(point); break;
            case Tool.Nodes: NodeDown(point); break;
            case Tool.Bezier: BezierDown(point, e.ClickCount); break;
            case Tool.Curve: CurveDown(point); break;
            case Tool.ConvertLineToBezier: ConvertLineToBezierAt(point); break;
            case Tool.SmoothPath: SmoothPathAt(point); break;
            case Tool.Dropper: SampleColor(point); break;
            case Tool.Pencil:
                gestureOrigin = document.Clone(); gestureChanged = false; freehandPoints = new List<Point> { point }; surface.CaptureMouse(); break;
            case Tool.Rectangle: case Tool.Ellipse: case Tool.Star: case Tool.Spiral: case Tool.Line:
                gestureOrigin = document.Clone(); gestureChanged = false; gestureStart = point; pointer = point; surface.CaptureMouse(); break;
            case Tool.Stamp: AddStamp(point); break;
            case Tool.Text: AddText(point); break;
            case Tool.Zoom: SetZoom(zoom * (IsShiftDown() ? 1 / 1.5 : 1.5)); break;
        }
        RefreshSurface(); UpdateStatus(); e.Handled = true;
    }

    private bool IsInsideMasterTile(Point surfacePoint)
    {
        double left = surface.TileOriginX * zoom, top = surface.TileOriginY * zoom;
        return surfacePoint.X >= left && surfacePoint.X <= left + document.Width * zoom &&
            surfacePoint.Y >= top && surfacePoint.Y <= top + document.Height * zoom;
    }

    private void BeginPan(Point viewportPoint)
    {
        panning = true; panStart = viewportPoint;
        panStartHorizontalOffset = drawingScroll.HorizontalOffset; panStartVerticalOffset = drawingScroll.VerticalOffset;
        surface.Cursor = Cursors.Hand; surface.CaptureMouse();
    }

    private void EndPan()
    {
        if (!panning) return;
        panning = false; surface.ReleaseMouseCapture();
        surface.Cursor = tool switch { Tool.Select => Cursors.Arrow, Tool.Text => Cursors.IBeam, Tool.Pan => Cursors.Hand, Tool.Zoom => Cursors.Cross, _ => Cursors.Cross };
        RefreshRulers();
    }

    private void Surface_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
        {
            BeginPan(e.GetPosition(drawingScroll)); e.Handled = true;
        }
    }

    private void Surface_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && panning) { EndPan(); e.Handled = true; }
    }

    private void SelectDown(Point point)
    {
        if (selectedObjectIds.Count <= 1 && selectedObjectId is Guid currentId && FindObject(currentId, out int currentLayer, out _) is { } selected && !document.Layers[currentLayer].Locked)
        {
            int handle = HitResizeHandle(selected, point);
            if (handle >= 0)
            {
                gestureOrigin = document.Clone(); gestureObjectOrigin = selected.Clone(); gestureChanged = false; resizeBounds = ObjectBounds(selected); resizeHandle = handle;
                resizeOpposite = OppositeHandle(resizeBounds, handle); gesturePoint = point; resizingObject = true; constrainAspect = IsShiftDown(); surface.CaptureMouse(); return;
            }
        }
        var hit = HitObject(point, out int layerIndex, out _);
        bool additive = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (hit is null)
        {
            if (!additive) { selectedObjectId = null; selectedObjectIds.Clear(); selectedNodeIndex = selectedNodePath = -1; }
            RefreshAll(); return;
        }
        if (additive && selectedObjectIds.Contains(hit.Id))
        {
            selectedObjectIds.Remove(hit.Id);
            selectedObjectId = selectedObjectIds.LastOrDefault();
            if (selectedObjectId == Guid.Empty) selectedObjectId = null;
            selectedNodeIndex = selectedNodePath = -1; RefreshAll(); return;
        }
        bool alreadySelected = selectedObjectIds.Contains(hit.Id);
        if (!additive && !alreadySelected) selectedObjectIds.Clear();
        if (!selectedObjectIds.Contains(hit.Id)) selectedObjectIds.Add(hit.Id);
        selectedObjectId = hit.Id; document.ActiveLayer = layerIndex;
        if (selectedObjectIds.Any(id => FindObject(id, out int selectedLayer, out _) is not null && document.Layers[selectedLayer].Locked))
        {
            RefreshAll(); statusText.Text = "یکی از اشیای انتخاب‌شده در لایهٔ قفل‌شده است؛ برای جابه‌جایی گروه ابتدا لایه را باز کنید.";
            return;
        }
        gestureOrigin = document.Clone(); gestureObjectOrigin = hit.Clone(); gestureChanged = false; gesturePoint = point; movingObject = true; surface.CaptureMouse();
        RefreshLayers(); RefreshObjectList(); RefreshProperties(); RefreshSurface();
    }

    private void NodeDown(Point point)
    {
        if (selectedObjectId is not Guid id) return;
        var selected = FindObject(id, out int layerIndex, out _);
        if (selected is null || selected.Text is not null || document.Layers[layerIndex].Locked) return;
        if (!FindNodeHandle(selected, point, out int pathIndex, out int nodeIndex, out int handleKind)) return;
        gestureOrigin = document.Clone(); gestureObjectOrigin = selected.Clone(); gestureChanged = false; gesturePoint = point; movingPathIndex = pathIndex; movingNodeIndex = nodeIndex; movingHandleKind = handleKind;
        selectedNodePath = pathIndex; selectedNodeIndex = nodeIndex; selectedHandle = handleKind; movingNode = true; surface.CaptureMouse(); RefreshSurface();
    }

    private bool FindNodeHandle(VectorDesignObject item, Point point, out int pathIndex, out int nodeIndex, out int handleKind)
    {
        double threshold = 9 / zoom;
        for (int p = 0; p < item.Paths.Count; p++)
        {
            var path = item.Paths[p];
            for (int i = 0; i < path.Nodes.Count; i++)
            {
                var node = path.Nodes[i];
                if (node.HasIn && Distance(point, new Point(node.InX, node.InY)) <= threshold) { pathIndex = p; nodeIndex = i; handleKind = 1; return true; }
                if (node.HasOut && Distance(point, new Point(node.OutX, node.OutY)) <= threshold) { pathIndex = p; nodeIndex = i; handleKind = 2; return true; }
            }
        }
        for (int p = 0; p < item.Paths.Count; p++)
            for (int i = 0; i < item.Paths[p].Nodes.Count; i++)
                if (Distance(point, new Point(item.Paths[p].Nodes[i].X, item.Paths[p].Nodes[i].Y)) <= threshold) { pathIndex = p; nodeIndex = i; handleKind = 0; return true; }
        pathIndex = nodeIndex = handleKind = -1; return false;
    }

    private void ConvertLineToBezierAt(Point point)
    {
        double threshold = 10 / zoom, bestDistance = threshold;
        int bestLayer = -1, bestObject = -1, bestPath = -1, bestSegment = -1;
        for (int layerIndex = document.Layers.Count - 1; layerIndex >= 0; layerIndex--)
        {
            var layer = document.Layers[layerIndex];
            if (!layer.Visible || layer.Locked) continue;
            for (int objectIndex = layer.Objects.Count - 1; objectIndex >= 0; objectIndex--)
            {
                var item = layer.Objects[objectIndex];
                if (!item.Visible || item.Text is not null) continue;
                for (int pathIndex = 0; pathIndex < item.Paths.Count; pathIndex++)
                {
                    var path = item.Paths[pathIndex];
                    int segmentCount = path.Closed ? path.Nodes.Count : path.Nodes.Count - 1;
                    for (int segment = 0; segment < segmentCount; segment++)
                    {
                        var from = path.Nodes[segment];
                        if (from.CurveToNext) continue;
                        var to = path.Nodes[(segment + 1) % path.Nodes.Count];
                        if (Distance(new Point(from.X, from.Y), new Point(to.X, to.Y)) < 1e-6) continue;
                        double distance = DistanceToSegment(point, new Point(from.X, from.Y), new Point(to.X, to.Y));
                        if (distance <= bestDistance)
                        {
                            bestDistance = distance;
                            bestLayer = layerIndex; bestObject = objectIndex; bestPath = pathIndex; bestSegment = segment;
                        }
                    }
                }
            }
        }
        if (bestLayer < 0)
        {
            statusText.Text = "روی یک خط مستقیم از مسیر قابل ویرایش کلیک کنید.";
            return;
        }

        var before = document.Clone();
        try
        {
            var item = document.Layers[bestLayer].Objects[bestObject].Clone();
            if (!VectorDesignDocument.ConvertLineSegmentToBezier(item.Paths[bestPath], bestSegment))
            {
                statusText.Text = "این پاره‌خط از قبل منحنی است یا قابل تبدیل نیست.";
                return;
            }
            document.Layers[bestLayer].Objects[bestObject] = item;
            document.ActiveLayer = bestLayer;
            selectedObjectId = item.Id; selectedObjectIds.Clear(); selectedObjectIds.Add(item.Id); selectedNodePath = bestPath; selectedNodeIndex = bestSegment; selectedHandle = -1;
            document.Validate(); Record(before); RefreshAll(); SelectTool(Tool.Nodes);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException)
        {
            document = before; RefreshAll();
            StudioDialogs.Show(this, ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static double DistanceToSegment(Point point, Point start, Point end)
    {
        Vector line = end - start;
        double lengthSquared = line.LengthSquared;
        if (lengthSquared < 1e-12) return Distance(point, start);
        double t = Math.Clamp(Vector.Multiply(point - start, line) / lengthSquared, 0, 1);
        return Distance(point, start + line * t);
    }

    private void SmoothPathAt(Point point)
    {
        double threshold = 10 / zoom, bestDistance = threshold;
        int bestLayer = -1, bestObject = -1, bestPath = -1;
        for (int layerIndex = document.Layers.Count - 1; layerIndex >= 0; layerIndex--)
        {
            var layer = document.Layers[layerIndex];
            if (!layer.Visible || layer.Locked) continue;
            for (int objectIndex = layer.Objects.Count - 1; objectIndex >= 0; objectIndex--)
            {
                var item = layer.Objects[objectIndex];
                if (!item.Visible || item.Text is not null) continue;
                for (int pathIndex = 0; pathIndex < item.Paths.Count; pathIndex++)
                {
                    var path = item.Paths[pathIndex];
                    if (path.Closed || path.Nodes.Count < 3) continue;
                    for (int segment = 0; segment < path.Nodes.Count - 1; segment++)
                    {
                        var from = path.Nodes[segment];
                        var to = path.Nodes[segment + 1];
                        double distance = DistanceToSegment(point, new Point(from.X, from.Y), new Point(to.X, to.Y));
                        if (distance <= bestDistance)
                        {
                            bestDistance = distance;
                            bestLayer = layerIndex; bestObject = objectIndex; bestPath = pathIndex;
                        }
                    }
                }
            }
        }
        if (bestLayer < 0)
        {
            statusText.Text = "روی خط آزادِ باز با دست‌کم سه گره کلیک کنید؛ مسیر بسته و متن قابل هموارسازی نیست.";
            return;
        }

        var before = document.Clone();
        try
        {
            var item = document.Layers[bestLayer].Objects[bestObject].Clone();
            var original = item.Paths[bestPath];
            int originalCount = original.Nodes.Count;
            var fitted = BezierCurveFitter.Fit(original.Nodes.Select(node => new Point(node.X, node.Y)).ToArray(), curveFitToleranceSlider.Value);
            item.Paths[bestPath] = fitted;
            document.Layers[bestLayer].Objects[bestObject] = item;
            document.ActiveLayer = bestLayer;
            selectedObjectId = item.Id; selectedObjectIds.Clear(); selectedObjectIds.Add(item.Id); selectedNodePath = bestPath; selectedNodeIndex = -1; selectedHandle = -1;
            document.Validate(); Record(before); RefreshAll(); SelectTool(Tool.Nodes);
            statusText.Text = $"خط آزاد با برازش بزیه هموار شد: {originalCount} ← {fitted.Nodes.Count} گره · تلرانس {curveFitToleranceSlider.Value:0.#} px · گره‌ها و دسته‌ها قابل ویرایش‌اند.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException)
        {
            document = before; RefreshAll();
            StudioDialogs.Show(this, ex.Message, "هموارسازی هوشمند خط آزاد", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BezierDown(Point point, int clickCount)
    {
        if (bezierDraft is not null && bezierDraft.Nodes.Count >= 3 && Distance(point, new Point(bezierDraft.Nodes[0].X, bezierDraft.Nodes[0].Y)) <= 10 / zoom)
        {
            FinishBezier(true); return;
        }
        if (bezierDraft is null)
        {
            bezierOrigin = document.Clone(); bezierDraft = new VectorDesignPath();
        }
        var previous = bezierDraft.Nodes.LastOrDefault();
        bezierDraft.Nodes.Add(VectorDesignDocument.Node(point.X, point.Y));
        if (previous is not null && previous.HasOut) previous.CurveToNext = true;
        pendingBezierNode = bezierDraft.Nodes.Count - 1; bezierAnchorDown = point; pointer = point;
        surface.CaptureMouse();
        if (clickCount >= 2 && bezierDraft.Nodes.Count >= 2) FinishBezier(false);
    }

    private void CurveDown(Point point)
    {
        if (curveStage == 0)
        {
            curveDraft = new VectorDesignPath();
            curveDraft.Nodes.Add(VectorDesignDocument.Node(point.X, point.Y));
            curveStage = 1;
            pointer = point;
            return;
        }
        if (curveDraft is null || curveDraft.Nodes.Count == 0) { CancelCurve(); return; }
        if (curveStage == 1)
        {
            Point start = new(curveDraft.Nodes[0].X, curveDraft.Nodes[0].Y);
            if (Distance(start, point) < 1 / zoom) { statusText.Text = "نقطه پایان باید با نقطه آغاز متفاوت باشد."; return; }
            curveDraft.Nodes.Add(VectorDesignDocument.Node(point.X, point.Y));
            curveStage = 2;
            UpdateCurveDraft(point, IsShiftDown());
            return;
        }
        if (curveStage == 2)
        {
            UpdateCurveDraft(point, IsShiftDown());
            FinishCurve();
        }
    }

    private void UpdateCurveDraft(Point control, bool symmetric)
    {
        if (curveStage != 2 || curveDraft is null || curveDraft.Nodes.Count < 2) return;
        Point start = new(curveDraft.Nodes[0].X, curveDraft.Nodes[0].Y);
        Point end = new(curveDraft.Nodes[1].X, curveDraft.Nodes[1].Y);
        curveDraft = VectorDesignDocument.CreateCubicArc(start, end, control, symmetric);
    }

    private bool IsShiftDown() => Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

    private void FinishCurve()
    {
        if (curveStage != 2 || curveDraft is null || curveDraft.Nodes.Count != 2) { CancelCurve(); return; }
        var before = document.Clone();
        try
        {
            var item = NewPathObject(curveDraft, closed: false);
            AddWithSymmetry(item);
            document.Validate();
            curveDraft = null; curveStage = 0;
            Record(before);
            surface.ReleaseMouseCapture(); RefreshAll(); surface.Focus();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException)
        {
            document = before; curveDraft = null; curveStage = 0; surface.ReleaseMouseCapture(); RefreshAll();
            StudioDialogs.Show(this, ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CancelCurve()
    {
        curveDraft = null; curveStage = 0; surface.ReleaseMouseCapture(); RefreshSurface(); UpdateStatus();
    }

    private void FinishActivePath()
    {
        if (curveStage == 2) FinishCurve();
        else if (bezierDraft is { Nodes.Count: >= 2 }) FinishBezier(false);
    }

    private void CancelActivePath()
    {
        if (curveStage > 0) CancelCurve();
        else if (bezierDraft is not null) CancelBezier();
    }

    private void Surface_MouseMove(object sender, MouseEventArgs e)
    {
        if (panning)
        {
            Point viewport = e.GetPosition(drawingScroll);
            drawingScroll.ScrollToHorizontalOffset(panStartHorizontalOffset - (viewport.X - panStart.X));
            drawingScroll.ScrollToVerticalOffset(panStartVerticalOffset - (viewport.Y - panStart.Y));
            RefreshRulers(); e.Handled = true; return;
        }
        Point surfacePoint = e.GetPosition(surface);
        Point point = DocumentPoint(surfacePoint); pointer = point; pointerInside = IsInsideMasterTile(surfacePoint);
        if (tool == Tool.Curve && curveStage == 2) UpdateCurveDraft(point, IsShiftDown());
        else if (pendingBezierNode >= 0 && e.LeftButton == MouseButtonState.Pressed && bezierDraft is not null)
        {
            VectorDesignNode node = bezierDraft.Nodes[pendingBezierNode];
            double dx = point.X - bezierAnchorDown.X, dy = point.Y - bezierAnchorDown.Y;
            if (Math.Sqrt(dx * dx + dy * dy) >= 3 / zoom)
            {
                node.HasIn = node.HasOut = true; node.InX = node.X - dx; node.InY = node.Y - dy; node.OutX = node.X + dx; node.OutY = node.Y + dy;
                if (pendingBezierNode > 0) bezierDraft.Nodes[pendingBezierNode - 1].CurveToNext = true;
                if (pendingBezierNode < bezierDraft.Nodes.Count - 1) node.CurveToNext = true;
            }
        }
        else if (movingObject && gestureObjectOrigin is not null && gestureOrigin is not null)
        {
            gestureChanged |= Distance(point, gesturePoint) > .1 / zoom;
            double dx = point.X - gesturePoint.X, dy = point.Y - gesturePoint.Y;
            foreach (Guid id in selectedObjectIds.ToArray())
            {
                VectorDesignObject? source = gestureOrigin.Layers.SelectMany(layer => layer.Objects).FirstOrDefault(item => item.Id == id);
                if (source is null) continue;
                var moved = source.Clone(); Translate(moved, dx, dy); ReplaceObject(id, moved);
            }
        }
        else if (resizingObject && gestureObjectOrigin is not null)
        {
            gestureChanged |= Distance(point, gesturePoint) > .1 / zoom;
            var resized = ResizeFromOriginal(gestureObjectOrigin, resizeBounds, resizeOpposite, resizeHandle, point, constrainAspect);
            ReplaceSelected(resized);
        }
        else if (movingNode && gestureObjectOrigin is not null)
        {
            gestureChanged |= Distance(point, gesturePoint) > .1 / zoom;
            var changed = MoveNodeFromOriginal(gestureObjectOrigin, movingPathIndex, movingNodeIndex, movingHandleKind, point);
            ReplaceSelected(changed);
        }
        else if (gestureStart is Point start && tool is Tool.Rectangle or Tool.Ellipse or Tool.Star or Tool.Spiral or Tool.Line)
        {
            previewObject = MakeShape(tool, start, point, IsShiftDown());
        }
        else if (tool == Tool.Pencil && freehandPoints is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            if (freehandPoints.Count < 12000 && Distance(freehandPoints[^1], point) >= 1.5 / zoom) freehandPoints.Add(point);
        }
        RefreshSurface(); RefreshRulers(); UpdateStatus();
    }

    private void Surface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (panning) { EndPan(); e.Handled = true; return; }
        if (pendingBezierNode >= 0) pendingBezierNode = -1;
        if (movingObject || resizingObject || movingNode)
        {
            movingObject = resizingObject = movingNode = false;
            FinishGesture(); surface.ReleaseMouseCapture();
        }
        else if (gestureStart is Point start && tool is Tool.Rectangle or Tool.Ellipse or Tool.Star or Tool.Spiral or Tool.Line)
        {
            var point = DocumentPoint(e.GetPosition(surface));
            var item = MakeShape(tool, start, point, IsShiftDown());
            gestureStart = null; previewObject = null;
            if (item is not null)
            {
                VectorDesignDocument before = gestureOrigin ?? document.Clone();
                Guid[] previousIds = selectedObjectIds.ToArray(); Guid? previousId = selectedObjectId;
                try { AddWithSymmetry(item); document.Validate(); gestureChanged = true; FinishGesture(); }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException or NotSupportedException)
                {
                    document = before; selectedObjectIds.Clear(); selectedObjectIds.AddRange(previousIds); selectedObjectId = previousId;
                    gestureOrigin = null; gestureChanged = false; StudioDialogs.Show(this, ex.Message, "ابزار ترسیم", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else { gestureOrigin = null; gestureChanged = false; }
            surface.ReleaseMouseCapture(); RefreshAll();
        }
        else if (tool == Tool.Pencil && freehandPoints is not null)
        {
            Point end = DocumentPoint(e.GetPosition(surface));
            if (freehandPoints.Count < 12000 && Distance(freehandPoints[^1], end) > 0.25) freehandPoints.Add(end);
            var points = freehandPoints; freehandPoints = null;
            if (points.Count >= 2)
            {
                VectorDesignDocument before = gestureOrigin ?? document.Clone();
                Guid[] previousIds = selectedObjectIds.ToArray(); Guid? previousId = selectedObjectId;
                try
                {
                    var path = FreehandPath(points); var item = NewPathObject(path, closed: false);
                    item.Fill = "none"; item.Stroke = strokeEnabled ? strokeValue : "none"; item.StrokeWidth = CurrentStrokeWidth();
                    AddWithSymmetry(item); document.Validate(); gestureChanged = true; FinishGesture();
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException or NotSupportedException)
                {
                    document = before; selectedObjectIds.Clear(); selectedObjectIds.AddRange(previousIds); selectedObjectId = previousId;
                    gestureOrigin = null; gestureChanged = false; StudioDialogs.Show(this, ex.Message, "مداد آزاد", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else { gestureOrigin = null; gestureChanged = false; }
            surface.ReleaseMouseCapture(); RefreshAll();
        }
        else surface.ReleaseMouseCapture();
        UpdateStatus(); e.Handled = true;
    }

    private void Surface_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (tool == Tool.Bezier && bezierDraft is not null) { FinishBezier(false); e.Handled = true; }
        else if (tool == Tool.Curve && curveStage > 0) { CancelCurve(); e.Handled = true; }
    }

    private void Surface_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { SetZoom(zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1)); e.Handled = true; }
    }

    private static double Distance(Point one, Point two) => (one - two).Length;
    private Point DocumentPoint(Point point) => new(
        Math.Clamp(point.X / zoom - surface.TileOriginX, 0, document.Width),
        Math.Clamp(point.Y / zoom - surface.TileOriginY, 0, document.Height));

    private void FinishBezier(bool close)
    {
        if (bezierDraft is null || bezierDraft.Nodes.Count < 2) { CancelBezier(); return; }
        VectorDesignDocument before = bezierOrigin ?? document.Clone();
        Guid[] previousIds = selectedObjectIds.ToArray(); Guid? previousId = selectedObjectId;
        try
        {
            bezierDraft.Closed = close;
            var item = NewPathObject(bezierDraft, close);
            if (!close) item.Fill = "none";
            AddWithSymmetry(item); document.Validate();
            gestureOrigin = before; gestureChanged = true; bezierOrigin = null; bezierDraft = null; pendingBezierNode = -1;
            FinishGesture(); surface.ReleaseMouseCapture(); RefreshAll(); surface.Focus();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException or NotSupportedException)
        {
            document = before; selectedObjectIds.Clear(); selectedObjectIds.AddRange(previousIds); selectedObjectId = previousId;
            gestureOrigin = null; gestureChanged = false; bezierOrigin = null; bezierDraft = null; pendingBezierNode = -1;
            surface.ReleaseMouseCapture(); RefreshAll(); StudioDialogs.Show(this, ex.Message, "مسیر بزیه", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CancelBezier()
    {
        bezierDraft = null; bezierOrigin = null; pendingBezierNode = -1; surface.ReleaseMouseCapture(); RefreshSurface(); UpdateStatus();
    }

    private VectorDesignObject NewPathObject(VectorDesignPath path, bool closed)
    {
        var clone = path.Clone(); clone.Closed = closed;
        return new VectorDesignObject
        {
            Name = closed ? "مسیر بسته" : "مسیر بزیه",
            Paths = new List<VectorDesignPath> { clone },
            Fill = closed && fillEnabled ? fillValue : "none",
            Stroke = strokeEnabled ? strokeValue : "none",
            StrokeWidth = CurrentStrokeWidth(),
            Opacity = CurrentOpacity()
        };
    }

    private void AddWithSymmetry(VectorDesignObject item)
    {
        if (!document.Studio.SymmetryEnabled)
        {
            document.CurrentLayer.Objects.Add(item);
            selectedObjectId = item.Id; selectedObjectIds.Clear(); selectedObjectIds.Add(item.Id);
            return;
        }
        if (item.Text is not null) VectorStudioAlgorithms.ConvertTextToPath(item);
        IReadOnlyList<VectorDesignObject> copies = VectorStudioAlgorithms.CreateSymmetryCopies(
            item, document.Width, document.Height, document.Studio.SymmetrySegments, document.Studio.SymmetryMode);
        foreach (VectorDesignObject copy in copies) document.CurrentLayer.Objects.Add(copy);
        selectedObjectId = copies[0].Id; selectedObjectIds.Clear(); selectedObjectIds.Add(copies[0].Id);
    }

    private VectorDesignObject? MakeShape(Tool shape, Point start, Point end, bool constrain)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y;
        if (constrain && shape is Tool.Rectangle or Tool.Ellipse or Tool.Star)
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy)); dx = Math.Sign(dx == 0 ? 1 : dx) * side; dy = Math.Sign(dy == 0 ? 1 : dy) * side;
            end = new Point(start.X + dx, start.Y + dy);
        }
        if (Distance(start, end) < 1 / zoom) return null;
        var item = new VectorDesignObject { Fill = fillEnabled ? fillValue : "none", Stroke = strokeEnabled ? strokeValue : "none", StrokeWidth = CurrentStrokeWidth(), Opacity = CurrentOpacity() };
        if (shape == Tool.Line)
        {
            item.Name = "خط"; item.Fill = "none";
            item.Paths.Add(new VectorDesignPath { Nodes = new List<VectorDesignNode> { VectorDesignDocument.Node(start.X, start.Y), VectorDesignDocument.Node(end.X, end.Y) } });
        }
        else if (shape == Tool.Rectangle)
        {
            item.Name = "مستطیل";
            double left = Math.Min(start.X, end.X), top = Math.Min(start.Y, end.Y), right = Math.Max(start.X, end.X), bottom = Math.Max(start.Y, end.Y);
            item.Paths.Add(VectorDesignDocument.RoundedRectanglePath(left, top, right - left, bottom - top, roundnessSlider.Value));
        }
        else if (shape == Tool.Ellipse)
        {
            item.Name = "بیضی"; item.Paths.Add(VectorDesignDocument.EllipsePath(start.X, start.Y, end.X, end.Y));
        }
        else if (shape == Tool.Star)
        {
            bool polygon = starPolygonCheck.IsChecked == true;
            item.Name = polygon ? "چندضلعی" : "ستاره";
            item.Paths.Add(StarPath(start, end, (int)Math.Round(starPointsSlider.Value), starInnerRatioSlider.Value, polygon));
        }
        else if (shape == Tool.Spiral)
        {
            item = VectorStudioAlgorithms.CreateSpiral(start, end, spiralTurnsSlider.Value);
            item.Stroke = strokeEnabled ? strokeValue : "none"; item.StrokeWidth = Math.Max(1, CurrentStrokeWidth()); item.Opacity = CurrentOpacity();
        }
        return item;
    }

    private static VectorDesignPath StarPath(Point center, Point radiusPoint, int points, double innerRatio, bool polygon)
    {
        points = Math.Clamp(points, 3, 16);
        innerRatio = Math.Clamp(innerRatio, .2, .8);
        double outer = Distance(center, radiusPoint), inner = outer * innerRatio, rotation = -Math.PI / 2;
        int count = polygon ? points : points * 2;
        var path = new VectorDesignPath { Closed = true };
        for (int i = 0; i < count; i++)
        {
            double radius = polygon || (i & 1) == 0 ? outer : inner;
            double angle = rotation + i * Math.PI * 2 / count;
            path.Nodes.Add(VectorDesignDocument.Node(center.X + Math.Cos(angle) * radius, center.Y + Math.Sin(angle) * radius));
        }
        return path;
    }

    private static VectorDesignPath FreehandPath(IReadOnlyList<Point> points)
    {
        if (points.Count < 2) throw new ArgumentException("برای مداد آزاد دست‌کم دو نقطه لازم است.");
        var path = new VectorDesignPath();
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i]; var node = VectorDesignDocument.Node(point.X, point.Y);
            if (points.Count > 2)
            {
                Point previous = points[Math.Max(0, i - 1)], next = points[Math.Min(points.Count - 1, i + 1)];
                double dx = (next.X - previous.X) / 6, dy = (next.Y - previous.Y) / 6;
                node.HasIn = node.HasOut = true; node.InX = point.X - dx; node.InY = point.Y - dy; node.OutX = point.X + dx; node.OutY = point.Y + dy;
                node.CurveToNext = i < points.Count - 1;
            }
            path.Nodes.Add(node);
        }
        return path;
    }

    private void AddStamp(Point point)
    {
        string id = stampId;
        string name = (stampSelector.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "بته‌جقه";
        double scale = stampScaleSlider.Value;
        var path = VectorStudioAlgorithms.CreateStampPath(id, point, scale);
        var item = new VectorDesignObject
        {
            Name = name, Paths = new List<VectorDesignPath> { path },
            Fill = path.Closed && fillEnabled ? fillValue : "none",
            Stroke = path.Closed ? (strokeEnabled ? strokeValue : "none") : (strokeEnabled ? strokeValue : "none"),
            StrokeWidth = path.Closed ? CurrentStrokeWidth() : Math.Max(2, CurrentStrokeWidth()), Opacity = CurrentOpacity()
        };
        var before = document.Clone();
        try { AddWithSymmetry(item); document.Validate(); Record(before); RefreshAll(); SelectTool(Tool.Select); }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
        { document = before; RefreshAll(); StudioDialogs.Show(this, ex.Message, "مهر موتیف"); }
    }

    private void AddText(Point point)
    {
        if (document.CurrentLayer.Locked) return;
        var item = new VectorDesignObject { Name = "متن", Text = "تار و پود", TextX = point.X, TextY = point.Y, FontSize = textSizeSlider.Value, Fill = fillEnabled ? fillValue : "#242424", Stroke = "none", StrokeWidth = 0, Opacity = CurrentOpacity() };
        var before = document.Clone();
        try { AddWithSymmetry(item); document.Validate(); Record(before); RefreshAll(); SelectTool(Tool.Select); objectText.Focus(); objectText.SelectAll(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
        { document = before; RefreshAll(); StudioDialogs.Show(this, ex.Message, "متن برداری"); }
    }

    private double CurrentStrokeWidth() => NumberInput.TryInt(strokeWidthText.Text, out int value) ? Math.Clamp(value, 1, 256) : 2;
    private double CurrentOpacity() => NumberInput.TryInt(fillOpacityText.Text, out int value) ? Math.Clamp(value, 0, 100) / 100.0 : 1;

    private VectorDesignObject? FindObject(Guid? id, out int layerIndex, out int objectIndex)
    {
        layerIndex = objectIndex = -1;
        if (id is null) return null;
        for (int l = 0; l < document.Layers.Count; l++)
            for (int o = 0; o < document.Layers[l].Objects.Count; o++)
                if (document.Layers[l].Objects[o].Id == id.Value) { layerIndex = l; objectIndex = o; return document.Layers[l].Objects[o]; }
        return null;
    }

    private VectorDesignObject? HitObject(Point point, out int layerIndex, out int objectIndex)
    {
        for (int l = document.Layers.Count - 1; l >= 0; l--)
        {
            var layer = document.Layers[l]; if (!layer.Visible || layer.Locked) continue;
            for (int o = layer.Objects.Count - 1; o >= 0; o--)
            {
                var item = layer.Objects[o]; if (!item.Visible) continue;
                if (Hit(item, point)) { layerIndex = l; objectIndex = o; return item; }
            }
        }
        layerIndex = objectIndex = -1; return null;
    }

    private bool Hit(VectorDesignObject item, Point point)
    {
        if (item.Text is { } text)
        {
            Rect bounds = ObjectBounds(item); return bounds.Contains(point) && !string.IsNullOrEmpty(text);
        }
        var geometry = VectorDesignDocument.GeometryFor(item.Paths); if (geometry is null) return false;
        if (item.Fill != "none" && geometry.FillContains(point)) return true;
        if (item.Stroke != "none" && item.StrokeWidth > 0)
        {
            var pen = new Pen(Brushes.Black, Math.Max(item.StrokeWidth, 8 / zoom));
            return geometry.GetWidenedPathGeometry(pen).FillContains(point);
        }
        return false;
    }

    private Rect ObjectBounds(VectorDesignObject item)
    {
        if (item.Text is { } text)
        {
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft, new Typeface(item.FontFamily), item.FontSize, Brushes.Black, 1.0);
            return new Rect(item.TextX, item.TextY - item.FontSize * .8, Math.Max(item.FontSize * .4, formatted.WidthIncludingTrailingWhitespace), Math.Max(item.FontSize, formatted.Height));
        }
        var geometry = VectorDesignDocument.GeometryFor(item.Paths);
        if (geometry is null) return Rect.Empty;
        Rect bounds = geometry.Bounds;
        if (item.Stroke != "none" && item.StrokeWidth > 0) bounds.Inflate(item.StrokeWidth / 2, item.StrokeWidth / 2);
        return bounds;
    }

    private int HitResizeHandle(VectorDesignObject item, Point point)
    {
        if (tool != Tool.Select) return -1;
        Rect bounds = ObjectBounds(item); if (bounds.IsEmpty) return -1;
        Point[] handles = Handles(bounds);
        for (int i = 0; i < handles.Length; i++) if (Distance(handles[i], point) <= 8 / zoom) return i;
        return -1;
    }

    private static Point[] Handles(Rect r) => new[]
    {
        new Point(r.Left,r.Top), new Point(r.Left+r.Width/2,r.Top), new Point(r.Right,r.Top), new Point(r.Right,r.Top+r.Height/2),
        new Point(r.Right,r.Bottom), new Point(r.Left+r.Width/2,r.Bottom), new Point(r.Left,r.Bottom), new Point(r.Left,r.Top+r.Height/2)
    };

    private static Point OppositeHandle(Rect r, int handle) => Handles(r)[(handle + 4) % 8];
    private static double ScaleRatio(double delta, double originalSpan) => Math.Abs(originalSpan) < 1e-6 ? 1 : delta / originalSpan;

    private static VectorDesignObject ResizeFromOriginal(VectorDesignObject source, Rect bounds, Point opposite, int handle, Point pointer, bool preserveAspect)
    {
        var copy = source.Clone();
        Point moving = Handles(bounds)[handle];
        double sx = 1, sy = 1;
        if (handle is 0 or 2 or 4 or 6) { sx = ScaleRatio(pointer.X - opposite.X, moving.X - opposite.X); sy = ScaleRatio(pointer.Y - opposite.Y, moving.Y - opposite.Y); }
        else if (handle is 1 or 5) sy = ScaleRatio(pointer.Y - opposite.Y, moving.Y - opposite.Y);
        else sx = ScaleRatio(pointer.X - opposite.X, moving.X - opposite.X);
        if (preserveAspect && handle is 0 or 2 or 4 or 6) { double factor = Math.Abs(sx) > Math.Abs(sy) ? sx : sy; sx = sy = factor; }
        sx = Math.Clamp(sx, .01, 1000); sy = Math.Clamp(sy, .01, 1000);
        var matrix = new Matrix(sx, 0, 0, sy, opposite.X * (1 - sx), opposite.Y * (1 - sy));
        TransformObject(copy, matrix);
        return copy;
    }

    private static VectorDesignObject MoveNodeFromOriginal(VectorDesignObject source, int pathIndex, int nodeIndex, int handle, Point point)
    {
        var copy = source.Clone();
        if ((uint)pathIndex >= copy.Paths.Count || (uint)nodeIndex >= copy.Paths[pathIndex].Nodes.Count) return copy;
        var selected = copy.Paths[pathIndex].Nodes[nodeIndex];
        if (handle == 0)
        {
            var original = source.Paths[pathIndex].Nodes[nodeIndex]; double dx = point.X - original.X, dy = point.Y - original.Y;
            selected.X += dx; selected.Y += dy;
            if (selected.HasIn) { selected.InX += dx; selected.InY += dy; }
            if (selected.HasOut) { selected.OutX += dx; selected.OutY += dy; }
        }
        else
        {
            if (handle == 1) { selected.HasIn = true; selected.InX = point.X; selected.InY = point.Y; }
            else { selected.HasOut = true; selected.OutX = point.X; selected.OutY = point.Y; selected.CurveToNext = true; }
            if (handle == 1 && selected.HasOut) { selected.OutX = 2 * selected.X - point.X; selected.OutY = 2 * selected.Y - point.Y; }
            if (handle == 2 && selected.HasIn) { selected.InX = 2 * selected.X - point.X; selected.InY = 2 * selected.Y - point.Y; }
            if (handle == 1 && (nodeIndex > 0 || copy.Paths[pathIndex].Closed && copy.Paths[pathIndex].Nodes.Count > 1))
                copy.Paths[pathIndex].Nodes[(nodeIndex - 1 + copy.Paths[pathIndex].Nodes.Count) % copy.Paths[pathIndex].Nodes.Count].CurveToNext = true;
        }
        return copy;
    }

    private static void Translate(VectorDesignObject item, double dx, double dy)
    {
        if (item.Text is not null) { item.TextX += dx; item.TextY += dy; return; }
        foreach (var path in item.Paths)
            foreach (var node in path.Nodes)
            {
                node.X += dx; node.Y += dy;
                if (node.HasIn) { node.InX += dx; node.InY += dy; }
                if (node.HasOut) { node.OutX += dx; node.OutY += dy; }
            }
    }

    private static void TransformObject(VectorDesignObject item, Matrix transform)
    {
        if (item.Text is not null)
        {
            var p = transform.Transform(new Point(item.TextX, item.TextY)); item.TextX = p.X; item.TextY = p.Y;
            item.FontSize *= Math.Sqrt(Math.Abs(transform.M11 * transform.M22)); item.StrokeWidth *= Math.Sqrt(Math.Abs(transform.M11 * transform.M22)); return;
        }
        foreach (var path in item.Paths)
            foreach (var node in path.Nodes)
            {
                var p = transform.Transform(new Point(node.X, node.Y)); node.X = p.X; node.Y = p.Y;
                if (node.HasIn) { p = transform.Transform(new Point(node.InX, node.InY)); node.InX = p.X; node.InY = p.Y; }
                if (node.HasOut) { p = transform.Transform(new Point(node.OutX, node.OutY)); node.OutX = p.X; node.OutY = p.Y; }
            }
        item.StrokeWidth *= Math.Sqrt(Math.Abs(transform.M11 * transform.M22));
    }

    private void ReplaceSelected(VectorDesignObject item)
    {
        if (selectedObjectId is Guid id) ReplaceObject(id, item);
    }

    private void ReplaceObject(Guid id, VectorDesignObject item)
    {
        if (FindObject(id, out int layer, out int index) is not null) document.Layers[layer].Objects[index] = item;
    }

    private bool TryGetUnlockedSelection(string action, out List<(int LayerIndex, int ObjectIndex, VectorDesignObject Item)> items)
    {
        items = new List<(int LayerIndex, int ObjectIndex, VectorDesignObject Item)>();
        Guid[] ids = selectedObjectIds.Count > 0 ? selectedObjectIds.ToArray() : selectedObjectId is Guid id ? new[] { id } : Array.Empty<Guid>();
        if (ids.Length == 0) return false;
        foreach (Guid selectedId in ids)
        {
            if (FindObject(selectedId, out int layerIndex, out int objectIndex) is not { } item) continue;
            if (document.Layers[layerIndex].Locked)
            {
                StudioDialogs.Show(this, $"برای {action} ابتدا لایهٔ قفل‌شدهٔ یکی از اشیای انتخاب‌شده را باز کنید.", "اشیای انتخاب‌شده");
                items.Clear(); return false;
            }
            items.Add((layerIndex, objectIndex, item));
        }
        return items.Count > 0;
    }

    private static string CopyName(string name)
    {
        const string suffix = " (نسخه)";
        int available = 160 - suffix.Length;
        return (name.Length > available ? name[..available] : name) + suffix;
    }

    private void DuplicateSelection()
    {
        if (!TryGetUnlockedSelection("تکثیر", out var items)) return;
        Guid[] previousIds = selectedObjectIds.ToArray(); Guid? previousId = selectedObjectId;
        var copies = new List<Guid>();
        bool success = Mutate(() =>
        {
            foreach (var entry in items)
            {
                var copy = entry.Item.Clone(); copy.Id = Guid.NewGuid(); copy.Name = CopyName(entry.Item.Name);
                Translate(copy, 12, 12);
                document.Layers[entry.LayerIndex].Objects.Add(copy); copies.Add(copy.Id);
            }
            selectedObjectIds.Clear(); selectedObjectIds.AddRange(copies);
            selectedObjectId = copies.LastOrDefault(); if (selectedObjectId == Guid.Empty) selectedObjectId = null;
            document.ActiveLayer = items[^1].LayerIndex;
        });
        if (!success) { selectedObjectIds.Clear(); selectedObjectIds.AddRange(previousIds); selectedObjectId = previousId; RefreshAll(); }
    }

    private void ApplySymmetryToSelected()
    {
        if (!TryGetUnlockedSelection("تکرار قرینه", out var items)) return;
        Guid[] previousIds = selectedObjectIds.ToArray(); Guid? previousId = selectedObjectId;
        var resultingIds = new List<Guid>();
        bool success = Mutate(() =>
        {
            foreach (var entry in items)
            {
                VectorDesignObject source = entry.Item.Clone();
                if (source.Text is not null) VectorStudioAlgorithms.ConvertTextToPath(source);
                IReadOnlyList<VectorDesignObject> copies = VectorStudioAlgorithms.CreateSymmetryCopies(
                    source, document.Width, document.Height, document.Studio.SymmetrySegments, document.Studio.SymmetryMode);
                resultingIds.Add(entry.Item.Id);
                for (int index = 1; index < copies.Count; index++)
                {
                    document.Layers[entry.LayerIndex].Objects.Add(copies[index]);
                    resultingIds.Add(copies[index].Id);
                }
            }
            selectedObjectIds.Clear(); selectedObjectIds.AddRange(resultingIds);
            selectedObjectId = resultingIds.LastOrDefault(); if (selectedObjectId == Guid.Empty) selectedObjectId = null;
            document.ActiveLayer = items[^1].LayerIndex;
        });
        if (!success) { selectedObjectIds.Clear(); selectedObjectIds.AddRange(previousIds); selectedObjectId = previousId; RefreshAll(); }
    }

    private void ConvertSelectionToPath()
    {
        if (!TryGetUnlockedSelection("تبدیل متن به مسیر", out var items)) return;
        var convertible = items.Where(entry => entry.Item.Text is not null).ToArray();
        if (convertible.Length == 0)
        {
            StudioDialogs.Show(this, "متن قابل تبدیل در انتخاب فعلی وجود ندارد؛ شکل‌ها و قلم‌ها از ابتدا مسیر قابل ویرایش هستند.", "تبدیل به مسیر");
            return;
        }
        bool success = Mutate(() =>
        {
            foreach (var entry in convertible)
            {
                VectorDesignObject item = document.Layers[entry.LayerIndex].Objects[entry.ObjectIndex];
                if (item.Text is not null && !VectorStudioAlgorithms.ConvertTextToPath(item))
                    throw new InvalidDataException("متن انتخاب‌شده مسیر قابل تبدیل نساخت.");
            }
        });
        if (success) statusText.Text = $"{convertible.Length} متن به مسیرهای قابل ویرایش تبدیل شد.";
    }

    private void SmoothSelectedPaths()
    {
        if (!TryGetUnlockedSelection("هموارسازی مسیر", out var items)) return;
        bool eligible = items.Any(entry => entry.Item.Text is null && entry.Item.Paths.Any(path => !path.Closed && path.Nodes.Count >= 3));
        if (!eligible)
        {
            StudioDialogs.Show(this, "برای هموارسازی، یک مسیر باز با دست‌کم سه گره انتخاب کنید.", "هموارسازی منحنی");
            return;
        }
        int smoothed = 0;
        bool success = Mutate(() =>
        {
            foreach (var entry in items)
            {
                VectorDesignObject item = entry.Item.Clone();
                for (int pathIndex = 0; pathIndex < item.Paths.Count; pathIndex++)
                {
                    VectorDesignPath source = item.Paths[pathIndex];
                    if (source.Closed || source.Nodes.Count < 3) continue;
                    item.Paths[pathIndex] = BezierCurveFitter.Fit(
                        source.Nodes.Select(node => new Point(node.X, node.Y)).ToArray(), curveFitToleranceSlider.Value);
                    smoothed++;
                }
                if (smoothed > 0) document.Layers[entry.LayerIndex].Objects[entry.ObjectIndex] = item;
            }
            selectedNodePath = selectedNodeIndex = -1; selectedHandle = -1;
        });
        if (success) statusText.Text = $"{smoothed} مسیر با برازش بزیه هموار شد؛ گره‌ها و دسته‌ها قابل ویرایش‌اند.";
    }

    private void MoveObjectOrder(int delta)
    {
        if (delta is not (-1 or 1) || !TryGetUnlockedSelection("تغییر ترتیب نقاشی", out var items)) return;
        var selectedIds = items.Select(entry => entry.Item.Id).ToHashSet();
        bool canMove = items.Any(entry =>
        {
            List<VectorDesignObject> objects = document.Layers[entry.LayerIndex].Objects;
            int adjacent = entry.ObjectIndex + delta;
            return (uint)adjacent < objects.Count && !selectedIds.Contains(objects[adjacent].Id);
        });
        if (!canMove) return;
        Mutate(() =>
        {
            foreach (IGrouping<int, (int LayerIndex, int ObjectIndex, VectorDesignObject Item)> group in items.GroupBy(entry => entry.LayerIndex))
            {
                List<VectorDesignObject> objects = document.Layers[group.Key].Objects;
                if (delta > 0)
                {
                    for (int index = objects.Count - 2; index >= 0; index--)
                        if (selectedIds.Contains(objects[index].Id) && !selectedIds.Contains(objects[index + 1].Id))
                            (objects[index], objects[index + 1]) = (objects[index + 1], objects[index]);
                }
                else
                {
                    for (int index = 1; index < objects.Count; index++)
                        if (selectedIds.Contains(objects[index].Id) && !selectedIds.Contains(objects[index - 1].Id))
                            (objects[index - 1], objects[index]) = (objects[index], objects[index - 1]);
                }
            }
        });
    }

    private void FinishGesture()
    {
        if (gestureOrigin is not null && gestureChanged) Record(gestureOrigin);
        gestureOrigin = null; gestureObjectOrigin = null; gestureChanged = false; resizeHandle = -1; selectedNodePath = selectedNodeIndex = -1; selectedHandle = -1;
    }

    private void Record(VectorDesignDocument before)
    {
        undo.Add(before);
        while (undo.Count > 40) undo.RemoveAt(0);
        redo.Clear(); dirty = true;
    }

    private bool Mutate(Action action)
    {
        var before = document.Clone();
        try { action(); document.Validate(); Record(before); RefreshAll(); return true; }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException or FormatException or NotSupportedException)
        {
            document = before; RefreshAll(); StudioDialogs.Show(this, ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning); return false;
        }
    }

    private void Undo()
    {
        if (undo.Count == 0) return;
        redo.Add(document.Clone()); document = undo[^1]; undo.RemoveAt(undo.Count - 1); dirty = true; selectedObjectId = null; selectedObjectIds.Clear(); isolatedColor = null; RefreshAll();
    }

    private void Redo()
    {
        if (redo.Count == 0) return;
        undo.Add(document.Clone()); document = redo[^1]; redo.RemoveAt(redo.Count - 1); dirty = true; selectedObjectId = null; selectedObjectIds.Clear(); isolatedColor = null; RefreshAll();
    }

    private void DeleteSelection()
    {
        Guid[] ids = selectedObjectIds.Count > 0 ? selectedObjectIds.ToArray() : selectedObjectId is Guid singleId ? new[] { singleId } : Array.Empty<Guid>();
        if (ids.Length == 0) return;
        foreach (Guid selectedId in ids)
            if (FindObject(selectedId, out int layer, out _) is not null && document.Layers[layer].Locked)
            { StudioDialogs.Show(this, "یکی از لایه‌های انتخاب‌شده قفل است؛ ابتدا آن را باز کنید."); return; }
        Mutate(() =>
        {
            foreach (VectorDesignLayer layer in document.Layers) layer.Objects.RemoveAll(item => ids.Contains(item.Id));
            selectedObjectId = null; selectedObjectIds.Clear();
        });
    }

    private void DeleteObject(Guid id)
    {
        if (FindObject(id, out int layerIndex, out _) is null) return;
        if (document.Layers[layerIndex].Locked) { StudioDialogs.Show(this, "لایهٔ این شیء قفل است."); return; }
        Mutate(() =>
        {
            document.Layers[layerIndex].Objects.RemoveAll(item => item.Id == id);
            selectedObjectIds.Remove(id);
            if (selectedObjectId == id) selectedObjectId = selectedObjectIds.LastOrDefault();
            if (selectedObjectId == Guid.Empty) selectedObjectId = null;
        });
    }

    private void ApplyStyle()
    {
        if (!NumberInput.TryInt(strokeWidthText.Text, out int width) || width is < 0 or > 256 || !NumberInput.TryInt(fillOpacityText.Text, out int opacity) || opacity is < 0 or > 100)
        {
            StudioDialogs.Show(this, "ضخامت دورخط باید بین صفر تا ۲۵۶ و شفافیت بین صفر تا ۱۰۰ باشد.", "رنگ و دورخط"); return;
        }
        fillValue = fillSwatch.Value; strokeValue = strokeSwatch.Value;
        Guid[] ids = selectedObjectIds.Count > 0 ? selectedObjectIds.ToArray() : selectedObjectId is Guid singleId ? new[] { singleId } : Array.Empty<Guid>();
        if (ids.Length == 0) { UpdateStatus(); return; }
        foreach (Guid selectedId in ids)
            if (FindObject(selectedId, out int layerIndex, out _) is not null && document.Layers[layerIndex].Locked)
            { StudioDialogs.Show(this, "یکی از لایه‌های انتخاب‌شده قفل است.", "رنگ و دورخط"); return; }
        Mutate(() =>
        {
            foreach (Guid itemId in ids)
                if (FindObject(itemId, out _, out _) is { } item)
                {
                    item.Fill = fillEnabled ? fillValue : "none"; item.Stroke = strokeEnabled ? strokeValue : "none";
                    item.StrokeWidth = width; item.Opacity = opacity / 100.0;
                }
        });
    }

    private void ApplyObjectText()
    {
        if (selectedObjectId is not Guid id || FindObject(id, out int layerIndex, out _) is not { } item) return;
        if (document.Layers[layerIndex].Locked) { StudioDialogs.Show(this, "لایه شیء انتخاب‌شده قفل است."); return; }
        string name = string.IsNullOrWhiteSpace(objectNameText.Text) ? item.Name : objectNameText.Text.Trim();
        if (name.Length > 160 || objectText.Text.Length > 4096) { StudioDialogs.Show(this, "نام شیء حداکثر ۱۶۰ و متن حداکثر ۴۰۹۶ نویسه است."); return; }
        Mutate(() => { item.Name = name; if (item.Text is not null) item.Text = objectText.Text; });
    }

    private void ApplyPageSize()
    {
        if (!NumberInput.TryInt(pageWidth.Text, out int width) || !NumberInput.TryInt(pageHeight.Text, out int height)) { StudioDialogs.Show(this, "عرض و ارتفاع باید عدد صحیح باشند."); return; }
        Mutate(() => { document.Width = width; document.Height = height; });
        FitPage();
    }

    private void AddLayer()
    {
        if (document.Layers.Count >= 64) { StudioDialogs.Show(this, "حداکثر ۶۴ لایه مجاز است."); return; }
        Mutate(() => { document.Layers.Add(new VectorDesignLayer { Name = $"لایه {document.Layers.Count + 1}" }); document.ActiveLayer = document.Layers.Count - 1; selectedObjectId = null; selectedObjectIds.Clear(); });
    }

    private void DeleteLayer()
    {
        if (document.Layers.Count <= 1) { StudioDialogs.Show(this, "آخرین لایه قابل حذف نیست."); return; }
        Mutate(() => { document.Layers.RemoveAt(document.ActiveLayer); document.ActiveLayer = Math.Min(document.ActiveLayer, document.Layers.Count - 1); selectedObjectId = null; selectedObjectIds.Clear(); });
    }

    private void RenameLayer()
    {
        if (string.IsNullOrWhiteSpace(layerNameText.Text) || layerNameText.Text.Trim().Length > 80) { StudioDialogs.Show(this, "نام لایه باید بین ۱ تا ۸۰ نویسه باشد."); return; }
        Mutate(() => document.CurrentLayer.Name = layerNameText.Text.Trim());
    }

    private void MoveLayer(int delta)
    {
        int target = document.ActiveLayer + delta;
        if ((uint)target >= document.Layers.Count) return;
        Mutate(() => { var layer = document.Layers[document.ActiveLayer]; document.Layers.RemoveAt(document.ActiveLayer); document.Layers.Insert(target, layer); document.ActiveLayer = target; });
    }

    private void ToggleLayerVisibility()
    {
        Mutate(() =>
        {
            document.CurrentLayer.Visible = !document.CurrentLayer.Visible;
            if (!document.CurrentLayer.Visible)
                foreach (Guid id in selectedObjectIds.Where(id => document.CurrentLayer.Objects.Any(item => item.Id == id)).ToArray()) selectedObjectIds.Remove(id);
            if (selectedObjectId is Guid selected && !selectedObjectIds.Contains(selected)) selectedObjectId = selectedObjectIds.LastOrDefault();
            if (selectedObjectId == Guid.Empty) selectedObjectId = null;
        });
    }

    private void ToggleLayerLock() => Mutate(() => document.CurrentLayer.Locked = !document.CurrentLayer.Locked);

    private void LayerSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (updatingUi || layerList.SelectedIndex < 0) return;
        document.ActiveLayer = Math.Clamp(document.Layers.Count - 1 - layerList.SelectedIndex, 0, document.Layers.Count - 1);
        selectedObjectId = null; selectedObjectIds.Clear(); RefreshProperties(); RefreshObjectList(); RefreshSurface(); UpdateStatus();
    }

    private bool ConfirmReplaceDocument()
    {
        if (!dirty) return true;
        var result = StudioDialogs.Show(this, "تغییرات SVG ذخیره نشده‌اند. پیش از ادامه ذخیره شوند؟", "استودیو طراحی برداری", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Cancel) return false;
        if (result == MessageBoxResult.No) return true;
        SaveSvg();
        return !dirty;
    }

    private void NewDocument()
    {
        if (!ConfirmReplaceDocument()) return;
        document = new VectorDesignDocument(); currentFile = null; dirty = false; undo.Clear(); redo.Clear(); selectedObjectId = null; selectedObjectIds.Clear(); isolatedColor = null; bezierDraft = null; bezierOrigin = null; curveDraft = null; curveStage = 0;
        referenceImage = null; surface.ReferenceImage = null; SetZoom(1); RefreshAll(); FitPage();
    }

    private void LoadDefaultPattern()
    {
        if (!ConfirmReplaceDocument()) return;
        ReplaceDocument(VectorStudioAlgorithms.CreateDefaultPattern(), null, null);
        dirty = true; RefreshAll();
        statusText.Text = "الگوی نمونهٔ پارچه بارگذاری شد؛ پیش از بستن یا جایگزینی آن را ذخیره کنید.";
    }

    private void ClearCanvas()
    {
        if (document.Layers.Any(layer => layer.Locked && layer.Objects.Count > 0))
        {
            StudioDialogs.Show(this, "برای پاک‌سازی همهٔ لایه‌ها، ابتدا لایه‌های قفل‌شده را باز کنید.", "پاک‌سازی بوم", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var answer = StudioDialogs.Show(this, "همهٔ اشیای برداری در تمام لایه‌ها حذف شوند؟", "پاک‌سازی بوم", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        Mutate(() =>
        {
            foreach (VectorDesignLayer layer in document.Layers) layer.Objects.Clear();
            selectedObjectId = null; selectedObjectIds.Clear(); isolatedColor = null;
            bezierDraft = null; bezierOrigin = null; curveDraft = null; curveStage = 0; previewObject = null;
        });
        SelectTool(Tool.Select);
    }

    private void OpenDocument()
    {
        var picker = new OpenFileDialog { Title = "بازکردن SVG یا تصویر مرجع", Filter = "SVG و تصویرهای برداری/مرجع|*.svg;*.pdf;*.ai;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|SVG|*.svg|PDF / AI سازگار|*.pdf;*.ai|تصویر|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff", CheckFileExists = true };
        if (picker.ShowDialog(this) != true || !ConfirmReplaceDocument()) return;
        try
        {
            string extension = Path.GetExtension(picker.FileName).ToLowerInvariant();
            if (extension == ".svg")
            {
                var info = new FileInfo(picker.FileName);
                if (info.Length > ImageLoader.MaxFileBytes) throw new InvalidDataException("پرونده SVG بیش از سقف ۱۲۸ مگابایت است.");
                string svg = File.ReadAllText(picker.FileName, new UTF8Encoding(false, true));
                var opened = VectorDesignDocument.FromSvg(svg);
                ReplaceDocument(opened, null, picker.FileName);
                statusText.Text = "SVG باز شد؛ مسیرها، شکل‌ها و لایه‌های پشتیبانی‌شده قابل ویرایش‌اند.";
            }
            else
            {
                var loaded = ImageLoader.Load(picker.FileName, 0, true, false);
                BitmapSource image = loaded.Image;
                if ((long)image.PixelWidth * image.PixelHeight > DesignProcessor.MaxPixels)
                {
                    double scale = Math.Sqrt((double)DesignProcessor.MaxPixels / ((long)image.PixelWidth * image.PixelHeight));
                    int w = Math.Max(1, (int)Math.Floor(image.PixelWidth * scale)), h = Math.Max(1, DesignProcessor.MaxPixels / w);
                    image = DesignProcessor.Resize(image, w, h);
                }
                ReplaceDocument(new VectorDesignDocument(image.PixelWidth, image.PixelHeight), image, null);
                statusText.Text = "تصویر فقط راهنمای ردیابی است و در SVG خروجی قرار نمی‌گیرد.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or System.Xml.XmlException)
        { StudioDialogs.Show(this, "بازکردن منبع ممکن نشد:\n" + ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void ReplaceDocument(VectorDesignDocument next, BitmapSource? reference, string? filename)
    {
        document = next; currentFile = filename; selectedObjectId = null; selectedObjectIds.Clear(); isolatedColor = null; undo.Clear(); redo.Clear(); dirty = false; bezierDraft = null; bezierOrigin = null; curveDraft = null; curveStage = 0;
        surface.ReferenceImage = reference; SetZoom(1); RefreshAll(); FitPage();
    }

    private void SaveSvg()
    {
        string? destination = currentFile;
        if (destination is null)
        {
            var picker = new SaveFileDialog { Title = "ذخیره طرح برداری", Filter = "Scalable Vector Graphics (*.svg)|*.svg", DefaultExt = ".svg", AddExtension = true, OverwritePrompt = true, FileName = "vector-design.svg" };
            if (picker.ShowDialog(this) != true) return;
            destination = picker.FileName;
        }
        try
        {
            string markup = document.ToSvg();
            WriteAtomic(destination, new UTF8Encoding(false).GetBytes(markup));
            currentFile = destination; dirty = false; statusText.Text = "SVG ذخیره شد: " + Path.GetFileName(destination);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
        { StudioDialogs.Show(this, "ذخیره SVG ممکن نشد:\n" + ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        string destination = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".jacquard-" + Guid.NewGuid().ToString("N") + ".tmp");
        try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, destination, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private void OpenMockup()
    {
        if (mockupWindow is { IsVisible: true }) { mockupWindow.Activate(); return; }
        mockupSurface = new VectorMockupSurface { Document = document, ScalePercent = 40 };
        var window = new Window
        {
            Owner = this, Title = "Jacquard Studio · موکاپ پارچه", Width = 980, Height = 700,
            MinWidth = 620, MinHeight = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("AppBackground"), Foreground = Brush("PrimaryText"), FlowDirection = FlowDirection.LeftToRight
        };
        window.SetResourceReference(BackgroundProperty, "AppBackground");
        window.SetResourceReference(ForegroundProperty, "PrimaryText");
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8) };
        toolbar.Children.Add(new TextBlock { Text = "مقیاس تکرار", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 6, 0) });
        var scale = new Slider { Minimum = 12, Maximum = 120, Value = 40, TickFrequency = 4, Width = 210, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
        var scaleLabel = new TextBlock { Text = "40٪", MinWidth = 46, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        scale.ValueChanged += (_, _) => { mockupSurface.ScalePercent = (int)Math.Round(scale.Value); scaleLabel.Text = $"{mockupSurface.ScalePercent}٪"; mockupSurface.InvalidateVisual(); };
        toolbar.Children.Add(scale); toolbar.Children.Add(scaleLabel);
        var host = new DockPanel(); DockPanel.SetDock(toolbar, Dock.Top); host.Children.Add(toolbar); host.Children.Add(mockupSurface);
        window.Content = host;
        mockupWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(mockupWindow, window)) mockupWindow = null; };
        window.Show();
    }

    private void OpenExportDialog()
    {
        var dialog = new Window
        {
            Owner = this, Title = "خروجی SVG و PNG", Width = 470, SizeToContent = SizeToContent.Height,
            MinWidth = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, FlowDirection = FlowDirection.RightToLeft,
            Background = Brush("AppBackground"), Foreground = Brush("PrimaryText"), ShowInTaskbar = false
        };
        dialog.SetResourceReference(BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(ForegroundProperty, "PrimaryText");
        var body = new StackPanel { Margin = new Thickness(18) };
        body.Children.Add(new TextBlock { Text = "محدوده و قالب خروجی", FontWeight = FontWeights.Bold, FontSize = 16, Margin = new Thickness(2, 0, 2, 8) });
        var format = new ComboBox { Margin = new Thickness(2, 4, 2, 8), SelectedValuePath = nameof(ComboBoxItem.Tag), MinHeight = 30 };
        format.Items.Add(new ComboBoxItem { Content = "SVG برداری قابل ویرایش", Tag = "svg" });
        format.Items.Add(new ComboBoxItem { Content = "PNG رستری", Tag = "png" }); format.SelectedIndex = 0;
        var area = new ComboBox { Margin = new Thickness(2, 4, 2, 8), SelectedValuePath = nameof(ComboBoxItem.Tag), MinHeight = 30 };
        area.Items.Add(new ComboBoxItem { Content = "یک تایل", Tag = false });
        area.Items.Add(new ComboBoxItem { Content = "راپورت تکراری ۳ × ۳", Tag = true }); area.SelectedValue = HasRepeatedPreview;
        var quality = new ComboBox { Margin = new Thickness(2, 4, 2, 8), SelectedValuePath = nameof(ComboBoxItem.Tag), MinHeight = 30 };
        foreach (int multiplier in new[] { 1, 2, 4 }) quality.Items.Add(new ComboBoxItem { Content = $"کیفیت {multiplier}×", Tag = multiplier });
        quality.SelectedIndex = 0;
        quality.IsEnabled = false;
        format.SelectionChanged += (_, _) => quality.IsEnabled = Equals(format.SelectedValue, "png");
        var fabric = new CheckBox { Content = "اعمال بافت پارچه در خروجی", IsChecked = true, Margin = new Thickness(2, 5, 2, 5) };
        var formatRow = new StackPanel();
        formatRow.Children.Add(new TextBlock { Text = "قالب", Foreground = Brush("Muted"), FontSize = 10 }); formatRow.Children.Add(format);
        formatRow.Children.Add(new TextBlock { Text = "محدوده", Foreground = Brush("Muted"), FontSize = 10 }); formatRow.Children.Add(area);
        formatRow.Children.Add(new TextBlock { Text = "کیفیت PNG", Foreground = Brush("Muted"), FontSize = 10 }); formatRow.Children.Add(quality);
        formatRow.Children.Add(fabric);
        formatRow.Children.Add(new TextBlock { Text = "خروجی SVG/PNG برای طراحی و چاپ است؛ فایل کنترلر ماشین باید جداگانه بازبینی شود.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("Muted"), FontSize = 10, Margin = new Thickness(2, 5, 2, 10) });
        body.Children.Add(formatRow);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left };
        var save = SmallButton("ذخیره خروجی…", "ساخت و ذخیره خروجی انتخاب‌شده", SaveExport, accent: true);
        var cancel = SmallButton("بستن", "بستن پنجره خروجی", () => dialog.Close());
        actions.Children.Add(save); actions.Children.Add(cancel); body.Children.Add(actions);
        dialog.Content = body;
        dialog.ShowDialog();

        void SaveExport()
        {
            bool repeated = area.SelectedValue is bool value && value;
            bool includeFabric = fabric.IsChecked == true;
            bool exportSvg = Equals(format.SelectedValue, "svg");
            var picker = new SaveFileDialog
            {
                Title = exportSvg ? "ذخیره SVG چاپ" : "ذخیره PNG چاپ",
                Filter = exportSvg ? "Scalable Vector Graphics (*.svg)|*.svg" : "PNG image (*.png)|*.png",
                DefaultExt = exportSvg ? ".svg" : ".png", AddExtension = true, OverwritePrompt = true,
                FileName = exportSvg ? "vector-print.svg" : "vector-print.png"
            };
            if (picker.ShowDialog(dialog) != true) return;
            try
            {
                if (exportSvg)
                {
                    string markup = VectorStudioSvgExport.Build(document, repeated, includeFabric);
                    WriteAtomic(picker.FileName, new UTF8Encoding(false).GetBytes(markup));
                }
                else
                {
                    int multiplier = quality.SelectedValue is int selectedMultiplier ? selectedMultiplier : 1;
                    BitmapSource bitmap = VectorStudioRenderer.Render(document, repeated, multiplier, includeFabric);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var buffer = new MemoryStream(); encoder.Save(buffer); WriteAtomic(picker.FileName, buffer.ToArray());
                }
                statusText.Text = $"خروجی {(exportSvg ? "SVG" : "PNG")} ذخیره شد: {Path.GetFileName(picker.FileName)}";
                dialog.Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException or System.Xml.XmlException)
            {
                StudioDialogs.Show(dialog, "ساخت خروجی ممکن نشد:\n" + ex.Message, "خروجی برداری", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void ExportPng()
    {
        var picker = new SaveFileDialog { Title = "خروجی تصویر", Filter = "PNG image (*.png)|*.png", DefaultExt = ".png", AddExtension = true, OverwritePrompt = true, FileName = "vector-design.png" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var bitmap = document.Render(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = new FileStream(picker.FileName, FileMode.Create, FileAccess.Write, FileShare.None); encoder.Save(output);
            statusText.Text = "تصویر PNG ذخیره شد: " + Path.GetFileName(picker.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
        { StudioDialogs.Show(this, "ذخیره تصویر ممکن نشد:\n" + ex.Message, "خروجی PNG", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void ApplyToProject()
    {
        try
        {
            ResultSvg = document.ToSvg(); ResultImage = document.Render(); ResultDocument = document.Clone();
            accepted = true; DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
        { StudioDialogs.Show(this, "اعمال طرح ممکن نشد:\n" + ex.Message, "استودیو طراحی برداری", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void CancelDialog()
    {
        if (dirty)
        {
            var result = StudioDialogs.Show(this, "تغییرات SVG ذخیره نشده‌اند. ذخیره و بستن؟", "استودیو طراحی برداری", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Cancel) return;
            if (result == MessageBoxResult.Yes) { SaveSvg(); if (dirty) return; }
        }
        skipClosePrompt = true; accepted = false; DialogResult = false;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (accepted || skipClosePrompt || !dirty) return;
        var result = StudioDialogs.Show(this, "تغییرات SVG ذخیره نشده‌اند. بستن پنجره؟", "استودیو طراحی برداری", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Cancel) { e.Cancel = true; return; }
        if (result == MessageBoxResult.Yes) { e.Cancel = true; SaveSvg(); if (!dirty) e.Cancel = false; }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (control && e.Key == Key.Z) { if (shift) Redo(); else Undo(); e.Handled = true; return; }
        if (control && e.Key == Key.Y) { Redo(); e.Handled = true; return; }
        if (control && e.Key == Key.S) { SaveSvg(); e.Handled = true; return; }
        if (control && e.Key == Key.O) { OpenDocument(); e.Handled = true; return; }
        if (control && e.Key == Key.D) { DuplicateSelection(); e.Handled = true; return; }
        if (e.Key == Key.Escape) { if (curveStage > 0) CancelCurve(); else if (bezierDraft is not null) CancelBezier(); else CancelDialog(); e.Handled = true; return; }
        if (e.Key == Key.Enter && curveStage == 2) { FinishCurve(); e.Handled = true; return; }
        if (e.Key == Key.Enter && bezierDraft is { Nodes.Count: >= 2 }) { FinishBezier(false); e.Handled = true; return; }
        if (e.Key == Key.Delete && e.OriginalSource is not TextBox) { DeleteSelection(); e.Handled = true; return; }
        if (e.OriginalSource is TextBox) return;
        Tool? selected = e.Key switch
        {
            Key.F1 or Key.S => Tool.Select, Key.N => Tool.Nodes, Key.B => Tool.Bezier, Key.C => Tool.Curve,
            Key.K => Tool.SmoothPath, Key.G => Tool.ConvertLineToBezier, Key.P => Tool.Pencil,
            Key.R => Tool.Rectangle, Key.E => Tool.Ellipse, Key.Y => Tool.Star, Key.I => Tool.Spiral,
            Key.M => Tool.Stamp, Key.L => Tool.Line, Key.T => Tool.Text, Key.D => Tool.Dropper,
            Key.H => Tool.Pan, Key.Z => Tool.Zoom,
            _ => null
        };
        if (selected is Tool next) { SelectTool(next); e.Handled = true; }
        else if (e.Key is Key.Add or Key.OemPlus) { SetZoom(zoom * 1.2); e.Handled = true; }
        else if (e.Key is Key.Subtract or Key.OemMinus) { SetZoom(zoom / 1.2); e.Handled = true; }
        else if (e.Key == Key.Home) { FitPage(); e.Handled = true; }
    }

    private void SetZoom(double value)
    {
        zoom = Math.Clamp(value, .05, 8);
        UpdateSurfaceExtent();
        RefreshSurface(); RefreshRulers(); zoomText.Text = $"{zoom * 100:0}%";
    }

    private void FitPage()
    {
        if (drawingScroll.ViewportWidth < 20 || drawingScroll.ViewportHeight < 20) return;
        double availableWidth = drawingScroll.ViewportWidth - 88, availableHeight = drawingScroll.ViewportHeight - 88;
        if (availableWidth < 1 || availableHeight < 1) return;
        double previewScale = HasRepeatedPreview ? 3 : 1;
        SetZoom(Math.Clamp(Math.Min(availableWidth / (document.Width * previewScale), availableHeight / (document.Height * previewScale)), .05, 8));
        drawingScroll.ScrollToHorizontalOffset(0); drawingScroll.ScrollToVerticalOffset(0);
        if (HasRepeatedPreview)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                drawingScroll.ScrollToHorizontalOffset(document.Width * zoom);
                drawingScroll.ScrollToVerticalOffset(document.Height * zoom);
                RefreshRulers();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

}

/// <summary>Vector page and editing overlays, drawn as one retained-mode WPF visual.</summary>
internal sealed class DrawingSurface : FrameworkElement
{
    public DrawingSurface()
    {
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Aliased);
    }

    public VectorDesignDocument Document { get; set; } = new();
    public double Zoom { get; set; } = 1;
    public Guid? SelectedObjectId { get; set; }
    public BitmapSource? ReferenceImage { get; set; }
    public VectorDesignPath? ActivePath { get; set; }
    public VectorDesignObject? ShapePreview { get; set; }
    public Point Pointer { get; set; }
    public bool PointerInside { get; set; }
    public object? EditorTool { get; set; }
    public int SelectedNodePath { get; set; } = -1;
    public int SelectedNodeIndex { get; set; } = -1;
    public int SelectedHandle { get; set; } = -1;
    public IReadOnlyCollection<Guid> SelectedObjectIds { get; set; } = Array.Empty<Guid>();
    public string? IsolatedColor { get; set; }
    public double TileOriginX { get; set; }
    public double TileOriginY { get; set; }
    public bool RepeatedPreview { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Brush canvas = Application.Current?.TryFindResource("GraphBackground") as Brush ?? Brushes.White;
        dc.DrawRectangle(canvas, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.PushTransform(new ScaleTransform(Zoom, Zoom));
        VectorStudioRenderer.DrawPreview(dc, Document, TileOriginX, TileOriginY, RepeatedPreview, Zoom, IsolatedColor, ReferenceImage);
        VectorStudioRenderer.DrawSymmetryGuides(dc, Document, TileOriginX, TileOriginY, Zoom);
        dc.Pop();
        dc.PushTransform(new MatrixTransform(new Matrix(Zoom, 0, 0, Zoom, TileOriginX * Zoom, TileOriginY * Zoom)));
        if (ShapePreview is not null) VectorDesignDocument.DrawObject(dc, ShapePreview);
        if (ActivePath is not null)
        {
            var geometry = VectorDesignDocument.GeometryFor(new[] { ActivePath });
            if (geometry is not null)
            {
                var accent = ColorBrush("Accent");
                var pen = new Pen(accent, 1.8 / Zoom) { DashStyle = DashStyles.Dash, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, geometry);
                foreach (var node in ActivePath.Nodes) dc.DrawEllipse(accent, null, new Point(node.X, node.Y), 3.5 / Zoom, 3.5 / Zoom);
            }
        }

        var selectedIds = SelectedObjectIds.ToHashSet();
        VectorDesignObject[] selected = Document.Layers.Where(layer => layer.Visible).SelectMany(layer => layer.Objects)
            .Where(item => item.Visible && selectedIds.Contains(item.Id)).ToArray();
        if (selected.Length == 0 && SelectedObjectId is Guid fallbackId)
            selected = Document.Layers.Where(layer => layer.Visible).SelectMany(layer => layer.Objects)
                .Where(item => item.Visible && item.Id == fallbackId).ToArray();
        foreach (VectorDesignObject item in selected)
        {
            Rect bounds = Bounds(item);
            if (bounds.IsEmpty) continue;
            var selectionPen = new Pen(ColorBrush("Accent"), 1.2 / Zoom) { DashStyle = DashStyles.Dash };
            dc.DrawRectangle(null, selectionPen, bounds);
            if (item.Id == SelectedObjectId && EditorTool?.ToString() == "Select")
                foreach (Point handle in Handles(bounds))
                    dc.DrawRectangle(ColorBrush("Accent"), new Pen(Brushes.White, 1 / Zoom),
                        new Rect(handle.X - 4 / Zoom, handle.Y - 4 / Zoom, 8 / Zoom, 8 / Zoom));
            if (item.Id == SelectedObjectId && EditorTool?.ToString() == "Nodes" && item.Text is null) DrawNodes(dc, item);
        }
        dc.Pop();
    }

    private void DrawNodes(DrawingContext dc, VectorDesignObject item)
    {
        for (int p = 0; p < item.Paths.Count; p++)
            for (int n = 0; n < item.Paths[p].Nodes.Count; n++)
            {
                var node = item.Paths[p].Nodes[n];
                if (node.HasIn) { dc.DrawLine(new Pen(ColorBrush("Accent"), 1 / Zoom), new Point(node.X, node.Y), new Point(node.InX, node.InY)); dc.DrawEllipse(Brushes.White, new Pen(ColorBrush("Accent"), 1.2 / Zoom), new Point(node.InX, node.InY), 3.5 / Zoom, 3.5 / Zoom); }
                if (node.HasOut) { dc.DrawLine(new Pen(ColorBrush("Accent"), 1 / Zoom), new Point(node.X, node.Y), new Point(node.OutX, node.OutY)); dc.DrawEllipse(Brushes.White, new Pen(ColorBrush("Accent"), 1.2 / Zoom), new Point(node.OutX, node.OutY), 3.5 / Zoom, 3.5 / Zoom); }
                var center = new Point(node.X, node.Y); var box = new Rect(center.X - 4 / Zoom, center.Y - 4 / Zoom, 8 / Zoom, 8 / Zoom);
                bool selected = p == SelectedNodePath && n == SelectedNodeIndex;
                dc.DrawRectangle(selected ? ColorBrush("Accent") : Brushes.White, new Pen(Brushes.Black, 1 / Zoom), box);
            }
    }

    private static Rect Bounds(VectorDesignObject item)
    {
        if (item.Text is { } text)
        {
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft, new Typeface(item.FontFamily), item.FontSize, Brushes.Black, 1.0);
            return new Rect(item.TextX, item.TextY - item.FontSize * .8, Math.Max(item.FontSize * .4, formatted.WidthIncludingTrailingWhitespace), Math.Max(item.FontSize, formatted.Height));
        }
        var geometry = VectorDesignDocument.GeometryFor(item.Paths); if (geometry is null) return Rect.Empty;
        var bounds = geometry.Bounds; if (item.Stroke != "none" && item.StrokeWidth > 0) bounds.Inflate(item.StrokeWidth / 2, item.StrokeWidth / 2); return bounds;
    }

    private static Point[] Handles(Rect r) => new[]
    {
        new Point(r.Left,r.Top), new Point(r.Left+r.Width/2,r.Top), new Point(r.Right,r.Top), new Point(r.Right,r.Top+r.Height/2),
        new Point(r.Right,r.Bottom), new Point(r.Left+r.Width/2,r.Bottom), new Point(r.Left,r.Bottom), new Point(r.Left,r.Top+r.Height/2)
    };

    private static SolidColorBrush ColorBrush(string key) => (SolidColorBrush)(Application.Current?.FindResource(key) ?? Brushes.DarkOrange);
}
