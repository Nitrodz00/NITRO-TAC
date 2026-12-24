using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class DeviceView : UserControl
{
    private readonly double _hostRamGb;
    private DeviceProfile _profile;
    private DeviceProfile? _previous;

    public DeviceView()
    {
        InitializeComponent();
        var L = App.State.L;
        TitleText.Text = L["Device.Title"];
        DescText.Text = L["Device.Desc"];
        CurrentLabel.Text = L["Device.Current"];
        ChooseTitle.Text = L["Device.Choose"];
        SelectedDeviceNote.Text = L["Device.SelectedNote"];
        AllocationMovedNote.Text = L["Device.AllocationMoved"];
        CertifiedTitle.Text = L["Device.CertifiedTitle"];
        CertifiedNote.Text = L["Device.CertifiedNote"];
        CustomTitle.Text = L["Device.CustomTitle"];
        CustomNote.Text = L["Device.CustomNote"];
        CustomManufacturerLabel.Text = L["Device.CustomManufacturer"];
        CustomModelLabel.Text = L["Device.CustomModel"];
        CustomBoardLabel.Text = L["Device.CustomBoard"];
        CustomNameLabel.Text = L["Device.CustomName"];
        CustomChipsetLabel.Text = L["Device.CustomChipset"];
        CustomSpecLabel.Text = L["Device.CustomSpec"];
        SaveCustomBtn.Content = L["Device.SaveCustom"];
        SavedCustomTitle.Text = L["Device.SavedCustom"];
        RefreshBtn.Content = L["Device.Refresh"];
        UndoBtn.Content = L["Device.Undo"];
        ApplyBtn.Content = L["Device.Apply"];
        HostHwTitle.Text = L["Device.HostHw"];
        WinGpuBtn.Content = L["Device.WinGpu"];
        WinDispBtn.Content = L["Device.WinDisp"];

        (_, _hostRamGb, _) = HardwareTelemetryService.ReadMemory();

        var cpu = HardwareTelemetryService.ReadCpuName();
        HostHardwareText.Text = $"{cpu} · {Environment.ProcessorCount} logical CPUs · {_hostRamGb:F1} GiB usable RAM";
        GlStatusPill.Text = App.State.InstallInfo.Detected ? L["Home.Detected"] : L["Home.NotDetected"];

        _profile = App.State.GetPendingDevice();
        _previous = App.State.DeviceConfig.LoadProfile();
        BindCurrent();
        BindSelected();
        BuildPresetCards();
        BuildCustomCards();
        Loaded += OnViewLoaded;
    }

    private void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        _previous = App.State.DeviceConfig.LoadProfile();
        _profile = App.State.GetPendingDevice();
        BindCurrent();
        BindSelected();
        BuildPresetCards();
        BuildCustomCards();
    }

    private void BindCurrent()
    {
        var saved = App.State.DeviceConfig.LoadProfile();
        CurrentDeviceTitle.Text = saved.Name;
        CurrentDeviceMeta.Text = $"{saved.Manufacturer} · {saved.Model} · Board {saved.Board}";
        CurrentDeviceSpec.Text = string.IsNullOrWhiteSpace(saved.SpecNote)
            ? SpecLine(saved)
            : $"{SpecLine(saved)} — {saved.SpecNote}";
        CurrentAllocationText.Text = string.Format(App.State.L["Device.CurrentAllocation"], saved.CpuCores, saved.RamMb);
    }

    private static string SpecLine(DeviceProfile p)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.Chipset)) parts.Add(p.Chipset);
        if (p.PhysicalCpuCores > 0) parts.Add($"{p.PhysicalCpuCores} physical cores");
        if (p.PhysicalRamMb > 0) parts.Add($"{p.PhysicalRamMb / 1024.0:0.#} GB RAM");
        return string.Join(" · ", parts);
    }

    private void BindSelected()
    {
        SelectedName.Text = _profile.Name;
        SelectedMeta.Text = $"{_profile.Manufacturer} · {_profile.Model} · Board {_profile.Board}";
        SelectedSpec.Text = SpecLine(_profile);
        SelectedAllocation.Text = string.Format(App.State.L["Device.SelectedAllocation"], _profile.CpuCores, _profile.RamMb);
        var val = App.State.DeviceConfig.ValidateAgainstHost(_profile, Environment.ProcessorCount, _hostRamGb);
        WarningText.Text = val.Warnings.Count > 0
            ? string.Join(" ", val.Warnings)
            : App.State.L["Device.HeadroomOk"];
    }

    private void StageSelection(DeviceProfile p)
    {
        var state = App.State;
        state.SetPendingOptimization(state.GetPendingDisplay(), state.GetPendingWindow(), p);
    }

    private Border BuildDeviceRow(DeviceProfile p, bool selected, string badge, Action onSelect, Action? onCopyToCustom, Action? onDelete = null)
    {
        var accent = (Brush)FindResource("AccentBrightBrush");
        var muted = (Brush)FindResource("TextMutedBrush");
        var teal = (Brush)FindResource("TealBrush");
        var borderBrush = (Brush)FindResource(selected ? "AccentBrush" : "BorderInputBrush");

        var stack = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.Bold, FontSize = 13.5 });
        titleRow.Children.Add(new TextBlock
        {
            Text = "  ·  " + badge,
            FontSize = 11,
            Foreground = selected ? accent : muted,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(titleRow);
        stack.Children.Add(new TextBlock
        {
            Text = $"{p.Manufacturer} · {p.Model} · Board {p.Board}",
            FontSize = 12,
            Foreground = accent,
            Margin = new Thickness(0, 2, 0, 0)
        });
        stack.Children.Add(new TextBlock
        {
            Text = SpecLine(p),
            FontSize = 11.5,
            Foreground = teal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        if (!string.IsNullOrWhiteSpace(p.SpecNote))
        {
            stack.Children.Add(new TextBlock
            {
                Text = p.SpecNote,
                FontSize = 11,
                Foreground = muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }
        stack.Children.Add(new TextBlock
        {
            Text = string.Format(App.State.L["Device.SelectedAllocation"], p.CpuCores, p.RamMb),
            FontSize = 11,
            Foreground = muted,
            Margin = new Thickness(0, 3, 0, 0)
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
        if (!selected)
        {
            var select = new Button
            {
                Content = App.State.L["Device.Select"],
                Style = (Style)FindResource("SecondaryButtonStyle"),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 0)
            };
            select.Click += (_, _) => onSelect();
            buttons.Children.Add(select);
        }
        else
        {
            buttons.Children.Add(new TextBlock
            {
                Text = App.State.L["Device.SelectedTag"],
                Foreground = accent,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
        }
        if (onCopyToCustom != null)
        {
            var copy = new Button
            {
                Content = App.State.L["Device.CopyToCustom"],
                Style = (Style)FindResource("SecondaryButtonStyle"),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 0)
            };
            copy.Click += (_, _) => onCopyToCustom();
            buttons.Children.Add(copy);
        }
        if (onDelete != null)
        {
            var del = new Button
            {
                Content = App.State.L["Device.Delete"],
                Style = (Style)FindResource("DangerButtonStyle"),
                Padding = new Thickness(10, 3, 10, 3)
            };
            del.Click += (_, _) => onDelete();
            buttons.Children.Add(del);
        }
        stack.Children.Add(buttons);

        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(7, 27, 23)),
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = stack
        };
    }

    private void BuildPresetCards()
    {
        PresetHost.Children.Clear();
        var selectedId = _profile.Id;
        var category = App.State.L;
        foreach (var preset in PresetCatalog.DevicePresets)
        {
            var p = preset;
            var badge = p.Category == DeviceCategory.Tablet ? category["Device.BadgeTablet"] : category["Device.BadgePhone"];
            var row = BuildDeviceRow(p, string.Equals(p.Id, selectedId, StringComparison.OrdinalIgnoreCase), badge,
                () => { _profile = p.Clone(); StageSelection(_profile); BindSelected(); BuildPresetCards(); BuildCustomCards(); StatusText.Text = string.Format(category["Device.Picked"], p.Name); },
                () => CopyToCustomForm(p),
                null);
            PresetHost.Children.Add(row);
        }
    }

    private void BuildCustomCards()
    {
        CustomHost.Children.Clear();
        var customs = App.State.DeviceConfig.LoadCustomDevices();
        var L = App.State.L;
        SavedCustomEmpty.Visibility = customs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (customs.Count == 0)
        {
            SavedCustomEmpty.Text = L["Device.NoCustom"];
            return;
        }
        foreach (var custom in customs)
        {
            var c = custom;
            var row = BuildDeviceRow(c, string.Equals(c.Id, _profile.Id, StringComparison.OrdinalIgnoreCase), L["Device.BadgeCustom"],
                () => { _profile = c.Clone(); StageSelection(_profile); BindSelected(); BuildPresetCards(); BuildCustomCards(); StatusText.Text = string.Format(L["Device.Picked"], c.Name); },
                () => CopyToCustomForm(c),
                () =>
                {
                    if (!App.State.DeviceConfig.DeleteCustomDevice(c.Id)) return;
                    if (string.Equals(_profile.Id, c.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _profile = App.State.DeviceConfig.LoadProfile();
                        StageSelection(_profile);
                        BindSelected();
                    }
                    BuildPresetCards();
                    BuildCustomCards();
                    StatusText.Text = string.Format(L["Device.DeletedCustom"], c.Name);
                });
            CustomHost.Children.Add(row);
        }
    }

    private void CopyToCustomForm(DeviceProfile p)
    {
        CustomNameBox.Text = p.IsPreset ? p.Name : p.Name;
        CustomManufacturerBox.Text = p.Manufacturer;
        CustomModelBox.Text = p.Model;
        CustomBoardBox.Text = p.Board;
        CustomChipsetBox.Text = p.Chipset;
        CustomSpecBox.Text = p.SpecNote;
        CustomStatusText.Text = App.State.L["Device.CopiedToCustom"];
    }

    private void OnSaveCustom(object sender, RoutedEventArgs e)
    {
        var L = App.State.L;
        if (string.IsNullOrWhiteSpace(CustomManufacturerBox.Text) ||
            string.IsNullOrWhiteSpace(CustomModelBox.Text) ||
            string.IsNullOrWhiteSpace(CustomBoardBox.Text))
        {
            var msg = L["Device.CustomRequired"];
            CustomStatusText.Text = msg;
            StatusText.Text = msg;
            return;
        }

        var baseAllocation = _profile ?? App.State.DeviceConfig.LoadProfile();
        var custom = new DeviceProfile
        {
            Name = CustomNameBox.Text.Trim(),
            Manufacturer = CustomManufacturerBox.Text.Trim(),
            Model = CustomModelBox.Text.Trim(),
            Board = CustomBoardBox.Text.Trim(),
            Chipset = CustomChipsetBox.Text.Trim(),
            SpecNote = CustomSpecBox.Text.Trim(),
            CpuCores = baseAllocation.CpuCores,
            RamMb = baseAllocation.RamMb,
            Category = DeviceCategory.Custom,
            IsPreset = false
        };
        var result = App.State.DeviceConfig.SaveCustomDevice(custom);
        if (!result.IsValid)
        {
            CustomStatusText.Text = string.Join(" ", result.Warnings);
            return;
        }
        _profile = custom.Clone();
        StageSelection(_profile);
        BindSelected();
        BuildPresetCards();
        BuildCustomCards();
        CustomStatusText.Text = string.Format(L["Device.SavedCustomOk"], custom.Name);
        StatusText.Text = CustomStatusText.Text;
        App.State.NotifyStatus(CustomStatusText.Text);
    }

    private void OnRefresh(object sender, RoutedEventArgs e)
    {
        _profile = App.State.DeviceConfig.LoadProfile();
        BindCurrent();
        BindSelected();
        BuildPresetCards();
        BuildCustomCards();
        StatusText.Text = App.State.L["Device.Refreshed"];
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        if (_previous == null) return;
        var isAr = App.State.L.IsRtl;
        _profile = _previous.Clone();
        var msg = App.State.DeviceConfig.Apply(_profile, App.State.InstallInfo);
        BindCurrent();
        BindSelected();
        BuildPresetCards();
        BuildCustomCards();
        StatusText.Text = isAr ? $"تمت استعادة الجهاز السابق: {msg}" : $"Reverted to previous device: {msg}";
        App.State.NotifyStatus(StatusText.Text);
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        _previous = App.State.DeviceConfig.LoadProfile();
        var msg = App.State.DeviceConfig.Apply(_profile, App.State.InstallInfo);
        BindCurrent();
        StatusText.Text = msg;
        App.State.NotifyStatus(msg);
    }

    private void OnOpenGpuPrefs(object sender, RoutedEventArgs e) =>
        SystemIntegrationService.OpenWindowsUri("ms-settings:display-advancedgraphics");

    private void OnOpenDisplaySettings(object sender, RoutedEventArgs e) =>
        SystemIntegrationService.OpenWindowsUri("ms-settings:display");
}
