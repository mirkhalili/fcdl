using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace JacquardStudio;

public enum VectorRepeatMode { Off, Grid, HalfDrop, Brick, Mirror }
public enum VectorFabricTexture { None, Linen, Silk, Twill, Crepe }
public enum VectorSymmetryMode { Mirror, Rotate }

/// <summary>Editable, SVG-persisted settings for the Jacquard textile workspace.</summary>
public sealed class VectorStudioSettings
{
    public string BackgroundColor { get; set; } = "#F7F5F0";
    public VectorRepeatMode RepeatMode { get; set; } = VectorRepeatMode.HalfDrop;
    public VectorFabricTexture FabricTexture { get; set; } = VectorFabricTexture.Linen;
    public double FabricOpacity { get; set; } = .30;
    public bool ShowFrame { get; set; } = true;
    public bool ShowGrid { get; set; }
    public bool SymmetryEnabled { get; set; }
    public int SymmetrySegments { get; set; } = 4;
    public VectorSymmetryMode SymmetryMode { get; set; } = VectorSymmetryMode.Mirror;
    public bool ShowSymmetryGuides { get; set; } = true;

    public VectorStudioSettings Clone() => (VectorStudioSettings)MemberwiseClone();

    public void Validate()
    {
        _ = VectorDesignDocument.ParseColor(BackgroundColor);
        if (!Enum.IsDefined(RepeatMode) || !Enum.IsDefined(FabricTexture) || !Enum.IsDefined(SymmetryMode))
            throw new InvalidDataException("تنظیمات راپورت یا بافت پارچه معتبر نیست.");
        if (!double.IsFinite(FabricOpacity) || FabricOpacity is < 0 or > 1 || SymmetrySegments is < 2 or > 24)
            throw new InvalidDataException("شفافیت بافت باید بین صفر و یک و تعداد بخش‌های تقارن بین ۲ تا ۲۴ باشد.");
    }

    internal void WriteSvgAttributes(XElement root)
    {
        root.SetAttributeValue("data-jacquard-studio", "1");
        root.SetAttributeValue("data-background-color", BackgroundColor);
        root.SetAttributeValue("data-repeat-mode", RepeatToken(RepeatMode));
        root.SetAttributeValue("data-fabric-texture", FabricToken(FabricTexture));
        root.SetAttributeValue("data-fabric-opacity", FabricOpacity.ToString("0.########", CultureInfo.InvariantCulture));
        root.SetAttributeValue("data-show-frame", ShowFrame ? "true" : "false");
        root.SetAttributeValue("data-show-grid", ShowGrid ? "true" : "false");
        root.SetAttributeValue("data-symmetry-enabled", SymmetryEnabled ? "true" : "false");
        root.SetAttributeValue("data-symmetry-segments", SymmetrySegments.ToString(CultureInfo.InvariantCulture));
        root.SetAttributeValue("data-symmetry-mode", SymmetryMode == VectorSymmetryMode.Mirror ? "mirror" : "rotate");
        root.SetAttributeValue("data-show-symmetry-guides", ShowSymmetryGuides ? "true" : "false");
    }

    internal static VectorStudioSettings ReadSvg(XElement root)
    {
        var backgroundRect = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "rect" &&
            ((string?)element.Attribute("id") is "page-background" or "export-background"));
        var settings = new VectorStudioSettings
        {
            BackgroundColor = (string?)root.Attribute("data-background-color") ?? (string?)backgroundRect?.Attribute("fill") ?? "#FFFFFF",
            RepeatMode = VectorRepeatMode.Off,
            FabricTexture = VectorFabricTexture.None,
            FabricOpacity = .30,
            ShowFrame = true,
            ShowGrid = false,
            SymmetryEnabled = false,
            SymmetrySegments = 4,
            SymmetryMode = VectorSymmetryMode.Mirror,
            ShowSymmetryGuides = true
        };
        if ((string?)root.Attribute("data-jacquard-studio") != "1")
        {
            settings.Validate();
            return settings;
        }

        string? repeat = (string?)root.Attribute("data-repeat-mode");
        if (!TryRepeat(repeat, out var repeatMode)) throw new InvalidDataException("حالت تکرار در SVG معتبر نیست.");
        settings.RepeatMode = repeatMode;
        string? fabric = (string?)root.Attribute("data-fabric-texture");
        if (!TryFabric(fabric, out var texture)) throw new InvalidDataException("بافت پارچه در SVG معتبر نیست.");
        settings.FabricTexture = texture;
        if (root.Attribute("data-fabric-opacity") is { } opacityAttribute)
        {
            if (!double.TryParse(opacityAttribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double opacity))
                throw new InvalidDataException("شفافیت بافت SVG معتبر نیست.");
            settings.FabricOpacity = opacity;
        }
        settings.ShowFrame = ReadBool(root, "data-show-frame", settings.ShowFrame);
        settings.ShowGrid = ReadBool(root, "data-show-grid", settings.ShowGrid);
        settings.SymmetryEnabled = ReadBool(root, "data-symmetry-enabled", settings.SymmetryEnabled);
        settings.ShowSymmetryGuides = ReadBool(root, "data-show-symmetry-guides", settings.ShowSymmetryGuides);
        if (root.Attribute("data-symmetry-segments") is { } segmentsAttribute)
        {
            if (!int.TryParse(segmentsAttribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int segments))
                throw new InvalidDataException("تعداد بخش‌های تقارن SVG معتبر نیست.");
            settings.SymmetrySegments = segments;
        }
        if (root.Attribute("data-symmetry-mode") is { } modeAttribute)
        {
            settings.SymmetryMode = modeAttribute.Value switch
            {
                "mirror" => VectorSymmetryMode.Mirror,
                "rotate" => VectorSymmetryMode.Rotate,
                _ => throw new InvalidDataException("حالت تقارن SVG معتبر نیست.")
            };
        }
        settings.Validate();
        return settings;
    }

    internal static string RepeatToken(VectorRepeatMode mode) => mode switch
    {
        VectorRepeatMode.Off => "off",
        VectorRepeatMode.Grid => "grid",
        VectorRepeatMode.HalfDrop => "half-drop",
        VectorRepeatMode.Brick => "brick",
        VectorRepeatMode.Mirror => "mirror",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    internal static string FabricToken(VectorFabricTexture texture) => texture switch
    {
        VectorFabricTexture.None => "none",
        VectorFabricTexture.Linen => "linen",
        VectorFabricTexture.Silk => "silk",
        VectorFabricTexture.Twill => "twill",
        VectorFabricTexture.Crepe => "crepe",
        _ => throw new ArgumentOutOfRangeException(nameof(texture))
    };

    private static bool ReadBool(XElement element, string name, bool fallback)
    {
        if (element.Attribute(name) is not { } attribute) return fallback;
        if (bool.TryParse(attribute.Value, out bool value)) return value;
        throw new InvalidDataException("مقدار بولی تنظیم SVG معتبر نیست: " + name);
    }

    private static bool TryRepeat(string? token, out VectorRepeatMode mode)
    {
        mode = token switch
        {
            "off" => VectorRepeatMode.Off,
            "grid" => VectorRepeatMode.Grid,
            "half-drop" => VectorRepeatMode.HalfDrop,
            "brick" => VectorRepeatMode.Brick,
            "mirror" => VectorRepeatMode.Mirror,
            _ => (VectorRepeatMode)(-1)
        };
        return Enum.IsDefined(mode);
    }

    private static bool TryFabric(string? token, out VectorFabricTexture texture)
    {
        texture = token switch
        {
            "none" => VectorFabricTexture.None,
            "linen" => VectorFabricTexture.Linen,
            "silk" => VectorFabricTexture.Silk,
            "twill" => VectorFabricTexture.Twill,
            "crepe" => VectorFabricTexture.Crepe,
            _ => (VectorFabricTexture)(-1)
        };
        return Enum.IsDefined(texture);
    }
}

