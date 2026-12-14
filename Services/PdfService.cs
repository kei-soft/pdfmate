using System.IO;
using System.Windows.Media;
using PdfMate.Models;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PdfMate.Services;

/// <summary>
/// PDF 읽기·병합·분할을 담당하는 서비스. UI에 의존하지 않으며 모든 작업은 백그라운드 스레드에서 실행됩니다.
/// </summary>
public sealed class PdfService
{
    #region 상수 / 필드

    /// <summary>파일별 구분 색상 (파일 순번 % 길이로 순환 사용)</summary>
    private static readonly Color[] FilePalette =
    [
        Color.FromRgb(14, 165, 233),  // Sky
        Color.FromRgb(16, 185, 129),  // Emerald
        Color.FromRgb(245, 158, 11),  // Amber
        Color.FromRgb(139, 92, 246),  // Violet
        Color.FromRgb(236, 72, 153),  // Pink
        Color.FromRgb(20, 184, 166)   // Teal
    ];

    #endregion

    #region PDF 불러오기

    /// <summary>
    /// 여러 PDF를 읽어 파일/페이지 모델로 변환합니다. 손상·암호 PDF는 오류 목록에만 남기고 나머지는 계속 처리합니다.
    /// </summary>
    /// <param name="existingFileCount">이미 로드된 파일 수 (색상 순환 기준)</param>
    /// <param name="existingPageCount">이미 로드된 페이지 수 (표시 순번 기준)</param>
    public Task<PdfLoadBatchResult> LoadFilesAsync(
        IEnumerable<string> filePaths,
        int existingFileCount,
        int existingPageCount)
    {
        return Task.Run(() =>
        {
            var files = new List<PdfSourceFile>();
            var pages = new List<PdfPageItem>();
            var errors = new List<string>();
            var fileIdx = existingFileCount;
            var pageOrder = existingPageCount;

            foreach (var rawPath in filePaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) continue;

                var name = Path.GetFileName(rawPath);
                if (!string.Equals(Path.GetExtension(rawPath), ".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"{name}: PDF 파일만 추가할 수 있습니다.");
                    continue;
                }

                try
                {
                    // Import 모드: 페이지 복사 전용으로 열며, 메타데이터만 읽고 즉시 닫습니다.
                    using var doc = PdfReader.Open(rawPath, PdfDocumentOpenMode.Import);
                    if (doc.PageCount == 0)
                    {
                        errors.Add($"{name}: 페이지가 없는 빈 PDF입니다.");
                        continue;
                    }

                    var source = new PdfSourceFile(rawPath, doc.PageCount, FilePalette[fileIdx % FilePalette.Length]);
                    files.Add(source);
                    fileIdx++;

                    for (var i = 0; i < doc.PageCount; i++)
                    {
                        var page = doc.Pages[i];
                        pages.Add(new PdfPageItem(source, i + 1, page.Width.Point, page.Height.Point, ++pageOrder));
                    }
                }
                catch (PdfReaderException ex)
                {
                    errors.Add($"{name}: 암호로 잠겨 있거나 손상된 PDF일 수 있습니다 ({ex.Message}).");
                }
                catch (Exception ex)
                {
                    errors.Add($"{name}: 읽기에 실패했습니다 ({ex.Message}).");
                }
            }

            return new PdfLoadBatchResult(files, pages, errors);
        });
    }

    #endregion

    #region 저장 (병합 · 추출)

