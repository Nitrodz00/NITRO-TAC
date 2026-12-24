using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class PerspectiveProfilesView : UserControl
{
    private const double PreviewWidthMax = 800;
    private const double PreviewHeightMax = 400;

    private KeymapLayout _layout = null!;
    private PerspectiveAspectProfile _profile = null!;
    private Border? _dragPin;
    private Point _dragStart;
    private double _pinStartLeft;
    private double _pinStartTop;
    private bool _busy;

    public PerspectiveProfilesView()
    {
        InitializeComponent();
        var L = App.State.L;
        ProfilesTitle.Text = L["Input.PerspProfilesTitle"];
        ProfilesNote.Text = L["Input.PerspProfilesNote"];
        DragHintText.Text = L["Input.DragHint"] + " " + L["Input.PreviewOnlyNote"];
        SaveKeymapBtn.Content = L["Input.SaveKeymap"];
        RevertOriginalBtn.Content = L["Input.RevertOriginal"];
        RestoreOriginalActiveBtn.Content = L["Input.RestoreOriginalActive"];
        LoadHudBtn.Content = L["Input.LoadHud"];
        ExportKeymapBtn.Content = L["Input.ExportKeymap"];
        ImportKeymapBtn.Content = L["Input.ImportKeymap"];

        LoadActiveWindowProfile();
        TryLoadReferenceImage(_layout.ReferenceImagePath);
        UpdateCanvasSize();
        RenderPins();
        ShowPreviewStatus();
    }

    /// <summary>The editor always edits the Window profile currently selected in Display & Graphics → Window.</summary>
    private void LoadActiveWindowProfile()
    {
        var state = App.State;
        var L = state.L;
        var selection = state.GetPendingWindow();
        var device = state.GetPendingDevice();
        var resolved = WindowSelectionService.Resolve(selection, device);
        _profile = resolved.Profile;
        _layout = state.InputService.LoadProfileKeymap(_profile);

        var compat = _profile.GameLoopAspectSupported
            ? $"GameLoop {GameLoopDisplayMapping.AspectLabel(_profile.GameLoopAspectId)}"
            : L["Input.CardKeymapOnly"];
        ActiveProfileText.Text = $"{L["Input.PerspEditing"]}: {_profile.Name} · {_profile.Dimensions} · {_profile.AspectLabel}";
        ActiveProfileHint.Text = resolved.AspectSupported
            ? $"{L["Input.PerspEditingHint"]} · {compat}"
            : $"{L["Input.PerspEditingHint"]} · {string.Format(L["Display.WindowWarning"], _profile.Dimensions, _profile.AspectLabel)}";
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragPin != null) return;
        LoadActiveWindowProfile();
        TryLoadReferenceImage(_layout.ReferenceImagePath);
        UpdateCanvasSize();
        RenderPins();
        ShowPreviewStatus();
    }

    private void UpdateCanvasSize()
    {
        var aspect = _profile.Height > 0 ? _profile.Aspect : 16.0 / 9.0;
        double w, h;
        if (aspect >= PreviewWidthMax / PreviewHeightMax)
        {
            w = PreviewWidthMax;
            h = Math.Max(120, Math.Round(w / aspect));
        }
        else
        {
            h = PreviewHeightMax;
            w = Math.Round(h * aspect);
        }
        PreviewFrame.Width = Math.Max(220, w);
        PreviewFrame.Height = Math.Max(120, h);
        KeyCanvas.Width = PreviewFrame.Width;
        KeyCanvas.Height = PreviewFrame.Height;
    }

    private void ShowPreviewStatus()
    {
        var L = App.State.L;
        var compat = _profile.GameLoopAspectSupported
            ? $"GameLoop {GameLoopDisplayMapping.AspectLabel(_profile.GameLoopAspectId)}"
            : L["Input.CardKeymapOnly"];
        PreviewStatus.Text = $"{L["Input.ProfilePreview"]}: {_profile.Name} · {_layout.Bindings.Count} keys · {compat} — {L["Input.PreviewOnlyNote"]}";
    }

    private void TryLoadReferenceImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            HudImage.Source = null;
            return;
        }
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            HudImage.Source = bmp;
        }
        catch
        {
            HudImage.Source = null;
        }
    }

    private void RenderPins()
    {
        KeyCanvas.Children.Clear();
        if (_layout == null) return;
        var w = KeyCanvas.Width > 0 ? KeyCanvas.Width : PreviewFrame.Width;
        var h = KeyCanvas.Height > 0 ? KeyCanvas.Height : PreviewFrame.Height;
        if (w <= 0 || h <= 0) return;

        var visualScale = _layout.Bindings.Count > 40 ? 0.82 : 1.0;
        foreach (var pin in _layout.Bindings)
        {
            var (pw, ph) = KeymapLayoutEngine.PinSizeForCanvas(pin, w, h);
            pw = Math.Max(15, pw * visualScale);
            ph = Math.Max(13, ph * visualScale);
            var border = new Border
            {
                Width = pw,
                Height = ph,
                Background = new SolidColorBrush(Color.FromArgb(235, 56, 189, 248)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(6, 17, 31)),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(Math.Min(ph, pw) * 0.35),
                Cursor = Cursors.SizeAll,
                Tag = pin,
                ToolTip = $"{pin.ActionName} ({pin.XPercent:F1}%, {pin.YPercent:F1}%)",
                Child = new TextBlock
                {
                    Text = pin.KeyLabel,
                    Foreground = new SolidColorBrush(Color.FromRgb(6, 17, 31)),
                    FontWeight = FontWeights.Bold,
                    FontSize = Math.Clamp(ph * 0.40, 7, 11),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            border.MouseLeftButtonDown += OnPinDown;
            border.MouseMove += OnPinMove;
            border.MouseLeftButtonUp += OnPinUp;
            Canvas.SetLeft(border, pin.XPercent / 100.0 * w - pw / 2);
            Canvas.SetTop(border, pin.YPercent / 100.0 * h - ph / 2);
            KeyCanvas.Children.Add(border);
        }
    }

    private void OnPinDown(object sender, MouseButtonEventArgs e)
    {
        if (_busy || sender is not Border b) return;
        _dragPin = b;
        _dragStart = e.GetPosition(KeyCanvas);
        _pinStartLeft = Canvas.GetLeft(b);
        _pinStartTop = Canvas.GetTop(b);
        b.CaptureMouse();
        e.Handled = true;
    }

    private void OnPinMove(object sender, MouseEventArgs e)
    {
        if (_dragPin == null || sender != _dragPin) return;
        var pos = e.GetPosition(KeyCanvas);
        var w = Math.Max(1, KeyCanvas.ActualWidth > 0 ? KeyCanvas.ActualWidth : KeyCanvas.Width);
        var h = Math.Max(1, KeyCanvas.ActualHeight > 0 ? KeyCanvas.ActualHeight : KeyCanvas.Height);
        var left = Math.Clamp(_pinStartLeft + (pos.X - _dragStart.X), 0, Math.Max(0, w - _dragPin.Width));
        var top = Math.Clamp(_pinStartTop + (pos.Y - _dragStart.Y), 0, Math.Max(0, h - _dragPin.Height));
        Canvas.SetLeft(_dragPin, left);
        Canvas.SetTop(_dragPin, top);
        if (_dragPin.Tag is KeyBindingPin pin)
        {
            pin.XPercent = Math.Round(Math.Clamp((left + _dragPin.Width / 2) / w * 100.0, 0, 100), 2);
            pin.YPercent = Math.Round(Math.Clamp((top + _dragPin.Height / 2) / h * 100.0, 0, 100), 2);
        }
    }

    private void OnPinUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragPin == null) return;
        _dragPin.ReleaseMouseCapture();
        _dragPin = null;
        e.Handled = true;
        if (_layout != null)
        {
            // Clamp only: stacked keys (medicine wheel, Z/L) are intentional in GL FINAL.
            KeymapLayoutEngine.ClampPins(_layout);
            try
            {
                App.State.InputService.SaveProfileKeymap(_profile, _layout);
                StatusText.Text = $"{App.State.L["Input.LayoutSaved"]} {_profile.Name}. {App.State.L["Input.PreviewOnlyNote"]}";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Save failed: " + ex.Message;
            }
            RenderPins();
            ShowPreviewStatus();
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ApplyProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        RestoreOriginalActiveBtn.IsEnabled = !busy;
        SaveKeymapBtn.IsEnabled = !busy;
        RevertOriginalBtn.IsEnabled = !busy;
        LoadHudBtn.IsEnabled = !busy;
        ExportKeymapBtn.IsEnabled = !busy;
        ImportKeymapBtn.IsEnabled = !busy;
    }

    private void OnRevertOriginal(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var L = App.State.L;
        _layout = App.State.InputService.RevertProfileKeymap(_profile);
        TryLoadReferenceImage(_layout.ReferenceImagePath);
        RenderPins();
        ShowPreviewStatus();
        StatusText.Text = $"{L["Input.LayoutReverted"]} {_profile.Name}. {L["Input.PreviewOnlyNote"]}";
    }

    private void OnSaveKeymap(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            App.State.InputService.SaveProfileKeymap(_profile, _layout);
            StatusText.Text = $"{App.State.L["Input.LayoutSaved"]} {_profile.Name}. {App.State.L["Input.PreviewOnlyNote"]}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Save failed: " + ex.Message;
        }
    }

    private async void OnRestoreOriginalActive(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var L = App.State.L;
        var rtl = L.IsRtl;
        var svc = new GameLoopKeymapProfileService(dataDir: App.State.Store.BaseDirectory);
        var hasGameLoopBackup = svc.HasOriginalBackup;
        var hasLocalBackup = App.State.InputService.HasOriginalActiveBackup();
        if (!hasGameLoopBackup && !hasLocalBackup)
        {
            StatusText.Text = L["Input.NoOriginalBackup"];
            return;
        }

        SetBusy(true);
        try
        {
            var (running, _) = HardwareTelemetryService.ReadGameLoopProcesses();
            if (hasGameLoopBackup && running > 0)
            {
                var confirm = rtl
                    ? "سيتم إغلاق GameLoop مؤقتاً لاستعادة المخطط الأصلي ثم إعادة تشغيل PUBG. متابعة؟"
                    : "GameLoop will be closed to restore your original keymap, then PUBG relaunched. Continue?";
                if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", Window.GetWindow(this)))
                {
                    StatusText.Text = rtl ? "لم تتم الاستعادة." : "Restore cancelled.";
                    return;
                }
                var closeRes = await Task.Run(() => SystemIntegrationService.CloseGameLoopAll());
                if (closeRes.RemainingProcesses.Count > 0)
                {
                    StatusText.Text = rtl
                        ? "لم يُغلق GameLoop بالكامل — لم تتم الاستعادة. وافق على نافذة UAC ثم أعد المحاولة."
                        : "GameLoop is still running — restore was not applied. Approve the UAC prompt and try again.";
                    return;
                }
                await Task.Delay(800);
            }

            if (hasGameLoopBackup)
            {
                StatusText.Text = rtl ? "جارٍ استعادة المخطط الأصلي..." : "Restoring original keymap...";
                var res = await Task.Run(() => svc.RestoreOriginal());
                if (!res.Success)
                {
                    StatusText.Text = res.Message;
                    return;
                }
            }

            App.State.InputService.RestoreOriginalActiveKeymap();
            LoadActiveWindowProfile();
            TryLoadReferenceImage(_layout.ReferenceImagePath);
            UpdateCanvasSize();
            RenderPins();
            ShowPreviewStatus();
            StatusText.Text = L["Input.OriginalRestored"];
            App.State.NotifyStatus(StatusText.Text);
            if (hasGameLoopBackup && running > 0)
            {
                var (stillRunning, _) = HardwareTelemetryService.ReadGameLoopProcesses();
                if (stillRunning == 0)
                    App.State.TryLaunchGame(PresetCatalog.GameTargets[0], out _);
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "Restore failed: " + ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnLoadHud(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dlg = new OpenFileDialog
        {
            Title = "Select HUD Screenshot",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dlg.ShowDialog() != true) return;
        _layout.ReferenceImagePath = dlg.FileName;
        try { App.State.InputService.SaveProfileKeymap(_profile, _layout); } catch { }
        TryLoadReferenceImage(dlg.FileName);
        StatusText.Text = $"{App.State.L["Input.ProfilePreview"]}: {Path.GetFileName(dlg.FileName)}";
    }

    private void OnExportKeymap(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dlg = new SaveFileDialog
        {
            Filter = "JSON (*.json)|*.json",
            FileName = $"nitro-keymap-{PerspectiveProfileCatalog.StorageKey(_profile)}.json"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            App.State.InputService.ExportKeymap(_layout, dlg.FileName);
            StatusText.Text = $"Exported keymap to {dlg.FileName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Export failed: " + ex.Message;
        }
    }

    private void OnImportKeymap(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dlg = new OpenFileDialog { Title = "Import keymap JSON", Filter = "JSON (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var loaded = App.State.InputService.ImportKeymap(dlg.FileName);
            if (loaded == null) { StatusText.Text = "Invalid keymap JSON."; return; }
            loaded.Bindings ??= [];
            loaded.ProfileId = PerspectiveProfileCatalog.StorageKey(_profile);
            loaded.Name = _profile.Name;
            loaded.ResolutionWidth = _profile.Width;
            loaded.ResolutionHeight = _profile.Height;
            _layout = loaded;
            KeymapLayoutEngine.ClampPins(_layout);
            App.State.InputService.SaveProfileKeymap(_profile, _layout);
            TryLoadReferenceImage(_layout.ReferenceImagePath);
            UpdateCanvasSize();
            RenderPins();
            ShowPreviewStatus();
            StatusText.Text = $"Imported {_layout.Name}. {App.State.L["Input.PreviewOnlyNote"]}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Import failed: " + ex.Message;
        }
    }
}
