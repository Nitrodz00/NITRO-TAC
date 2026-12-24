using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NitroTac.App.Views;

public partial class GuideQuickStartWindow : Window
{
    private sealed record QuickItem(string Title, string Body);
    private sealed record QuickSection(string Title, string? Intro, string AccentKey, string Marker, QuickItem[] Items);
    private sealed record SideFact(string Title, string Body);

    private bool _allowClose;

    public GuideQuickStartWindow()
    {
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(900, workArea.Width - 32));
        Height = Math.Min(Height, Math.Max(620, workArea.Height - 32));
        ApplyLanguage();
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        Closing += OnWindowClosing;
    }

    private void ApplyLanguage()
    {
        var rtl = App.State.L.IsRtl;
        FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        var version = AppInfo.DisplayVersion;
        Title = $"NITRO TAC {version} — GUIDE QUICK START";
        TitleText.Text = "GUIDE QUICK START";
        SubTitleText.Text = rtl ? $"مرحباً بك في NITRO TAC {version}" : $"Welcome to NITRO TAC {version}";
        SubText.Text = rtl
            ? "دليل الإعداد الأول — اقرأه قبل تطبيق أول ملف."
            : "Your first-run setup guide — read this before applying your first profile.";
        Badge1.Text = rtl ? "مجاني 100% · مفتوح المصدر" : "100% FREE · OPEN SOURCE";
        Badge2.Text = rtl ? "غير تدخّلي" : "NON-INVASIVE";
        Badge3.Text = rtl ? "قابل للاستعادة" : "REVERSIBLE";
        CloseSkipBtn.ToolTip = rtl ? "تخطي الدليل" : "Skip guide";
        LangBtn.Content = rtl ? "English" : "العربية";
        LangBtn.ToolTip = rtl ? "التبديل إلى الإنجليزية" : "Switch to Arabic";
        SkipBtn.Content = rtl ? "تخطي الدليل" : "SKIP GUIDE";
        ContinueBtn.Content = rtl ? "متابعة" : "CONTINUE";
        FooterNote.Text = rtl
            ? "اضغط CONTINUE لفتح اللوحة الرئيسية. يمكنك إعادة فتح الدليل التفاعلي ذي 14 موضوعاً أو هذا الترحيب لاحقاً من الإعداد والصحة. زر SKIP GUIDE يغلق الترحيب ولن يظهر مجدداً."
            : "Press CONTINUE to open the main dashboard. You can reopen the 14-topic interactive guide or this welcome anytime from Health & Setup. SKIP GUIDE closes this welcome and won't show it again.";

        BuildSide(rtl);
        BuildContent(rtl);
    }

    private void BuildSide(bool rtl)
    {
        SideHost.Children.Clear();
        var accent = ResBrush("AccentBrightBrush");
        var accentColor = ColorOf(accent);
        var text = ResBrush("TextBrush");
        var muted = ResBrush("TextMutedBrush");

        SideHost.Children.Add(new TextBlock
        {
            Text = rtl ? $"مرحباً بك في NITRO TAC {AppInfo.DisplayVersion}" : $"Welcome to NITRO TAC {AppInfo.DisplayVersion}",
            FontSize = 19.5,
            FontWeight = FontWeights.Bold,
            Foreground = accent,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        SideHost.Children.Add(new TextBlock
        {
            Text = rtl
                ? "أداة مجانية ومفتوحة المصدر لتحسين أداء GameLoop ولوحة قياس عتاد النظام. اضبط المحاكي بأمان عبر إعدادات قابلة للاستعادة وتحذيرات واضحة ونتائج مرئية — بدون اشتراكات أو حقن أو تعريفات نواة."
                : "A free, open-source GameLoop performance optimizer and hardware telemetry dashboard. Tune your emulator safely with reversible settings, clear warnings and visible results — without subscriptions, injection or kernel drivers.",
            FontSize = 12.2,
            Foreground = text,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var facts = rtl
            ? new[]
            {
                new SideFact("كل الأدوات في مكان واحد",
                    "العرض والرسومات، ملف الجهاز، الفأرة والأزرار، Boost Lab وحارس الجلسة، الشبكة، التخزين، فحص الحاسب والإعدادات."),
                new SideFact("قابل للاستعادة بالتصميم",
                    "واجهات Windows الرسمية وإعدادات GameLoop، مع نسخ احتياطي تلقائي قبل التطبيق واستعادة عبر حارس الجلسة."),
                new SideFact("صريح بشأن الحدود",
                    "بدون حقن أو DLL hooking أو تعريف نواة أو تعطيل للحماية. تغييرات GameLoop تقديرية وقد تُعاد بعد تحديث المحاكي.")
            }
            : new[]
            {
                new SideFact("Everything in one place",
                    "Display & graphics, device profile, mouse & keys, Boost Lab / Session Guard, network, storage, PC Check and health setup."),
                new SideFact("Reversible by design",
                    "Official Windows APIs and GameLoop configuration, with automatic backups before changes and Session Guard restore."),
                new SideFact("Honest about limits",
                    "No injection, DLL hooking, kernel driver or disabled security. GameLoop changes are best-effort and may reset after emulator updates.")
            };

        foreach (var fact in facts)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(accentColor),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 10, 0)
            };
            Grid.SetColumn(dot, 0);
            row.Children.Add(dot);

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = fact.Title,
                FontSize = 12.3,
                FontWeight = FontWeights.SemiBold,
                Foreground = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            });
            stack.Children.Add(new TextBlock
            {
                Text = fact.Body,
                FontSize = 11.5,
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17
            });
            Grid.SetColumn(stack, 1);
            row.Children.Add(stack);

            SideHost.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x07, 0x1B, 0x17)),
                BorderBrush = ResBrush("BorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Child = row
            });
        }

        SideHost.Children.Add(new TextBlock
        {
            Text = rtl
                ? "نصيحة: يمكنك إعادة فتح الدليل التفاعلي (14 موضوعاً) أو هذا الترحيب في أي وقت من الإعداد والصحة."
                : "Tip: You can reopen the 14-topic interactive guide or this welcome anytime from Health & Setup.",
            FontSize = 10.8,
            Foreground = muted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16,
            Margin = new Thickness(0, 6, 0, 0)
        });
    }

    private void BuildContent(bool rtl)
    {
        ContentHost.Children.Clear();

        var sections = rtl
            ? new[]
            {
                new QuickSection(
                    "كيفية استخدام NITRO TAC",
                    "أربع خطوات بسيطة — كل الشاشات تتبع نفس النمط الآمن.",
                    "AccentBrightBrush",
                    "number",
                    new[]
                    {
                        new QuickItem("اختر الشاشة",
                            "استخدم القائمة الجانبية: الرئيسية، العرض والرسومات، الجهاز، الفأرة والأزرار، Boost Lab، الشبكة، التخزين، فحص الحاسب، أو الإعداد والصحة."),
                        new QuickItem("اختر ملفاً أو اضبط الخيار",
                            "ابدأ من ملف موصى به أو إعداد جاهز، ثم عدّل ما تحتاجه فقط. كل شاشة تعرض التغييرات قبل التطبيق."),
                        new QuickItem("اضغط Apply optimization",
                            "تكتب NITRO TAC الإعدادات. إذا كان GameLoop يعمل، فسيتم إغلاقه بالكامل وتطبيق التغييرات والتحقق منها ثم إعادة تشغيل GameLoop/PUBG Mobile."),
                        new QuickItem("تحقق داخل PUBG",
                            "افتح PUBG ← الإعدادات ← الرسومات وأكّد النتيجة بصرياً. استخدم النسخ الاحتياطية أو التراجع (Undo) عند الحاجة.")
                    }),
                new QuickSection(
                    "الإعداد الأولي — اتبع الترتيب",
                    "جديد هنا؟ نفّذ هذه القائمة مرة واحدة؛ يمكنك تغيير كل خيار لاحقاً.",
                    "AccentBrightBrush",
                    "number",
                    new[]
                    {
                        new QuickItem("تأكد من اكتشاف GameLoop",
                            "افتح الإعداد والصحة ← تثبيت GameLoop واضغط تحديث الاكتشاف. عند الحاجة اضغط تحديد GameLoop.exe واختر المجلد الذي يحتوي على GameLoop.exe. بدون اكتشاف التثبيت تبقى الأداة في وضع المعاينة."),
                        new QuickItem("راجع الإعداد والصحة",
                            "اختر English أو العربية، وأبقِ «نسخ احتياطي تلقائي قبل التطبيق» مفعّلاً، وحدّد ما إذا كانت NITRO TAC تبقى في علبة النظام عند الضغط على X."),
                        new QuickItem("اختر ملف بدء",
                            "من الرئيسية أو العرض والرسومات اختر ملفاً موصى به أو أبقِ Auto. عدّل الدقة وأهداف الرسومات وملف الجهاز ومخطط الأزرار فقط إذا كنت تفهم التغيير."),
                        new QuickItem("اضبط الأداء (اختياري)",
                            "في Boost Lab اختر High Performance أو Ultimate Performance، واضبط أولوية/ارتباط المعالج، وشغّل حارس الجلسة إذا أردته نشطاً أثناء اللعب."),
                        new QuickItem("طبّق وتحقق",
                            "اضغط Apply optimization، ووافق على نافذة UAC إذا ظهرت، ثم شغّل PUBG وتحقق من النتيجة من PUBG ← الإعدادات ← الرسومات. راجع التقرير للتحذيرات أو الخطوات المجدولة.")
                    }),
                new QuickSection(
                    "متطلبات التشغيل والصلاحيات",
                    null,
                    "TealBrush",
                    "bullet",
                    new[]
                    {
                        new QuickItem("Windows 10 / 11 (64-bit)",
                            "تتضمن حزمة التثبيت وقت تشغيل .NET 8 والمكتبات والموارد — لا حاجة لتثبيت وقت تشغيل منفصل أو فك ضغط ZIP."),
                        new QuickItem("صلاحيات المسؤول (UAC)",
                            "تطلب NITRO TAC رفع الصلاحيات عند التشغيل لأنها تدير عمليات/خدمة GameLoop وإعدادات أداء Windows. وافق على نافذة UAC القياسية. لا تتجاوز الأداة UAC أو Windows Security أو Defender أو جدار الحماية ولا تعطّلها."),
                        new QuickItem("GameLoop 7 للضبط الفعلي",
                            "التغييرات الفعلية تتطلب تثبيت GameLoop مكتشفاً. يبقى وصول ADB قياسياً/بدون root؛ تستخدم NITRO TAC المسارات المدعومة فقط ولا تعتمد على root أو تجاوز run-as."),
                        new QuickItem("مسار PUBG الداخلي الاختياري",
                            "تغيير رسومات PUBG الداخلية اختياري وتجريبي. يعدّل فقط قيم IntProperty المعروفة في Active.sav بعد نسخة احتياطية، ثم يزامن ويقرأ للتحقق بايت ببايت ويعيد تشغيل PUBG ويقرأ مجدداً. ليس مطلوباً للاستخدام العادي.")
                    }),
                new QuickSection(
                    "مهم — قبل التطبيق",
                    "يرجى قراءة ما يلي قبل تغيير الإعدادات.",
                    "DangerBrush",
                    "warning",
                    new[]
                    {
                        new QuickItem("احفظ تقدمك أولاً",
                            "قد يؤدي تطبيق الملفات إلى إغلاق GameLoop وPUBG Mobile وإعادة تشغيلهما. قد يُفقد التقدم غير المحفوظ."),
                        new QuickItem("إعدادات المحاكي قد تتغير",
                            "إعدادات GameLoop مستنتجة بالملاحظة وليست واجهة موثقة. قد يؤدي تحديث GameLoop إلى إعادة القيم أو تجاهلها. أبقِ النسخ الاحتياطي التلقائي مفعّلاً؛ فهو يتيح استعادة الريجستري وConfigs.db."),
                        new QuickItem("HDR / 120 FPS يحتاج إثباتاً بصرياً",
                            "قيم renderqualitylevel وcontentscale وسجلات المحاكي ليست دليلاً على تفعيل HDR أو Ultra HDR أو 120 FPS. أكّد الخيارات من PUBG ← الإعدادات ← الرسومات ← Customize. اعتبر تعديل Active.sav غير مطبّق حتى تؤكد القراءة بعد التشغيل ثم تتحقق من القائمة."),
                        new QuickItem("لا ضمان لـ FPS أو خلو من الحظر",
                            "الأداء يعتمد على سرعة النواة الواحدة والمعالج والذاكرة والقرص وتعريف كرت الشاشة والحرارة ونمط المحاكاة الافتراضية. تنظيف الكاش قد يزيد زمن الإطار مؤقتاً أثناء إعادة بناء ذاكرة التظليل. لا يمكن لأي أداة ضمان صفر حظر؛ لا تحقن NITRO TAC في PUBG ولا تعطّل الحماية."),
                        new QuickItem("التراجع متاح",
                            "تحتفظ NITRO TAC بنسخ احتياطية ومسار تراجع للتغييرات المدعومة. إذا ظهر خطأ فاستعد الحالة السابقة وأعد الفحص قبل التطبيق مجدداً.")
                    })
            }
            : new[]
            {
                new QuickSection(
                    "How to use NITRO TAC",
                    "Four simple steps — every screen follows the same safe pattern.",
                    "AccentBrightBrush",
                    "number",
                    new[]
                    {
                        new QuickItem("Pick a screen",
                            "Use the left sidebar: Home, Display & Graphics, Device, Mouse & Keys, Boost Lab, Network, Storage, PC Check or Health & Setup."),
                        new QuickItem("Choose a profile or tune a field",
                            "Start from a recommended profile or preset, then adjust only what you need. Each screen previews the changes before you apply."),
                        new QuickItem("Press Apply optimization",
                            "NITRO TAC writes the settings. If GameLoop is running, it closes GameLoop cleanly, applies the changes, verifies them and relaunches GameLoop/PUBG Mobile."),
                        new QuickItem("Verify inside PUBG",
                            "Open PUBG → Settings → Graphics and confirm the result visually. Use backups or Undo whenever you want to roll back.")
                    }),
                new QuickSection(
                    "Initial setup — do these in order",
                    "New here? Follow this checklist once; you can change every option later.",
                    "AccentBrightBrush",
                    "number",
                    new[]
                    {
                        new QuickItem("Confirm GameLoop is detected",
                            "Open Health & Setup → GameLoop installation and click Refresh detection. If needed, click Locate GameLoop.exe and select the folder containing GameLoop.exe. Without a detected install, NITRO TAC stays in preview mode."),
                        new QuickItem("Review Health & Setup",
                            "Choose English or العربية, leave Auto-backup before applying changes enabled, and decide whether NITRO TAC should stay in the system tray when you press X."),
                        new QuickItem("Select a starting profile",
                            "On Home or Display & Graphics, pick a recommended profile or keep Auto. Adjust resolution, graphics targets, device profile and keymap only if you understand the change."),
                        new QuickItem("Configure performance (optional)",
                            "In Boost Lab, choose High Performance or Ultimate Performance, set CPU priority/affinity and start Session Guard if you want it active during play."),
                        new QuickItem("Apply and verify",
                            "Press Apply optimization, approve the Windows UAC prompt if it appears, then launch PUBG and verify the result in PUBG → Settings → Graphics. Check the report for warnings or queued steps.")
                    }),
                new QuickSection(
                    "Requirements & permissions",
                    null,
                    "TealBrush",
                    "bullet",
                    new[]
                    {
                        new QuickItem("Windows 10 / 11 (64-bit)",
                            "The installer includes the .NET 8 runtime, libraries and resources — no separate runtime installation and no ZIP extraction are required."),
                        new QuickItem("Administrator permission (UAC)",
                            "NITRO TAC requests elevation when it starts because it manages GameLoop processes/service and Windows performance settings. Approve the standard Windows UAC prompt. NITRO TAC never bypasses or disables UAC, Windows Security, Defender or the firewall."),
                        new QuickItem("GameLoop 7 for live tuning",
                            "Live changes require a detected GameLoop installation. GameLoop ADB access stays standard/unrooted; NITRO TAC uses only supported paths and does not rely on root or run-as bypasses."),
                        new QuickItem("Optional PUBG in-game path",
                            "Changing PUBG in-game graphics is opt-in and experimental. It patches only known IntProperty values in Active.sav after a backup, syncs, reads back byte-for-byte, relaunches PUBG and re-reads. It is never required for normal use.")
                    }),
                new QuickSection(
                    "Important — before you apply",
                    "Please read this before changing settings.",
                    "DangerBrush",
                    "warning",
                    new[]
                    {
                        new QuickItem("Save your game first",
                            "Applying profiles can close and relaunch GameLoop and PUBG Mobile. Unsaved game progress may be lost."),
                        new QuickItem("Emulator settings can change",
                            "GameLoop configuration is obtained by observation, not a documented API. A GameLoop update can reset or ignore values. Keep Auto-backup enabled; backups let you restore registry and Configs.db state."),
                        new QuickItem("In-game HDR / 120 FPS needs visual proof",
                            "renderqualitylevel, contentscale and emulator logs are not proof that HDR, Ultra HDR or 120 FPS is active. Confirm the options inside PUBG → Settings → Graphics → Customize. Treat the in-game Active.sav patch as not applied until read-back confirms and you verify it in the menu."),
                        new QuickItem("No guaranteed FPS or ban-free promise",
                            "Performance depends on CPU single-core speed, RAM, disk, GPU driver, thermals and virtualization mode. Cache cleaning can temporarily worsen frame time while shader caches rebuild. No tool can guarantee zero bans; NITRO TAC never injects into PUBG or disables protections."),
                        new QuickItem("Undo is available",
                            "NITRO TAC keeps backups and an Undo path for supported changes. If something looks wrong, restore the previous state and re-check before applying again.")
                    })
            };

        foreach (var section in sections)
            ContentHost.Children.Add(BuildSectionCard(section, rtl));
    }

    private Border BuildSectionCard(QuickSection section, bool rtl)
    {
        var accent = ResBrush(section.AccentKey);
        var accentColor = ColorOf(accent);
        var text = ResBrush("TextBrush");
        var muted = ResBrush("TextMutedBrush");
        var isWarning = section.Marker == "warning";

        var stack = new StackPanel();

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(new Border
        {
            Width = 3,
            Height = 14,
            CornerRadius = new CornerRadius(2),
            Background = accent,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 8, 0)
        });
        header.Children.Add(new TextBlock
        {
            Text = section.Title,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = accent,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(header);

        if (!string.IsNullOrWhiteSpace(section.Intro))
        {
            stack.Children.Add(new TextBlock
            {
                Text = section.Intro,
                FontSize = 11.8,
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17.5,
                Margin = new Thickness(0, 0, 0, 9)
            });
        }

        for (int i = 0; i < section.Items.Length; i++)
        {
            var item = section.Items[i];
            var row = new Grid { Margin = new Thickness(0, 0, 0, i == section.Items.Length - 1 ? 0 : 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement marker;
            if (section.Marker == "number")
            {
                marker = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Color.FromArgb(0x26, accentColor.R, accentColor.G, accentColor.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, accentColor.R, accentColor.G, accentColor.B)),
                    BorderThickness = new Thickness(1),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 0, 10, 0),
                    Child = new TextBlock
                    {
                        Text = (i + 1).ToString(),
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = accent,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FlowDirection = FlowDirection.LeftToRight
                    }
                };
            }
            else if (isWarning)
            {
                marker = new Border
                {
                    Width = 21,
                    Height = 21,
                    CornerRadius = new CornerRadius(10.5),
                    Background = new SolidColorBrush(Color.FromArgb(0x26, accentColor.R, accentColor.G, accentColor.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, accentColor.R, accentColor.G, accentColor.B)),
                    BorderThickness = new Thickness(1),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1, 10, 0),
                    Child = new TextBlock
                    {
                        Text = "!",
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = accent,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FlowDirection = FlowDirection.LeftToRight
                    }
                };
            }
            else
            {
                marker = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = accent,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(2, 5, 12, 0)
                };
            }
            Grid.SetColumn(marker, 0);
            row.Children.Add(marker);

            var itemText = new StackPanel();
            itemText.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontSize = 12.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            });
            itemText.Children.Add(new TextBlock
            {
                Text = item.Body,
                FontSize = 11.7,
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17.5
            });
            Grid.SetColumn(itemText, 1);
            row.Children.Add(itemText);

            stack.Children.Add(row);
        }

        return new Border
        {
            Background = isWarning
                ? new SolidColorBrush(Color.FromArgb(0xCC, 0x1B, 0x12, 0x14))
                : new SolidColorBrush(Color.FromArgb(0xCC, 0x07, 0x1B, 0x17)),
            BorderBrush = isWarning
                ? new SolidColorBrush(Color.FromArgb(0x88, accentColor.R, accentColor.G, accentColor.B))
                : ResBrush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
            Child = stack
        };
    }

    private Brush ResBrush(string key) => (Brush)FindResource(key);

    private static Color ColorOf(Brush brush) =>
        brush is SolidColorBrush solid ? solid.Color : Colors.White;

    private void OnContinueClick(object sender, RoutedEventArgs e) => CompleteGuide();

    private void OnSkipClick(object sender, RoutedEventArgs e) => CompleteGuide();

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var next = state.L.IsRtl ? "en" : "ar";
        if (state.Settings.Language == next)
        {
            ApplyLanguage();
            return;
        }
        state.Settings.Language = next;
        state.SaveSettings();
        ApplyLanguage();
    }

    private void CompleteGuide()
    {
        try
        {
            var state = App.State;
            if (!state.Settings.QuickStartGuideCompleted)
            {
                state.Settings.QuickStartGuideCompleted = true;
                state.Settings.UpdatedAt = DateTimeOffset.UtcNow;
                state.Store.Save("settings.json", state.Settings);
            }
        }
        catch
        {
            // Never block access to the main dashboard if the completion flag cannot be saved.
        }

        _allowClose = true;
        DialogResult = true;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        CompleteGuide();
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        try { DragMove(); }
        catch { }
    }
}
