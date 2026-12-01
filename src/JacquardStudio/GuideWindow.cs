using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace JacquardStudio;

/// <summary>Searchable offline Persian guide. Diagrams are schematic, not screenshots.</summary>
public sealed class GuideWindow : Window
{
    private static readonly Brush Ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#17343E"));
    private static readonly Brush Accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#087E70"));
    private static readonly Brush Pale = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E8F6F2"));
    private static readonly Brush Edge = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#84B9B0"));
    private sealed record GuideSection(string Title, string Body, FrameworkElement View, Button NavigationButton);

    private static readonly string[] Titles =
    {
        "شروع سریع", "بانک و طراحی بافت", "کناره", "فلوت‌گیری", "تحلیل تار", "پودگذاری (Box Motion)",
        "خروجی ماشین", "ذخیره پروژه و گزارش", "کلیدهای میان‌بر", "نصب و SmartScreen", "شبیه‌سازی پارچه",
        "بافت ترکیبی و نمای سه‌بعدی", "نمای سه‌بعدی نخ و ورودی فایل", "رندر بدون هموارسازی، PNG و نمایش رنگ",
        "تازه‌های مرحله ۲۲", "شبیه‌سازی پارچه با نمره و تراکم", "انتخاب ناحیه و پالت رنگ", "محیط ماژولی",
        "رابط گره‌ای و ساخت بافت", "ابزارهای گراف، برش، راپورت و گزارش", "واردکردن تصویر و پالت اولیه",
        "تنظیمات محیط ماژولی", "رضایت‌های فعال‌سازی جداگانه‌اند"
    };