    /// <summary>주어진 페이지 순서·회전 그대로 하나의 PDF로 저장합니다 (병합/추출 공용).</summary>
    public Task<PdfSaveResult> SavePagesToSinglePdfAsync(IReadOnlyList<PdfPageItem> pages, string outputPath)
    {
        return Task.Run(() =>
        {
            if (pages.Count == 0)
                return new PdfSaveResult(false, [], "저장할 페이지가 없습니다.");

            // 원본 파일을 덮어쓰면 열려 있는 입력과 충돌하므로 사전에 차단합니다.
            if (IsSourceFile(pages, outputPath))
                return new PdfSaveResult(false, [], "원본 PDF와 같은 경로에는 저장할 수 없습니다. 다른 이름으로 저장해 주세요.");

            using var sources = new SourceDocCache();
            try
            {
                using var outputDoc = new PdfDocument();
                foreach (var item in pages)
                    CopyPage(sources, outputDoc, item);

                EnsureDirectory(outputPath);
                outputDoc.Save(outputPath);

                return new PdfSaveResult(
                    true,
                    [outputPath],
                    $"총 {pages.Count}페이지를 '{Path.GetFileName(outputPath)}'로 저장했습니다.");
            }
            catch (Exception ex)
            {
                return new PdfSaveResult(false, [], $"PDF 저장 중 오류가 발생했습니다: {ex.Message}");
            }
        });
    }

    #endregion

    #region 분할 (1장씩 · 구간별)

    /// <summary>1장씩 분리할 때 생성될 파일 경로 목록 (덮어쓰기 사전 확인용).</summary>
    public static List<string> BuildSplitEachPaths(int pageCount, string outputDirectory, string baseFileName) =>
        Enumerable.Range(1, pageCount)
            .Select(n => Path.Combine(outputDirectory, $"{baseFileName}_p{n:D3}.pdf"))
            .ToList();

    /// <summary>구간별 분할 시 생성될 파일 경로 목록 (덮어쓰기 사전 확인용).</summary>
    public static List<string> BuildSplitRangePaths(
        IReadOnlyList<List<int>> groups,
        string outputDirectory,
        string baseFileName)
    {
        var paths = new List<string>(groups.Count);
        for (var g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            var label = group.Count == 1 ? $"p{group[0]}" : $"p{group[0]}-{group[^1]}";
            paths.Add(Path.Combine(outputDirectory, $"{baseFileName}_part{g + 1}_{label}.pdf"));
        }
        return paths;
    }

    /// <summary>모든 페이지를 1장짜리 PDF로 저장합니다. <paramref name="outputPaths"/>는 BuildSplitEachPaths 결과입니다.</summary>
    public Task<PdfSaveResult> SplitEachPageAsync(IReadOnlyList<PdfPageItem> pages, IReadOnlyList<string> outputPaths)
    {
        return Task.Run(() =>
        {
            if (pages.Count == 0)
                return new PdfSaveResult(false, [], "분할할 페이지가 없습니다.");

            var groups = pages.Select((_, i) => new List<int> { i + 1 }).ToList();
            var result = SaveGroups(pages, groups, outputPaths, "페이지별 분할");
            return result.Success
                ? result with { Message = $"총 {result.OutputPaths.Count}개의 개별 PDF 파일로 분할했습니다." }
                : result;
        });
    }

    /// <summary>구간(1-based 화면 순번 묶음)별로 PDF를 분할 저장합니다.</summary>
    public Task<PdfSaveResult> SplitByRangesAsync(
        IReadOnlyList<PdfPageItem> pages,
        IReadOnlyList<List<int>> groups,
        IReadOnlyList<string> outputPaths)
    {
        return Task.Run(() =>
        {
            if (pages.Count == 0)
                return new PdfSaveResult(false, [], "분할할 페이지가 없습니다.");

            var result = SaveGroups(pages, groups, outputPaths, "구간 분할");
            return result.Success
                ? result with { Message = $"지정한 {groups.Count}개 구간을 PDF 파일 {result.OutputPaths.Count}개로 분할했습니다." }
                : result;
        });
    }

