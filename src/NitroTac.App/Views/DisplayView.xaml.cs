using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NitroTac.App.ViewModels;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class DisplayView : UserControl
{
    private DisplayProfile _profile = new();
    private WindowSelection _windowSelection = new();
    private DeviceProfile _device = new();
    private DeviceProfile _savedDevice = new();
    private KeymapLayout? _windowLayout;
    private string? _previewProfileKey;
    private int _monitorWidth;
    private int _monitorHeight;
    private bool _binding = true;
    private bool _inGameBusy;
    private PubgSaveValues? _saveNow;
    private readonly Dictionary<string, RadioButton> _windowButtons = new();

    public DisplayView()
    {
        _profile = App.State.HasPendingOptimization ? App.State.GetPendingDisplay() : App.State.DisplayConfig.LoadProfile();
        _windowSelection = App.State.GetPendingWindow();
        _savedDevice = App.State.DeviceConfig.LoadProfile();
        _device = App.State.GetPendingDevice();
        _binding = true;
        InitializeComponent();
        LocalizeControls();
        BuildWindowCategorySections();

        ApiCombo.ItemsSource = Enum.GetValues<RenderApi>().Where(a => a != RenderApi.DirectXPlus).ToArray();
        PopulatePubgCombos();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        BindProfile();
    }

    private void LocalizeControls()
    {
        var L = App.State.L;
        TitleText.Text = L["Display.Title"];
        DescText.Text = L["Display.Desc"];

        HeroResLabel.Text = L["Display.SumResolution"];
        HeroGraphicsLabel.Text = L["Display.SumGraphics"];
        HeroFrameLabel.Text = L["Display.SumFrame"];
        HeroLayoutLabel.Text = L["Display.SumLayout"];

        TabGame.Content = L["Display.TabGame"];
        TabEngine.Content = L["Display.TabEngine"];
        TabWindow.Content = L["Display.TabWindow"];
        TabOverlay.Content = L["Display.TabOverlay"];

        ResSectionTitle.Text = L["Display.ResSection"];
        ResNote.Text = L["Display.ResNote"];
        Res720Title.Text = L["Display.Res720"];
        Res1080Title.Text = L["Display.Res1080"];
        Res2KTitle.Text = L["Display.Res2K"];
        Res720Sub.Text = L["Display.ResSdSub"];
        Res1080Sub.Text = L["Display.ResHdSub"];
        Res2KSub.Text = L["Display.Res2KSub"];
        ClarityGearLabel.Text = L["Display.ClarityGear"];
        ClarityGearAuto.Content = L["Display.ClarityAuto"];
        var comingSoon = L["Display.ComingSoon"];
        ClarityGear4K.Content = $"{L["Display.Clarity4K"]}  ·  {comingSoon}";
        ClarityGear2K.Content = $"{L["Display.Clarity2K"]}  ·  {comingSoon}";
        ClarityGear4K.ToolTip = L["Display.ClarityComingSoonNote"];
        ClarityGear2K.ToolTip = L["Display.ClarityComingSoonNote"];
        ClarityComingSoonNote.Text = L["Display.ClarityComingSoonNote"];
        ClarityGear1080.Content = L["Display.Clarity1080"];
        ClarityGear900.Content = L["Display.Clarity900"];
        ClarityGear720.Content = L["Display.Clarity720"];
        FpsCapLabel.Text = L["Display.FpsCapShort"];

        GraphicsSectionTitle.Text = L["Display.GraphicsSection"];
        GraphicsNote.Text = L["Display.GraphicsNote"];
        QAutoTitle.Text = L["Display.QAuto"];
        QSmoothTitle.Text = L["Display.QSmooth"];
        QBalancedTitle.Text = L["Display.QBalanced"];
        QHDTitle.Text = L["Display.QHD"];
        QualNote.Text = L["Display.QualNote"];

        WindowSectionTitle.Text = L["Display.WindowSection"];
        WindowNoteText.Text = L["Display.WindowNote"];
        WindowAutoTitle.Text = L["Display.WindowAuto"];
        WindowManualLabel.Text = L["Display.WindowManual"];
        WindowManualBtn.Content = L["Display.WindowManualBtn"];
        OpenKeymapEditorBtn.Content = L["Display.WindowEditButtons"];

        PubgTitleText.Text = L["Display.PubgSection"];
        PubgNoteText.Text = L["Display.PubgNote"];
        ReadFromPubgBtn.Content = L["Display.ReadFromPubg"];
        MatchFrameLabel.Text = L["Display.MatchFrame"];
        MatchQualityLabel.Text = L["Display.MatchQuality"];
        LobbyFrameLabel.Text = L["Display.LobbyFrame"];
        LobbyQualityLabel.Text = L["Display.LobbyQuality"];
        InGameNote.Text = L["Display.InGameNote"];
        PubgComingSoonNote.Text = L["Display.PubgComingSoonNote"];
        InGameApplyTitle.Text = L["Display.InGameApplyTitle"];
        InGameApplyNote.Text = L["Display.InGameApplyNote"];
        PubgAdbCheck.Content = L["Display.PubgAdbConsent"];
        InGameReadBtn.Content = L["Display.InGameReadBtn"];
        InGameUndoBtn.Content = L["Display.InGameUndoBtn"];

        PresetsSectionTitle.Text = L["Display.PresetsTitle"];
        PresetHint.Text = L["Display.PresetHint"];
        PresetCompetitiveBtn.Content = L["Display.PresetCompetitive"];
        PresetBalancedBtn.Content = L["Display.PresetBalanced"];
        PresetCinematicBtn.Content = L["Display.PresetCinematic"];
        PresetUltraBtn.Content = L["Display.PresetUltra"];

        EngineTitleText.Text = L["Display.EngineTitle"];
        EngineNoteText.Text = L["Display.EngineNote"];
        ApiLabel.Text = L["Display.RenderApi"];
        AaLabel.Text = L["Display.AntiAliasing"];
        DpiLabel.Text = L["Display.Dpi"];
        GpuOptionsTitle.Text = L["Display.GpuOptionsTitle"];
        HighPerfGpuCheck.Content = L["Display.HighPerfGpu"];
        RenderOptimizeCheck.Content = L["Display.RenderOptimize"];
        ShaderCacheCheck.Content = L["Display.ShaderCache"];
        DisableFsoCheck.Content = L["Display.DisableFso"];
        GpuOptionsNote.Text = L["Display.GpuOptionsNote"];
        AllocationTitle.Text = L["Display.AllocationTitle"];
        AllocationNote.Text = L["Display.AllocationNote"];
        EngineCoresLabel.Text = L["Display.AllocationCores"];
        EngineRamLabel.Text = L["Display.AllocationRam"];
        ResetAllocationBtn.Content = L["Display.AllocationReset"];

        OverlayTitleText.Text = L["Display.OverlayTitle"];
        OverlayCheck.Content = L["Display.OverlayToggle"];
        OverlayOpacityLabel.Text = L["Display.OverlayOpacity"];
        OverlayScaleLabel.Text = L["Display.OverlaySize"];
        OverlayNoteText.Text = L["Display.OverlayNote"];

        RestoreBtn.Content = L["Display.Restore"];
        DiscardPendingBtn.Content = L["Display.Discard"];
        LivePreviewTitle.Text = L["Display.LivePreviewTitle"];
        ApplyHintText.Text = L["Display.LivePreviewHint"];
    }

    private void BuildWindowCategorySections()
    {
        var L = App.State.L;
        var muted = (Brush)FindResource("TextMutedBrush");
        var accent = (Brush)FindResource("AccentBrightBrush");
        var warning = (Brush)FindResource("WarningBrush");
        var borderBrush = (Brush)FindResource("BorderBrush");
        WindowCategoryHost.Children.Clear();
        _windowButtons.Clear();

        foreach (var category in PerspectiveProfileCatalog.Categories)
        {
            var profiles = PerspectiveProfileCatalog.InCategory(category).ToList();
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 5) };
            header.Children.Add(new TextBlock
            {
                Text = L[PerspectiveProfileCatalog.CategoryKey(category)],
                FontWeight = FontWeights.Bold,
                FontSize = 12.5,
                Foreground = accent
            });
            header.Children.Add(new TextBlock
            {
                Text = $"  ({profiles.Count})",
                FontSize = 11,
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Center
            });
            WindowCategoryHost.Children.Add(header);

            var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 2) };
            foreach (var p in profiles)
            {
                var rb = new RadioButton
                {
                    Style = (Style)FindResource("TileOptionStyle"),
                    GroupName = "WindowTile",
                    Tag = p,
                    Margin = new Thickness(0, 0, 6, 6)
                };
                var panel = new StackPanel();
                var name = new TextBlock
                {
                    Text = p.Name,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                var dims = new TextBlock
                {
                    Text = p.Dimensions,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 11,
                    Foreground = accent,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                var compat = new TextBlock
                {
                    Text = p.GameLoopAspectSupported
                        ? $"{p.AspectLabel} · GameLoop {GameLoopDisplayMapping.AspectLabel(p.GameLoopAspectId)}"
                        : $"{p.AspectLabel} · {L["Display.WindowSizeNoPreset"]}",
                    FontSize = 10,
                    Foreground = p.GameLoopAspectSupported ? muted : warning,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                panel.Children.Add(name);
                panel.Children.Add(dims);
                panel.Children.Add(compat);
                rb.Content = panel;
                rb.Click += OnWindowSizeClick;
                _windowButtons[p.Id] = rb;
                grid.Children.Add(rb);
            }
            WindowCategoryHost.Children.Add(grid);

            WindowCategoryHost.Children.Add(new Border
            {
                Height = 1,
                Background = borderBrush,
                Opacity = 0.5,
                Margin = new Thickness(0, 1, 0, 2)
            });
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        App.State.OptimizationApplied += OnOptimizationApplied;
        ReloadFromState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.State.OptimizationApplied -= OnOptimizationApplied;
    }

    private void OnOptimizationApplied(AppContextState.UnifiedApplyOutcome outcome)
    {
        Dispatcher.BeginInvoke(() =>
        {
            ReloadFromState();
            ResultText.Text = outcome.Summary;
        });
    }

    private void ReloadFromState()
    {
        _profile = App.State.HasPendingOptimization ? App.State.GetPendingDisplay() : App.State.DisplayConfig.LoadProfile();
        _windowSelection = App.State.GetPendingWindow();
        _savedDevice = App.State.DeviceConfig.LoadProfile();
        _device = App.State.GetPendingDevice();
        _previewProfileKey = null;
        RefreshMonitorMode();
        PubgAdbCheck.IsChecked = App.State.Settings.ApplyPubgInGameOnApply;
        BindProfile();
        if (App.State.HasPendingOptimization) SyncPending();
    }

    private void RefreshMonitorMode()
    {
        var (w, h, _) = SystemIntegrationService.GetMonitorDisplayMode();
        _monitorWidth = w;
        _monitorHeight = h;
    }

    private void PopulatePubgCombos()
    {
        FillFrameCombo(MatchFrameCombo);
        FillFrameCombo(LobbyFrameCombo);
        FillQualityCombo(MatchQualityCombo);
        FillQualityCombo(LobbyQualityCombo);
    }

    private static void FillFrameCombo(ComboBox combo)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Content = "Auto", Tag = "Auto" });
        foreach (var o in PubgGraphicsTierCatalog.FrameRates)
            combo.Items.Add(new ComboBoxItem { Content = o.Label, Tag = PubgGraphicsTierCatalog.CanonicalFrameTarget(o.Value) });
    }

    private void FillQualityCombo(ComboBox combo)
    {
        var comingSoon = App.State.L["Display.ComingSoon"];
        var lockedTooltip = App.State.L["Display.PubgComingSoonNote"];
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Content = "Auto", Tag = "Auto" });
        foreach (var o in PubgGraphicsTierCatalog.Qualities)
        {
            var target = PubgGraphicsTierCatalog.CanonicalQualityTarget(o.Value);
            var locked = DisplayProfile.IsInGameQualityComingSoon(target);
            combo.Items.Add(new ComboBoxItem
            {
                Content = locked ? $"{o.Label}  ·  {comingSoon}" : o.Label,
                Tag = target,
                IsEnabled = !locked,
                ToolTip = locked ? lockedTooltip : null
            });
        }
    }

    private void OnSubTabClick(object sender, RoutedEventArgs e)
    {
        if (PanelGame == null || PanelEngine == null || PanelOverlay == null)
            return;
        PanelGame.Visibility = TabGame.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelEngine.Visibility = TabEngine.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (PanelWindow != null)
            PanelWindow.Visibility = TabWindow.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelOverlay.Visibility = TabOverlay.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BindProfile()
    {
        _profile.Normalize();
        _profile.SanitizeComingSoonSelections();
        _windowSelection.Normalize();
        _binding = true;
        try
        {
            Res720.IsChecked = _profile.Width == 1280 && _profile.Height == 720;
            Res1080.IsChecked = _profile.Width == 1920 && _profile.Height == 1080;
            Res2K.IsChecked = _profile.Width == 2560 && _profile.Height == 1440;

            SelectGraphicsTile(_profile.Quality);
            SelectComboByTag(ClarityGearCombo, _profile.ClarityGear.ToString());
            SelectByContent(MatchFpsCombo, _profile.MatchFps.ToString());
            SelectComboByTag(MatchQualityCombo, DisplayProfile.NormalizeInGameTarget(_profile.InGameGraphicsTarget));
            SelectComboByTag(LobbyQualityCombo, DisplayProfile.NormalizeInGameTarget(_profile.InGameLobbyGraphicsTarget));
            SelectComboByTag(MatchFrameCombo, DisplayProfile.NormalizeInGameFrameRateTarget(_profile.InGameFrameRateTarget));
            SelectComboByTag(LobbyFrameCombo, DisplayProfile.NormalizeInGameFrameRateTarget(_profile.InGameLobbyFrameRateTarget));

            ApiCombo.SelectedItem = _profile.RenderApi;
            SelectByContent(AaCombo, _profile.AntiAliasing.ToString());

            DpiSlider.Value = Math.Clamp(_profile.Dpi, 120, 480);
            HighPerfGpuCheck.IsChecked = _profile.WindowsHighPerfGpu;
            RenderOptimizeCheck.IsChecked = _profile.RenderOptimizeEnabled;
            ShaderCacheCheck.IsChecked = _profile.LocalShaderCacheEnabled;
            DisableFsoCheck.IsChecked = _profile.DisableFullscreenOptimizations;
            EngineCoresSlider.Maximum = Math.Max(1, Math.Min(32, Environment.ProcessorCount));
            EngineCoresSlider.Value = Math.Clamp(_device.CpuCores, (int)EngineCoresSlider.Minimum, (int)EngineCoresSlider.Maximum);
            EngineRamSlider.Value = Math.Clamp(_device.RamMb, (int)EngineRamSlider.Minimum, (int)EngineRamSlider.Maximum);
            OverlayCheck.IsChecked = _profile.OverlayEnabled;
            PubgAdbCheck.IsChecked = App.State.Settings.ApplyPubgInGameOnApply;
            WindowWidthBox.Text = _windowSelection.ManualWidth.ToString();
            WindowHeightBox.Text = _windowSelection.ManualHeight.ToString();
            SelectWindowTile();
        }
        finally
        {
            _binding = false;
        }

        UpdateSliderLabels();
        UpdateAllocationUi();
        UpdateNowLabels();
        UpdateHeroCards();
        UpdateResCompat();
        UpdateWindowPreview();
        UpdateLivePreview();
    }

    private void SelectGraphicsTile(GraphicsQuality quality)
    {
        QAuto.IsChecked = quality == GraphicsQuality.Auto;
        QSmooth.IsChecked = quality == GraphicsQuality.Smooth;
        QBalanced.IsChecked = quality == GraphicsQuality.Balanced;
        QHD.IsChecked = quality == GraphicsQuality.HD;
    }

    private void SelectWindowTile()
    {
        WindowAutoTile.IsChecked = false;
        Window43Tile.IsChecked = false;
        Window1610Tile.IsChecked = false;
        Window169Tile.IsChecked = false;
        Window219Tile.IsChecked = false;
        Window32Tile.IsChecked = false;
        foreach (var rb in _windowButtons.Values) rb.IsChecked = false;

        var s = _windowSelection.Clone().Normalize();
        if (s.Mode == "auto")
        {
            WindowAutoTile.IsChecked = true;
            return;
        }
        if (s.Mode == "manual") return;
        var profileId = s.ProfileId;
        if (string.Equals(profileId, WindowSelectionService.AspectCards[0].ProfileId, StringComparison.OrdinalIgnoreCase) && s.Mode == "aspect")
            Window43Tile.IsChecked = true;
        else if (string.Equals(profileId, WindowSelectionService.AspectCards[1].ProfileId, StringComparison.OrdinalIgnoreCase) && s.Mode == "aspect")
            Window1610Tile.IsChecked = true;
        else if (string.Equals(profileId, WindowSelectionService.AspectCards[2].ProfileId, StringComparison.OrdinalIgnoreCase) && s.Mode == "aspect")
            Window169Tile.IsChecked = true;
        else if (string.Equals(profileId, WindowSelectionService.AspectCards[3].ProfileId, StringComparison.OrdinalIgnoreCase) && s.Mode == "aspect")
            Window219Tile.IsChecked = true;
        else if (string.Equals(profileId, WindowSelectionService.AspectCards[4].ProfileId, StringComparison.OrdinalIgnoreCase) && s.Mode == "aspect")
            Window32Tile.IsChecked = true;

        if (profileId != null && s.Mode == "size" && _windowButtons.TryGetValue(profileId, out var button))
            button.IsChecked = true;
    }

    private void SyncPending()
    {
        if (_binding) return;
        _profile = ReadProfile();
        _device = ReadDevice();
        _windowSelection.Normalize();
        App.State.SetPendingOptimization(_profile, _windowSelection, _device);
        UpdateHeroCards();
        UpdateResCompat();
        UpdateWindowPreview();
        UpdateLivePreview();
    }

    private void OnResRowClick(object sender, RoutedEventArgs e)
    {
        if (_binding || _profile == null) return;
        // Resolution tiles auto-follow the clarity gear so a 2K tile never leaves a stale manual override behind.
        if (ClarityGearCombo != null && ClarityGearCombo.SelectedIndex != 0)
        {
            _binding = true;
            try { ClarityGearCombo.SelectedIndex = 0; }
            finally { _binding = false; }
        }
        _profile = ReadProfile();
        SyncPending();
    }

    /// <summary>Emulator graphics tile only: changes GameLoop's profile — PUBG in-game targets stay untouched.</summary>
    private void OnGraphicsTileClick(object sender, RoutedEventArgs e)
    {
        if (_binding || _profile == null) return;
        if (sender is not FrameworkElement { Tag: string target }) return;
        var p = ReadProfile();
        p.SetEmulatorQuality(target switch
        {
            "Smooth" => GraphicsQuality.Smooth,
            "Balanced" => GraphicsQuality.Balanced,
            "HD" => GraphicsQuality.HD,
            _ => GraphicsQuality.Auto
        });
        _profile = p;
        SelectGraphicsTile(_profile.Quality);
        SyncPending();
    }

    private void OnPubgComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_binding || !IsLoaded || _profile == null) return;
        _profile = ReadProfile();
        SyncPending();
    }

    private void OnWindowAspectClick(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        if (sender is not FrameworkElement { Tag: string tag }) return;
        if (tag == "auto")
        {
            _windowSelection = new WindowSelection { Mode = "auto" };
        }
        else
        {
            var card = WindowSelectionService.AspectCards.FirstOrDefault(c => c.Id == tag);
            if (card == null) return;
            _windowSelection = new WindowSelection { Mode = "aspect", ProfileId = card.ProfileId };
        }
        SelectWindowTile();
        SyncPending();
    }

    private void OnWindowSizeClick(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        if (sender is not RadioButton { Tag: PerspectiveAspectProfile profile }) return;
        _windowSelection = new WindowSelection
        {
            Mode = "size",
            ProfileId = profile.Id,
            ManualWidth = profile.Width,
            ManualHeight = profile.Height
        };
        WindowWidthBox.Text = profile.Width.ToString();
        WindowHeightBox.Text = profile.Height.ToString();
        SelectWindowTile();
        SyncPending();
    }

    private void OnWindowManualClick(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        var L = App.State.L;
        if (!int.TryParse(WindowWidthBox.Text.Trim(), out var w) || !int.TryParse(WindowHeightBox.Text.Trim(), out var h) ||
            w < 800 || w > 3840 || h < 576 || h > 2160)
        {
            var err = L["Display.WindowManualInvalid"];
            WindowWarningText.Text = err;
            ResultText.Text = err;
            return;
        }
        _windowSelection = new WindowSelection { Mode = "manual", ManualWidth = w, ManualHeight = h };
        SelectWindowTile();
        SyncPending();
    }

    private void OnOpenKeymapEditor(object sender, RoutedEventArgs e)
    {
        (Window.GetWindow(this) as MainWindow)?.Navigate("input");
    }

    private void OnPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        var preset = PresetCatalog.QuickDisplayPresets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return;

        var p = ReadProfile();
        p.ApplyQuickPreset(preset);
        var L = App.State.L;
        var rtl = L.IsRtl;
        string msg;
        var opt = GameLoopResolutionCatalog.FindForProfile(p);
        var compat = GameLoopResolutionCatalog.CheckCompatibility(opt, p.RenderApi, App.State.PrimaryGpuName);
        if (!compat.Supported)
        {
            msg = rtl
                ? $"تم تجهيز الإعداد: {preset.Name}. تنبيه توافق: {compat.Reason} — سيُطبَّق الإعداد المطلوب كما اخترته."
                : $"Staged preset: {preset.Name}. Compatibility warning: {compat.Reason} The selected resolution will still be applied.";
        }
        else
        {
            msg = rtl
                ? $"تم تجهيز الإعداد: {preset.Name}. راجع المعاينة المباشرة ثم اضغط Apply optimization في الأسفل."
                : $"Staged preset: {preset.Name}. Review the live preview, then press Apply optimization at the bottom.";
        }
        _profile = p;
        BindProfile();
        SyncPending();
        ResultText.Text = msg;
        App.State.NotifyStatus(msg);
    }

    private DisplayProfile ReadProfile()
    {
        var p = (_profile ?? new DisplayProfile()).Clone();
        if (Res720?.IsChecked == true) { p.Width = 1280; p.Height = 720; }
        else if (Res1080?.IsChecked == true) { p.Width = 1920; p.Height = 1080; }
        else if (Res2K?.IsChecked == true) { p.Width = 2560; p.Height = 1440; }
        if (ClarityGearCombo?.SelectedItem is ComboBoxItem cg && int.TryParse(cg.Tag?.ToString(), out var cgv)) p.ClarityGear = cgv;

        if (ApiCombo?.SelectedItem is RenderApi api) p.RenderApi = api;
        if (MatchFpsCombo?.SelectedItem is ComboBoxItem mf && int.TryParse(mf.Content?.ToString(), out var mv)) p.MatchFps = mv;
        if (AaCombo?.SelectedItem is ComboBoxItem aa && int.TryParse(aa.Content?.ToString(), out var av)) p.AntiAliasing = av;

        if (MatchQualityCombo?.SelectedItem is ComboBoxItem mq)
            p.InGameGraphicsTarget = DisplayProfile.NormalizeInGameTarget(mq.Tag as string ?? mq.Content?.ToString());
        if (LobbyQualityCombo?.SelectedItem is ComboBoxItem lq)
            p.InGameLobbyGraphicsTarget = DisplayProfile.NormalizeInGameTarget(lq.Tag as string ?? lq.Content?.ToString());
        if (MatchFrameCombo?.SelectedItem is ComboBoxItem mfr)
            p.InGameFrameRateTarget = DisplayProfile.NormalizeInGameFrameRateTarget(mfr.Tag as string ?? mfr.Content?.ToString());
        if (LobbyFrameCombo?.SelectedItem is ComboBoxItem lfr)
            p.InGameLobbyFrameRateTarget = DisplayProfile.NormalizeInGameFrameRateTarget(lfr.Tag as string ?? lfr.Content?.ToString());

        p.Quality = QAuto?.IsChecked == true ? GraphicsQuality.Auto
            : QSmooth?.IsChecked == true ? GraphicsQuality.Smooth
            : QBalanced?.IsChecked == true ? GraphicsQuality.Balanced
            : QHD?.IsChecked == true ? GraphicsQuality.HD
            : p.Quality;

        if (DpiSlider != null) p.Dpi = (int)DpiSlider.Value;
        if (HighPerfGpuCheck != null) p.WindowsHighPerfGpu = HighPerfGpuCheck.IsChecked == true;
        if (RenderOptimizeCheck != null) p.RenderOptimizeEnabled = RenderOptimizeCheck.IsChecked == true;
        if (ShaderCacheCheck != null) p.LocalShaderCacheEnabled = ShaderCacheCheck.IsChecked == true;
        if (DisableFsoCheck != null) p.DisableFullscreenOptimizations = DisableFsoCheck.IsChecked == true;
        if (OverlayCheck != null) p.OverlayEnabled = OverlayCheck.IsChecked == true;
        p.Normalize();
        p.SanitizeComingSoonSelections();
        return p;
    }

    private DeviceProfile ReadDevice()
    {
        var d = (_device ?? App.State.DeviceConfig.LoadProfile()).Clone();
        if (EngineCoresSlider != null) d.CpuCores = (int)Math.Round(EngineCoresSlider.Value);
        if (EngineRamSlider != null) d.RamMb = (int)Math.Round(EngineRamSlider.Value);
        return d;
    }

    private DeviceProfile CurrentDevice() => _device ?? App.State.DeviceConfig.LoadProfile();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        SyncPending();
    }

    private void OnClarityGearChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        SyncPending();
    }

    private void OnHighPerfGpuChanged(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        SyncPending();
    }

    private void OnEngineOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        SyncPending();
    }

    private void OnAllocationChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_binding || !IsLoaded) return;
        UpdateAllocationUi();
        SyncPending();
    }

    private void OnResetAllocation(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        var baseline = App.State.DeviceConfig.LoadProfile();
        _binding = true;
        try
        {
            EngineCoresSlider.Value = Math.Clamp(baseline.CpuCores, (int)EngineCoresSlider.Minimum, (int)EngineCoresSlider.Maximum);
            EngineRamSlider.Value = Math.Clamp(baseline.RamMb, (int)EngineRamSlider.Minimum, (int)EngineRamSlider.Maximum);
        }
        finally
        {
            _binding = false;
        }
        UpdateAllocationUi();
        SyncPending();
    }

    private void UpdateAllocationUi()
    {
        if (EngineCoresValue == null || EngineRamValue == null) return;
        var L = App.State.L;
        var d = ReadDevice();
        EngineCoresValue.Text = $"{d.CpuCores} / {Environment.ProcessorCount} " + (L.IsRtl ? "أنوية منطقية" : "logical cores");
        EngineRamValue.Text = $"{d.RamMb} MB";
        var hostGb = HardwareTelemetryService.ReadMemory().TotalGb;
        var check = App.State.DeviceConfig.ValidateAgainstHost(d, Environment.ProcessorCount, hostGb);
        EngineAllocationWarning.Text = string.Join(" ", check.Warnings);
        var specs = string.IsNullOrWhiteSpace(d.Chipset)
            ? $"{d.Manufacturer} {d.Model}"
            : $"{d.Manufacturer} {d.Model} · {d.Chipset}";
        if (d.PhysicalCpuCores > 0 || d.PhysicalRamMb > 0)
        {
            var physicalMemory = d.PhysicalRamMb >= 1024
                ? $"{d.PhysicalRamMb / 1024} GB"
                : $"{d.PhysicalRamMb} MB";
            specs += L.IsRtl
                ? $" · {d.PhysicalCpuCores} أنوية · {physicalMemory} ذاكرة"
                : $" · {d.PhysicalCpuCores} cores / {physicalMemory}";
        }
        var host = L.IsRtl
            ? $"{Environment.ProcessorCount} أنوية منطقية / {hostGb:F1} GB ذاكرة"
            : $"{Environment.ProcessorCount} logical cores / {hostGb:F1} GB RAM";
        AllocationDeviceText.Text = (L.IsRtl ? "الجهاز: " : "Device: ") + specs +
                                    (L.IsRtl ? " · المضيف: " : " · Host: ") + host;
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_binding || !IsLoaded) return;
        UpdateSliderLabels();
        SyncPending();
    }

    private void UpdateSliderLabels()
    {
        if (DpiValue != null && DpiSlider != null) DpiValue.Text = $"{(int)DpiSlider.Value} DPI";
    }

    private void UpdateResCompat()
    {
        if (ResCompatText == null || Res2K == null) return;
        var L = App.State.L;
        var p = ReadProfile();
        var rtl = L.IsRtl;
        var opt = GameLoopResolutionCatalog.FindForProfile(p);
        var gpu = App.State.PrimaryGpuName;
        var compat = GameLoopResolutionCatalog.CheckCompatibility(opt, p.RenderApi, gpu);
        Res2K.IsEnabled = true;

        var lines = new List<string>();
        if (opt.PubgResolution >= 2)
        {
            if (!compat.Supported)
            {
                lines.Add(rtl
                    ? $"تنبيه توافق 2K/4K: GameLoop يوصي بـ NVIDIA GTX 1060 أو أعلى (الكرت المكتشف: {gpu}). ستُطبَّق الدقة المطلوبة كما اخترتها، لكن الأداء غير مضمون."
                    : $"2K/4K compatibility warning: GameLoop lists NVIDIA GTX 1060 or higher (detected GPU: {gpu}). The selected resolution will still be applied, but performance is not guaranteed.");
            }
            else if (p.RenderApi != RenderApi.Vulkan)
            {
                lines.Add(rtl
                    ? "Ultra HD 2K يحتاج Vulkan للعمل بموثوقية — غيّر Rendering API إلى Vulkan من تبويب Engine."
                    : "Ultra HD 2K needs Vulkan for reliable operation — set Rendering API to Vulkan in the Engine tab.");
            }
            else if (string.IsNullOrWhiteSpace(gpu))
            {
                lines.Add(rtl
                    ? "لم يتم التعرف على كرت الشاشة؛ GameLoop يشترط NVIDIA GTX 1060 أو أعلى لـ 2K."
                    : "GPU not detected; GameLoop lists Ultra HD 2K as requiring NVIDIA GTX 1060 or higher.");
            }
        }

        if (_monitorWidth <= 0 || _monitorHeight <= 0)
            RefreshMonitorMode();
        var window = WindowSelectionService.Resolve(_windowSelection, CurrentDevice());
        var derivedGear = GameLoopDisplayMapping.ClarityForResolution(p.Width, p.Height);
        if (DisplayProfile.IsClarityGearComingSoon(p.ClarityGear))
        {
            lines.Add(rtl
                ? "خيارا Quad HD 2K و Ultra HD 4K في clarity gear مقفلان مؤقتاً (قريباً) ولن يُطبَّقا."
                : "Quad HD 2K and Ultra HD 4K clarity gear options are locked (Coming Soon) and will not be applied.");
        }
        else if (p.ClarityGear is >= 1 and <= 5 && p.ClarityGear != derivedGear)
        {
            var label = GameLoopDisplayMapping.ClarityGearLabel(p.ClarityGear, p.Width, p.Height);
            var (targetW, targetH) = GameLoopDisplayMapping.TargetDimensions(p.ClarityGear, p.Width, p.Height, window.Profile.Aspect);
            var pubgLabel = GameLoopDisplayMapping.PubgResolutionMenuLabel(
                GameLoopDisplayMapping.PubgResolutionForProfile(p.ClarityGear, p.Width, p.Height));
            lines.Add(rtl
                ? $"جودة GameLoop (clarity gear) مضبوطة يدوياً: {label} بينما الدقة الأساسية {p.Width}×{p.Height}. ستُكتب الشاشة الافتراضية {targetW}×{targetH} حسب منظور النافذة مع دقة اللعب {pubgLabel}."
                : $"GameLoop Quality clarity gear set manually to {label} while base resolution is {p.Width}×{p.Height}. The emulator virtual display will be written as {targetW}×{targetH} for the selected Window aspect with Gaming Resolution {pubgLabel}.");
        }

        var desktopNote = GameLoopResolutionCatalog.DesktopWindowNote(p, window.Profile.Aspect, _monitorWidth, _monitorHeight, rtl);
        if (desktopNote != null) lines.Add(desktopNote);

        ResCompatText.Text = string.Join(Environment.NewLine, lines);
    }

    private void UpdateWindowPreview()
    {
        if (WindowWarningText == null || WindowPreviewFrame == null || WindowKeyCanvas == null) return;
        var L = App.State.L;
        var rtl = L.IsRtl;
        var device = CurrentDevice();
        var resolved = WindowSelectionService.Resolve(_windowSelection, device);
        var profile = resolved.Profile;

        WindowAutoSub.Text = device.Category == DeviceCategory.Tablet
            ? L["Display.WindowAutoSubTablet"]
            : L["Display.WindowAutoSubPhone"];
        Window43Sub.Text = L["Display.WindowAspectSub"];
        Window1610Sub.Text = L["Display.WindowAspectSub"];
        Window169Sub.Text = L["Display.WindowAspectSub"];
        Window219Sub.Text = L["Display.WindowAspectSub"];
        Window32Sub.Text = L["Display.WindowAspectSub"];

        WindowWarningText.Text = resolved.AspectSupported
            ? string.Empty
            : string.Format(L["Display.WindowWarning"], profile.Dimensions, profile.AspectLabel);

        // Only touch disk when the resolved window profile actually changes (not on every slider tick).
        var previewKey = PerspectiveProfileCatalog.StorageKey(profile);
        if (_windowLayout == null || !string.Equals(_previewProfileKey, previewKey, StringComparison.Ordinal))
        {
            _previewProfileKey = previewKey;
            _windowLayout = App.State.InputService.LoadProfileKeymap(profile);
            try
            {
                if (!string.IsNullOrWhiteSpace(_windowLayout.ReferenceImagePath) && File.Exists(_windowLayout.ReferenceImagePath))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(_windowLayout.ReferenceImagePath);
                    bmp.EndInit();
                    WindowHudImage.Source = bmp;
                    WindowHudImage.Visibility = Visibility.Visible;
                }
                else
                {
                    WindowHudImage.Source = null;
                    WindowHudImage.Visibility = Visibility.Collapsed;
                }
            }
            catch
            {
                WindowHudImage.Source = null;
                WindowHudImage.Visibility = Visibility.Collapsed;
            }
        }

        var aspect = profile.Aspect;
        const double maxW = 440;
        const double maxH = 220;
        double w, h;
        if (aspect >= maxW / maxH) { w = maxW; h = Math.Max(90, w / aspect); }
        else { h = maxH; w = Math.Max(120, h * aspect); }
        WindowPreviewFrame.Width = w;
        WindowPreviewFrame.Height = h;
        WindowKeyCanvas.Width = w;
        WindowKeyCanvas.Height = h;
        WindowKeyCanvas.Children.Clear();

        if (_windowLayout != null)
        {
            var visualScale = _windowLayout.Bindings.Count > 40 ? 0.72 : 0.9;
            foreach (var pin in _windowLayout.Bindings)
            {
                var (pw, ph) = KeymapLayoutEngine.PinSizeForCanvas(pin, w, h);
                pw = Math.Max(12, pw * visualScale);
                ph = Math.Max(11, ph * visualScale);
                var border = new Border
                {
                    Width = pw,
                    Height = ph,
                    Background = new SolidColorBrush(Color.FromArgb(235, 56, 189, 248)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(6, 17, 31)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(Math.Min(ph, pw) * 0.35),
                    Child = new TextBlock
                    {
                        Text = pin.KeyLabel,
                        Foreground = new SolidColorBrush(Color.FromRgb(6, 17, 31)),
                        FontWeight = FontWeights.Bold,
                        FontSize = Math.Clamp(ph * 0.40, 6, 10),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Canvas.SetLeft(border, pin.XPercent / 100.0 * w - pw / 2);
                Canvas.SetTop(border, pin.YPercent / 100.0 * h - ph / 2);
                WindowKeyCanvas.Children.Add(border);
            }
        }

        var keysWord = rtl ? "مفتاح" : "keys";
        var compatText = profile.GameLoopAspectSupported
            ? $"GameLoop {GameLoopDisplayMapping.AspectLabel(profile.GameLoopAspectId)}"
            : L["Display.WindowNoPreset"];
        var prefix = resolved.IsAuto ? $"{L["Display.WindowAuto"]} → " : string.Empty;
        var keymapNote = App.State.Settings.IncludeKeymapOnApply
            ? string.Empty
            : $" · {L["Display.WindowKeymapOff"]}";
        WindowPreviewCaption.Text =
            $"{L["Display.WindowPreview"]}: {prefix}{profile.Name} · {profile.Dimensions} · {profile.AspectLabel} · " +
            $"{_windowLayout?.Bindings.Count ?? 0} {keysWord} · GL FINAL · {compatText}{keymapNote}";
    }

    private void UpdateLivePreview()
    {
        if (DiffList == null || LivePreviewSummary == null || LivePreviewEmpty == null) return;
        var L = App.State.L;
        var rtl = L.IsRtl;
        var savedDisplay = App.State.GetBaselineDisplay();
        var savedWindow = App.State.GetBaselineWindow();
        var device = CurrentDevice();
        var savedDevice = App.State.DeviceConfig.LoadProfile();
        var diffs = UnifiedOptimizationPlanner.BuildLiveDiff(savedDisplay, ReadProfile(), savedWindow, _windowSelection, device, savedDevice);
        DiffList.ItemsSource = diffs;
        LivePreviewEmpty.Visibility = diffs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LivePreviewEmpty.Text = L["Display.LivePreviewEmpty"];
        LivePreviewSummary.Text = diffs.Count == 0
            ? (rtl ? "لا توجد تغييرات مجهزة حالياً." : "No staged changes right now.")
            : (rtl ? $"تم تجهيز {diffs.Count} تغيير(ات):" : $"{diffs.Count} change(s) staged:");
    }

    private void UpdateHeroCards()
    {
        if (HeroResText == null || HeroDpiText == null || HeroQualityText == null ||
            HeroApiText == null || HeroLayoutText == null || HeroMatchText == null)
            return;

        var p = ReadProfile();
        var device = CurrentDevice();
        var window = WindowSelectionService.Resolve(_windowSelection, device);
        var (targetW, targetH) = GameLoopDisplayMapping.TargetDimensions(p.ClarityGear, p.Width, p.Height, window.Profile.Aspect);
        var targetPubg = GameLoopDisplayMapping.PubgResolutionForProfile(p.ClarityGear, p.Width, p.Height);
        HeroResText.Text = $"{GameLoopDisplayMapping.PubgResolutionMenuLabel(targetPubg)} · {targetW}×{targetH}";
        HeroDpiText.Text = p.Dpi.ToString();
        HeroQualityText.Text = p.Quality.ToString();
        var f = PubgGraphicsTierCatalog.FindFrame(p.InGameFrameRateTarget);
        HeroMatchText.Text = f != null ? f.Label : p.MatchFpsLabel;
        HeroApiText.Text = p.RenderApi == RenderApi.OpenGLPlus ? "OpenGL+" : p.RenderApi.ToString();
        HeroLayoutText.Text = $"{window.Dimensions} · {window.AspectLabel}";
    }

    private static void SelectByContent(ComboBox? combo, string val)
    {
        if (combo == null || combo.Items.Count == 0) return;
        foreach (ComboBoxItem item in combo.Items)
            if (string.Equals(item.Content?.ToString(), val, StringComparison.OrdinalIgnoreCase)) { combo.SelectedItem = item; return; }
        combo.SelectedIndex = 0;
    }

    private static void SelectComboByTag(ComboBox? combo, string tag)
    {
        if (combo == null || combo.Items.Count == 0) return;
        foreach (ComboBoxItem item in combo.Items)
            if (item.Tag is string t && string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) { combo.SelectedItem = item; return; }
        combo.SelectedIndex = 0;
    }

    private void UpdateNowLabels()
    {
        var L = App.State.L;
        var unknown = $"{L["Display.Now"]}: {L["Display.NowUnknown"]}";
        if (_saveNow == null)
        {
            MatchFrameNow.Text = unknown;
            MatchQualityNow.Text = unknown;
            LobbyFrameNow.Text = unknown;
            LobbyQualityNow.Text = unknown;
            return;
        }
        var v = _saveNow;
        var now = L["Display.Now"];
        MatchFrameNow.Text = $"{now}: {PubgGraphicsTierCatalog.MenuFrameLabel(v.BattleFps)}";
        MatchQualityNow.Text = $"{now}: {PubgGraphicsTierCatalog.MenuQualityLabel(v.BattleQuality)}";
        LobbyFrameNow.Text = $"{now}: {PubgGraphicsTierCatalog.MenuFrameLabel(v.LobbyFps)}";
        LobbyQualityNow.Text = $"{now}: {PubgGraphicsTierCatalog.MenuQualityLabel(v.LobbyQuality)}";
    }

    private void OnOverlayToggle(object sender, RoutedEventArgs e)
    {
        if (_binding || !IsLoaded) return;
        var visible = OverlayCheck.IsChecked == true;
        App.State.SetHudOverlay(visible, OverlayOpacitySlider?.Value ?? 85, OverlayScaleSlider?.Value ?? 100);
        SyncPending();
    }

    private void OnPubgAdbConsentChanged(object sender, RoutedEventArgs e)
    {
        if (_binding) return;
        App.State.Settings.ApplyPubgInGameOnApply = PubgAdbCheck.IsChecked == true;
        App.State.Store.Save("settings.json", App.State.Settings);
        if (IsLoaded) SyncPending();
    }

    private void SetInGameBusy(bool busy)
    {
        if (InGameReadBtn != null) InGameReadBtn.IsEnabled = !busy;
        if (ReadFromPubgBtn != null) ReadFromPubgBtn.IsEnabled = !busy;
        if (InGameUndoBtn != null) InGameUndoBtn.IsEnabled = !busy;
        if (InGameProgress != null) InGameProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private PubgInGameGraphicsService CreateInGameService() => new(App.State.Store, App.State.InstallInfo);

    private async void OnReadInGameSave(object sender, RoutedEventArgs e)
    {
        if (_binding || _inGameBusy) return;
        _inGameBusy = true;
        SetInGameBusy(true);
        InGameStatusText!.Text = App.State.L.IsRtl ? "جاري قراءة ملف الحفظ الحالي..." : "Reading current save...";
        try
        {
            var svc = CreateInGameService();
            var res = await Task.Run(() => svc.Read());
            if (!res.Ok || res.Values == null)
            {
                _saveNow = null;
                UpdateNowLabels();
                InGameStatusText.Text = (App.State.L.IsRtl ? "فشلت القراءة: " : "Read failed: ") + res.Message;
            }
            else
            {
                _saveNow = res.Values;
                UpdateNowLabels();
                var v = res.Values;
                InGameStatusText.Text = $"Current save: Match {v.QualityLabel(v.BattleQuality)} / {v.FrameLabel(v.BattleFps)} · Lobby {v.QualityLabel(v.LobbyQuality)} / {v.FrameLabel(v.LobbyFps)}";
            }
            App.State.NotifyStatus(InGameStatusText.Text);
        }
        catch (Exception ex)
        {
            InGameStatusText.Text = (App.State.L.IsRtl ? "خطأ في القراءة: " : "Read error: ") + ex.Message;
        }
        finally
        {
            _inGameBusy = false;
            SetInGameBusy(false);
        }
    }

    private async void OnUndoInGame(object sender, RoutedEventArgs e)
    {
        if (_binding || _inGameBusy) return;
        _inGameBusy = true;
        SetInGameBusy(true);
        InGameStatusText!.Text = App.State.L.IsRtl ? "جاري استعادة آخر نسخة احتياطية داخل اللعبة..." : "Restoring the last in-game backup...";
        try
        {
            var svc = CreateInGameService();
            var res = await Task.Run(() => svc.UndoLast());
            if (res.After != null)
            {
                _saveNow = res.After;
                UpdateNowLabels();
            }
            InGameStatusText.Text = res.Summary;
            App.State.NotifyStatus(res.Summary);
        }
        catch (Exception ex)
        {
            InGameStatusText.Text = (App.State.L.IsRtl ? "فشل التراجع: " : "Undo failed: ") + ex.Message;
        }
        finally
        {
            _inGameBusy = false;
            SetInGameBusy(false);
        }
    }

    private void OnOverlayOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_binding || OverlayOpacityValue == null) return;
        var val = (int)OverlayOpacitySlider.Value;
        OverlayOpacityValue.Text = $"{val}%";
        if (OverlayCheck?.IsChecked == true)
            App.State.SetHudOverlay(true, val, OverlayScaleSlider?.Value ?? 100);
    }

    private void OnOverlayScaleChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_binding || OverlayScaleValue == null) return;
        var val = (int)OverlayScaleSlider.Value;
        OverlayScaleValue.Text = $"{val}%";
        if (OverlayCheck?.IsChecked == true)
            App.State.SetHudOverlay(true, OverlayOpacitySlider?.Value ?? 85, val);
    }

    private void OnDiscardPending(object sender, RoutedEventArgs e)
    {
        var rtl = App.State.L.IsRtl;
        _profile = App.State.DisplayConfig.LoadProfile();
        _windowSelection = App.State.GetBaselineWindow();
        _savedDevice = App.State.DeviceConfig.LoadProfile();
        _device = _savedDevice.Clone();
        App.State.ClearPendingOptimization();
        BindProfile();
        var msg = rtl
            ? "تم تجاهل التغييرات المجهزة والعودة إلى الإعدادات المحفوظة."
            : "Staged changes discarded — back to the saved settings.";
        ResultText.Text = msg;
        App.State.NotifyStatus(msg);
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var rtl = App.State.L.IsRtl;
        if (RestoreBtn != null) RestoreBtn.IsEnabled = false;
        try
        {
            var (running, _) = HardwareTelemetryService.ReadGameLoopProcesses();
            if (running > 0)
            {
                var confirm = rtl
                    ? $"يوجد {running} عملية GameLoop قيد التشغيل. ستُغلق GameLoop بالكامل قبل استعادة النسخة الاحتياطية ثم تُعاد تشغيلها. متابعة؟"
                    : $"{running} GameLoop process(es) are running. GameLoop will be closed completely before restoring the backup, then relaunched. Continue?";
                if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", Window.GetWindow(this)))
                    return;
                ResultText.Text = rtl ? "جاري إغلاق GameLoop قبل الاستعادة..." : "Closing GameLoop before restore...";
                var close = await Task.Run(() => SystemIntegrationService.CloseGameLoopAll());
                if (close.RemainingProcesses.Count > 0)
                {
                    ResultText.Text = close.Message;
                    App.State.NotifyStatus(close.Message);
                    return;
                }
                await Task.Delay(600);
            }

            ResultText.Text = rtl ? "جاري استعادة النسخة الاحتياطية..." : "Restoring backup profile...";
            var res = await Task.Run(() => App.State.DisplayConfig.RestoreBackup(App.State.InstallInfo));
            if (res.Success)
            {
                _profile = App.State.DisplayConfig.LoadProfile();
                _previewProfileKey = null;
                BindProfile();
                SyncPending();
                if (running > 0)
                    App.State.TryLaunchGameLoop(out _);
            }
            ResultText.Text = res.Message;
            App.State.NotifyStatus(res.Message);
        }
        catch (Exception ex)
        {
            ResultText.Text = ex.Message;
            App.State.NotifyStatus(ex.Message);
        }
        finally
        {
            if (RestoreBtn != null) RestoreBtn.IsEnabled = true;
        }
    }
}