public readonly record struct VectorTilePlacement(double X, double Y, bool FlipX, bool FlipY, int Column, int Row)
{
    public bool IsCenter => Column == 0 && Row == 0;
}

public sealed record VectorColorway(string Name, string Ground, IReadOnlyList<string> Palette);

/// <summary>Pure geometry and document operations shared by the canvas, SVG export, and Smoke tests.</summary>
public static class VectorStudioAlgorithms
{
    public static IReadOnlyList<VectorColorway> Colorways { get; } = Array.AsReadOnly(new[]
    {
        new VectorColorway("فیروزه‌ای و سرمه‌ای", "#F7F5F0", new[] { "#0F6B7A", "#1B3A5C", "#D4A048", "#2B7A8C" }),
        new VectorColorway("سفال و خاک", "#F3EDE2", new[] { "#C87D55", "#243832", "#D9A75A", "#8C4332" }),
        new VectorColorway("سبز گیاهی", "#F2F4EF", new[] { "#3A5A40", "#588157", "#A3B18A", "#344E41" }),
        new VectorColorway("زعفرانی شب", "#1A1D24", new[] { "#E0A43B", "#2DD4BF", "#EFE7D6", "#C45B3B" })
    });

    public static IReadOnlyList<VectorTilePlacement> TilePlacements(VectorRepeatMode mode, int columns, int rows, bool centered = false)
    {
        if (columns is < 1 or > 9 || rows is < 1 or > 9) throw new ArgumentOutOfRangeException(nameof(columns), "تعداد کاشی‌های پیش‌نمایش باید بین ۱ تا ۹ باشد.");
        var result = new List<VectorTilePlacement>(columns * rows);
        int startColumn = centered ? -(columns / 2) : 0;
        int startRow = centered ? -(rows / 2) : 0;
        for (int rowIndex = 0; rowIndex < rows; rowIndex++)
            for (int columnIndex = 0; columnIndex < columns; columnIndex++)
            {
                int column = startColumn + columnIndex, row = startRow + rowIndex;
                double x = column, y = row;
                if (mode == VectorRepeatMode.HalfDrop && Math.Abs(column) % 2 == 1) y += .5;
                if (mode == VectorRepeatMode.Brick && Math.Abs(row) % 2 == 1) x += .5;
                bool flipX = mode == VectorRepeatMode.Mirror && Math.Abs(column) % 2 == 1;
                bool flipY = mode == VectorRepeatMode.Mirror && Math.Abs(row) % 2 == 1;
                result.Add(new VectorTilePlacement(x, y, flipX, flipY, column, row));
            }
        return result;
    }

    /// <summary>Returns only the extra staggered neighbors needed to fully cover a centered 3×3 repeat viewport.</summary>
    public static IReadOnlyList<VectorTilePlacement> RepeatPreviewPlacements(VectorRepeatMode mode)
    {
        int columns = mode == VectorRepeatMode.Brick ? 5 : 3;
        int rows = mode == VectorRepeatMode.HalfDrop ? 5 : 3;
        return TilePlacements(mode, columns, rows, centered: true);
    }

