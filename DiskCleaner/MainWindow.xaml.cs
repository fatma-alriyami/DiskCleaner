using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using MessageBox = DiskCleaner.AppDialog;

namespace DiskCleaner
{
    public partial class MainWindow : Window
    {
        private const long BytesPerMiB = 1_048_576;
        private static readonly Guid DownloadsFolderId =
            new("374DE290-123F-4565-9164-39C4925E467B");

        private List<FileRow>? scannedFiles;
        private bool isFullPcScan;
        private TempScanResult? tempPreview;
        private CancellationTokenSource? activeScan;

        public MainWindow()
        {
            InitializeComponent();
        }

        private void PageContent_Loaded(object sender, RoutedEventArgs e)
        {
            if (!SystemParameters.ClientAreaAnimation)
                return;

            var offset = new TranslateTransform();
            PageContent.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.YProperty, EntranceAnimation(12, 0, 280));
            PageContent.BeginAnimation(OpacityProperty, EntranceAnimation(0, 1, 280));
        }

        private async void ScanThisPc_Click(object sender, RoutedEventArgs e)
        {
            await ScanFilesAsync("This PC", ReadLocalDrives, fullPc: true);
        }

        private async void ScanDownloads_Click(object sender, RoutedEventArgs e)
        {
            await ScanFilesAsync("Downloads",
                (progress, token) => ReadSelectedFolder(GetDownloadsPath(), progress, token));
        }

        private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Choose a folder to scan" };
            if (dialog.ShowDialog(this) != true)
                return;

