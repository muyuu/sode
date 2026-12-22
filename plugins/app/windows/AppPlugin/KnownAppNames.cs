namespace Sode.Plugins;

/// <summary>
/// 識別子からは読み取れない、アプリの英語の名前と呼び名の表。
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

        // Windows の「設定」。
        ["windows.immersivecontrolpanel"] =
        [
            "設定", "環境設定", "システム設定", "Settings", "System Settings", "Preferences", "System Preferences",
            "Prefs",
        ],
    };

    /// <summary>
    /// 表に無いアプリでは、空を返す。
    /// </summary>
    public static IReadOnlyList<string> Of(string appUserModelId) =>
        Names.GetValueOrDefault(appUserModelId.Split('_')[0], []);
}