    public static IReadOnlyList<VectorDesignObject> CreateSymmetryCopies(VectorDesignObject source, int width, int height, int segments, VectorSymmetryMode mode)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (width < 1 || height < 1 || segments is < 2 or > 24 || !Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(segments));
        var result = new List<VectorDesignObject>(segments);
        double centerX = width / 2.0, centerY = height / 2.0;
        for (int index = 0; index < segments; index++)
        {
            bool flipX = mode == VectorSymmetryMode.Mirror && index % 2 == 1;
            double radians = index * Math.PI * 2 / segments;
            var copy = source.Clone();
            if (index > 0)
            {
                copy.Id = Guid.NewGuid();
                string suffix = " (" + (index + 1).ToString(CultureInfo.InvariantCulture) + ")";
                int prefixLength = Math.Max(0, 160 - suffix.Length);
                copy.Name = (source.Name.Length > prefixLength ? source.Name[..prefixLength] : source.Name) + suffix;
            }
            Transform(copy, point =>
            {
                double dx = point.X - centerX, dy = point.Y - centerY;
                if (flipX) dx = -dx;
                return new Point(centerX + dx * Math.Cos(radians) - dy * Math.Sin(radians), centerY + dx * Math.Sin(radians) + dy * Math.Cos(radians));
            });
            result.Add(copy);
        }
        return result;
    }

    public static bool ConvertTextToPath(VectorDesignObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Text is not { Length: > 0 } text) return false;
        var typeface = new Typeface(new FontFamily(string.IsNullOrWhiteSpace(item.FontFamily) ? "Vazirmatn" : item.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft, typeface, item.FontSize, Brushes.Black, 1.0)
        {
            MaxTextWidth = 16000,
            MaxTextHeight = 4096,
            Trimming = TextTrimming.None
        };
        Geometry geometry = formatted.BuildGeometry(new Point(item.TextX, item.TextY - item.FontSize * .8));
        PathGeometry flattened = geometry.GetFlattenedPathGeometry(.65, ToleranceType.Absolute);
        var paths = new List<VectorDesignPath>();
        int nodes = 0;
        foreach (PathFigure figure in flattened.Figures)
        {
            var path = new VectorDesignPath { Closed = figure.IsClosed };
            path.Nodes.Add(VectorDesignDocument.Node(figure.StartPoint.X, figure.StartPoint.Y));
            foreach (PathSegment segment in figure.Segments)
            {
                if (segment is LineSegment line)
                    path.Nodes.Add(VectorDesignDocument.Node(line.Point.X, line.Point.Y));
                else if (segment is PolyLineSegment polyline)
                    foreach (Point point in polyline.Points) path.Nodes.Add(VectorDesignDocument.Node(point.X, point.Y));
                else
                    throw new InvalidDataException("متن انتخاب‌شده به مسیر چندضلعی قابل تبدیل نیست.");
            }
            nodes += path.Nodes.Count;
            if (nodes > VectorDesignDocument.MaxNodes) throw new InvalidDataException("متن برای تبدیل به مسیر بیش از حد پیچیده است.");
            if (path.Nodes.Count > 1) paths.Add(path);
        }
        if (paths.Count == 0) return false;
        item.Paths = paths;
        item.Text = null;
        item.TextX = item.TextY = 0;
        return true;
    }

    public static VectorDesignPath CreateStampPath(string stampId, Point center, double scale)
    {
        if (!double.IsFinite(center.X) || !double.IsFinite(center.Y) || !double.IsFinite(scale) || scale is < .1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(scale), "اندازهٔ مهر باید بین ۰٫۱ تا ۲۰ باشد.");
        var path = new VectorDesignPath();
        VectorDesignNode N(double x, double y, double inX = 0, double inY = 0, double outX = 0, double outY = 0, bool handles = false, bool curve = false) => new()
        {
            X = center.X + x * scale, Y = center.Y + y * scale,
            InX = center.X + (x + inX) * scale, InY = center.Y + (y + inY) * scale,
            OutX = center.X + (x + outX) * scale, OutY = center.Y + (y + outY) * scale,
            HasIn = handles, HasOut = handles, CurveToNext = curve
        };
        switch (stampId)
        {
            case "shahabbasi":
                path.Closed = true;
                path.Nodes.Add(N(0, -40, -16, 6, 16, 6, true, true));
                path.Nodes.Add(N(28, -12, -4, -14, 12, 12, true, true));
                path.Nodes.Add(N(18, 28, 10, -8, -8, 10, true, true));
                path.Nodes.Add(N(0, 36, 8, 0, -8, 0, true, true));
                path.Nodes.Add(N(-18, 28, 8, 10, -10, -8, true, true));
                path.Nodes.Add(N(-28, -12, -12, 12, 4, -14, true, true));
                break;
            case "leaf":
                path.Closed = true;
                path.Nodes.Add(N(0, -36, -18, 14, 18, 14, true, true));
                path.Nodes.Add(N(0, 36, 18, -14, -18, -14, true, true));
                break;
            case "eslimi":
                path.Nodes.Add(N(-28, 24, 0, 0, 4, -36, true, true));
                path.Nodes.Add(N(18, -26, -24, -12, 20, 10, true, true));
                path.Nodes.Add(N(12, 14, 14, -4, -16, 6, true, false));
                break;
            case "boteh":
            default:
                path.Closed = true;
                path.Nodes.Add(N(4, -38, -12, 6, 16, 6, true, true));
                path.Nodes.Add(N(24, 2, 4, -16, 4, 22, true, true));
                path.Nodes.Add(N(-2, 36, 16, 0, -20, 0, true, true));
                path.Nodes.Add(N(-22, 0, -4, 18, 4, -18, true, true));
                break;
        }
        return path;
    }

    public static VectorDesignDocument CreateDefaultPattern()
    {
        var document = new VectorDesignDocument(400, 400);
        document.Studio.BackgroundColor = "#F7F5F0";
        document.Studio.RepeatMode = VectorRepeatMode.HalfDrop;
        document.Studio.FabricTexture = VectorFabricTexture.Linen;
        document.Studio.FabricOpacity = .30;
        document.CurrentLayer.Objects.Add(Stamp("گل شاه‌عباسی", "shahabbasi", new Point(200, 200), 1.12, "#0F6B7A"));
        document.CurrentLayer.Objects.Add(Stamp("برگ فیروزه‌ای ۱", "leaf", new Point(100, 100), .78, "#1B3A5C"));
        document.CurrentLayer.Objects.Add(Stamp("برگ فیروزه‌ای ۲", "leaf", new Point(300, 300), .78, "#1B3A5C"));
        document.CurrentLayer.Objects.Add(Stamp("بته‌جقه ۱", "boteh", new Point(304, 96), .68, "#D4A048"));
        document.CurrentLayer.Objects.Add(Stamp("بته‌جقه ۲", "boteh", new Point(96, 304), .68, "#D4A048"));
        var spiral = CreateSpiral(new Point(200, 48), new Point(218, 48), 2.5);
        spiral.Name = "اسلیمی ظریف"; spiral.Stroke = "#0F6B7A"; spiral.StrokeWidth = 2.2; spiral.Fill = "none";
        document.CurrentLayer.Objects.Add(spiral);
        document.Validate();
        return document;
    }

    public static VectorDesignObject CreateSpiral(Point center, Point radiusPoint, double turns)
    {
        if (!double.IsFinite(turns) || turns is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(turns));
        double radius = (radiusPoint - center).Length;
        int steps = Math.Clamp((int)Math.Ceiling(turns * 24), 24, 192);
        var path = new VectorDesignPath();
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps, angle = t * turns * Math.PI * 2, r = t * radius;
            double x = center.X + Math.Cos(angle) * r, y = center.Y + Math.Sin(angle) * r;
            var node = VectorDesignDocument.Node(x, y);
            if (i > 0 || i < steps)
            {
                double previousT = Math.Max(0, t - 1.0 / steps), nextT = Math.Min(1, t + 1.0 / steps);
                Point previous = SpiralPoint(center, radius, turns, previousT), next = SpiralPoint(center, radius, turns, nextT);
                double dx = (next.X - previous.X) / 6, dy = (next.Y - previous.Y) / 6;
                node.HasIn = node.HasOut = true;
                node.InX = x - dx; node.InY = y - dy;
                node.OutX = x + dx; node.OutY = y + dy;
                node.CurveToNext = i < steps;
            }
            path.Nodes.Add(node);
        }
        return new VectorDesignObject { Name = "مارپیچ", Fill = "none", Stroke = "#1B3A5C", StrokeWidth = 2.5, Paths = new List<VectorDesignPath> { path } };
    }

    private static Point SpiralPoint(Point center, double radius, double turns, double t)
    {
        double angle = t * turns * Math.PI * 2, r = t * radius;
        return new Point(center.X + Math.Cos(angle) * r, center.Y + Math.Sin(angle) * r);
    }

    private static VectorDesignObject Stamp(string name, string id, Point center, double scale, string fill) => new()
    {
        Name = name, Fill = fill, Stroke = "none", StrokeWidth = 0,
        Paths = new List<VectorDesignPath> { CreateStampPath(id, center, scale) }
    };

    private static void Transform(VectorDesignObject item, Func<Point, Point> transform)
    {
        if (item.Text is not null)
        {
            Point position = transform(new Point(item.TextX, item.TextY));
            item.TextX = position.X; item.TextY = position.Y;
        }
        foreach (VectorDesignPath path in item.Paths)
            foreach (VectorDesignNode node in path.Nodes)
            {
                Point point = transform(new Point(node.X, node.Y)); node.X = point.X; node.Y = point.Y;
                if (node.HasIn) { point = transform(new Point(node.InX, node.InY)); node.InX = point.X; node.InY = point.Y; }
                if (node.HasOut) { point = transform(new Point(node.OutX, node.OutY)); node.OutX = point.X; node.OutY = point.Y; }
            }
    }
}