            string folder = dialog.FolderName;
            await ScanFilesAsync(folder,
                (progress, token) => ReadSelectedFolder(folder, progress, token));
        }

        private void CancelScan_Click(object sender, RoutedEventArgs e)
        {
            if (activeScan is null)
                return;

            CancelScanButton.IsEnabled = false;
            FileScanProgressText.Text = "Cancelling…";
            activeScan.Cancel();
        }

        private async Task ScanFilesAsync(
            string label,
            Func<IProgress<FileScanProgress>, CancellationToken, FileScanResult> scan,
            bool fullPc = false)
        {
            if (activeScan is not null)
                return;

            using var cancellation = new CancellationTokenSource();
            activeScan = cancellation;
            CancellationToken token = cancellation.Token;

            isFullPcScan = fullPc;
            scannedFiles = null;
            ScanActions.IsEnabled = false;
            SizeFilter.IsEnabled = false;
            OpenLocationButton.IsEnabled = false;
            RecycleButton.IsEnabled = false;
            FilesGrid.ItemsSource = null;
            FilesCountText.Text = "—";
            TotalSizeText.Text = "—";
            ScanFolderText.Text = $"Scanning: {label}";
            ScanFolderText.ToolTip = label;
            ShowDownloadStatus("Results will appear when the scan finishes.");

            FileScanProgressPanel.Visibility = Visibility.Visible;
            FileScanProgressBar.Visibility = Visibility.Visible;
            FileScanProgressBar.Value = 0;
            FileScanProgressBar.IsIndeterminate = true;
            FileScanProgressText.Text = "Starting scan…";
            FileScanPathText.Text = label;
            FileScanPathText.ToolTip = label;
            FileScanPathText.Visibility = Visibility.Visible;
            CancelScanButton.IsEnabled = true;
            CancelScanButton.Visibility = Visibility.Visible;

            var progress = new Progress<FileScanProgress>(update =>
            {
                if (activeScan != cancellation || token.IsCancellationRequested)
                    return;

                string driveLabel = update.DriveCount > 0
                    ? $"Drive {update.DriveNumber} of {update.DriveCount} · "
                    : string.Empty;

                FileScanProgressText.Text =
                    $"{driveLabel}{update.FilesRead:N0} files checked";
                FileScanPathText.Text = update.Folder;
                FileScanPathText.ToolTip = update.Folder;
            });

            try
            {
                var result = await Task.Run(() => scan(progress, token), token);
                token.ThrowIfCancellationRequested();

                scannedFiles = result.Files;
                ScanFolderText.Text = fullPc
                    ? $"{result.Description} · Preview only"
                    : result.Description;
                ScanFolderText.ToolTip = result.Description
                    + "\nLocations Windows restricts may be skipped.";

                SizeFilter.IsEnabled = true;
                ApplyFilters(animate: true);

                FileScanProgressBar.IsIndeterminate = false;
                FileScanPathText.Visibility = Visibility.Collapsed;

                if (result.IsPartial)
                {
                    FileScanProgressBar.Visibility = Visibility.Collapsed;
                    FileScanProgressText.Text =
                        $"Partial results · {result.Files.Count:N0} files checked";
                }
                else
                {
                    FileScanProgressBar.Value = 100;
                    FileScanProgressText.Text =
                        $"100% · Scan complete · {result.Files.Count:N0} files checked";
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                FileScanProgressPanel.Visibility = Visibility.Collapsed;
                ScanFolderText.Text = $"Scan cancelled: {label}";
                ShowDownloadStatus("Scan cancelled. Choose where to scan again.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                FileScanProgressPanel.Visibility = Visibility.Collapsed;
                ScanFolderText.Text = $"Could not scan: {label}";
                ShowDownloadStatus(ex.Message);
            }
            finally
            {
                activeScan = null;
                CancelScanButton.Visibility = Visibility.Collapsed;
                FileScanProgressBar.IsIndeterminate = false;
                ScanActions.IsEnabled = true;
            }
        }

        private static FileScanResult ReadSelectedFolder(
            string folder, IProgress<FileScanProgress> progress, CancellationToken token)
        {
            var files = new List<FileRow>();
            ReadFolder(folder, files, progress, token, driveNumber: 0, driveCount: 0);

            return BuildFileScanResult(files, $"Scanned: {folder}", false, token);
        }

        private static FileScanResult ReadLocalDrives(
            IProgress<FileScanProgress> progress, CancellationToken token)
        {
            var files = new List<FileRow>();
            var scanned = new List<string>();
            var unfinished = new List<string>();

            token.ThrowIfCancellationRequested();
            var drives = DriveInfo.GetDrives()
                .Where(drive => drive.DriveType == DriveType.Fixed && drive.IsReady)
                .ToArray();

            for (int index = 0; index < drives.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var drive = drives[index];

                try
                {
                    ReadFolder(drive.RootDirectory.FullName, files, progress, token,
                        driveNumber: index + 1, driveCount: drives.Length);
                    scanned.Add(drive.Name);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    unfinished.Add(drive.Name);
                }
            }

            token.ThrowIfCancellationRequested();

            if (scanned.Count == 0 && files.Count == 0)
                throw new IOException("No local drives could be scanned.");

            string description = scanned.Count > 0
                ? $"Scanned: {string.Join(", ", scanned)}"
                : "Partial results";

            if (unfinished.Count > 0)
                description += $" · Scan incomplete: {string.Join(", ", unfinished)}";

            return BuildFileScanResult(files, description, unfinished.Count > 0, token);
        }

        private static FileScanResult BuildFileScanResult(
            List<FileRow> files, string description, bool isPartial, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            files.Sort((left, right) => right.SizeBytes.CompareTo(left.SizeBytes));
            token.ThrowIfCancellationRequested();
            return new FileScanResult(files, description, isPartial);
        }

        private static void ReadFolder(
            string folder, List<FileRow> files, IProgress<FileScanProgress> progress,
            CancellationToken token, int driveNumber, int driveCount)
        {
            token.ThrowIfCancellationRequested();

            var timer = Stopwatch.StartNew();
            string currentFolder = folder;
            progress.Report(new FileScanProgress(files.Count, currentFolder, driveNumber, driveCount));

            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", ScanOptions()))
            {
                token.ThrowIfCancellationRequested();
                currentFolder = file.DirectoryName ?? folder;

                try
                {
                    files.Add(new FileRow(file.Name, file.Length, file.LastWriteTime,
                        currentFolder, file.FullName));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A file can move or become unavailable during a scan.
                }

                if (timer.ElapsedMilliseconds >= 150)
                {
                    progress.Report(new FileScanProgress(
                        files.Count, currentFolder, driveNumber, driveCount));
                    timer.Restart();
                }
            }

            token.ThrowIfCancellationRequested();
            progress.Report(new FileScanProgress(files.Count, currentFolder, driveNumber, driveCount));
        }

        private void Filters_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyFilters(animate: false);
        }

        private void ApplyFilters(bool animate)
        {
            if (scannedFiles is null
                || SizeFilter.SelectedItem is not ComboBoxItem sizeOption
                || DateFilter.SelectedItem is not ComboBoxItem dateOption)
            {
                return;
            }

            long minimumBytes = long.Parse(
                (string)sizeOption.Tag, CultureInfo.InvariantCulture) * BytesPerMiB;
            int minimumMonths = int.Parse(
                (string)dateOption.Tag, CultureInfo.InvariantCulture);
            DateTime cutoff = DateTime.Now.AddMonths(-minimumMonths);

            var visibleFiles = scannedFiles
                .Where(file => file.SizeBytes >= minimumBytes
                    && (minimumMonths == 0 || file.LastModified <= cutoff))
                .ToList();

            FilesGrid.ItemsSource = visibleFiles;
            FilesCountText.Text = visibleFiles.Count.ToString("N0");
            TotalSizeText.Text = FormatSize(visibleFiles.Sum(file => file.SizeBytes));

            if (visibleFiles.Count == 0)
            {
                ShowDownloadStatus(scannedFiles.Count == 0
                    ? "No files were found in the scanned locations."
                    : "No files match these filters.");
                return;
            }

            ScanStatusText.Visibility = Visibility.Collapsed;

            if (animate && SystemParameters.ClientAreaAnimation)
                FilesGrid.BeginAnimation(OpacityProperty, EntranceAnimation(0.3, 1, 240));
        }

        private void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            bool hasSelection = ((DataGrid)sender).SelectedItem is FileRow;
            OpenLocationButton.IsEnabled = hasSelection;
            RecycleButton.IsEnabled = hasSelection && !isFullPcScan;
        }

        private void OpenLocation_Click(object sender, RoutedEventArgs e)
        {
            if (FilesGrid.SelectedItem is not FileRow file || !CheckFileExists(file))
                return;

            try
            {
                using var explorer = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        "explorer.exe"),
                    Arguments = $"/select,\"{file.FullPath}\"",
                    UseShellExecute = false
                });
            }
            catch (Win32Exception)
            {
                MessageBox.Show(this, "Could not open File Explorer.", "Disk Cleaner",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RecycleButton_Click(object sender, RoutedEventArgs e)
        {
            if (isFullPcScan || FilesGrid.SelectedItem is not FileRow file || !CheckFileExists(file))
                return;

            string message = $"Move this file to the Recycle Bin?\n\n"
                           + $"Name: {file.Name}\nSize: {file.DisplaySize}\n"
                           + $"Location: {file.Location}";

            var answer = MessageBox.Show(this, message, "Move to Recycle Bin",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                FileSystem.DeleteFile(file.FullPath, UIOption.AllDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
            {
                MessageBox.Show(this, ex.Message, "Could not move the file",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            scannedFiles?.Remove(file);
            ApplyFilters(animate: false);
        }

        private bool CheckFileExists(FileRow file)
        {
            if (File.Exists(file.FullPath))
                return true;

            MessageBox.Show(this, "This file is no longer accessible. Run the scan again.",
                "File unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private void ShowDownloadStatus(string message)
        {
            ScanStatusText.Text = message;
            ScanStatusText.Visibility = Visibility.Visible;
        }

        private async void ScanTemporaryFiles_Click(object sender, RoutedEventArgs e)
        {
            tempPreview = null;
            ScanTempButton.IsEnabled = false;
            CleanTempButton.IsEnabled = false;
            TempResultsGrid.ItemsSource = null;
            TempResultsGrid.Visibility = Visibility.Collapsed;
            TempCountText.Text = "Scanning…";
            TempSizeText.Text = string.Empty;
            TempStatusText.Text = "Checking temporary folders…";

            try
            {
                var result = await Task.Run(ReadTemporaryFiles);
                tempPreview = result;
                int count = result.Files.Count;

                TempCountText.Text = count switch
                {
                    0 => "No files to clean",
                    1 => "1 file ready to clean",
                    _ => $"{count:N0} files ready to clean"
                };

                TempStatusText.Text = count == 0
                    ? "No eligible files were found in the locations scanned."
                    : "Review the results before cleaning.";

                if (count == 0)
                    return;

                TempSizeText.Text =
                    $"{FormatSize(result.Files.Sum(file => file.Bytes))} ready to clean";
                TempResultsGrid.ItemsSource = result.Rows;
                TempResultsGrid.Visibility = Visibility.Visible;
                CleanTempButton.IsEnabled = true;

                if (SystemParameters.ClientAreaAnimation)
                    TempResultsGrid.BeginAnimation(OpacityProperty, EntranceAnimation(0.3, 1, 240));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TempCountText.Text = "Scan could not finish";
                TempStatusText.Text = ex.Message;
            }
            finally
            {
                ScanTempButton.IsEnabled = true;
            }
        }

        private static TempScanResult ReadTemporaryFiles()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(windows))
                throw new IOException("Windows could not resolve the temporary folders.");

            var locations = new (string Category, string Folder)[]
            {
                ("My temporary files", Path.Combine(local, "Temp")),
                ("Windows temporary files", Path.Combine(windows, "Temp")),
                ("Graphics cache", Path.Combine(local, "D3DSCache")),
                ("App crash reports", Path.Combine(local, "CrashDumps"))
            };

            var files = new List<TempCandidate>();
            var rows = new List<TempLocationRow>();
            DateTime cutoff = DateTime.UtcNow.AddHours(-24);

            foreach (var location in locations)
            {
                int count = 0;
                long bytes = 0;

                try
                {
                    if (!Directory.Exists(location.Folder) || ContainsLinkedDirectory(location.Folder))
                        continue;

                    foreach (var file in new DirectoryInfo(location.Folder).EnumerateFiles("*", ScanOptions()))
                    {
                        try
                        {
                            DateTime modified = file.LastWriteTimeUtc;
                            if (modified > cutoff)
                                continue;

                            long size = file.Length;
                            files.Add(new TempCandidate(file.FullName, size, modified));
                            count++;
                            bytes += size;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            // Skip files that cannot be read.
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Keep the files already found and continue to the next location.
                }

                if (count > 0)
                    rows.Add(new TempLocationRow(location.Category, count, bytes));
            }

            return new TempScanResult(
                files, rows.OrderByDescending(row => row.SizeBytes).ToList());
        }

        private async void CleanTemporaryFiles_Click(object sender, RoutedEventArgs e)
        {
            if (tempPreview is not { } preview || preview.Files.Count == 0)
                return;

            int count = preview.Files.Count;
            long size = preview.Files.Sum(file => file.Bytes);
            string filesLabel = count == 1 ? "1 temporary file" : $"{count:N0} temporary files";

            if (!AppDialog.ConfirmCleanup(this, filesLabel, FormatSize(size)))
                return;

            tempPreview = null;
            ScanTempButton.IsEnabled = false;
            CleanTempButton.IsEnabled = false;
            TempStatusText.Text = "Cleaning temporary files…";

            try
            {
                var result = await Task.Run(() => DeleteScannedTemporaryFiles(preview.Files));
                TempResultsGrid.ItemsSource = null;
                TempResultsGrid.Visibility = Visibility.Collapsed;
                TempCountText.Text = result.Removed == 1
                    ? "1 file deleted"
                    : $"{result.Removed:N0} files deleted";
                TempSizeText.Text = $"{FormatSize(result.Bytes)} total size deleted";
                TempStatusText.Text = result.Skipped == 0
                    ? "Cleanup complete. Scan again for updated results."
                    : $"Cleanup complete. Skipped {result.Skipped:N0} of {count:N0} files. "
                      + "They may have changed, moved, or been in use.";
            }
            finally
            {
                ScanTempButton.IsEnabled = true;
            }
        }

        private static (int Removed, long Bytes, int Skipped) DeleteScannedTemporaryFiles(
            List<TempCandidate> files)
        {
            int removed = 0;
            int skipped = 0;
            long bytes = 0;

            foreach (var candidate in files)
            {
                try
                {
                    string? parent = Path.GetDirectoryName(candidate.Path);
                    if (parent is null || ContainsLinkedDirectory(parent))
                    {
                        skipped++;
                        continue;
                    }

                    var file = new FileInfo(candidate.Path);
                    if (!file.Exists
                        || (file.Attributes & FileAttributes.ReparsePoint) != 0
                        || file.Length != candidate.Bytes
                        || file.LastWriteTimeUtc != candidate.ModifiedUtc)
                    {
                        skipped++;
                        continue;
                    }

                    file.Delete();
                    removed++;
                    bytes += candidate.Bytes;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++;
                }
            }

            return (removed, bytes, skipped);
        }

        private static bool ContainsLinkedDirectory(string path)
        {
            for (DirectoryInfo? directory = new DirectoryInfo(path);
                 directory is not null;
                 directory = directory.Parent)
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    return true;
            }

            return false;
        }

        private static EnumerationOptions ScanOptions() => new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        private static string GetDownloadsPath()
        {
            int result = SHGetKnownFolderPath(
                in DownloadsFolderId, 0, IntPtr.Zero, out var pointer);

            try
            {
                if (result < 0)
                    throw new IOException($"Windows could not locate Downloads (0x{result:X8}).");

                return Marshal.PtrToStringUni(pointer)
                    ?? throw new IOException("Windows did not return a Downloads path.");
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }

        private static DoubleAnimation EntranceAnimation(double from, double to, int milliseconds) =>
            new(from, to, new Duration(TimeSpan.FromMilliseconds(milliseconds)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };

        private static string FormatSize(long bytes) => bytes switch
        {
            >= 1_073_741_824 => $"{bytes / 1_073_741_824d:N1} GiB",
            >= BytesPerMiB => $"{bytes / (double)BytesPerMiB:N1} MiB",
            >= 1_024 => $"{bytes / 1_024d:N1} KiB",
            _ => $"{bytes:N0} B"
        };

        public sealed record FileRow(
            string Name, long SizeBytes, DateTime LastModified, string Location, string FullPath)
        {
            public string DisplaySize => FormatSize(SizeBytes);
        }

        public sealed record TempLocationRow(string Category, int Count, long SizeBytes)
        {
            public string DisplaySize => FormatSize(SizeBytes);
        }

        private sealed record FileScanProgress(
            int FilesRead, string Folder, int DriveNumber, int DriveCount);

        private sealed record FileScanResult(
            List<FileRow> Files, string Description, bool IsPartial);

        private readonly record struct TempCandidate(string Path, long Bytes, DateTime ModifiedUtc);

        private sealed record TempScanResult(List<TempCandidate> Files, List<TempLocationRow> Rows);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath(
            in Guid folderId, uint flags, IntPtr token, out IntPtr path);
    }
}