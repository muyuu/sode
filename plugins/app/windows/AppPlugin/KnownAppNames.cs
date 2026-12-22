namespace Sode.Plugins;

/// <summary>
/// 識別子からは今の名前を読み取れないアプリの、英語の名前の表。
/// </summary>
internal static class KnownAppNames
{
    /// <summary>
    /// キーは、AppUserModelID の <c>_</c> より前（パッケージの名前）。
    /// </summary>
    private static readonly Dictionary<string, string[]> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.ScreenSketch"] = ["Snipping Tool"],
        ["Microsoft.WindowsAlarms"] = ["Clock"],
        ["Microsoft.ZuneMusic"] = ["Media Player"],
    };

    /// <summary>
    /// 表に無いアプリでは、空を返す。
    /// </summary>
    public static IReadOnlyList<string> Of(string appUserModelId) =>
        Names.GetValueOrDefault(appUserModelId.Split('_')[0], []);
}