/// <summary>WPF renderer for one wrapped rapport tile and live 3×3 repeat previews.</summary>
public static class VectorStudioRenderer
{
    public static BitmapSource Render(VectorDesignDocument document, bool repeatedPattern = false, int scale = 1, bool includeFabric = false, string? isolatedColor = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.Validate();
        if (scale is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(scale), "کیفیت خروجی باید ۱، ۲ یا ۴ برابر باشد.");
        int columns = repeatedPattern ? 3 : 1, rows = repeatedPattern ? 3 : 1;
        int pixelWidth = checked(document.Width * columns * scale), pixelHeight = checked(document.Height * rows * scale);
        if (pixelWidth > 32767 || pixelHeight > 32767 || (long)pixelWidth * pixelHeight > ImageLoader.MaxPixels)
            throw new ArgumentOutOfRangeException(nameof(scale), "اندازه خروجی از سقف ۴۰ میلیون پیکسل یا حد ابعاد PNG بیشتر است؛ کیفیت یا اندازه بوم را کاهش دهید.");
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess()) return dispatcher.Invoke(() => RenderCore(document, repeatedPattern, scale, includeFabric, isolatedColor, pixelWidth, pixelHeight));
        return RenderCore(document, repeatedPattern, scale, includeFabric, isolatedColor, pixelWidth, pixelHeight);
    }

    private static BitmapSource RenderCore(VectorDesignDocument document, bool repeatedPattern, int scale, bool includeFabric, string? isolatedColor, int pixelWidth, int pixelHeight)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Aliased);
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawRectangle(ColorBrush(document.Studio.BackgroundColor), null, new Rect(0, 0, document.Width * (repeatedPattern ? 3 : 1), document.Height * (repeatedPattern ? 3 : 1)));
            var placements = repeatedPattern
                ? VectorStudioAlgorithms.RepeatPreviewPlacements(document.Studio.RepeatMode)
                : new[] { new VectorTilePlacement(0, 0, false, false, 0, 0) };
            double centerOffsetX = repeatedPattern && document.Studio.RepeatMode == VectorRepeatMode.Brick ? 2 : 1;
            double centerOffsetY = repeatedPattern && document.Studio.RepeatMode == VectorRepeatMode.HalfDrop ? 2 : 1;
            if (!repeatedPattern) centerOffsetX = centerOffsetY = 0;
            foreach (VectorTilePlacement placement in placements)
                DrawTile(dc, document, placement with
                {
                    X = (placement.X + centerOffsetX) * document.Width,
                    Y = (placement.Y + centerOffsetY) * document.Height
                }, includeFabric, isolatedColor);
            dc.Pop();
        }
        var output = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        output.Render(visual);
        output.Freeze();
        return output;
    }

    internal static void DrawPreview(DrawingContext dc, VectorDesignDocument document, double originX, double originY, bool repeated, double zoom, string? isolatedColor, BitmapSource? referenceImage)
    {
        IReadOnlyList<VectorTilePlacement> placements = repeated
            ? VectorStudioAlgorithms.RepeatPreviewPlacements(document.Studio.RepeatMode)
            : new[] { new VectorTilePlacement(0, 0, false, false, 0, 0) };
        foreach (VectorTilePlacement relative in placements)
        {
            var placement = relative with { X = originX + relative.X * document.Width, Y = originY + relative.Y * document.Height };
            DrawTile(dc, document, placement, includeFabric: true, isolatedColor, referenceImage);
            if (document.Studio.ShowGrid) DrawGrid(dc, placement.X, placement.Y, document.Width, document.Height, zoom);
            if (document.Studio.ShowFrame) DrawFrame(dc, placement, document.Width, document.Height, zoom, relative.IsCenter);
        }
    }

    internal static void DrawTile(DrawingContext dc, VectorDesignDocument document, VectorTilePlacement placement, bool includeFabric, string? isolatedColor = null, BitmapSource? referenceImage = null)
    {
        double width = document.Width, height = document.Height;
        var clip = new RectangleGeometry(new Rect(placement.X, placement.Y, width, height));
        dc.PushClip(clip);
        dc.DrawRectangle(ColorBrush(document.Studio.BackgroundColor), null, new Rect(placement.X, placement.Y, width, height));
        if (referenceImage is not null && placement.IsCenter)
        {
            dc.PushOpacity(.28);
            dc.DrawImage(referenceImage, new Rect(placement.X, placement.Y, width, height));
            dc.Pop();
        }

        foreach (VectorDesignLayer layer in document.Layers)
        {
            if (!layer.Visible) continue;
            foreach (VectorDesignObject item in layer.Objects)
            {
                if (!item.Visible) continue;
                VectorDesignObject? paint = Isolated(item, isolatedColor);
                if (paint is null) continue;
                foreach (double dy in new[] { -height, 0d, height })
                    foreach (double dx in new[] { -width, 0d, width })
                    {
                        double sx = placement.FlipX ? -1 : 1, sy = placement.FlipY ? -1 : 1;
                        double offsetX = placement.X + (placement.FlipX ? width : 0) + sx * dx;
                        double offsetY = placement.Y + (placement.FlipY ? height : 0) + sy * dy;
                        dc.PushTransform(new MatrixTransform(new Matrix(sx, 0, 0, sy, offsetX, offsetY)));
                        VectorDesignDocument.DrawObject(dc, paint);
                        dc.Pop();
                    }
            }
        }
        if (includeFabric) DrawFabricTexture(dc, new Rect(placement.X, placement.Y, width, height), document.Studio.FabricTexture, document.Studio.FabricOpacity);
        dc.Pop();
    }

    internal static void DrawFabricTexture(DrawingContext dc, Rect bounds, VectorFabricTexture texture, double opacity)
    {
        if (texture == VectorFabricTexture.None || opacity <= 0 || bounds.IsEmpty) return;
        double scaledOpacity = Math.Clamp(opacity, 0, 1);
        dc.PushOpacity(scaledOpacity);
        if (texture == VectorFabricTexture.Silk)
        {
            var silk = new LinearGradientBrush
            {
                StartPoint = new Point(bounds.Left, bounds.Top),
                EndPoint = new Point(bounds.Right, bounds.Bottom),
                MappingMode = BrushMappingMode.Absolute,
                GradientStops = new GradientStopCollection
                {
                    new(Colors.Transparent, 0), new(Color.FromArgb(56, 255, 255, 255), .18),
                    new(Color.FromArgb(28, 45, 54, 66), .34), new(Color.FromArgb(72, 255, 255, 255), .49),
                    new(Color.FromArgb(30, 35, 45, 56), .67), new(Color.FromArgb(54, 255, 255, 255), .84),
                    new(Colors.Transparent, 1)
                }
            };
            silk.Freeze(); dc.DrawRectangle(silk, null, bounds);
            var glint = new Pen(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)), .6);
            for (double x = bounds.Left - bounds.Height; x < bounds.Right; x += 12)
                dc.DrawLine(glint, new Point(x, bounds.Top), new Point(x + bounds.Height, bounds.Bottom));
        }
        else if (texture == VectorFabricTexture.Linen)
        {
            var vertical = new Pen(new SolidColorBrush(Color.FromArgb(42, 81, 91, 101)), .45);
            var horizontal = new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), .6);
            for (double x = Math.Floor(bounds.Left / 5) * 5; x <= bounds.Right; x += 5) dc.DrawLine(vertical, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
            for (double y = Math.Floor(bounds.Top / 5) * 5; y <= bounds.Bottom; y += 5) dc.DrawLine(horizontal, new Point(bounds.Left, y), new Point(bounds.Right, y));
        }
        else if (texture == VectorFabricTexture.Twill)
        {
            var dark = new Pen(new SolidColorBrush(Color.FromArgb(40, 52, 65, 78)), 1.15);
            var light = new Pen(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), .6);
            for (double x = bounds.Left - bounds.Height; x < bounds.Right; x += 8)
            {
                dc.DrawLine(dark, new Point(x, bounds.Top), new Point(x + bounds.Height, bounds.Bottom));
                dc.DrawLine(light, new Point(x + 3, bounds.Top), new Point(x + bounds.Height + 3, bounds.Bottom));
            }
        }
        else if (texture == VectorFabricTexture.Crepe)
        {
            var dot = new SolidColorBrush(Color.FromArgb(42, 67, 78, 88)); dot.Freeze();
            var highlight = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)); highlight.Freeze();
            for (double y = Math.Floor(bounds.Top / 7) * 7; y <= bounds.Bottom; y += 7)
                for (double x = Math.Floor(bounds.Left / 7) * 7; x <= bounds.Right; x += 7)
                {
                    double stagger = ((int)Math.Round(y / 7) & 1) == 0 ? 0 : 3.5;
                    dc.DrawEllipse(dot, null, new Point(x + stagger, y), .8, .8);
                    dc.DrawEllipse(highlight, null, new Point(x + stagger + 1.5, y + 1.5), .65, .65);
                }
        }
        dc.Pop();
    }

    internal static void DrawSymmetryGuides(DrawingContext dc, VectorDesignDocument document, double x, double y, double zoom)
    {
        if (!document.Studio.SymmetryEnabled || !document.Studio.ShowSymmetryGuides) return;
        int count = document.Studio.SymmetrySegments;
        double cx = x + document.Width / 2.0, cy = y + document.Height / 2.0;
        var color = ResourceColor("Accent", Color.FromRgb(44, 96, 246));
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(145, color.R, color.G, color.B)), 1 / Math.Max(.05, zoom)) { DashStyle = DashStyles.Dash };
        for (int i = 0; i < count; i++)
        {
            double angle = -Math.PI / 2 + Math.PI * 2 * i / count;
            double dx = Math.Cos(angle), dy = Math.Sin(angle);
            double tx = Math.Abs(dx) < 1e-9 ? double.PositiveInfinity : document.Width / 2.0 / Math.Abs(dx);
            double ty = Math.Abs(dy) < 1e-9 ? double.PositiveInfinity : document.Height / 2.0 / Math.Abs(dy);
            double length = Math.Min(tx, ty);
            dc.DrawLine(pen, new Point(cx, cy), new Point(cx + dx * length, cy + dy * length));
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(180, color.R, color.G, color.B)), null, new Point(cx, cy), 2.5 / zoom, 2.5 / zoom);
    }

    private static void DrawGrid(DrawingContext dc, double x, double y, int width, int height, double zoom)
    {
        var color = ResourceColor("GraphGrid", Color.FromRgb(220, 225, 232));
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(80, color.R, color.G, color.B)), 1 / Math.Max(.05, zoom));
        const int spacing = 50;
        for (int gx = spacing; gx < width; gx += spacing) dc.DrawLine(pen, new Point(x + gx, y), new Point(x + gx, y + height));
        for (int gy = spacing; gy < height; gy += spacing) dc.DrawLine(pen, new Point(x, y + gy), new Point(x + width, y + gy));
    }

    private static void DrawFrame(DrawingContext dc, VectorTilePlacement placement, int width, int height, double zoom, bool center)
    {
        Color color = center ? ResourceColor("Accent", Color.FromRgb(44, 96, 246)) : ResourceColor("Border", Color.FromRgb(190, 198, 208));
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(center ? (byte)220 : (byte)120, color.R, color.G, color.B)), (center ? 1.5 : 1) / Math.Max(.05, zoom));
        dc.DrawRectangle(null, pen, new Rect(placement.X, placement.Y, width, height));
    }

    private static VectorDesignObject? Isolated(VectorDesignObject source, string? isolatedColor)
    {
        if (isolatedColor is null) return source;
        bool fillMatches = PaintMatches(source.Fill, isolatedColor);
        bool strokeMatches = PaintMatches(source.Stroke, isolatedColor);
        if (source.Text is not null)
        {
            if (!fillMatches) return null;
            var text = source.Clone(); text.Stroke = "none"; return text;
        }
        if (!fillMatches && !strokeMatches) return null;
        var clone = source.Clone();
        if (!fillMatches) clone.Fill = "none";
        if (!strokeMatches) clone.Stroke = "none";
        return clone;
    }

    private static bool PaintMatches(string paint, string target)
    {
        if (paint.Equals("none", StringComparison.OrdinalIgnoreCase) || paint.Equals("transparent", StringComparison.OrdinalIgnoreCase)) return false;
        try { return VectorDesignDocument.ParseColor(paint) == VectorDesignDocument.ParseColor(target); }
        catch (InvalidDataException) { return false; }
    }

    private static SolidColorBrush ColorBrush(string value)
    {
        var brush = new SolidColorBrush(VectorDesignDocument.ParseColor(value)); brush.Freeze(); return brush;
    }

    private static Color ResourceColor(string key, Color fallback)
    {
        if (Application.Current?.FindResource(key) is SolidColorBrush brush) return brush.Color;
        return fallback;
    }
}

