using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class GuideWindow : Window
{
    private sealed record GuideSection(string Heading, string Body);
    private sealed record GuideTopic(
        string Nav,
        string IconKey,
        string ColorKey,
        string Title,
        string Subtitle,
        string StageTitle,
        string[] Chips,
        GuideSection[] Sections,
        string Tip);

    private List<GuideTopic> _topics = [];
    private readonly List<Button> _navButtons = [];
    private int _current;

    public GuideWindow()
    {
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(900, workArea.Width - 32));
        Height = Math.Min(Height, Math.Max(600, workArea.Height - 32));
        ApplyLanguage();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
        BeginAnimation(OpacityProperty, fade);
    }

    private void ApplyLanguage()
    {
        var rtl = App.State.L.IsRtl;
        FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Title = rtl ? "الدليل التفاعلي — NITRO TAC" : "NITRO TAC — Interactive Guide";
        TitleText.Text = rtl ? "الدليل التفاعلي لـ NITRO TAC" : "NITRO TAC Interactive Guide";
        SubText.Text = rtl
            ? "شرح تفاعلي لكل شاشة وكل خيار — اختر موضوعاً من القائمة الجانبية."
            : "Interactive walkthrough of every screen and every control — pick a topic on the side.";
        Badge1.Text = rtl ? "غير تدخّلي 100%" : "100% Non-invasive";
        Badge2.Text = rtl ? "بدون حقن أو DLL" : "Zero injection / DLL hooking";
        Badge3.Text = rtl ? "موثّق وقابل للاستعادة" : "Verified & reversible";
        SafetyNote.Text = rtl
            ? "NITRO TAC لا يحقن في PUBG ولا يعدّل ملفات اللعبة إلا عبر تعديل Active.sav الاختياري التجريبي مع نسخة احتياطية وتحقق قراءة بعد التشغيل، ولا يستخدم تعريفات نواة ولا يعطّل Windows Security/Defender. لا يمكن لأي أداة ضمان «صفر حظر» مطلقاً؛ كل تعديل هنا عبر واجهات Windows وإعدادات GameLoop الرسمية."
            : "NITRO TAC never injects into PUBG; the only game-file edit is the optional experimental Active.sav patch (backup + verified post-launch read-back). It uses no kernel drivers and never disables Windows Security/Defender. No tool can guarantee zero bans absolutely; every change here uses official Windows APIs and GameLoop's own configuration.";
        GotItBtn.Content = rtl ? "حسناً، فهمت" : "Got it";
        PrevBtn.Content = rtl ? "السابق" : "Previous";
        NextBtn.Content = rtl ? "التالي" : "Next";
        TipLabel.Text = rtl ? "نصيحة" : "PRO TIP";
        NavTitle.Text = rtl ? "مواضيع الدليل" : "GUIDE TOPICS";
        StageHint.Text = rtl ? "معاينة حية" : "LIVE PREVIEW";

        _topics = rtl ? ArabicTopics() : EnglishTopics();
        NavSub.Text = rtl ? $"{_topics.Count} موضوعاً تفاعلياً" : $"{_topics.Count} interactive topics";
        BuildNav(rtl);
        ShowTopic(0);
    }

    private void BuildNav(bool rtl)
    {
        NavHost.Children.Clear();
        _navButtons.Clear();
        for (int i = 0; i < _topics.Count; i++)
        {
            var index = i;
            var item = new Grid();
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var number = new TextBlock
            {
                Text = $"{i + 1:00}",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Opacity = 0.62
            };
            number.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            item.Children.Add(number);

            var icon = new System.Windows.Shapes.Path
            {
                Data = FindGeometry(_topics[i].IconKey),
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                Fill = Brushes.Transparent,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0)
            };
            icon.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            Grid.SetColumn(icon, 1);
            item.Children.Add(icon);

            var label = new TextBlock
            {
                Text = _topics[i].Nav,
                FontSize = 12.2,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = FindBrush("TextBrush")
            };
            label.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            Grid.SetColumn(label, 2);
            item.Children.Add(label);

            var btn = new Button
            {
                Content = item,
                Tag = i,
                Style = (Style)FindResource("GuideNavButtonStyle"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = _topics[i].Title
            };
            btn.Click += (_, _) => ShowTopic(index);
            _navButtons.Add(btn);
            NavHost.Children.Add(btn);
        }
    }

    private void ShowTopic(int index)
    {
        if (index < 0 || index >= _topics.Count) return;
        _current = index;
        var topic = _topics[index];
        var accent = FindBrush(topic.ColorKey);
        var accentColor = accent is SolidColorBrush scb ? scb.Color : Colors.White;

        for (int i = 0; i < _navButtons.Count; i++)
        {
            var selected = i == index;
            var b = _navButtons[i];
            b.Background = selected
                ? new SolidColorBrush(Color.FromArgb(56, accentColor.R, accentColor.G, accentColor.B))
                : Brushes.Transparent;
            b.BorderBrush = selected ? accent : Brushes.Transparent;
            b.Foreground = selected ? accent : FindBrush("TextBrush");
            b.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }

        TopicTitle.Text = topic.Title;
        TopicTitle.Foreground = accent;
        TopicSubtitle.Text = topic.Subtitle;
        TopicCounter.Text = $"{index + 1:00} / {_topics.Count:00}";
        TopicCounter.Foreground = accent;
        TopicIcon.Data = FindGeometry(topic.IconKey);
        TopicIcon.Stroke = accent;
        TopicIconTile.Background = new SolidColorBrush(Color.FromArgb(38, accentColor.R, accentColor.G, accentColor.B));
        TopicIconTile.BorderBrush = accent;
        StageBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(110, accentColor.R, accentColor.G, accentColor.B));
        TipBorder.BorderBrush = accent;
        TipBorder.Background = new SolidColorBrush(Color.FromArgb(24, accentColor.R, accentColor.G, accentColor.B));
        TipText.Text = topic.Tip;
        PrevBtn.IsEnabled = index > 0;
        NextBtn.IsEnabled = index < _topics.Count - 1;

        BuildSections(topic, accent, accentColor);
        DrawStage(topic, accent, accentColor);
        SectionsScroll.ScrollToTop();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => SectionsScroll.ScrollToTop()));

        // Topic transition: quick rise + fade for the stage and the text.
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        StageCanvas.RenderTransform = new TranslateTransform(0, 8);
        StageCanvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
        ((TranslateTransform)StageCanvas.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        SectionsHost.RenderTransform = new TranslateTransform(0, 6);
        SectionsHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        ((TranslateTransform)SectionsHost.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
    }

    private void OnPrev(object sender, RoutedEventArgs e) => ShowTopic(_current - 1);

    private void OnNext(object sender, RoutedEventArgs e) => ShowTopic(_current + 1);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var rtl = App.State.L.IsRtl;
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Left:
                ShowTopic(_current + (rtl ? 1 : -1));
                e.Handled = true;
                break;
            case Key.Right:
                ShowTopic(_current + (rtl ? -1 : 1));
                e.Handled = true;
                break;
            case Key.PageUp:
                ShowTopic(_current - 1);
                e.Handled = true;
                break;
            case Key.PageDown:
                ShowTopic(_current + 1);
                e.Handled = true;
                break;
        }
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); }
        catch { }
    }

    private void BuildSections(GuideTopic topic, Brush accent, Color accentColor)
    {
        SectionsHost.Children.Clear();
        foreach (var section in topic.Sections)
        {
            var panel = new StackPanel();
            var headRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            headRow.Children.Add(new Border
            {
                Width = 4,
                Height = 14,
                CornerRadius = new CornerRadius(2),
                Background = accent,
                Margin = new Thickness(0, 1, 8, 0),
                VerticalAlignment = VerticalAlignment.Top
            });
            headRow.Children.Add(new TextBlock
            {
                Text = section.Heading,
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Foreground = accent,
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(headRow);
            panel.Children.Add(new TextBlock
            {
                Text = section.Body,
                FontSize = 12.2,
                Foreground = FindBrush("TextBrush"),
                Opacity = 0.9,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19.5,
                Margin = new Thickness(12, 0, 0, 0)
            });
            SectionsHost.Children.Add(new Border
            {
                Background = new LinearGradientBrush(
                    Color.FromArgb(34, accentColor.R, accentColor.G, accentColor.B),
                    Color.FromArgb(14, accentColor.R, accentColor.G, accentColor.B), 0),
                BorderBrush = new SolidColorBrush(Color.FromArgb(72, accentColor.R, accentColor.G, accentColor.B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 11),
                Margin = new Thickness(0, 0, 0, 8),
                Child = panel
            });
        }
    }

    private void DrawStage(GuideTopic topic, Brush accent, Color accentColor)
    {
        StageCanvas.Children.Clear();
        var rtl = App.State.L.IsRtl;

        // Soft back glow + isometric floor slab for depth.
        StageCanvas.Children.Add(new Ellipse
        {
            Width = 560,
            Height = 150,
            Fill = new SolidColorBrush(Color.FromArgb(34, accentColor.R, accentColor.G, accentColor.B)),
            IsHitTestVisible = false,
            Effect = new BlurEffect { Radius = 26 }
        });
        Canvas.SetLeft(StageCanvas.Children[0], 70);
        Canvas.SetTop(StageCanvas.Children[0], 44);

        var floor = new Polygon
        {
            Points = new PointCollection
            {
                new Point(95, 176), new Point(350, 90), new Point(605, 176), new Point(350, 236)
            },
            Fill = new LinearGradientBrush(
                Color.FromArgb(128, accentColor.R, accentColor.G, accentColor.B),
                Color.FromArgb(18, accentColor.R, accentColor.G, accentColor.B), 90),
            Stroke = new SolidColorBrush(Color.FromArgb(120, accentColor.R, accentColor.G, accentColor.B)),
            StrokeThickness = 1
        };
        StageCanvas.Children.Add(floor);

        // Two translucent panels stacked behind the main mockup (2.5D layers).
        AddLayerPanel(122, 34, 456, 156, accentColor, 26);
        AddLayerPanel(146, 24, 408, 164, accentColor, 40);

        // Main mockup screen with a subtle tilt and shadow.
        var screen = new Border
        {
            Width = 344,
            Height = 174,
            CornerRadius = new CornerRadius(11),
            Background = new LinearGradientBrush(Color.FromRgb(9, 38, 32), Color.FromRgb(4, 13, 15), 90),
            BorderBrush = accent,
            BorderThickness = new Thickness(1.4),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 8, Opacity = 0.55, Color = Colors.Black },
            RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(1, 1), new RotateTransform(-1.2) }
            }
        };
        Canvas.SetLeft(screen, 178);
        Canvas.SetTop(screen, 18);

        var screenContent = new StackPanel { Margin = new Thickness(12, 9, 12, 8) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
        bar.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = accent, Margin = new Thickness(0, 1, 6, 0) });
        bar.Children.Add(new TextBlock { Text = topic.StageTitle, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = accent, TextTrimming = TextTrimming.CharacterEllipsis });
        screenContent.Children.Add(bar);

        // Skeleton UI rows + highlighted control hint.
        for (int r = 0; r < 3; r++)
        {
            var row = new UniformGrid { Columns = 3, Height = 25, Margin = new Thickness(0, 0, 0, 5) };
            for (int c = 0; c < 3; c++)
            {
                var on = (r + c) % 3 == 0;
                row.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(0, 0, 6, 0),
                    Background = new SolidColorBrush(on
                        ? Color.FromArgb(120, accentColor.R, accentColor.G, accentColor.B)
                        : Color.FromArgb(46, 148, 163, 184)),
                    BorderBrush = new SolidColorBrush(on
                        ? Color.FromArgb(220, accentColor.R, accentColor.G, accentColor.B)
                        : Color.FromArgb(60, 148, 163, 184)),
                    BorderThickness = new Thickness(1),
                    Child = new Border
                    {
                        Height = 4,
                        Width = 34,
                        CornerRadius = new CornerRadius(2),
                        Background = new SolidColorBrush(on ? accentColor : Color.FromArgb(120, 148, 163, 184)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });
            }
            screenContent.Children.Add(row);
        }
        var cta = new Border
        {
            Height = 26,
            Width = 138,
            CornerRadius = new CornerRadius(6),
            Background = new LinearGradientBrush(
                Color.FromArgb(235, accentColor.R, accentColor.G, accentColor.B),
                Color.FromArgb(190, accentColor.R, accentColor.G, accentColor.B), 0),
            HorizontalAlignment = rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = rtl ? "تطبيق التحسين" : "Apply optimization",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(4, 18, 16)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        screenContent.Children.Add(cta);
        screen.Child = screenContent;
        StageCanvas.Children.Add(screen);

        // Floating 2.5D callout cards connected to the mockup.
        var positions = new (double X, double Y, double Delay)[]
        {
            (12, 20, 0.0), (524, 20, 0.35), (12, 126, 0.6), (524, 126, 0.9)
        };
        var anchors = new (double X1, double Y1, double X2, double Y2)[]
        {
            (176, 52, 182, 58), (524, 52, 518, 58), (176, 154, 182, 146), (524, 154, 518, 146)
        };
        for (int i = 0; i < Math.Min(4, topic.Chips.Length); i++)
        {
            var p = positions[i];
            var a = anchors[i];
            var line = new Line
            {
                X1 = a.X1, Y1 = a.Y1, X2 = a.X2, Y2 = a.Y2,
                Stroke = accent,
                StrokeThickness = 1.1,
                StrokeDashArray = new DoubleCollection { 3, 3 },
                Opacity = 0.65
            };
            StageCanvas.Children.Add(line);

            var card = BuildCalloutCard(i + 1, topic.Chips[i], accent, accentColor, rtl);
            Canvas.SetLeft(card, p.X);
            Canvas.SetTop(card, p.Y);
            var tf = new TranslateTransform(0, 0);
            card.RenderTransform = tf;
            var bob = new DoubleAnimation(0, -6, TimeSpan.FromMilliseconds(1500))
            {
                BeginTime = TimeSpan.FromSeconds(p.Delay),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            tf.BeginAnimation(TranslateTransform.YProperty, bob);
            StageCanvas.Children.Add(card);
        }
    }

    private void AddLayerPanel(double left, double top, double width, double height, Color accentColor, byte alpha)
    {
        var layer = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(alpha, accentColor.R, accentColor.G, accentColor.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, alpha * 2), accentColor.R, accentColor.G, accentColor.B)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(layer, left);
        Canvas.SetTop(layer, top);
        StageCanvas.Children.Add(layer);
    }

    private Border BuildCalloutCard(int number, string text, Brush accent, Color accentColor, bool rtl)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var num = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = accent,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = number.ToString(),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(4, 18, 16)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        grid.Children.Add(num);
        var label = new TextBlock
        {
            Text = text,
            FontSize = 10.3,
            FontWeight = FontWeights.SemiBold,
            Foreground = FindBrush("TextBrush"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 14
        };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        return new Border
        {
            Width = 166,
            MinHeight = 50,
            CornerRadius = new CornerRadius(9),
            Background = new LinearGradientBrush(
                Color.FromArgb(242, 9, 32, 27),
                Color.FromArgb(242, 4, 17, 15), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(185, accentColor.R, accentColor.G, accentColor.B)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 8),
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            Child = grid,
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        };
    }

    private Brush FindBrush(string key) =>
        TryFindResource(key) as Brush
        ?? Application.Current?.TryFindResource(key) as Brush
        ?? Brushes.White;

    private Geometry? FindGeometry(string key) =>
        TryFindResource(key) as Geometry
        ?? Application.Current?.TryFindResource(key) as Geometry;

    private static GuideSection S(string heading, string body) => new(heading, body);

    private static List<GuideTopic> EnglishTopics() =>
    [
        new("Home", "IconHome", "AccentBrightBrush",
            "Home — Live Dashboard",
            "The first screen: real hardware telemetry, GameLoop detection, recommended profile and Session Guard status.",
            "HOME DASHBOARD",
            ["Live CPU / RAM / GPU telemetry", "60-second history chart", "Recommended starting profile", "Session Guard status & quick launch"],
            [
                S("Live telemetry & chart", "CPU, RAM and GPU usage are read from Windows performance counters once per second and drawn as a smooth 60-second chart. Nothing is uploaded — everything stays local."),
                S("GameLoop detection & recommendation", "NITRO TAC detects the newest GameLoop install folder and shows running process count in the top bar. The recommended profile is chosen from your RAM and logical cores (for example 1080p Balanced on 8 GB, 2K Crisp on 24 GB / 12+ threads)."),
                S("Quick launch & Session Guard", "Launch cards start PUBG Mobile (Global), Flash/Lite or CODM through GameLoop's launcher. The Session Guard badge shows whether Boost Lab tuning is active and restores original Windows settings when stopped."),
                S("Top bar actions", "Close GameLoop performs a complete shutdown (UI processes, helpers, renderer, ADB tools and the GameLoop service) and verifies nothing remains. Clear cache opens the safe cache cleanup, System monitor returns here, Create log exports a diagnostic TXT/JSON report, and the language button switches EN/AR instantly. The X button hides NITRO TAC to the system tray near the clock so it keeps running in the background — double-click the tray icon to reopen it (see the Background & Tray topic).")
            ],
            "Edits you stage on Display, Device or Engine never apply until you press the bottom Apply optimization button."),
        new("Unified Apply", "IconCrown", "GoldBrush",
            "Bottom Bar — Apply optimization & Launch",
            "One single Apply for every screen: preview first, then close → write → verify → relaunch.",
            "APPLY PIPELINE",
            ["Live preview of every staged change", "Full GameLoop close + automatic relaunch", "Read-back verification of every write", "Queued PUBG patch when GameLoop is closed"],
            [
                S("Preview before writing", "Every edit on Display (Game, Engine, Window, Overlay), Device and Engine allocation is staged. The Live Preview card lists each change as saved value → new value, and Apply optimization shows a final review with compatibility warnings before touching anything."),
                S("When GameLoop is running", "Apply closes GameLoop completely (processes + Windows service), writes registry + Configs.db and read-back verifies them, applies CPU/RAM allocation, applies Boost Lab session tuning when enabled, writes the Window keymap, then relaunches PUBG if it was running (or restarts GameLoop)."),
                S("PUBG GRAPHICS over ADB", "When Match quality and Match frame rate are concrete and the opt-in toggle is on, Apply stops PUBG, backs up Active.sav, patches the four known IntProperty values in place, runs adb sync, reads the bytes back, relaunches PUBG and re-reads the save. If the post-launch read does not confirm persistence, the result is reported as NOT applied."),
                S("When GameLoop is closed", "Settings are written immediately. Any PUBG GRAPHICS patch is queued and runs when you press Launch PUBG Mobile: launch → wait for the ADB bridge → backup → patch → sync → read-back → relaunch → re-read."),
                S("Honest verification", "Emulator logs are never treated as proof of HDR or 120 FPS. Always confirm the final result visually in PUBG → Settings → Graphics.")
            ],
            "If GameLoop refuses to close, approve the Windows UAC prompt and press Apply again — settings are not written while any GameLoop process remains."),
        new("Display · Game", "IconDisplay", "TealBrush",
            "Display & Graphics → Game tab",
            "Resolution, clarity gear, FPS cap, emulator graphics, PUBG in-game targets and quick presets.",
            "DISPLAY · GAME",
            ["Resolution tiles + GPU compatibility", "Clarity gear auto / manual override", "Emulator graphics & FPS cap", "PUBG Match/Lobby targets + Active.sav"],
            [
                S("Resolution", "Three real GameLoop gaming-resolution options: SD 720P, HD 1080P and Ultra HD 2K. Ultra HD 2K is blocked on GPUs GameLoop does not list (NVIDIA GTX 1060 or higher) and warns when the Rendering API is not Vulkan."),
                S("GameLoop Quality (clarity gear)", "Follows the resolution automatically by default (Auto). A manual override is possible for 4K/2K/1080p/900p/720p but is clearly flagged; clicking a resolution tile resets the override to Auto so a 2K tile never leaves a stale duplicate warning. The monitor cap still applies — GameLoop clamps clarity to your desktop maximum and logs the cap."),
                S("Emulator graphics & FPS cap", "The 2×2 tiles write GameLoop's own per-game profile (Auto / Smooth / Balanced / HD) to Configs.db. GameLoop FPS cap sets the emulator frame limit (30/60/90/120). These are emulator-side only and never change PUBG's in-game settings."),
                S("PUBG GRAPHICS (Match / Lobby)", "Choose PUBG's own quality and frame rate for Match and Lobby (Lobby Auto falls back to Match). Read from PUBG reads the current Active.sav values. The experimental in-game apply toggle is opt-in; HDR / Ultra HDR / 120 FPS rendering can only be confirmed visually inside PUBG."),
                S("Quick presets", "Competitive, Balanced, Cinematic and Ultra stage a verified mix of resolution, emulator graphics and PUBG targets for review — no 4K preset is offered in quick presets, and engine settings are never touched.")
            ],
            "If Ultra HD 2K is greyed out, check the detected GPU text — the limit comes from GameLoop's own requirements, not from NITRO TAC."),
        new("Display · Engine", "IconBoost", "TealBrush",
            "Display & Graphics → Engine tab",
            "Rendering API, anti-aliasing, DPI, GPU/Windows rendering options and CPU/RAM allocation.",
            "DISPLAY · ENGINE",
            ["Rendering API: Auto / OpenGL+ / Vulkan", "Anti-aliasing & DPI (120–480)", "GPU & Windows rendering switches", "CPU cores & RAM allocation"],
            [
                S("Rendering API & anti-aliasing", "GameLoop 7 has no DirectX option: choose Auto, OpenGL+ or Vulkan. Anti-aliasing offers 0, 2 or 4. All are written to GameLoop's registry/database and read-back verified."),
                S("DPI", "Sets the emulator display density (120–480 DPI). Higher values give sharper text and UI in Android but cost GPU time; 240 is a balanced default and 320+ suits 2K."),
                S("GPU & Windows rendering", "Windows high-performance GPU preference (DirectX UserGpuPreferences), GameLoop Render Optimization, Local Shader Cache, and Disable Fullscreen Optimizations. Each switch maps to a real registry value that Apply writes and verifies."),
                S("CPU & memory allocation", "Choose logical CPU cores and RAM for the emulator. Warnings appear when you leave fewer than 2 cores or less than 4 GB for Windows. Reset returns to the saved device allocation; changes are staged into the unified Apply and written during Apply."),
                S("No duplicated session tuning", "Engine process priority, CPU affinity masks, power plan and EcoQoS tuning are intentionally not here — they live in Boost Lab so each setting has exactly one owner.")
            ],
            "If the GPU or display mode changes and GameLoop looks blurry, re-apply DPI and run Apply optimization so the emulator restarts with the new values."),
        new("Display · Window", "IconCrosshair", "VioletBrush",
            "Display & Graphics → Window tab",
            "Game perspective / screen aspect, independent from resolution, with an adaptive keymap preview.",
            "DISPLAY · WINDOW",
            ["Auto + 5 aspect cards", "20 ready sizes grouped by device type", "Manual width × height", "Adaptive keymap preview"],
            [
                S("Aspect cards", "Auto picks the recommended aspect for your Device profile (16:9 for phones, 16:10 for tablets). Manual aspect cards cover 4:3, 16:10, 16:9, 21:9 and 3:2; unsupported aspects show a warning that GameLoop has no matching preset."),
                S("Ready sizes", "Twenty ready resolutions are grouped into iPad, Normal and Competitive sections. Selecting a size writes both the size and the matching perspective to WindowSelection, independent of the render resolution in Game."),
                S("Manual size", "Enter any width 800–3840 and height 576–2160 and press Use manual size. Invalid input is rejected with a message and leaves the previous selection intact."),
                S("Keymap preview", "The preview frame shows the selected aspect with the 59-button GL FINAL layout that auto-follows the Window choice. Buttons can be dragged and edited in Mouse & Keys — use the Edit buttons button. If keymap auto-apply is off, the preview notes that Apply will not write the layout.")
            ],
            "Changing Window never changes render resolution or FPS — they are independent by design."),
        new("Overlay", "IconGauge", "GoldBrush",
            "Display & Graphics → Overlay tab",
            "A floating, draggable NITRO TAC HUD with zero game injection.",
            "HUD OVERLAY",
            ["Draggable live HUD", "Opacity 30–100%", "Size 50–200%", "Zero DLL hooking"],
            [
                S("Show live HUD", "Toggles a floating window on top of the desktop showing CPU, RAM and Session Guard status. Drag it anywhere; it is a normal Windows topmost window."),
                S("Opacity & size", "Opacity ranges 30–100% and size 50–200%, applied immediately to the overlay window."),
                S("Honest scope", "The overlay reads Windows counters only — it never injects into PUBG or GameLoop, reads no game memory and draws no in-game ESP/data.")
            ],
            "Place the HUD on a second monitor or a corner so it does not cover touch controls."),
        new("Device", "IconDevice", "VioletBrush",
            "Device — Certified models & custom entry",
            "The Android identity GameLoop reports: real documented specs, or your own exact identifiers.",
            "DEVICE PROFILE",
            ["Current device specs & allocation", "6 certified models with real notes", "Custom manufacturer / model / board", "Saved custom profiles + Undo"],
            [
                S("Current device card", "Shows the saved device's manufacturer, model, board, chipset, physical core/RAM specs, spec note and current emulator allocation (cores / MB)."),
                S("Certified models", "Six models with publicly documented identifiers: REDMAGIC 9 Pro (NX769J), ASUS ROG Phone 6, Galaxy S24 Ultra (SM-S928U), OnePlus 12 (CPH2581), ROG Phone 8 Pro and Galaxy Tab S9 Ultra (SM-X910). Each lists the real model number, board, chipset and physical specs, plus a note when regional variants differ."),
                S("Custom device", "Enter Manufacturer, Model and Board (required, from ro.product.*), plus optional display name, chipset and spec note. Copy from any card pre-fills the form. Saved custom devices are stored locally in custom_devices.json, can be re-selected, and can be deleted."),
                S("Allocation moved to Engine", "CPU/RAM sliders live in Display → Engine. A new device brings its recommended allocation as a starting point; adjust it in Engine and press Apply optimization so allocation and device identity are written together."),
                S("Apply, Refresh, Undo", "Apply device writes the identity and allocation to GameLoop's registry and Configs.db with read-back. Undo truly re-applies the previous device profile. Host hardware shortcuts open Windows graphics and display settings.")
            ],
            "For an Exynos Galaxy S24 international variant, use Add a custom device instead of the US Snapdragon certified entry."),
        new("Mouse & Keys", "IconGamingMouse", "TealBrush",
            "Mouse & Keys — pointer and keymap alignment",
            "Real Windows pointer tuning and a verified keymap import into GameLoop's Configs.db.",
            "MOUSE & KEYS",
            ["Pointer speed 1–20 + acceleration", "Keymap profile per Window aspect", "Verified import with backup", "Drag-and-drop binding editor"],
            [
                S("Windows pointer", "Sets the real Windows pointer speed (1–20) and can disable Enhance Pointer Precision (acceleration). Values are written through official Windows APIs."),
                S("Keymap profiles", "Each Window layout maps to a keymap profile. The 59-button GL FINAL layout auto-follows the Window tab choice; you can also activate GameLoop's official Smart Key Layout."),
                S("Editor", "Drag buttons on the HUD canvas to reposition them, add or remove pins, and save the profile. Percent-based coordinates keep bindings aligned when the Window size changes."),
                S("Import to GameLoop", "Import writes the layout into Configs.db after asking GameLoop to close, keeps a one-time .nitrotac.bak backup and read-back verifies the written rows. Auto-apply during Apply optimization can be disabled here.")
            ],
            "Edit bindings here, preview them in Display → Window — the preview updates automatically."),
        new("Boost Lab", "IconBoost", "GoldBrush",
            "Boost Lab — frame stability & Session Guard",
            "The single home for priority, affinity, power plan, diagnostics and reversible session tuning.",
            "BOOST LAB",
            ["Low Input Delay preset", "Read-only frame stability analysis", "Priority / affinity / power plan / EcoQoS", "Cache cleaner + Session Guard log"],
            [
                S("Low Input Delay", "Stages and applies the 1080p Smooth 120 FPS profile through the unified pipeline and sets engine priority to Above Normal. It never changes Device identity."),
                S("Frame stability diagnostics", "Analyze checks free RAM, active power plan, monitor refresh rate, Windows Game Mode, Game DVR capture, whether the system drive is an HDD or SSD (via seek-penalty query), GameLoop process count and the top background memory consumers. It also flags running OBS/Discord/Chrome when the matching friendly mode is off."),
                S("Read-only & honest limits", "Diagnostics never change Windows Security, never add Defender exclusions, never disable antivirus and never end background apps on their own. Temperatures need a kernel driver, which NITRO TAC does not install or read."),
                S("Session tuning", "Session power plan lets you pick High Performance or Ultimate Performance — an installed Ultimate plan is detected once and reused (NITRO TAC never creates duplicate power plans), missing High Performance falls back to the installed Ultimate plan, and the original plan is restored when Session Guard stops. Other options: apply session settings with optimization, prevent power throttling (EcoQoS anti-throttling), disable mouse acceleration for the session, engine priority (Normal / Above Normal / High), optional logical CPU mask such as 0-3, 6, and OBS-friendly mode. Tune running engines starts Session Guard; Restore session settings undoes every change; Session Guard updates already-running GameLoop processes and keeps a crash-safe journal."),
                S("Cache cleaner & log", "Scan and clean GameLoop caches, %TEMP% and Windows Temp. Prefetch is intentionally never touched. The Session Guard log lists every action with timestamps.")
            ],
            "OBS / Discord / Chrome friendly modes and Windows Game Mode toggles live in Health & Setup to avoid duplicate switches."),
        new("Network", "IconNetwork", "TealBrush",
            "Network — local latency checks",
            "Adapter summary, on-demand ICMP probes and DNS cache flush — fully offline by default.",
            "NETWORK",
            ["Active adapter summary", "ICMP probes only on click", "DNS resolver cache flush", "No background traffic"],
            [
                S("Adapter summary", "Shows the active Windows network adapter, link speed and local addressing."),
                S("Latency probes", "ICMP pings run only when you press a test button, never in the background. Results are informational — NITRO TAC does not change routing, DNS servers or firewall rules."),
                S("DNS flush", "Flushes the Windows DNS resolver cache through the official command; it does not modify hosts or DNS configuration.")
            ],
            "If ping is high, fix the network path first — no optimizer can lower physical latency."),
        new("Storage", "IconCheck", "AccentBrightBrush",
            "Storage — verified game data backups",
            "SHA-256 verified backups of game resource folders with manifest and fast restore.",
            "STORAGE BACKUP",
            ["SHA-256 per-file manifest", "Integrity verification", "Overlap & free-space checks", "Fast import / restore"],
            [
                S("Create backup", "Copies game resource folders and writes a manifest containing SHA-256 hashes, sizes and relative paths for every file."),
                S("Verify", "Re-hashes files against the manifest and reports any modified or missing file."),
                S("Restore / fast import", "Checks overlapping files and free disk space before copying, then verifies hashes after restore. Backups stay on your own drives.")
            ],
            "Keep at least the free space of the backed-up folder plus 10% before restoring."),
        new("PC Check", "IconCrown", "GoldBrush",
            "PC Check — 13-point readiness scan",
            "A weighted 0–100 score with exportable TXT/JSON reports.",
            "PC CHECK",
            ["13 readiness checks", "Weighted 0–100 score", "TXT / JSON export", "Read-only diagnostics"],
            [
                S("What is checked", "CPU, RAM, free disk, GPU, driver/GameLoop presence, virtualization support, power plan, Windows version, running GameLoop processes and other readiness points — all read-only."),
                S("Score & reports", "Each check has a weight and the total is normalized to 0–100. From the top bar Create log exports a timestamped diagnostic report to the NITRO TAC data folder."),
                S("No silent fixes", "PC Check reports findings only. Fixes are always explicit actions you take in other screens or Windows settings.")
            ],
            "Run PC Check before applying aggressive 2K or 4K settings to see which component limits you."),
        new("Health & Setup", "IconCrown", "AccentBrightBrush",
            "Health & Setup — shortcuts, language, tray & app modes",
            "Guide, desktop shortcut, language, system tray behavior, while-you-play modes, GameLoop path and startup control.",
            "HEALTH & SETUP",
            ["Quick start guide button", "PUBG desktop shortcut", "Language EN / AR + system tray", "Install path, auto-start, backup"],
            [
                S("Shortcuts & language", "Open guide reopens this window. Create PUBG MOBILE shortcut makes a Desktop shortcut that launches the game directly without the GameLoop Market UI. Language switches English (LTR) / العربية (RTL) instantly. Keep in system tray on X controls whether the X button hides NITRO TAC to the tray (default) or closes it — see the Background & Tray topic for the full tray flow."),
                S("While you play (all free)", "OBS Mode, Discord Mode and Chrome Mode keep those apps at Normal priority while Session Guard is active so they do not starve the emulator."),
                S("GameLoop installation", "Shows or overrides the GameLoop folder (Locate GameLoop.exe) and refreshes detection. Useful when GameLoop is installed on another drive."),
                S("Startup & backup", "Block GameLoop auto-start prevents GameLoop from launching with Windows. Auto-backup before applying changes keeps a registry/Configs.db backup before each Apply.")
            ],
            "Saved settings are stored in %APPDATA%\\NITRO_TAC; Open App Data Folder jumps there."),
        new("Background & Tray", "IconRocket", "TealBrush",
            "Background Mode & System Tray",
            "NITRO TAC keeps working when the window is hidden — how to bring it back, use the tray menu, or exit completely.",
            "SYSTEM TRAY",
            ["X hides to tray — it does not quit", "Balloon tip says it is still running", "Double-click tray icon to restore", "Tray menu: Open / PC Check / Boost / Exit"],
            [
                S("Pressing X hides instead of quitting", "When Keep in system tray on X is enabled (the default), the X button hides NITRO TAC to the system tray near the clock. The process keeps running, so an active Session Guard session keeps tuning GameLoop and restoring your original Windows settings when stopped — nothing is lost. The app can also start hidden in the tray with NitroTac.exe --tray."),
                S("Balloon reminder & restoring the window", "The first time the window hides, a balloon tip says NITRO TAC is still running in the background. Double-click the NITRO TAC tray icon to bring the window back. Opening the app again while it is running shows the single-instance message and keeps the existing window or tray icon."),
                S("Tray right-click menu", "Right-click the tray icon for Open NITRO TAC, PC Check, Boost Lab / Session Guard and Exit NITRO TAC. PC Check and Boost Lab restore the window directly on that screen."),
                S("Exiting completely", "Choose Exit NITRO TAC from the tray menu. If Session Guard is running, NITRO TAC restores your original Windows settings first, removes the tray icon and then exits completely."),
                S("If you prefer X to close", "Turn off Keep in system tray on X in Health & Setup. X then closes the window normally instead of hiding it; launching NITRO TAC again from the Desktop or Start menu starts a fresh instance.")
            ],
            "The tray icon is your always-available handle — even while hidden, PC Check and Boost Lab are one right-click away.")
    ];

    private static List<GuideTopic> ArabicTopics() =>
    [
        new("الرئيسية", "IconHome", "AccentBrightBrush",
            "الرئيسية — اللوحة الحية",
            "أول شاشة: قياسات عتاد حقيقية، اكتشاف GameLoop، الملف المقترح وحالة حارس الجلسة.",
            "لوحة الرئيسية",
            ["قياسات CPU / RAM / GPU حية", "مخطط آخر 60 ثانية", "ملف بدء مقترح لجهازك", "حالة حارس الجلسة والتشغيل السريع"],
            [
                S("القياسات والمخطط", "تُقرأ نسب المعالج والذاكرة وبطاقة الرسوميات من عدادات Windows مرة كل ثانية وتُرسم في مخطط ناعم لآخر 60 ثانية. لا يُرسل شيء إلى الإنترنت."),
                S("اكتشاف GameLoop والاقتراح", "تكتشف الأداة أحدث مجلد تثبيت لـ GameLoop وتعرض عدد العمليات النشطة في الشريط العلوي. يُختار الملف المقترح حسب الذاكرة والأنوية (مثلاً 1080p Balanced على 8 GB و2K Crisp على 24 GB / 12+ خيطاً)."),
                S("التشغيل السريع وحارس الجلسة", "بطاقات التشغيل تبدأ PUBG Mobile (Global) أو Flash/Lite أو CODM عبر مشغّل GameLoop. شارة حارس الجلسة تعرض هل الضبط نشط؛ وعند إيقافه تُستعاد إعدادات Windows الأصلية."),
                S("أزرار الشريط العلوي", "إغلاق GameLoop يغلق كل شيء بالكامل (العمليات والمساعدات والمصيّر وأدوات ADB وخدمة GameLoop) ويتحقق من عدم بقاء شيء. مسح الكاش يفتح التنظيف الآمن، مراقبة النظام تعود هنا، إنشاء سجل يصدّر تقرير TXT/JSON، وزر اللغة يبدّل عربي/إنجليزي فوراً. زر X يخفي NITRO TAC إلى علبة النظام بجانب الساعة لتستمر بالعمل في الخلفية — انقر مرتين على أيقونة العلبة لإعادة فتحها (راجع موضوع الخلفية وعلبة النظام).")
            ],
            "أي تعديل تجهّزه في Display أو Device أو Engine لا يُطبَّق إلا عند الضغط على زر Apply optimization في الأسفل."),
        new("التطبيق الموحّد", "IconCrown", "GoldBrush",
            "الشريط السفلي — Apply optimization و Launch",
            "زر تطبيق واحد لكل الشاشات: معاينة أولاً، ثم إغلاق ← كتابة ← تحقق ← إعادة تشغيل.",
            "مسار التطبيق",
            ["معاينة حية لكل تغيير مجهّز", "إغلاق كامل ثم إعادة تشغيل تلقائية", "تحقق بالقراءة العكسية لكل كتابة", "تعديل PUBG مجدول إن كان المحاكي مغلقاً"],
            [
                S("المعاينة قبل الكتابة", "كل تعديل في Display (Game وEngine وWindow وOverlay) وDevice وتخصيص CPU/RAM يُجهَّز. بطاقة Live Preview تعرض القيمة المحفوظة ← القيمة الجديدة، وزر Apply يعرض مراجعة نهائية مع التحذيرات قبل لمس أي شيء."),
                S("عندما يكون GameLoop يعمل", "يغلق Apply المحاكي بالكامل (العمليات + خدمة Windows)، يكتب الريجستري وConfigs.db ويتحقق منها بالقراءة العكسية، يطبّق تخصيص CPU/RAM، يطبّق ضبط جلسة Boost Lab إن كان مفعّلاً، يكتب مخطط Window، ثم يعيد تشغيل PUBG إن كان يعمل أو يعيد تشغيل GameLoop."),
                S("PUBG GRAPHICS عبر ADB", "عندما تكون جودة وإطارات Match محددة والخيار الاختياري التجريبي مفعّلاً، يوقف Apply اللعبة، ينسخ Active.sav احتياطياً، يعدّل القيم الأربع المعروفة في مكانها، ينفّذ adb sync، يقرأ البايتات للتحقق، يعيد تشغيل PUBG ثم يعيد قراءة الملف. إذا لم تؤكد القراءة بعد التشغيل البقاء فتُبلَّغ النتيجة كغير مطبقة."),
                S("عندما يكون GameLoop مغلقاً", "تُكتب الإعدادات فوراً، ويُجدول تعديل PUBG حتى تضغط Launch PUBG Mobile: تشغيل ← انتظار جسر ADB ← نسخة احتياطية ← تعديل ← مزامنة ← قراءة تحقق ← إعادة تشغيل ← قراءة مجدداً."),
                S("تحقق صادق", "سجلات المحاكي لا تُعتبر أبداً دليلاً على HDR أو 120 FPS. أكد النتيجة النهائية بصرياً داخل PUBG > Settings > Graphics.")
            ],
            "إذا رفض GameLoop الإغلاق، وافق على نافذة UAC ثم اضغط Apply مجدداً — لا تُكتب الإعدادات ما دامت أي عملية GameLoop تعمل."),
        new("Display · Game", "IconDisplay", "TealBrush",
            "Display & Graphics ← تبويب Game",
            "الدقة، clarity gear، حد الإطارات، رسوميات المحاكي، أهداف PUBG الداخلية والإعدادات السريعة.",
            "DISPLAY · GAME",
            ["بطاقات الدقة + توافق GPU", "clarity gear تلقائي / تجاوز يدوي", "رسوميات المحاكي وحد الإطارات", "أهداف Match/Lobby و Active.sav"],
            [
                S("الدقة (Resolution)", "ثلاث دقات فعلية من GameLoop: SD 720P وHD 1080P وUltra HD 2K. تُحظر 2K على الكروت غير المدعومة (NVIDIA GTX 1060 أو أعلى) وتظهر تحذيرات عند عدم استخدام Vulkan."),
                S("جودة GameLoop (clarity gear)", "تتبع الدقة تلقائياً افتراضياً (Auto). يمكن تجاوزها يدوياً لـ 4K/2K/1080p/900p/720p مع تحذير واضح؛ والضغط على بطاقة دقة يعيد الإعداد إلى Auto حتى لا تبقى تحذيرات مكررة. حد الشاشة يظل سارياً — GameLoop يحدّ الوضوح حسب أقصى دقة لسطح المكتب."),
                S("رسوميات المحاكي وحد الإطارات", "البطاقات الأربع تكتب ملف GameLoop الخاص باللعبة (Auto / Smooth / Balanced / HD) إلى Configs.db. حد الإطارات يضبط سقف المحاكي (30/60/90/120). هذه إعدادات المحاكي فقط ولا تغيّر إعدادات PUBG."),
                S("PUBG GRAPHICS (Match / Lobby)", "اختر جودة ومعدل إطارات PUBG للـ Match والـ Lobby (Lobby Auto يرجع إلى Match). زر Read from PUBG يقرأ القيم الحالية من Active.sav. خيار التعديل الداخلي التجريبي اختياري؛ ولا يمكن تأكيد HDR / Ultra HDR / 120 FPS إلا بصرياً داخل اللعبة."),
                S("الإعدادات السريعة", "Competitive وBalanced وCinematic وUltra تجهّز خلطة موثقة من الدقة ورسوميات المحاكي وأهداف PUBG للمراجعة — لا يوجد 4K في السريعة، ولا تُلمس إعدادات Engine.")
            ],
            "إذا كانت Ultra HD 2K معطلة، راجع نص كرت الشاشة المكتشف — القيد من متطلبات GameLoop نفسها لا من الأداة."),
        new("Display · Engine", "IconBoost", "TealBrush",
            "Display & Graphics ← تبويب Engine",
            "واجهة الرسم، مضاد التعرج، DPI، خيارات GPU/Windows وتخصيص CPU/RAM.",
            "DISPLAY · ENGINE",
            ["Render API: Auto / OpenGL+ / Vulkan", "مضاد التعرج و DPI (120–480)", "مفاتيح GPU ورسم Windows", "أنوية CPU وذاكرة RAM"],
            [
                S("واجهة الرسم ومضاد التعرج", "لا يوجد DirectX في GameLoop 7: اختر Auto أو OpenGL+ أو Vulkan. خيارات مضاد التعرج 0 أو 2 أو 4. تُكتب في ريجستري وقاعدة GameLoop وتُتحقق بالقراءة العكسية."),
                S("DPI", "يضبط كثافة عرض المحاكي (120–480). القيم الأعلى تعطي نصاً أوضح لكنها تستهلك GPU أكثر؛ 240 افتراض متوازن و320+ تناسب 2K."),
                S("GPU ورسم Windows", "تفضيل GPU عالي الأداء في Windows، وGameLoop Render Optimization، وLocal Shader Cache، وDisable Fullscreen Optimizations. كل مفتاح يطابق قيمة ريجستري حقيقية يكتبها Apply ويتحقق منها."),
                S("تخصيص CPU والذاكرة", "اختر الأنوية المنطقية والذاكرة للمحاكي. تظهر تحذيرات عند ترك أقل من نواتين أو أقل من 4 GB لـ Windows. زر Reset يعيد تخصيص الجهاز المحفوظ؛ والتغيير يُجهَّز ضمن التطبيق الموحّد."),
                S("بدون تكرار ضبط الجلسة", "أولوية عمليات المحاكي وقناع الأنوية وخطة الطاقة ومنع خنق EcoQoS ليست هنا عمداً — مكانها Boost Lab حتى يكون لكل إعداد مالك واحد.")
            ],
            "إذا تغيّر GPU أو وضع العرض وظهرت الشاشة ضبابية، أعد تطبيق DPI ثم Apply optimization لإعادة تشغيل المحاكي بالقيم الجديدة."),
        new("Display · Window", "IconCrosshair", "VioletBrush",
            "Display & Graphics ← تبويب Window",
            "منظور/نسبة اللعبة مستقلاً عن الدقة، مع معاينة مخطط متكيفة.",
            "DISPLAY · WINDOW",
            ["Auto + 5 بطاقات نسبة", "20 مقاساً جاهزاً مصنفة", "عرض × ارتفاع يدوي", "معاينة مخطط متكيفة"],
            [
                S("بطاقات النسبة", "Auto يختار النسبة الموصى بها حسب جهازك (16:9 للهواتف و16:10 للأجهزة اللوحية). البطاقات اليدوية: 4:3 و16:10 و16:9 و21:9 و3:2؛ والأنسب غير المدعومة تُظهر تحذيراً بعدم وجود إعداد مطابق في GameLoop."),
                S("المقاسات الجاهزة", "عشرون دقة جاهزة مصنفة iPad وNormal وCompetitive. اختيار مقاس يكتب المقاس والمنظور في WindowSelection مستقلاً عن دقة الرندر في Game."),
                S("المقاس اليدوي", "أدخل أي عرض 800–3840 وارتفاع 576–2160 واضغط Use manual size. تُرفض القيم غير الصالحة برسالة ويبقى الاختيار السابق."),
                S("معاينة المخطط", "إطار المعاينة يعرض النسبة المختارة مع مخطط GL FINAL ذي 59 زراً الذي يتبع Window تلقائياً. يمكن سحب الأزرار وتحريرها في Mouse & Keys عبر زر Edit buttons. إن كان التطبيق التلقائي للمخطط متوقفاً تظهر ملاحظة في المعاينة.")
            ],
            "تغيير Window لا يغيّر دقة الرندر أو FPS — الفصل مقصود."),
        new("Overlay", "IconGauge", "GoldBrush",
            "Display & Graphics ← تبويب Overlay",
            "لوحة HUD عائمة قابلة للسحب بدون أي حقن في اللعبة.",
            "HUD OVERLAY",
            ["HUD حي قابل للسحب", "الشفافية 30–100%", "الحجم 50–200%", "بدون حقن DLL"],
            [
                S("إظهار HUD الحي", "يشغّل نافذة عائمة فوق سطح المكتب تعرض CPU وRAM وحالة حارس الجلسة. اسحبها لأي مكان؛ هي نافذة Windows عادية."),
                S("الشفافية والحجم", "الشفافية 30–100% والحجم 50–200% وتُطبق فوراً على النافذة العائمة."),
                S("نطاق صادق", "الـ Overlay يقرأ عدادات Windows فقط — لا يحقن في PUBG أو GameLoop ولا يقرأ ذاكرة اللعبة ولا يرسم أي معلومات داخل اللعبة.")
            ],
            "ضع الـ HUD على شاشة ثانية أو زاوية حتى لا يغطي أزرار اللمس."),
        new("Device", "IconDevice", "VioletBrush",
            "Device — موديلات معتمدة وإدخال مخصص",
            "هوية أندرويد التي يعرضها GameLoop: مواصفات حقيقية موثقة أو معرفاتك الدقيقة.",
            "DEVICE PROFILE",
            ["مواصفات الجهاز الحالي وتخصيصه", "6 موديلات معتمدة بمواصفات حقيقية", "إدخال شركة / طراز / لوحة", "ملفات مخصصة محفوظة + Undo"],
            [
                S("بطاقة الجهاز الحالي", "تعرض الشركة والطراز واللوحة والشريحة وعدد الأنوية والذاكرة الفعلية وملاحظة المواصفات والتخصيص الحالي (أنوية / MB)."),
                S("الموديلات المعتمدة", "ستة موديلات بمعرفات موثقة علناً: REDMAGIC 9 Pro (NX769J)، ASUS ROG Phone 6، Galaxy S24 Ultra (SM-S928U)، OnePlus 12 (CPH2581)، ROG Phone 8 Pro وGalaxy Tab S9 Ultra (SM-X910). كل بطاقة تعرض رقم الطراز واللوحة والشريحة والمواصفات وملاحظة عند اختلاف النسخ الإقليمية."),
                S("جهاز مخصص", "أدخل Manufacturer وModel وBoard (مطلوبة من ro.product.*) مع اسم عرض وشريحة وملاحظة اختيارية. زر Copy pre-fills يعبّئ النموذج من أي بطاقة. تُحفظ الملفات المخصصة محلياً في custom_devices.json ويمكن اختيارها أو حذفها."),
                S("نقل التخصيص إلى Engine", "منزلقات CPU/RAM في Display ← Engine. الجهاز الجديد يجلب تخصيصه الموصى به كنقطة بداية؛ عدّله في Engine ثم اضغط Apply optimization لتُكتب الهوية والتخصيص معاً."),
                S("تطبيق وتحديث وتراجع", "Apply device يكتب الهوية والتخصيص في ريجستري GameLoop وConfigs.db مع تحقق القراءة. Undo يعيد تطبيق ملف الجهاز السابق فعلياً. أزرار العتاد تفتح إعدادات الرسوميات والعرض في Windows.")
            ],
            "لنسخة Galaxy S24 الدولية بمعالج Exynos، استخدم Add a custom device بدلاً من مدخل Snapdragon الأمريكي."),
        new("Mouse & Keys", "IconGamingMouse", "TealBrush",
            "Mouse & Keys — ضبط المؤشر ومحاذاة المفاتيح",
            "ضبط حقيقي لمؤشر Windows واستيراد مخطط موثق إلى Configs.db.",
            "MOUSE & KEYS",
            ["سرعة المؤشر 1–20 وإلغاء التسارع", "ملف مخطط لكل نسبة Window", "استيراد موثق مع نسخة احتياطية", "محرر سحب وإفلات"],
            [
                S("مؤشر Windows", "يضبط سرعة المؤشر الحقيقية (1–20) ويمكن إلغاء Enhance Pointer Precision (التسارع) عبر واجهات Windows الرسمية."),
                S("ملفات المخطط", "لكل Window ملف مخطط؛ مخطط GL FINAL ذو 59 زراً يتبع اختيار Window تلقائياً، ويمكن أيضاً تفعيل المخطط الذكي الرسمي من GameLoop."),
                S("المحرر", "اسحب الأزرار على لوحة HUD لتغيير أماكنها وأضف أو احذف نقاطاً ثم احفظ الملف. الإحداثيات بالنسب المئوية تحافظ على المحاذاة عند تغيير حجم Window."),
                S("الاستيراد إلى GameLoop", "الاستيراد يكتب المخطط في Configs.db بعد طلب إغلاق GameLoop، مع نسخة .nitrotac.bak لمرة واحدة وتحقق قراءة عكسية. يمكن تعطيل التطبيق التلقائي أثناء Apply من هنا.")
            ],
            "حرّر الأزرار هنا وشاهد المعاينة في Display ← Window — تتحدث تلقائياً."),
        new("Boost Lab", "IconBoost", "GoldBrush",
            "Boost Lab — استقرار الفريمات وحارس الجلسة",
            "المكان الوحيد للأولوية والأنوية وخطة الطاقة والتشخيص وضبط الجلسة القابل للاستعادة.",
            "BOOST LAB",
            ["ملف Low Input Delay", "تحليل استقرار فريمات للقراءة فقط", "أولوية / أنوية / خطة طاقة / EcoQoS", "تنظيف الكاش وسجل حارس الجلسة"],
            [
                S("Low Input Delay", "يجهّز ويطبّق ملف 1080p Smooth 120 FPS عبر المسار الموحّد ويضبط أولوية المحاكي على Above Normal دون تغيير هوية الجهاز."),
                S("تشخيص استقرار الفريمات", "تحليل يفحص الذاكرة المتاحة وخطة الطاقة النشطة ومعدل تحديث الشاشة وWindows Game Mode وGame DVR (التسجيل الخلفي) ونوع قرص النظام (HDD أم SSD عبر استعلام seek-penalty) وعدد عمليات GameLoop وأكبر مستهلكي الذاكرة الخلفيين. وينبّه إذا كان OBS/Discord/Chrome يعمل ووضعه غير مفعّل."),
                S("حدود صادقة", "التشخيص لا يغيّر Windows Security ولا يضيف استثناءات Defender ولا يعطّل مكافح الفيروسات ولا يغلق تطبيقات الخلفية تلقائياً. الحرارة تحتاج تعريف kernel والأداة لا تثبّته ولا تقرأها."),
                S("ضبط الجلسة", "خطة الطاقة للجلسة تتيح اختيار High Performance أو Ultimate Performance — تُكتشف خطة Ultimate المثبتة مرة واحدة وتُعاد استخدامها دون إنشاء نسخ مكررة أبداً، وإذا لم تكن High Performance مثبتة يُستخدم Ultimate المثبت، وتُستعاد الخطة الأصلية عند إيقاف حارس الجلسة. خيارات أخرى: تطبيق ضبط الجلسة مع التحسين، منع خنق الطاقة (تعطيل EcoQoS)، تعطيل تسارع الماوس أثناء الجلسة، أولوية المحاكي (Normal / Above Normal / High)، قناع أنوية منطقية اختياري مثل 0-3, 6، ووضع OBS-friendly. Tune running engines يبدأ حارس الجلسة؛ Restore session settings يعيد كل شيء؛ والحارس يحدّث عمليات GameLoop الموجودة بسجل آمن ضد الانهيار."),
                S("منظّف الكاش والسجل", "فحص وتنظيف كاش GameLoop و %TEMP% وWindows Temp. لا يُلمس Prefetch نهائياً. سجل حارس الجلسة يعرض كل إجراء بالوقت.")
            ],
            "أوضاع OBS / Discord / Chrome وWindows Game Mode في Health & Setup لتفادي تكرار المفاتيح."),
        new("الشبكة", "IconNetwork", "TealBrush",
            "Network — فحوص زمن الاستجابة المحلية",
            "ملخص المحول، فحوص ICMP عند الطلب، ومسح كاش DNS — محلي بالكامل افتراضياً.",
            "NETWORK",
            ["ملخص المحول النشط", "فحوص ICMP عند الضغط فقط", "مسح كاش DNS", "بدون اتصالات خلفية"],
            [
                S("ملخص المحول", "يعرض محول الشبكة النشط وسرعة الرابط والعنوان المحلي."),
                S("فحوص الاستجابة", "تُشغَّل ICMP فقط عند الضغط على زر الفحص لا في الخلفية. النتائج معلوماتية — الأداة لا تغيّر التوجيه أو خوادم DNS أو قواعد الجدار."),
                S("مسح DNS", "يمسح كاش DNS في Windows بالأمر الرسمي دون تعديل ملف hosts أو إعدادات DNS.")
            ],
            "إذا كان الـ ping مرتفعاً فأصلح مسار الشبكة أولاً — لا توجد أداة تخفض زمن الاستجابة الفيزيائي."),
        new("التخزين", "IconCheck", "AccentBrightBrush",
            "Storage — نسخ احتياطية موثقة لبيانات اللعبة",
            "نسخ موثقة ببصمة SHA-256 مع بيان (manifest) واستعادة سريعة.",
            "STORAGE BACKUP",
            ["بيان SHA-256 لكل ملف", "تحقق من السلامة", "فحص التداخل والمساحة", "استيراد / استعادة سريعة"],
            [
                S("إنشاء نسخة", "ينسخ مجلدات موارد اللعبة ويكتب بياناً يحتوي بصمة SHA-256 والحجم والمسار لكل ملف."),
                S("التحقق", "يعيد حساب البصمات ويقارنها بالبيان ويبلّغ عن أي ملف معدّل أو مفقود."),
                S("الاستعادة / الاستيراد السريع", "يفحص التداخل والمساحة الحرة قبل النسخ ثم يتحقق من البصمات بعد الاستعادة. النسخ تبقى على أقراصك.")
            ],
            "اترك مساحة حرة تساوي حجم المجلد المستعاد + 10% قبل الاستعادة."),
        new("فحص الجهاز", "IconCrown", "GoldBrush",
            "PC Check — فحص جاهزية من 13 نقطة",
            "درجة موزونة من 0 إلى 100 مع تصدير TXT/JSON.",
            "PC CHECK",
            ["13 فحص جاهزية", "درجة موزونة 0–100", "تصدير TXT / JSON", "تشخيص للقراءة فقط"],
            [
                S("ما يُفحص", "المعالج والذاكرة والقرص الحر وGPU والحضور/المشغّل ودعم المحاكاة الافتراضية وخطة الطاقة وإصدار Windows وعمليات GameLoop وغيرها — كلها للقراءة فقط."),
                S("الدرجة والتقارير", "لكل فحص وزن والنتيجة تُحوَّل إلى 0–100. زر إنشاء سجل يصدّر تقريراً موثقاً بالوقت إلى مجلد بيانات NITRO TAC."),
                S("بدون إصلاح صامت", "PC Check يبلّغ فقط؛ الإصلاحات دائماً إجراءات صريحة من الشاشات الأخرى أو إعدادات Windows.")
            ],
            "شغّل PC Check قبل تطبيق إعدادات 2K أو 4K الثقيلة لمعرفة المكوّن المحدِّد لجهازك."),
        new("الإعداد والصحة", "IconCrown", "AccentBrightBrush",
            "Health & Setup — اختصارات ولغة وعلبة النظام وأوضاع التطبيقات",
            "الدليل واختصار سطح المكتب واللغة وسلوك علبة النظام وأوضاع أثناء اللعب ومسار GameLoop وإقلاعه.",
            "HEALTH & SETUP",
            ["زر الدليل التفاعلي", "اختصار PUBG على سطح المكتب", "اللغة عربي / إنجليزي + علبة النظام", "مسار التثبيت والإقلاع والنسخ"],
            [
                S("الاختصارات واللغة", "فتح الدليل يعيد فتح هذه النافذة. إنشاء اختصار PUBG MOBILE على سطح المكتب يفتح اللعبة مباشرة بدون واجهة المتجر. تبديل اللغة فوري. خيار «إبقاء الأداة في علبة النظام عند الضغط على X» يحدد هل يخفي X الأداة في علبة النظام (افتراضياً) أم يغلقها — راجع موضوع الخلفية وعلبة النظام لتفاصيل سلوك الأيقونة."),
                S("أثناء اللعب (كلها مجانية)", "أوضاع OBS وDiscord وChrome تُبقي تلك التطبيقات على أولوية Normal أثناء حارس الجلسة حتى لا تزاحم المحاكي."),
                S("تثبيت GameLoop", "يعرض أو يحدد مجلد GameLoop (Locate GameLoop.exe) ويحدّث الاكتشاف — مفيد إذا كان مثبتاً على قرص آخر."),
                S("الإقلاع والنسخ", "منع إقلاع GameLoop يمنعه من التشغيل مع Windows. النسخ الاحتياطي التلقائي يحفظ نسخة من الريجستري وConfigs.db قبل كل Apply.")
            ],
            "تُحفظ الإعدادات في %APPDATA%\\NITRO_TAC وزر Open App Data Folder يفتحها مباشرة."),
        new("الخلفية وعلبة النظام", "IconRocket", "TealBrush",
            "العمل في الخلفية وعلبة النظام",
            "تستمر NITRO TAC بالعمل عند إخفاء النافذة — كيف تعيدها، تستخدم قائمة الأيقونة، أو تخرج منها بالكامل.",
            "علبة النظام",
            ["X يخفي الأداة ولا يغلقها", "رسالة منبثقة تؤكد أنها تعمل بالخلفية", "نقر مزدوج على الأيقونة للاستعادة", "قائمة الأيقونة: فتح / فحص / تسريع / خروج"],
            [
                S("زر X يخفي ولا يغلق", "عند تفعيل «إبقاء الأداة في علبة النظام عند الضغط على X» (الافتراضي)، يخفي زر X نافذة NITRO TAC إلى علبة النظام بجانب الساعة بدلاً من إغلاقها. تستمر الأداة في العمل، فيبقى حارس الجلسة نشطاً ويضبط GameLoop ويستعيد إعدادات Windows الأصلية عند الإيقاف دون فقدان أي شيء. ويمكن أيضاً تشغيل الأداة مخفية في علبة النظام بالأمر NitroTac.exe --tray."),
                S("رسالة التذكير وإعادة النافذة", "في أول مرة تُخفى فيها النافذة تظهر رسالة منبثقة توضح أن NITRO TAC ما زالت تعمل في الخلفية. انقر مرتين على أيقونة NITRO TAC بجانب الساعة لإعادة النافذة. وإذا حاولت فتح الأداة مجدداً وهي تعمل تظهر رسالة النسخة الواحدة وتبقى النافذة أو أيقونة العلبة الموجودة."),
                S("قائمة الزر الأيمن", "انقر بزر الفأرة الأيمن على أيقونة العلبة لاختيار: فتح NITRO TAC، فحص الكمبيوتر، مختبر التسريع / حارس الجلسة، أو الخروج من NITRO TAC. خيارا الفحص والتسريع يعيدان النافذة الرئيسية على تلك الشاشة مباشرة."),
                S("الخروج الكامل", "اختر «خروج من NITRO TAC» من قائمة الأيقونة. إذا كان حارس الجلسة يعمل، تستعيد الأداة إعدادات Windows الأصلية أولاً ثم تزيل أيقونة العلبة وتخرج بالكامل."),
                S("إذا أردت أن يغلق X الأداة", "أوقف خيار «إبقاء الأداة في علبة النظام عند الضغط على X» في الإعداد والصحة؛ عندها يغلق زر X النافذة مباشرة بدلاً من إخفائها. وتشغيل NITRO TAC مجدداً من سطح المكتب أو قائمة ابدأ يبدأ نسخة جديدة.")
            ],
            "أيقونة علبة النظام هي مقبض NITRO TAC الدائم — حتى والنافذة مخفية، يبقى فحص الكمبيوتر ومختبر التسريع على بعد نقرة يمين.")
    ];

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
