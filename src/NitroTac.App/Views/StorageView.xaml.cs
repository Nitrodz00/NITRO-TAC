using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class StorageView : UserControl
{
    public StorageView()
    {
        InitializeComponent();
        var L = App.State.L;

        TitleText.Text = L["Storage.Title"];
        DescText.Text = L["Storage.Desc"];
        NameLabel.Text = L["Storage.BackupName"];
        SourceLabel.Text = L["Storage.SourceFolder"];
        DestLabel.Text = L["Storage.BackupRoot"];
        BrowseSourceBtn.Content = L["Storage.Browse"];
        BrowseDestBtn.Content = L["Storage.Browse"];
        CreateBtn.Content = L["Storage.CreateBackup"];
        ImportBtn.Content = L["Storage.FastImport"];
        VerifyBtn.Content = L["Storage.Verify"];
        DeleteBtn.Content = L["Storage.Delete"];

        DestBox.Text = App.State.Store.GetPath("backups");
        RefreshList();
    }

    private void RefreshList()
    {
        BackupsList.ItemsSource = App.State.StorageService.ListBackups();
    }

    private void OnBrowseSource(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select source resource folder" };
        if (dlg.ShowDialog() == true) SourceBox.Text = dlg.FolderName;
    }

    private void OnBrowseDest(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select backup destination folder" };
        if (dlg.ShowDialog() == true) DestBox.Text = dlg.FolderName;
    }

    private async void OnCreateBackup(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SourceBox.Text) || !Directory.Exists(SourceBox.Text))
        {
            StatusText.Text = "Please choose an existing source folder.";
            return;
        }
        CreateBtn.IsEnabled = false;
        var progress = new Progress<double>(v => BackupProgress.Value = v);
        try
        {
            var record = await App.State.StorageService.CreateBackupAsync(
                SourceBox.Text, DestBox.Text, NameBox.Text, "PUBG Mobile Global", progress);
            StatusText.Text = $"Backup created: {record.FileCount} files ({record.TotalSizeFormatted})";
            RefreshList();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Backup failed: {ex.Message}";
        }
        finally
        {
            CreateBtn.IsEnabled = true;
        }
    }

    private async void OnFastImport(object sender, RoutedEventArgs e)
    {
        if (BackupsList.SelectedItem is not BackupRecord record)
        {
            StatusText.Text = "Select a backup record first.";
            return;
        }
        var dlg = new OpenFolderDialog { Title = "Select target folder to fast-import into" };
        if (dlg.ShowDialog() != true) return;

        var progress = new Progress<double>(v => BackupProgress.Value = v);
        ImportBtn.IsEnabled = false;
        try
        {
            var (ok, count, msg) = await App.State.StorageService.FastImportAsync(record, dlg.FolderName, progress);
            StatusText.Text = msg;
            App.State.NotifyStatus(ok ? $"Fast-imported {count} file(s)." : msg);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Fast import failed: {ex.Message}";
            App.State.NotifyStatus(StatusText.Text);
        }
        finally
        {
            ImportBtn.IsEnabled = true;
        }
    }

    private async void OnVerify(object sender, RoutedEventArgs e)
    {
        var isAr = App.State.L.IsRtl;
        if (BackupsList.SelectedItem is not BackupRecord record)
        {
            StatusText.Text = isAr ? "اختر نسخة احتياطية أولاً." : "Select a backup record first.";
            return;
        }
        VerifyBtn.IsEnabled = false;
        StatusText.Text = isAr ? "جاري التحقق من البصمة..." : "Verifying SHA-256 integrity...";
        try
        {
            var ok = await Task.Run(() => StorageBackupService.VerifyBackupIntegrity(record));
            StatusText.Text = ok
                ? (isAr ? "التحقق ناجح: جميع الملفات موجودة ومطابقة لبصمة SHA-256." : "Integrity PASSED — every file exists and matches its SHA-256 hash.")
                : (isAr ? "فشل التحقق: ملف مفقود أو معدّل أو المانيفست غير مطابق." : "Integrity FAILED — a file is missing/modified or the manifest hash does not match.");
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
        finally
        {
            VerifyBtn.IsEnabled = true;
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var isAr = App.State.L.IsRtl;
        if (BackupsList.SelectedItem is not BackupRecord record) return;
        var confirm = isAr
            ? $"إزالة سجل النسخة '{record.Name}' من القائمة؟ (ملفات النسخة على القرص لن تُحذف)"
            : $"Remove backup record '{record.Name}' from the list? (Backup files on disk are kept)";
        if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", Window.GetWindow(this))) return;
        App.State.StorageService.DeleteBackupRecord(record.Id, deleteFiles: false);
        RefreshList();
        StatusText.Text = isAr ? "تمت إزالة السجل من الفهرس (الملفات باقية)." : "Backup record removed from index (files kept on disk).";
    }
}
