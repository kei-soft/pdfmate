using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace PdfMate.Models;

/// <summary>불러온 원본 PDF 한 개 (불변 데이터이므로 변경 알림 불필요).</summary>
public sealed class PdfSourceFile
{
    public string FilePath { get; }
    public string FileName { get; }
    public long FileSizeBytes { get; }
    public int PageCount { get; }
    public Brush AccentBrush { get; }
    public Brush AccentSoftBrush { get; }

    public string FileSizeText => FileSizeBytes switch
    {
        < 1024 => $"{FileSizeBytes} B",
        < 1024 * 1024 => $"{FileSizeBytes / 1024.0:F1} KB",
        _ => $"{FileSizeBytes / (1024.0 * 1024.0):F2} MB"
    };

    public string SummaryText => $"{PageCount}쪽 · {FileSizeText}";

    public PdfSourceFile(string filePath, int pageCount, Color accentColor)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        FileSizeBytes = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
        PageCount = pageCount;

        var accent = new SolidColorBrush(accentColor);
        accent.Freeze();
        AccentBrush = accent;

        var soft = new SolidColorBrush(Color.FromArgb(28, accentColor.R, accentColor.G, accentColor.B));
        soft.Freeze();
        AccentSoftBrush = soft;
    }
}

/// <summary>화면에 배치되는 페이지 1장 (순서·회전·선택 상태를 가집니다).</summary>
public sealed class PdfPageItem : INotifyPropertyChanged
{
    private int _displayOrder;
    private int _rotationDegrees;
    private bool _isSelected;

    public Guid Id { get; } = Guid.NewGuid();
    public PdfSourceFile SourceFile { get; }
    public int OriginalPageNumber { get; }
    public double WidthPoints { get; }
    public double HeightPoints { get; }
    public string PaperSizeLabel { get; }

    public int DisplayOrder
    {
        get => _displayOrder;
        set
        {
            if (_displayOrder != value)
            {
                _displayOrder = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayOrderText));
            }
        }
    }

    public int RotationDegrees
    {
        get => _rotationDegrees;
        set
        {
            var normalized = ((value % 360) + 360) % 360;
            if (_rotationDegrees != normalized)
            {
                _rotationDegrees = normalized;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasRotation));
                OnPropertyChanged(nameof(RotationText));
                OnPropertyChanged(nameof(OrientationHint));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public string DisplayOrderText => $"#{DisplayOrder}";
    public string SourcePageText => $"{OriginalPageNumber} / {SourceFile.PageCount}쪽";
    public bool HasRotation => RotationDegrees != 0;
    public string RotationText => $"{RotationDegrees}°";

    public string OrientationHint
    {
        get
        {
            var isRotated90 = RotationDegrees is 90 or 270;
            var w = isRotated90 ? HeightPoints : WidthPoints;
            var h = isRotated90 ? WidthPoints : HeightPoints;
            return w > h ? $"{PaperSizeLabel} 가로" : $"{PaperSizeLabel} 세로";
        }
    }

    public PdfPageItem(PdfSourceFile sourceFile, int originalPageNumber, double widthPoints, double heightPoints, int displayOrder)
    {
        SourceFile = sourceFile;
        OriginalPageNumber = originalPageNumber;
        WidthPoints = widthPoints;
        HeightPoints = heightPoints;
        _displayOrder = displayOrder;
        PaperSizeLabel = DetectPaperSize(widthPoints, heightPoints);
    }

    private static string DetectPaperSize(double widthPt, double heightPt)
    {
        var minMm = Math.Min(widthPt, heightPt) * 25.4 / 72.0;
        var maxMm = Math.Max(widthPt, heightPt) * 25.4 / 72.0;

        if (Math.Abs(minMm - 210) < 8 && Math.Abs(maxMm - 297) < 8) return "A4";
        if (Math.Abs(minMm - 297) < 8 && Math.Abs(maxMm - 420) < 8) return "A3";
        if (Math.Abs(minMm - 148) < 8 && Math.Abs(maxMm - 210) < 8) return "A5";
        if (Math.Abs(minMm - 215.9) < 8 && Math.Abs(maxMm - 279.4) < 8) return "Letter";
        return $"{Math.Round(widthPt * 25.4 / 72.0)}×{Math.Round(heightPt * 25.4 / 72.0)}mm";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record PdfLoadBatchResult(
    IReadOnlyList<PdfSourceFile> LoadedFiles,
    IReadOnlyList<PdfPageItem> LoadedPages,
    IReadOnlyList<string> Errors);

public sealed record PdfSaveResult(
    bool Success,
    IReadOnlyList<string> OutputPaths,
    string Message);