    public GuideWindow(bool english)
    {
        Title = english ? "User guide (Persian)" : "راهنمای تصویری برنامه";
        Width = 1120; Height = 790; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FlowDirection = FlowDirection.RightToLeft;
        Background = (Brush)Application.Current.FindResource("AppBackground");

        var root = new Grid { Margin = new Thickness(16) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        Content = root;

        var navigationPanel = new DockPanel { Margin = new Thickness(0, 0, 12, 0), LastChildFill = true };
        var navigationHeader = new StackPanel { Margin = new Thickness(4, 4, 4, 10) };
        navigationHeader.Children.Add(new TextBlock { Text = "راهنمای تصویری ژاکارد استودیو", FontSize = 18, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        navigationHeader.Children.Add(new TextBlock { Text = "موضوع را انتخاب کنید یا در متن همهٔ بخش‌ها جست‌وجو کنید.", FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), Foreground = (Brush)Application.Current.FindResource("Muted") });
        var search = new TextBox { Padding = new Thickness(9, 7, 9, 7), MinHeight = 38, ToolTip = "جست‌وجو در عنوان و متن راهنما" };
        navigationHeader.Children.Add(search);
        DockPanel.SetDock(navigationHeader, Dock.Top);
        navigationPanel.Children.Add(navigationHeader);
        var navigation = new StackPanel();
        navigationPanel.Children.Add(new ScrollViewer { Content = navigation, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        root.Children.Add(navigationPanel);

        var article = new StackPanel { Margin = new Thickness(10, 0, 4, 14) };
        article.Children.Add(new TextBlock { Text = "راهنمای کاربردی برنامه", FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) });
        article.Children.Add(new TextBlock { Text = "راهنما آفلاین است و رفتار همین نسخه را توضیح می‌دهد. تصویرهای زیر شماتیک‌اند؛ محدودیت‌های دستگاه و فرمت را پیش از استفادهٔ صنعتی در نظر بگیرید.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 15), Foreground = (Brush)Application.Current.FindResource("Muted") });
        var empty = new TextBlock { Text = "موضوعی با این عبارت پیدا نشد.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 16, 8, 8), Visibility = Visibility.Collapsed };
        article.Children.Add(empty);
        var scroll = new ScrollViewer { Content = article, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroll, 1); root.Children.Add(scroll);

        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/JacquardStudio;component/Help.fa.txt", UriKind.Absolute)) ?? throw new InvalidOperationException("Guide resource is missing.");
        using var reader = new StreamReader(resource.Stream);
        string text = reader.ReadToEnd().Replace("\r\n", "\n");
        var sections = new List<GuideSection>();
        for (int i = 0; i < Titles.Length; i++)
        {
            string title = Titles[i];
            string marker = "\n" + title + "\n";
            int headingStart = text.IndexOf(marker, StringComparison.Ordinal);
            if (headingStart < 0) continue;
            int bodyStart = headingStart + marker.Length;
            int bodyEnd = text.Length;
            for (int next = i + 1; next < Titles.Length; next++)
            {
                int nextHeading = text.IndexOf("\n" + Titles[next] + "\n", bodyStart, StringComparison.Ordinal);
                if (nextHeading >= 0) { bodyEnd = nextHeading; break; }
            }
            string body = text[bodyStart..bodyEnd].Trim();
            var sectionContent = new StackPanel();
            sectionContent.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("Accent"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7) });
            sectionContent.Children.Add(Diagram(i));
            sectionContent.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 24, Margin = new Thickness(0, 10, 0, 0) });
            var view = new Border { Margin = new Thickness(0, 0, 0, 14), Padding = new Thickness(17), Background = (Brush)Application.Current.FindResource("Surface"), BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = sectionContent };
            var button = new Button { Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right }, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 2, 4, 2), Padding = new Thickness(9, 7, 9, 7), FontSize = 11, Tag = view };
            button.Click += (_, _) => view.BringIntoView();
            navigation.Children.Add(button);
            article.Children.Add(view);
            sections.Add(new GuideSection(title, body, view, button));
        }

        static string Normalize(string value) => value.Trim().ToLowerInvariant().Replace('ي', 'ی').Replace('ى', 'ی').Replace('ك', 'ک');
        void ApplySearch()
        {
            string query = Normalize(search.Text);
            int visible = 0;
            foreach (var section in sections)
            {
                bool match = query.Length == 0 || Normalize(section.Title + "\n" + section.Body).Contains(query, StringComparison.Ordinal);
                section.View.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                section.NavigationButton.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) visible++;
            }
            empty.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (visible == 0) scroll.ScrollToTop();
        }
        search.TextChanged += (_, _) => ApplySearch();
        ApplySearch();
    }

    private static FrameworkElement Diagram(int section)
    {
        var canvas = new Canvas { Width = 680, Height = 160, Background = Brushes.White, ClipToBounds = true, FlowDirection = FlowDirection.LeftToRight };
        void Box(double x, double y, double w, double h, string text, Brush? fill = null)
        {
            var b = new Border { Width = w, Height = h, Background = fill ?? Pale, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Child = new TextBlock { Text = text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Ink, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.RightToLeft } };
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y); canvas.Children.Add(b);
        }
        void Arrow(double x1, double y1, double x2, double y2)
        {
            var line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = Accent, StrokeThickness = 2 }; canvas.Children.Add(line);
            double angle = Math.Atan2(y2 - y1, x2 - x1), n = 8;
            var p = new Polygon { Fill = Accent, Points = new PointCollection { new(x2, y2), new(x2 - n * Math.Cos(angle - .45), y2 - n * Math.Sin(angle - .45)), new(x2 - n * Math.Cos(angle + .45), y2 - n * Math.Sin(angle + .45)) } }; canvas.Children.Add(p);
        }
        void Cells(double x, double y, int columns, int rows, Func<int,int,bool> black, double size = 20)
        {
            for (int r = 0; r < rows; r++) for (int c = 0; c < columns; c++)
            { var rect = new Rectangle { Width = size, Height = size, Fill = black(c,r) ? Brushes.Black : Brushes.White, Stroke = Edge, StrokeThickness = .6 }; Canvas.SetLeft(rect, x+c*size); Canvas.SetTop(rect, y+r*size); canvas.Children.Add(rect); }
        }
        switch (section)
        {
            case 0: Box(25, 50, 125, 55, "۱ · باز کردن\nتصویر یا پروژه"); Box(205, 50, 125, 55, "۲ · اندازه\nو رنگ"); Box(385, 50, 125, 55, "۳ · انتخاب\nبافت هر رنگ"); Box(555, 50, 100, 55, "۴ · ادامه\nمراحل"); Arrow(150,77,205,77); Arrow(330,77,385,77); Arrow(510,77,555,77); break;
            case 1: Cells(35,35,4,4,(x,y)=>(x<2)!=(y<2)); Box(160,45,130,55,"۱ · طراحی\nیا پاناما"); Box(350,45,130,55,"۲ · ذخیره\nدر بانک"); Box(540,45,110,55,"۳ · اختصاص\nبه رنگ"); Arrow(115,75,160,75); Arrow(290,75,350,75); Arrow(480,75,540,75); break;
            case 2: Box(25,45,115,60,"کناره چپ",Brushes.LightSteelBlue); Box(140,45,400,60,"طرح اصلی"); Box(540,45,115,60,"کناره راست",Brushes.LightSteelBlue); Arrow(82,130,82,108); Arrow(597,130,597,108); break;
            case 3: Cells(40,30,6,5,(x,y)=>(x+y)%2==0,18); Box(205,45,130,55,"۱ · حداقل طول\nو جهت"); Box(390,45,120,55,"۲ · بررسی"); Box(555,45,95,55,"۳ · اصلاح\nخودکار مرکز"); Arrow(335,73,390,73); Arrow(510,73,555,73); break;
            case 4: Box(30,42,150,65,"۱ · نقشه طرح\nو کناره"); Box(265,42,150,65,"۲ · محاسبه\nدرصدها"); Box(500,42,150,65,"۳ · نوار حرارتی\nو درصد هر تار"); Arrow(180,75,265,75); Arrow(415,75,500,75); break;
            case 5: Box(20,32,115,55,"۱ · ورود اعداد\nپیش‌نویس"); Box(185,32,115,55,"۲ · اعمال"); Box(350,32,140,55,"۳ · نقشه نهایی\nو خروجی"); Arrow(135,60,185,60); Arrow(300,60,350,60); Box(35,108,90,30,"پود ۱ تا ۳"); Box(160,108,115,30,"سفید ۴ تا ۱۱"); Box(310,108,120,30,"کناره ۱۲ تا ۱۹"); Box(465,108,165,30,"شروع طرح: ۲۰"); break;
            case 6: Box(30,45,150,55,"۱ · انتخاب JC5\nیا JC6"); Box(265,45,150,55,"۲ · نمایش قرمز\nو بررسی نقشه"); Box(500,45,150,55,"۳ · تبدیل\nو ذخیره"); Arrow(180,72,265,72); Arrow(415,72,500,72); break;
            case 7: Box(35,45,145,55,"Ctrl+S\nذخیره پروژه"); Box(265,45,145,55,"SAM\nتصویر و تنظیمات"); Box(495,45,145,55,"گزارش\nPDF و چاپ"); Arrow(180,72,265,72); Arrow(410,72,495,72); break;
            case 8: Box(30,45,130,55,"F1\nراهنما"); Box(195,45,130,55,"Ctrl+S\nذخیره"); Box(360,45,130,55,"Ctrl+Z\nبازگشت"); Box(525,45,130,55,"Alt+1…9\nمراحل"); break;
            case 10: Box(30,45,150,55,"۱ · نخ تار و پود"); Box(265,45,150,55,"۲ · بافت و سایه"); Box(500,45,150,55,"۳ · تصویر تقریبی"); Arrow(180,72,265,72); Arrow(415,72,500,72); break;
            case 11: Cells(30,25,5,4,(x,y)=>(x+y)%2==0,18); Box(150,45,140,55,"چند بافت\nترکیبی"); Box(345,45,140,55,"تقسیم بر اساس\nپود"); Box(535,45,120,55,"بازسازی\nنقشه"); Arrow(120,72,150,72); Arrow(290,72,345,72); Arrow(485,72,535,72); break;
            case 12: Box(25,45,145,55,"ورودی\nتصویر / SVG"); Box(205,45,145,55,"رندر و\nانتخاب صفحه"); Box(385,45,145,55,"پیش‌نمایش\nکنترل‌شده"); Box(555,45,105,55,"بررسی\nمحدودیت"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 13: Box(25,45,145,55,"منبع\nپیکسلی یا برداری"); Box(205,45,145,55,"اندازه / آلفا\nو نمونه‌برداری"); Box(385,45,145,55,"پالت\nمحدودشده"); Box(555,45,105,55,"خروجی\nجداگانه"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 14: Box(25,45,145,55,"بررسی ناحیه\nو رنگ"); Box(205,45,145,55,"تحلیل و\nنمونه‌برداری"); Box(385,45,145,55,"بازبینی\nتصویری"); Box(555,45,105,55,"تأیید\nکاربر"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 15: Box(25,45,145,55,"نمره و واحد\nنخ"); Box(205,45,145,55,"تراکم و\nچگالی مؤثر"); Box(385,45,145,55,"قطر تخمینی\nو هشدار"); Box(555,45,105,55,"نمایش\nتقریبی"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 16: Cells(25,35,5,4,(x,y)=>(x+y)%3==0,16); Box(145,45,145,55,"انتخاب\nناحیه / رنگ"); Box(330,45,145,55,"ادغام / قفل\n/ حذف"); Box(515,45,145,55,"جدول PNG\nجدا از نقشه"); Arrow(110,72,145,72); Arrow(290,72,330,72); Arrow(475,72,515,72); break;
            case 17: Box(25,45,145,55,"کتابخانه\nماژول‌ها"); Box(205,45,145,55,"اتصال\nورودی / خروجی"); Box(385,45,145,55,"اجرای\nشاخهٔ لازم"); Box(555,45,105,55,"بازبینی\nنتیجه"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 18: Box(25,45,145,55,"جست‌وجو و\nانتخاب گره"); Box(205,45,145,55,"اتصال سازگار\nو بدون چرخه"); Box(385,45,145,55,"تنظیم و\nاجرای گراف"); Box(555,45,105,55,"ذخیره\nپروژه"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 19: Box(25,45,145,55,"منبع و\nپارامترها"); Box(205,45,145,55,"برش / راپورت\nو گزارش"); Box(385,45,145,55,"پیش‌نمایش\nشاخه‌ها"); Box(555,45,105,55,"خروجی\nمجزا"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 20: Box(25,45,145,55,"فایل و\nصفحهٔ منبع"); Box(205,45,145,55,"اندازه و\nمحدودیت رنگ"); Box(385,45,145,55,"بازبینی\nپالت"); Box(555,45,105,55,"حفظ فایل\nاصلی"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 21: Box(25,45,145,55,"تم و\nکتابخانه"); Box(205,45,145,55,"گذرواژه و\nحریم خصوصی"); Box(385,45,145,55,"ثبت‌نام و\nاستعلام جدا"); Box(555,45,105,55,"بازبینی\nگزینه‌ها"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            case 22: Box(25,45,145,55,"استعلام\nکمینه"); Box(205,45,145,55,"ثبت درخواست\nبا رضایت"); Box(385,45,145,55,"گزارش کامل\nجداگانه"); Box(555,45,105,55,"لغو\nمستقل"); Arrow(170,72,205,72); Arrow(350,72,385,72); Arrow(530,72,555,72); break;
            default: Box(70,45,155,55,"دریافت از\nمنبع رسمی"); Box(260,45,155,55,"بررسی هش\nو ناشر"); Box(450,45,155,55,"نصب و\nارتقای نسخه"); Arrow(225,72,260,72); Arrow(415,72,450,72); break;
        }
        return new Border { Background = Brushes.White, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas } };
    }
}
