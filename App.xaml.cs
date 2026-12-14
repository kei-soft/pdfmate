using System.Text;
using System.Windows;

namespace PdfMate;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 한글 등 레거시 코드페이지 인코딩이 포함된 PDF 처리를 위해 등록
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Theme.Apply(Theme.LoadSaved()); // 저장된 라이트/다크 복원 (첫 창이 뜨기 전에 적용)
        StartupPaths = e.Args; // "연결 프로그램"/명령줄로 넘어온 PDF 경로
        base.OnStartup(e);
    }

    /// <summary>시작할 때 열 PDF 경로 (없으면 빈 배열).</summary>
    public static string[] StartupPaths { get; private set; } = [];
}
