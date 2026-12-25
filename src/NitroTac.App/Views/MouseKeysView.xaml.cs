using System.Windows;
using System.Windows.Controls;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class MouseKeysView : UserControl
{
    private bool _init;

    public MouseKeysView()
    {
        InitializeComponent();
        _init = true;
        var L = App.State.L;
        TitleText.Text = L["Input.Title"];
        DescText.Text = L["Input.Desc"];
        MapTitle.Text = L["Input.MapTitle"];
        MapDesc.Text = L["Input.MapDesc"];
        LaunchPubgBtn.Content = L["Input.LaunchPubg"];
        GuideBtn.Content = L["Input.Guide"];
        DisableAccelBtn.Content = L["Input.DisableAccel"];
        EnableAccelBtn.Content = L["Input.EnableAccel"];
        KeymapTitle.Text = L["Display.KeymapTitle"];
        KeymapDesc.Text = L["Display.KeymapDesc"];
        KeymapAutoCheck.Content = L["Display.KeymapToggle"];
        KeymapImportBtn.Content = L["Display.KeymapImport"];
        KeymapAutoCheck.IsChecked = App.State.Settings.IncludeKeymapOnApply;
        WasdTitle.Text = L["Input.WasdTitle"];
        WasdDesc.Text = L["Input.WasdDesc"];
        FreeBadgeText.Text = L["Input.FreeBadge"];
        WasdDefaultBtn.Content = L["Input.WasdDefault"];
        WasdSlider.Value = Math.Clamp(App.State.Settings.MouseSpeed, 1, 20);
        WasdValueText.Text = ((int)WasdSlider.Value).ToString();
        RefreshMouseStatus();
        _init = false;
    }

    private void RefreshMouseStatus()
    {
        var (_, speed, accel) = MouseAndKeymapService.ReadWindowsMouseState();
        PointerStatus.Text = App.State.L.IsRtl
            ? accel
                ? $"تحسين دقة المؤشر: مفعّل (السرعة {speed}/20) — يُنصح بتعطيله"
                : $"تحسين دقة المؤشر: متوقف (السرعة {speed}/20) — حركة 1:1 منتظمة"
            : accel
                ? $"Enhance Pointer Precision: ON (Speed {speed}/20) — disabling is recommended"
                : $"Enhance Pointer Precision: OFF (Speed {speed}/20) — clean 1:1 uniform aim";
    }

    private void OnLaunchPubg(object sender, RoutedEventArgs e)
    {
        var ok = App.State.TryLaunchGame(PresetCatalog.GameTargets[0], out var msg);
        PointerStatus.Text = msg;
        if (!ok) NitroDialog.ShowInfo(msg, "NITRO TAC");
    }

    private void OnShowGuide(object sender, RoutedEventArgs e)
    {
        var rtl = App.State.L.IsRtl;
        var content = rtl
            ? "1. اختر منظور اللعبة (Window) من العرض والرسوميات ← Window. يوصي Auto بأفضل نسبة مدعومة لملف جهازك، كما تتوفر أحجام جاهزة وإدخال يدوي للعرض×الارتفاع.\n" +
              "2. يتبع مخطط GL FINAL ذي 59 زراً إعداد Window تلقائياً: عدّل هنا تخطيط ملف Window المحدد، وستعرض بطاقته الأزرار المتكيّفة.\n" +
              "3. اسحب أي زر في المعاينة لضبط موضعه (يُحفظ تلقائياً)، أو اضغط حفظ التخطيط. تبقى المفاتيح المتراكبة مثل عجلة العلاج وZ/L كما هي.\n" +
              "4. اضغط Apply optimization في الشريط السفلي لتطبيق التغييرات بعد إعادة تشغيل واحدة: يُغلق GameLoop بالكامل، ثم تُكتب الإعدادات والمنظور والمخطط ويُتحقق منها، وبعدها يُعاد تشغيل PUBG إن كان مفتوحاً أو GameLoop.\n" +
              "5. الأحجام التي لا تملك إعداد نسبة في GameLoop (مثل 1720×1440 و2340×1080 و2400×1080) تعرض تنبيهاً؛ لا تتغير النسبة، بينما يظل مخطط الأزرار متكيّفاً.\n" +
              "6. يعيد خيار استعادة التخطيط الأصلي مخطط GameLoop ونسبته من النسخة الاحتياطية التلقائية. للحصول على حركة 1:1، أبقِ تحسين دقة المؤشر في Windows متوقفاً."
            : "1. Pick the game perspective (Window) in Display & Graphics → Window. Auto recommends the best supported aspect for your device profile; ready sizes and manual width×height are also available.\n" +
              "2. The 59-button GL FINAL keymap follows Window automatically: this page edits the layout for the currently selected Window profile, and the preview on the Window card shows the adapted buttons.\n" +
              "3. Drag any button in the preview to fine-tune it (it saves automatically), or press Save layout. Stacked keys (medicine wheel, Z/L) are kept as-is.\n" +
              "4. Press Apply optimization in the bottom bar to apply all changes in one restart: GameLoop is fully closed, settings + Window aspect + keymap are written and verified, then PUBG (if it was running) or GameLoop restarts.\n" +
              "5. Sizes without a GameLoop aspect preset (1720×1440, 2340×1080, 2400×1080…) show a warning: aspect is left unchanged while the 59-button keymap still adapts and works.\n" +
              "6. Restore my original layout brings back your GameLoop keymap and aspect from the automatic backup. Keep Windows Enhance Pointer Precision OFF for consistent 1:1 aim.";
        NitroDialog.ShowInfo(content, rtl ? "دليل تخطيط الأزرار — NITRO TAC" : "Key Mapping Guide — NITRO TAC");
    }

    private void OnKeymapAutoChanged(object sender, RoutedEventArgs e)
    {
        if (_init) return;
        App.State.Settings.IncludeKeymapOnApply = KeymapAutoCheck.IsChecked == true;
        App.State.Store.Save("settings.json", App.State.Settings);
        KeymapStatusText.Text = App.State.Settings.IncludeKeymapOnApply
            ? (App.State.L.IsRtl ? "سيُطبَّق مخطط Window (GL FINAL المتكيف) تلقائياً عند Apply optimization." : "The Window keymap (adapted GL FINAL) will be applied automatically by Apply optimization.")
            : (App.State.L.IsRtl ? "لن يُطبَّق مخطط Window تلقائياً عند Apply optimization." : "The Window keymap will not be auto-applied by Apply optimization.");
    }

    private async void OnImportKeymapNow(object sender, RoutedEventArgs e)
    {
        var activeId = new GameLoopKeymapProfileService(dataDir: App.State.Store.BaseDirectory).ReadAppliedProfileId();
        if (activeId != null)
        {
            KeymapStatusText.Text = App.State.L.IsRtl
                ? "يوجد مخطط Window مفعّل حالياً — عدّله من قسم مخطط Window ثم اضغط Apply optimization."
                : "A Window keymap is currently active — edit it in the Window layout editor, then press Apply optimization.";
            return;
        }

        KeymapImportBtn.IsEnabled = false;
        try
        {
            var (running, _) = HardwareTelemetryService.ReadGameLoopProcesses();
            if (running > 0)
            {
                var confirm = App.State.L.IsRtl
                    ? "سيتم إغلاق GameLoop مؤقتاً لاستيراد المخطط الأساسي. متابعة؟"
                    : "GameLoop will be closed to import the base keymap. Continue?";
                if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", Window.GetWindow(this))) return;
                var closeRes = await Task.Run(() => SystemIntegrationService.CloseGameLoopAll());
                if (closeRes.RemainingProcesses.Count > 0)
                {
                    KeymapStatusText.Text = App.State.L.IsRtl
                        ? "لم يُغلق GameLoop بالكامل — لم يُستورد المخطط."
                        : "GameLoop is still running — keymap was not imported.";
                    return;
                }
                await Task.Delay(800);
            }
            var res = await Task.Run(() => GameLoopKeymapImportService.ImportReadyKeymap());
            KeymapStatusText.Text = res.Message;
            App.State.NotifyStatus(res.Message);
        }
        catch (Exception ex)
        {
            KeymapStatusText.Text = (App.State.L.IsRtl ? "فشل استيراد المخطط: " : "Import failed: ") + ex.Message;
        }
        finally
        {
            KeymapImportBtn.IsEnabled = true;
        }
    }

    private void OnDisableAccel(object sender, RoutedEventArgs e)
    {
        MouseAndKeymapService.SetEnhancePointerPrecision(false);
        RefreshMouseStatus();
        App.State.NotifyStatus(App.State.L.IsRtl
            ? "تم إيقاف تحسين دقة مؤشر الماوس."
            : "Mouse pointer precision disabled.");
    }

    private void OnEnableAccel(object sender, RoutedEventArgs e)
    {
        MouseAndKeymapService.SetEnhancePointerPrecision(true);
        RefreshMouseStatus();
        App.State.NotifyStatus(App.State.L.IsRtl
            ? "تمت استعادة إعداد تسارع المؤشر الافتراضي في Windows."
            : "Mouse pointer precision restored to Windows default.");
    }

    private void OnWasdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init || WasdValueText == null) return;
        var val = (int)WasdSlider.Value;
        WasdValueText.Text = val.ToString();
        App.State.Settings.MouseSpeed = val;
        App.State.Store.Save("settings.json", App.State.Settings);
        MouseAndKeymapService.SetMouseSpeed(val);
        RefreshMouseStatus();
        App.State.NotifyStatus(App.State.L.IsRtl
            ? $"تم ضبط سرعة مؤشر Windows على {val}/20."
            : $"Windows pointer speed set to {val}/20.");
    }

    private void OnWasdDec(object sender, RoutedEventArgs e) => WasdSlider.Value = Math.Max(1, WasdSlider.Value - 1);
    private void OnWasdInc(object sender, RoutedEventArgs e) => WasdSlider.Value = Math.Min(20, WasdSlider.Value + 1);
    private void OnWasdDefault(object sender, RoutedEventArgs e) => WasdSlider.Value = 10;
}
