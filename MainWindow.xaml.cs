using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PdfMate.Models;
using PdfMate.Services;

namespace PdfMate;

public partial class MainWindow : Window
{
    private readonly PdfService _pdfService = new();
    private readonly ObservableCollection<PdfSourceFile> _files = [];
    private readonly ObservableCollection<PdfPageItem> _pages = [];
    private bool _suppressStats;

    public MainWindow()
    {
        InitializeComponent();
        FileListBox.ItemsSource = _files;
        PageItemsControl.ItemsSource = _pages;
        RefreshUiState();
        UpdateThemeButton();
        Loaded += async (_, _) =>
        {
            if (App.StartupPaths.Length > 0) await LoadPdfPathsAsync(App.StartupPaths);
        };
    }

    #region 타이틀바 창 제어

    private void MinBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxBtn_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            RootBorder.BorderThickness = new Thickness(0);
            MaxBtn.Content = "\uE923";
        }
        else
        {
            RootBorder.BorderThickness = new Thickness(1);
            MaxBtn.Content = "\uE922";
        }
    }

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        Theme.Apply(!Theme.IsDark);
        Theme.Save();
        UpdateThemeButton();
    }

    /// <summary>라이트일 땐 "다크"(달), 다크일 땐 "라이트"(해)로 표시합니다.</summary>
    private void UpdateThemeButton()
    {
        ThemeBtn.Content = Theme.IsDark ? "라이트" : "다크";
        ThemeBtn.Tag = Theme.IsDark ? "" : "";
    }

    private void HelpBtn_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "피디메이트 (PdfMate)\n\n" +
            "• 여러 PDF를 끌어다 놓고 순서를 바꾼 뒤 하나로 병합할 수 있습니다.\n" +
            "• 원하는 페이지만 체크해 90° 회전, 순서 이동, 삭제, 별도 PDF 추출이 가능합니다.\n" +
            "• 분할 구간(예: 1-3, 4-6) 입력 또는 1장씩 모두 분리 저장을 지원합니다.\n" +
            "• 모든 처리는 100% 오프라인 로컬에서 실행됩니다.",
            "사용 안내",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    #endregion

    #region 파일 불러오기 및 드래그 앤 드롭

    private async void AddPdfBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "PDF 파일 선택 (여러 개 선택 가능)",
            Filter = "PDF 문서 (*.pdf)|*.pdf",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) == true && dialog.FileNames.Length > 0)
        {
            await LoadPdfPathsAsync(dialog.FileNames);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DragOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        DragOverlay.Visibility = Visibility.Collapsed;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        DragOverlay.Visibility = Visibility.Collapsed;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        if (e.Data.GetData(DataFormats.FileDrop) is string[] droppedPaths && droppedPaths.Length > 0)
        {
            await LoadPdfPathsAsync(droppedPaths);
        }
    }

    private async Task LoadPdfPathsAsync(IEnumerable<string> paths)
    {
        SetLoading(true, "PDF 파일을 읽고 있습니다...");
        try
        {
            var result = await _pdfService.LoadFilesAsync(paths, _files.Count, _pages.Count);

            foreach (var file in result.LoadedFiles)
            {
                _files.Add(file);
            }

            foreach (var page in result.LoadedPages)
            {
                page.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(PdfPageItem.IsSelected))
                        UpdateSummaryStats();
                };
                _pages.Add(page);
            }

            ReindexPages();
            RefreshUiState();

            if (result.Errors.Count > 0)
            {
                ShowBanner(string.Join("\n", result.Errors), isError: true);
            }
            else if (result.LoadedFiles.Count > 0)
            {
                ShowBanner($"{result.LoadedFiles.Count}개 파일({result.LoadedPages.Count}페이지)을 불러왔습니다.", isError: false);
            }
        }
        finally
        {
            SetLoading(false);
        }
    }

    #endregion

    #region 파일 단위 조작

    private void OpenSourceFileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PdfSourceFile file } && File.Exists(file.FilePath))
        {
            try
            {
                Process.Start(new ProcessStartInfo(file.FilePath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ShowBanner($"기본 앱으로 열지 못했습니다: {ex.Message}", isError: true);
            }
        }
    }

    private void MoveFileUpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PdfSourceFile file }) return;
        var idx = _files.IndexOf(file);
        if (idx <= 0) return;

        _files.Move(idx, idx - 1);
        RebuildPageOrderByFileList();
    }

    private void MoveFileDownBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PdfSourceFile file }) return;
        var idx = _files.IndexOf(file);
        if (idx < 0 || idx >= _files.Count - 1) return;

        _files.Move(idx, idx + 1);
        RebuildPageOrderByFileList();
    }

    private void RemoveFileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PdfSourceFile file }) return;

        for (var i = _pages.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_pages[i].SourceFile, file))
                _pages.RemoveAt(i);
        }

        _files.Remove(file);
        ReindexPages();
        RefreshUiState();
    }

    private void RebuildPageOrderByFileList()
    {
        var grouped = _files.SelectMany(f => _pages.Where(p => ReferenceEquals(p.SourceFile, f))).ToList();
        _pages.Clear();
        foreach (var p in grouped) _pages.Add(p);
        ReindexPages();
        RefreshUiState();
    }

    #endregion

    #region 페이지 선택 · 회전 · 이동 · 삭제

    private void PageCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && IsInsideButtonOrCheckBox(dep))
            return;

        if (sender is FrameworkElement { DataContext: PdfPageItem item })
        {
            item.IsSelected = !item.IsSelected;
        }
    }

    private static bool IsInsideButtonOrCheckBox(DependencyObject current)
    {
        while (current != null)
        {
            if (current is Button || current is CheckBox) return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void SelectAllBtn_Click(object sender, RoutedEventArgs e) => SetAllSelected(true);

    private void ClearSelectBtn_Click(object sender, RoutedEventArgs e) => SetAllSelected(false);

    /// <summary>일괄 선택 중에는 요약 갱신을 미뤄 O(n²) 재계산을 피합니다.</summary>
    private void SetAllSelected(bool selected)
    {
        _suppressStats = true;
        foreach (var p in _pages) p.IsSelected = selected;
        _suppressStats = false;
        UpdateSummaryStats();
    }

    private void RotateLeftBtn_Click(object sender, RoutedEventArgs e) => RotateTargets(-90);

    private void RotateRightBtn_Click(object sender, RoutedEventArgs e) => RotateTargets(90);

    private void RotateTargets(int delta)
    {
        var targets = GetSelectedOrAllPages();
        if (targets.Count == 0) return;

        foreach (var page in targets)
            page.RotationDegrees += delta;
    }

    private void RotateSinglePageBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PdfPageItem page })
            page.RotationDegrees += 90;
    }

    private void MovePrevBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _pages.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            ShowBanner("이동할 페이지를 먼저 선택해 주세요.", isError: false);
            return;
        }

        for (var i = 1; i < _pages.Count; i++)
        {
            if (_pages[i].IsSelected && !_pages[i - 1].IsSelected)
            {
                _pages.Move(i, i - 1);
            }
        }
        ReindexPages();
    }

    private void MoveNextBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _pages.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            ShowBanner("이동할 페이지를 먼저 선택해 주세요.", isError: false);
            return;
        }

        for (var i = _pages.Count - 2; i >= 0; i--)
        {
            if (_pages[i].IsSelected && !_pages[i + 1].IsSelected)
            {
                _pages.Move(i, i + 1);
            }
        }
        ReindexPages();
    }

    private void DeletePagesBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _pages.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            ShowBanner("삭제할 페이지를 먼저 선택해 주세요.", isError: false);
            return;
        }

        foreach (var item in selected)
            _pages.Remove(item);

        PruneUnusedFiles();
        ReindexPages();
        RefreshUiState();
    }

    private void DeleteSinglePageBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PdfPageItem page })
        {
            _pages.Remove(page);
            PruneUnusedFiles();
            ReindexPages();
            RefreshUiState();
        }
    }

    private void ResetAllBtn_Click(object sender, RoutedEventArgs e)
    {
        _pages.Clear();
        _files.Clear();
        StatusBanner.Visibility = Visibility.Collapsed;
        RefreshUiState();
    }

    private void PruneUnusedFiles()
    {
        for (var i = _files.Count - 1; i >= 0; i--)
        {
            var file = _files[i];
            if (_pages.All(p => !ReferenceEquals(p.SourceFile, file)))
                _files.RemoveAt(i);
        }
    }

    #endregion

    #region 병합 · 추출 · 분할 저장

    private async void MergeSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;

        var dialog = new SaveFileDialog
        {
            Title = "병합된 PDF 저장",
            Filter = "PDF 문서 (*.pdf)|*.pdf",
            FileName = SuggestBaseName() + "_병합.pdf"
        };

        if (dialog.ShowDialog(this) != true) return;

        SetLoading(true, "PDF 페이지를 병합 저장하고 있습니다...");
        try
        {
            var result = await _pdfService.SavePagesToSinglePdfAsync(_pages.ToList(), dialog.FileName);
            ShowBanner(result.Message, isError: !result.Success);
        }
        finally
        {
            SetLoading(false);
        }
    }

    private async void ExtractSelectedBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _pages.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            ShowBanner("추출할 페이지를 먼저 선택해 주세요.", isError: true);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "선택한 페이지 추출 저장",
            Filter = "PDF 문서 (*.pdf)|*.pdf",
            FileName = SuggestBaseName() + "_추출.pdf"
        };

        if (dialog.ShowDialog(this) != true) return;

        SetLoading(true, "선택한 페이지를 새 PDF로 추출하고 있습니다...");
        try
        {
            var result = await _pdfService.SavePagesToSinglePdfAsync(selected, dialog.FileName);
            ShowBanner(result.Message, isError: !result.Success);
        }
        finally
        {
            SetLoading(false);
        }
    }

    private async void SplitByRangeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;

        // 폴더 선택 전에 입력부터 검증해 불필요한 대화상자를 피합니다.
        if (!PdfService.TryParseRangeGroups(SplitRangeTextBox.Text, _pages.Count, out var groups, out var error))
        {
            ShowBanner(error, isError: true);
            return;
        }

        var folderDialog = new OpenFolderDialog
        {
            Title = "분할된 PDF 파일을 저장할 폴더 선택"
        };
        if (folderDialog.ShowDialog(this) != true) return;

        var outputPaths = PdfService.BuildSplitRangePaths(groups, folderDialog.FolderName, SuggestBaseName());
        if (!ConfirmOverwrite(outputPaths)) return;

        SetLoading(true, "지정한 구간별로 PDF를 분할하고 있습니다...");
        try
        {
            var result = await _pdfService.SplitByRangesAsync(_pages.ToList(), groups, outputPaths);
            ShowBanner(result.Message, isError: !result.Success);
        }
        finally
        {
            SetLoading(false);
        }
    }

    private async void SplitEachBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;

        var folderDialog = new OpenFolderDialog
        {
            Title = "1장씩 분리된 PDF를 저장할 폴더 선택"
        };
        if (folderDialog.ShowDialog(this) != true) return;

        var outputPaths = PdfService.BuildSplitEachPaths(_pages.Count, folderDialog.FolderName, SuggestBaseName());
        if (!ConfirmOverwrite(outputPaths)) return;

        SetLoading(true, "모든 페이지를 1장씩 개별 PDF로 분리하고 있습니다...");
        try
        {
            var result = await _pdfService.SplitEachPageAsync(_pages.ToList(), outputPaths);
            ShowBanner(result.Message, isError: !result.Success);
        }
        finally
        {
            SetLoading(false);
        }
    }

    /// <summary>저장 대상 중 이미 존재하는 파일이 있으면 덮어쓸지 사용자에게 묻습니다.</summary>
    private bool ConfirmOverwrite(IReadOnlyList<string> outputPaths)
    {
        var existing = outputPaths.Where(File.Exists).Select(Path.GetFileName).ToList();
        if (existing.Count == 0) return true;

        const int previewMax = 5;
        var list = string.Join("\n", existing.Take(previewMax).Select(n => $"• {n}"));
        if (existing.Count > previewMax) list += $"\n… 외 {existing.Count - previewMax}개";

        return MessageBox.Show(
            this,
            $"선택한 폴더에 같은 이름의 파일 {existing.Count}개가 이미 있습니다.\n\n{list}\n\n덮어쓰시겠습니까?",
            "덮어쓰기 확인",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private string SuggestBaseName()
    {
        if (_files.Count == 0) return "PdfMate";
        return Path.GetFileNameWithoutExtension(_files[0].FileName);
    }

    #endregion

    #region UI 상태 갱신

    private IReadOnlyList<PdfPageItem> GetSelectedOrAllPages()
    {
        var selected = _pages.Where(p => p.IsSelected).ToList();
        return selected.Count > 0 ? selected : _pages.ToList();
    }

    private void ReindexPages()
    {
        for (var i = 0; i < _pages.Count; i++)
            _pages[i].DisplayOrder = i + 1;
    }

    private void RefreshUiState()
    {
        var hasPages = _pages.Count > 0;
        var hasFiles = _files.Count > 0;

        FileListBox.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        FileEmptyText.Visibility = hasFiles ? Visibility.Collapsed : Visibility.Visible;
        FileCountBadge.Text = $"{_files.Count}개";

        PageGridScroll.Visibility = hasPages ? Visibility.Visible : Visibility.Collapsed;
        EmptyDropZone.Visibility = hasPages ? Visibility.Collapsed : Visibility.Visible;

        SelectAllBtn.IsEnabled = hasPages;
        ClearSelectBtn.IsEnabled = hasPages;
        RotateLeftBtn.IsEnabled = hasPages;
        RotateRightBtn.IsEnabled = hasPages;
        MovePrevBtn.IsEnabled = hasPages;
        MoveNextBtn.IsEnabled = hasPages;
        DeletePagesBtn.IsEnabled = hasPages;
        ResetAllBtn.IsEnabled = hasPages;
        SplitByRangeBtn.IsEnabled = hasPages;
        SplitEachBtn.IsEnabled = hasPages;
        ExtractSelectedBtn.IsEnabled = hasPages;
        MergeSaveBtn.IsEnabled = hasPages;

        UpdateSummaryStats();
    }

    private void UpdateSummaryStats()
    {
        if (_suppressStats) return;

        var selectedCount = _pages.Count(p => p.IsSelected);
        SummaryStatsText.Text = $"총 {_files.Count}개 파일 · {_pages.Count}페이지 (선택 {selectedCount}페이지)";
    }

    private void SetLoading(bool isLoading, string? message = null)
    {
        LoadingOverlay.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        if (!string.IsNullOrWhiteSpace(message))
            LoadingMessageText.Text = message;
    }

    private void ShowBanner(string message, bool isError)
    {
        StatusBannerText.Text = message;
        StatusBanner.Background = (Brush)FindResource(isError ? "DangerSoftBrush" : "PrimarySoftBrush");
        StatusBanner.BorderBrush = (Brush)FindResource(isError ? "DangerBorderBrush" : "PrimaryBorderBrush");
        StatusBannerText.Foreground = (Brush)FindResource(isError ? "DangerBrush" : "PrimaryHoverBrush");
        StatusBanner.Visibility = Visibility.Visible;
    }

    private void CloseStatusBannerBtn_Click(object sender, RoutedEventArgs e)
    {
        StatusBanner.Visibility = Visibility.Collapsed;
    }

    #endregion
}