/// <summary>SVG print export with optional 3×3 repeat and editable fabric-pattern overlays.</summary>
public static class VectorStudioSvgExport
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string XLinkNamespace = "http://www.w3.org/1999/xlink";

    public static string Build(VectorDesignDocument document, bool repeatedPattern, bool includeFabric)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.Validate();
        XNamespace svg = SvgNamespace, xlink = XLinkNamespace;
        int columns = repeatedPattern ? 3 : 1, rows = repeatedPattern ? 3 : 1;
        int width = checked(document.Width * columns), height = checked(document.Height * rows);
        XDocument editable = XDocument.Parse(document.ToSvg(), LoadOptions.None);
        XElement sourceLayers = new(svg + "g", new XAttribute("id", "masterObjects"));
        foreach (XElement layer in editable.Root!.Elements(svg + "g")) sourceLayers.Add(new XElement(layer));
        var root = new XElement(svg + "svg",
            new XAttribute("version", "1.1"),
            new XAttribute(XNamespace.Xmlns + "xlink", XLinkNamespace),
            new XAttribute("width", width.ToString(CultureInfo.InvariantCulture) + "px"),
            new XAttribute("height", height.ToString(CultureInfo.InvariantCulture) + "px"),
            new XAttribute("viewBox", FormattableString.Invariant($"0 0 {width} {height}")));
        document.Studio.WriteSvgAttributes(root);
        root.SetAttributeValue("data-export-scope", repeatedPattern ? "pattern-3x3" : "tile");
        root.SetAttributeValue("data-tile-width", document.Width.ToString(CultureInfo.InvariantCulture));
        root.SetAttributeValue("data-tile-height", document.Height.ToString(CultureInfo.InvariantCulture));
        var defs = new XElement(svg + "defs",
            new XElement(svg + "clipPath", new XAttribute("id", "rapportClip"), new XElement(svg + "rect", new XAttribute("width", document.Width), new XAttribute("height", document.Height))),
            sourceLayers);
        if (includeFabric && document.Studio.FabricTexture != VectorFabricTexture.None) AddFabricPattern(defs, svg, document.Studio.FabricTexture);
        var wrappedTile = new XElement(svg + "g", new XAttribute("id", "wrappedTile"), new XAttribute("clip-path", "url(#rapportClip)"),
            new XElement(svg + "rect", new XAttribute("x", "0"), new XAttribute("y", "0"), new XAttribute("width", document.Width), new XAttribute("height", document.Height), new XAttribute("fill", document.Studio.BackgroundColor)));
        var wrapOffsets = from row in new[] { -1, 0, 1 } from column in new[] { -1, 0, 1 } select (column, row);
        foreach ((int column, int row) in wrapOffsets)
            wrappedTile.Add(Use(svg, xlink, "#masterObjects", column * document.Width, row * document.Height, 1, 1));
        if (includeFabric && document.Studio.FabricTexture != VectorFabricTexture.None)
            wrappedTile.Add(new XElement(svg + "rect", new XAttribute("id", "fabric-overlay"), new XAttribute("width", document.Width), new XAttribute("height", document.Height), new XAttribute("fill", "url(#jacquard-fabric)"), new XAttribute("opacity", document.Studio.FabricOpacity.ToString("0.########", CultureInfo.InvariantCulture))));
        defs.Add(wrappedTile);
        root.Add(defs);
        root.Add(new XElement(svg + "rect", new XAttribute("id", "export-background"), new XAttribute("width", width), new XAttribute("height", height), new XAttribute("fill", document.Studio.BackgroundColor)));
        IReadOnlyList<VectorTilePlacement> placements = repeatedPattern
            ? VectorStudioAlgorithms.RepeatPreviewPlacements(document.Studio.RepeatMode)
            : new[] { new VectorTilePlacement(0, 0, false, false, 0, 0) };
        double centerOffsetX = repeatedPattern && document.Studio.RepeatMode == VectorRepeatMode.Brick ? 2 : 1;
        double centerOffsetY = repeatedPattern && document.Studio.RepeatMode == VectorRepeatMode.HalfDrop ? 2 : 1;
        if (!repeatedPattern) centerOffsetX = centerOffsetY = 0;
        foreach (VectorTilePlacement placement in placements)
        {
            double x = (placement.X + centerOffsetX) * document.Width, y = (placement.Y + centerOffsetY) * document.Height;
            double sx = placement.FlipX ? -1 : 1, sy = placement.FlipY ? -1 : 1;
            double tx = x + (placement.FlipX ? document.Width : 0), ty = y + (placement.FlipY ? document.Height : 0);
            root.Add(Use(svg, xlink, "#wrappedTile", tx, ty, sx, sy));
        }
        string result = new XDocument(new XDeclaration("1.0", "utf-8", null), root).ToString(SaveOptions.DisableFormatting);
        if (Encoding.UTF8.GetByteCount(result) > ImageLoader.MaxFileBytes) throw new InvalidDataException("پرونده SVG خروجی بیش از سقف ۱۲۸ مگابایت است.");
        return result;
    }

    private static XElement Use(XNamespace svg, XNamespace xlink, string href, double x, double y, double scaleX, double scaleY)
    {
        string f(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
        return new XElement(svg + "use",
            new XAttribute("href", href), new XAttribute(xlink + "href", href),
            new XAttribute("transform", FormattableString.Invariant($"matrix({f(scaleX)} 0 0 {f(scaleY)} {f(x)} {f(y)})")));
    }

    private static void AddFabricPattern(XElement defs, XNamespace svg, VectorFabricTexture texture)
    {
        XElement pattern = new(svg + "pattern", new XAttribute("id", "jacquard-fabric"), new XAttribute("patternUnits", "userSpaceOnUse"), new XAttribute("width", "12"), new XAttribute("height", "12"));
        switch (texture)
        {
            case VectorFabricTexture.Linen:
                pattern.Add(new XElement(svg + "path", new XAttribute("d", "M0 2 H12 M0 8 H12"), new XAttribute("stroke", "#52606D"), new XAttribute("stroke-opacity", ".20"), new XAttribute("stroke-width", ".45")));
                pattern.Add(new XElement(svg + "path", new XAttribute("d", "M2 0 V12 M8 0 V12"), new XAttribute("stroke", "#FFFFFF"), new XAttribute("stroke-opacity", ".45"), new XAttribute("stroke-width", ".6")));
                break;
            case VectorFabricTexture.Silk:
                pattern.Add(new XElement(svg + "rect", new XAttribute("width", "12"), new XAttribute("height", "12"), new XAttribute("fill", "url(#jacquard-silk-gradient)")));
                pattern.Add(new XElement(svg + "path", new XAttribute("d", "M-3 12 L9 0 M3 12 L15 0"), new XAttribute("stroke", "#FFFFFF"), new XAttribute("stroke-opacity", ".32"), new XAttribute("stroke-width", "1.2")));
                defs.Add(new XElement(svg + "linearGradient", new XAttribute("id", "jacquard-silk-gradient"), new XAttribute("x1", "0"), new XAttribute("y1", "0"), new XAttribute("x2", "1"), new XAttribute("y2", "1"), new XAttribute("gradientUnits", "objectBoundingBox"),
                    new XElement(svg + "stop", new XAttribute("offset", "0"), new XAttribute("stop-color", "#FFFFFF"), new XAttribute("stop-opacity", ".32")),
                    new XElement(svg + "stop", new XAttribute("offset", ".5"), new XAttribute("stop-color", "#66727D"), new XAttribute("stop-opacity", ".08")),
                    new XElement(svg + "stop", new XAttribute("offset", "1"), new XAttribute("stop-color", "#FFFFFF"), new XAttribute("stop-opacity", ".24"))));
                break;
            case VectorFabricTexture.Twill:
                pattern.Add(new XElement(svg + "path", new XAttribute("d", "M-3 3 L3 -3 M0 12 L12 0 M9 15 L15 9"), new XAttribute("stroke", "#405366"), new XAttribute("stroke-opacity", ".24"), new XAttribute("stroke-width", "1.1")));
                pattern.Add(new XElement(svg + "path", new XAttribute("d", "M-1 5 L5 -1 M2 14 L14 2"), new XAttribute("stroke", "#FFFFFF"), new XAttribute("stroke-opacity", ".30"), new XAttribute("stroke-width", ".55")));
                break;
            case VectorFabricTexture.Crepe:
                foreach (int y in new[] { 2, 8 }) foreach (int x in new[] { 2, 8 })
                    pattern.Add(new XElement(svg + "circle", new XAttribute("cx", x), new XAttribute("cy", y), new XAttribute("r", ".75"), new XAttribute("fill", "#465461"), new XAttribute("fill-opacity", ".22")));
                break;
        }
        defs.Add(pattern);
    }
}

