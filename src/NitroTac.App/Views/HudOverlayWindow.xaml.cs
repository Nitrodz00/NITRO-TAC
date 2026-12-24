using System.Windows;
using System.Windows.Input;
using NitroTac.Core.Models;

namespace NitroTac.App.Views;

public partial class HudOverlayWindow : Window
{
    public HudOverlayWindow()
    {
        InitializeComponent();
        App.State.TelemetryUpdated += OnTelemetry;
        Closed += (_, _) => App.State.TelemetryUpdated -= OnTelemetry;
        Update(App.State.LatestSample);
    }

    public void SetOverlayOpacity(double opacityPercent)
    {
        Opacity = Math.Clamp(opacityPercent / 100.0, 0.3, 1.0);
    }

    private void OnTelemetry(TelemetrySample sample) => Dispatcher.Invoke(() => Update(sample));

    private void Update(TelemetrySample? sample)
    {
        if (sample != null)
        {
            CpuText.Text = $"{sample.CpuPercent:F0}%";
            RamText.Text = $"{sample.RamUsedGb:F1}G";
        }
        GuardText.Text = App.State.SessionGuard.IsRunning ? "ACTIVE" : "IDLE";
    }

    private void OnDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void OnCloseOverlay(object sender, RoutedEventArgs e) => Hide();

    private void OnPinToggle(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        PinBtn.Content = Topmost ? "📍" : "▣";
    }

    public void SetOverlayScale(double scalePercent)
    {
        double s = Math.Clamp(scalePercent / 100.0, 0.5, 2.0);
        RootBorder.LayoutTransform = new System.Windows.Media.TransformGroup()
        {
            Children = { new System.Windows.Media.ScaleTransform(s, s) }
        };
    }
}