    /// <summary>그룹마다 새 PDF를 만들어 대응하는 경로에 저장합니다 (1장씩/구간 분할 공용).</summary>
    private static PdfSaveResult SaveGroups(
        IReadOnlyList<PdfPageItem> pages,
        IReadOnlyList<List<int>> groups,
        IReadOnlyList<string> outputPaths,
        string actionName)
    {
        var created = new List<string>();
        using var sources = new SourceDocCache();
        try
        {
            for (var g = 0; g < groups.Count; g++)
            {
                if (IsSourceFile(pages, outputPaths[g]))
                    return new PdfSaveResult(false, created, $"원본 PDF와 같은 경로({Path.GetFileName(outputPaths[g])})에는 저장할 수 없습니다.");

                using var outDoc = new PdfDocument();
                foreach (var oneBased in groups[g])
                    CopyPage(sources, outDoc, pages[oneBased - 1]);

                EnsureDirectory(outputPaths[g]);
                outDoc.Save(outputPaths[g]);
                created.Add(outputPaths[g]);
            }

            return new PdfSaveResult(true, created, string.Empty);
        }
        catch (Exception ex)
        {
            return new PdfSaveResult(false, created, $"{actionName} 중 오류가 발생했습니다: {ex.Message}");
        }
    }

    #endregion

    #region 구간 표현식 파싱

    /// <summary>
    /// "1-3, 4-6, 8" 형태의 문자열을 페이지 그룹(1-based, 화면 순번 기준)으로 변환합니다.
    /// </summary>
    public static bool TryParseRangeGroups(
        string expression,
        int maxPage,
        out List<List<int>> groups,
        out string errorMessage)
    {
        groups = [];
        errorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(expression))
        {
            errorMessage = "분할 구간을 입력해 주세요. 예: 1-3, 4-6, 8";
            return false;
        }

        var parts = expression.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            errorMessage = "분할 구간을 올바르게 입력해 주세요. 예: 1-3, 4-6";
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Contains('-'))
            {
                var bounds = part.Split('-', StringSplitOptions.TrimEntries);
                if (bounds.Length != 2 ||
                    !int.TryParse(bounds[0], out var start) ||
                    !int.TryParse(bounds[1], out var end))
                {
                    errorMessage = $"'{part}' 형식이 올바르지 않습니다. '시작-끝' 형태로 입력해 주세요.";
                    return false;
                }

                if (start < 1 || end > maxPage || start > end)
                {
                    errorMessage = $"'{part}' 범위가 전체 페이지(1~{maxPage})를 벗어났습니다.";
                    return false;
                }

                groups.Add(Enumerable.Range(start, end - start + 1).ToList());
            }
            else
            {
                if (!int.TryParse(part, out var single) || single < 1 || single > maxPage)
                {
                    errorMessage = $"'{part}'은(는) 유효한 페이지 번호(1~{maxPage})가 아닙니다.";
                    return false;
                }

                groups.Add([single]);
            }
        }

        return true;
    }

    #endregion

    #region 내부 헬퍼

    /// <summary>원본 페이지를 출력 문서에 복사하고, 사용자가 지정한 회전을 더합니다.</summary>
    private static void CopyPage(SourceDocCache sources, PdfDocument target, PdfPageItem item)
    {
        var srcPage = sources.Get(item.SourceFile.FilePath).Pages[item.OriginalPageNumber - 1];
        var added = target.AddPage(srcPage);
        if (item.RotationDegrees != 0)
            added.Rotate = (added.Rotate + item.RotationDegrees) % 360;
    }

    /// <summary>출력 경로가 작업 대상 원본 파일 중 하나인지 확인합니다.</summary>
    private static bool IsSourceFile(IEnumerable<PdfPageItem> pages, string outputPath)
    {
        var full = Path.GetFullPath(outputPath);
        return pages.Any(p => string.Equals(Path.GetFullPath(p.SourceFile.FilePath), full, StringComparison.OrdinalIgnoreCase));
    }

    private static void EnsureDirectory(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    /// <summary>같은 원본을 여러 번 열지 않도록 캐시하고, 해제 시 모두 닫습니다.</summary>
    private sealed class SourceDocCache : IDisposable
    {
        private readonly Dictionary<string, PdfDocument> _docs = new(StringComparer.OrdinalIgnoreCase);

        public PdfDocument Get(string filePath)
        {
            if (!_docs.TryGetValue(filePath, out var doc))
                _docs[filePath] = doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);
            return doc;
        }

        public void Dispose()
        {
            foreach (var doc in _docs.Values) doc.Dispose();
        }
    }

    #endregion
}