/// <summary>Fabric mockup viewport with repeat, woven texture, fold shadows and highlights.</summary>
internal sealed class VectorMockupSurface : FrameworkElement
{
    public VectorDesignDocument Document { get; set; } = new();
    public int ScalePercent { get; set; } = 40;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Color background = Application.Current?.FindResource("GraphBackground") is SolidColorBrush brush ? brush.Color : Color.FromRgb(29, 38, 50);
        dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (ActualWidth < 50 || ActualHeight < 50) return;
        var fabric = new Rect(26, 24, Math.Max(1, ActualWidth - 52), Math.Max(1, ActualHeight - 48));
        var shadow = new SolidColorBrush(Color.FromArgb(72, 0, 0, 0)); shadow.Freeze();
        dc.DrawRoundedRectangle(shadow, null, new Rect(fabric.X + 5, fabric.Y + 9, fabric.Width, fabric.Height), 16, 16);
        dc.PushClip(new RectangleGeometry(fabric));
        var pageBackground = new SolidColorBrush(VectorDesignDocument.ParseColor(Document.Studio.BackgroundColor));
        pageBackground.Freeze(); dc.DrawRectangle(pageBackground, null, fabric);
        if (Document.Studio.RepeatMode == VectorRepeatMode.Off)
        {
            double fitScale = Math.Min(fabric.Width / Document.Width, fabric.Height / Document.Height);
            double scale = fitScale * Math.Clamp(ScalePercent / 40.0, .3, 3);
            double x = (fabric.X + (fabric.Width - Document.Width * scale) / 2) / scale;
            double y = (fabric.Y + (fabric.Height - Document.Height * scale) / 2) / scale;
            dc.PushTransform(new ScaleTransform(scale, scale));
            VectorStudioRenderer.DrawTile(dc, Document, new VectorTilePlacement(x, y, false, false, 0, 0), includeFabric: true);
            dc.Pop();
        }
        else
        {
            double requestedScale = Math.Clamp(ScalePercent / 100.0, .12, 1.2);
            double scale = Math.Max(requestedScale,
                Math.Max(fabric.Width / (24.0 * Document.Width), fabric.Height / (16.0 * Document.Height)));
            dc.PushTransform(new ScaleTransform(scale, scale));
            double left = fabric.X / scale, top = fabric.Y / scale, right = (fabric.X + fabric.Width) / scale, bottom = (fabric.Y + fabric.Height) / scale;
            int firstColumn = (int)Math.Floor((left - Document.Width) / Document.Width), lastColumn = (int)Math.Ceiling((right + Document.Width) / Document.Width);
            int firstRow = (int)Math.Floor((top - Document.Height) / Document.Height), lastRow = (int)Math.Ceiling((bottom + Document.Height) / Document.Height);
            for (int row = firstRow; row <= lastRow; row++)
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    double x = left + column * Document.Width;
                    double y = top + row * Document.Height;
                    if (Document.Studio.RepeatMode == VectorRepeatMode.HalfDrop && Math.Abs(column) % 2 == 1) y += Document.Height / 2.0;
                    if (Document.Studio.RepeatMode == VectorRepeatMode.Brick && Math.Abs(row) % 2 == 1) x += Document.Width / 2.0;
                    bool flipX = Document.Studio.RepeatMode == VectorRepeatMode.Mirror && Math.Abs(column) % 2 == 1;
                    bool flipY = Document.Studio.RepeatMode == VectorRepeatMode.Mirror && Math.Abs(row) % 2 == 1;
                    VectorStudioRenderer.DrawTile(dc, Document, new VectorTilePlacement(x, y, flipX, flipY, column, row), includeFabric: true);
                }
            dc.Pop();
        }
        dc.Pop();
        var folds = new LinearGradientBrush
        {
            StartPoint = new Point(fabric.Left, fabric.Top), EndPoint = new Point(fabric.Right, fabric.Top), MappingMode = BrushMappingMode.Absolute,
            GradientStops = new GradientStopCollection
            {
                new(Color.FromArgb(65, 0, 0, 0), 0), new(Color.FromArgb(24, 255, 255, 255), .12),
                new(Color.FromArgb(38, 0, 0, 0), .23), new(Color.FromArgb(20, 255, 255, 255), .36),
                new(Color.FromArgb(58, 0, 0, 0), .49), new(Color.FromArgb(30, 255, 255, 255), .61),
                new(Color.FromArgb(48, 0, 0, 0), .75), new(Color.FromArgb(24, 255, 255, 255), .88),
                new(Color.FromArgb(62, 0, 0, 0), 1)
            }
        };
        folds.Freeze(); dc.DrawRectangle(folds, null, fabric);
        var verticalShade = new LinearGradientBrush(Color.FromArgb(54, 0, 0, 0), Colors.Transparent, new Point(0, 1), new Point(0, .35));
        verticalShade.Freeze(); dc.DrawRectangle(verticalShade, null, fabric);
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1);
        dc.DrawRoundedRectangle(null, edge, fabric, 16, 16);
        var caption = new FormattedText("پیش‌نمایش پارچه · چین و نور تقریبی", CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft, new Typeface("Vazirmatn"), 12, Brushes.White, 1.0);
        dc.DrawText(caption, new Point(fabric.Right - caption.Width - 12, fabric.Bottom - caption.Height - 10));
    }
}

