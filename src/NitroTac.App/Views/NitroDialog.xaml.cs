using System.Windows;

namespace NitroTac.App.Views;

public partial class NitroDialog : Window
{
    public bool Confirmed { get; private set; }

    private NitroDialog(string title, string message, bool yesNo)
    {
        InitializeComponent();
        if (App.State?.L.IsRtl == true)
            FlowDirection = FlowDirection.RightToLeft;

        TitleText.Text = title;
        MessageText.Text = message;
        if (yesNo)
        {
            OkBtn.Content = App.State?.L.IsRtl == true ? "نعم" : "Yes";
            NoBtn.Content = App.State?.L.IsRtl == true ? "لا" : "No";
            NoBtn.Visibility = Visibility.Visible;
        }
        else
        {
            OkBtn.Content = App.State?.L.IsRtl == true ? "حسناً" : "OK";
        }
    }

    public static void ShowInfo(string message, string title = "NITRO TAC", Window? owner = null)
    {
        var dlg = new NitroDialog(title, message, yesNo: false)
        {
            Owner = owner ?? Application.Current?.MainWindow
        };
        dlg.ShowDialog();
    }

    public static bool ShowConfirm(string message, string title = "NITRO TAC", Window? owner = null)
    {
        var dlg = new NitroDialog(title, message, yesNo: true)
        {
            Owner = owner ?? Application.Current?.MainWindow
        };
        dlg.ShowDialog();
        return dlg.Confirmed;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void OnNo(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }
}
