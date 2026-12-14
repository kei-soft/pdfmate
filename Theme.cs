using System.IO;
using System.Windows;
using System.Windows.Media;

namespace PdfMate;

/// <summary>
/// 라이트/다크 전환. 앱 리소스의 브러시를 새 색으로 갈아 끼우며(XAML은 모두 DynamicResource),
/// 열려 있는 창도 즉시 바뀝니다. 선택값은 로컬 파일에 저장합니다.
/// </summary>
static class Theme
{
    #region 팔레트

    /// <summary>키 → (라이트, 다크). 라이트 값은 DesignTokens.xaml과 같아야 합니다.</summary>
    private static readonly (string Key, string Light, string Dark)[] Colors =
    [
        ("NavyBrush",          "#1A1F40", "#1C1D3A"),
        ("NavyHoverBrush",     "#262C57", "#2A2C52"),
        ("NavyTextBrush",      "#B9BEDA", "#B9BEDA"),
        ("AppBackgroundBrush", "#F4F5FB", "#14152B"),
        ("CardBackgroundBrush","#FFFFFF", "#1E1F3D"),
        ("SubtleSurfaceBrush", "#F1F3FB", "#272A52"),
        ("SelectBrush",        "#E6EAFB", "#2F3668"),
        ("BorderBrush",        "#E3E6F0", "#30325A"),
        ("PrimaryHoverBrush",  "#D9560F", "#FF9A5C"),
        ("PrimarySoftBrush",   "#FFEDE1", "#4A2E1E"),
        ("PrimaryBorderBrush", "#FBCDAE", "#7A4222"),
        ("TextPrimaryBrush",   "#14183B", "#F1F2FA"),
        ("TextSecondaryBrush", "#5B6080", "#B9BEDA"),
        ("TextMutedBrush",     "#8A8FA8", "#9096B8"),
        ("DangerBrush",        "#D9363E", "#FF6B72"),
        ("DangerSoftBrush",    "#FDE9EA", "#4A2330"),
        ("DangerBorderBrush",  "#F6C3C6", "#7A3340"),
        ("WarningSoftBrush",   "#FEF3C7", "#4A3A18"),
        ("WarningTextBrush",   "#B45309", "#FBBF24"),
        ("DragOverlayBrush",   "#E6FFF1E6", "#E6332426"),
        ("LoadingScrimBrush",  "#661A1F40", "#990A0B18"),
    ];

    private static readonly string SettingPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PdfMate", "theme.txt");

    #endregion

    #region 적용 / 저장

    public static bool IsDark { get; private set; }

    /// <summary>다크(true)/라이트(false)로 바꿉니다.</summary>
    public static void Apply(bool dark)
    {
        IsDark = dark;
        var res = Application.Current.Resources;
        foreach (var (key, light, darkColor) in Colors)
            res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? darkColor : light));
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light; // 체크박스·스크롤바 등 기본 컨트롤
    }

    /// <summary>마지막으로 저장한 테마를 읽습니다 (없으면 라이트).</summary>
    public static bool LoadSaved()
    {
        try { return File.Exists(SettingPath) && File.ReadAllText(SettingPath).Trim() == "dark"; }
        catch { return false; }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingPath)!);
            File.WriteAllText(SettingPath, IsDark ? "dark" : "light");
        }
        catch { /* 저장 실패는 무시: 다음 실행 때 라이트로 시작할 뿐입니다. */ }
    }

    #endregion
}