internal sealed class VectorRuler : FrameworkElement
{
    public Orientation Orientation { get; set; }
    public double Zoom { get; set; } = 1;
    public double ScrollOffset { get; set; }
    public double PageInset { get; set; } = 43;
    public double TileOrigin { get; set; }
    public int DocumentLength { get; set; }
    public double PointerValue { get; set; } = double.NaN;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        SolidColorBrush background = AppBrush("GraphHeader", Color.FromRgb(244, 246, 250));
        SolidColorBrush tick = AppBrush("Muted", Color.FromRgb(112, 120, 135));
        SolidColorBrush accent = AppBrush("Accent", Color.FromRgb(44, 96, 246));
        dc.DrawRectangle(background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        double zoom = Math.Max(.05, Zoom), length = Orientation == Orientation.Horizontal ? ActualWidth : ActualHeight;
        double step = zoom < .55 ? 100 : 50;
        double visibleStart = (ScrollOffset - PageInset) / zoom - TileOrigin;
        double visibleEnd = (ScrollOffset + length - PageInset) / zoom - TileOrigin;
        double first = Math.Floor(visibleStart / step) * step;
        var pen = new Pen(tick, 1);
        for (double value = first; value <= visibleEnd + step; value += step)
        {
            double screen = PageInset + (value + TileOrigin) * zoom - ScrollOffset;
            if (Orientation == Orientation.Horizontal)
            {
                if (screen < 0 || screen > ActualWidth) continue;
                dc.DrawLine(pen, new Point(screen, ActualHeight), new Point(screen, ActualHeight - 7));
                var text = new FormattedText(value.ToString("0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Vazirmatn"), 9, tick, 1.0);
                dc.DrawText(text, new Point(screen + 2, 2));
                if (double.IsFinite(PointerValue) && Math.Abs(value - PointerValue) < step / 2)
                    dc.DrawLine(new Pen(accent, 1.5), new Point(screen, 0), new Point(screen, ActualHeight));
            }
            else
            {
                if (screen < 0 || screen > ActualHeight) continue;
                dc.DrawLine(pen, new Point(ActualWidth, screen), new Point(ActualWidth - 7, screen));
                var text = new FormattedText(value.ToString("0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Vazirmatn"), 9, tick, 1.0);
                dc.PushTransform(new RotateTransform(-90, 10, screen + 5));
                dc.DrawText(text, new Point(2, screen + 1));
                dc.Pop();
                if (double.IsFinite(PointerValue) && Math.Abs(value - PointerValue) < step / 2)
                    dc.DrawLine(new Pen(accent, 1.5), new Point(0, screen), new Point(ActualWidth, screen));
            }
        }
        dc.DrawLine(new Pen(AppBrush("Border", Color.FromRgb(210, 216, 225)), 1), Orientation == Orientation.Horizontal ? new Point(0, ActualHeight - .5) : new Point(ActualWidth - .5, 0), Orientation == Orientation.Horizontal ? new Point(ActualWidth, ActualHeight - .5) : new Point(ActualWidth - .5, ActualHeight));
    }

    private static SolidColorBrush AppBrush(string key, Color fallback) => Application.Current?.FindResource(key) as SolidColorBrush ?? new SolidColorBrush(fallback);
}
