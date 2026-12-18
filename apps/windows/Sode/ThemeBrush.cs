namespace Sode;

/// <summary>
/// WPF の Fluent テーマが持つ色の名前。OS のライトとダーク、アクセントカラーに合わせて変わる。
/// </summary>
/// <remarks>
/// 要素には <c>SetResourceReference</c> で参照させる。値を写して持つと、OS の設定を変えたときに追いつかない。
/// </remarks>
internal static class ThemeBrush
{
    public const string Background = "SolidBackgroundFillColorBaseBrush";

    public const string Border = "SurfaceStrokeColorDefaultBrush";

    public const string Divider = "DividerStrokeColorDefaultBrush";

    /// <summary>キーワードの印や、画像の枠のように、背景から少しだけ浮かせる面。</summary>
    public const string SubtleFill = "SubtleFillColorSecondaryBrush";

    public const string Accent = "AccentFillColorDefaultBrush";

    public const string TextOnAccent = "TextOnAccentFillColorPrimaryBrush";

    /// <summary>補足や件数のように、本文より目立たせない文字。</summary>
    public const string QuietText = "TextFillColorSecondaryBrush";

    /// <summary>入力欄が空のときの案内。</summary>
    public const string PlaceholderText = "TextFillColorTertiaryBrush";

    /// <summary>問題を知らせる文字。</summary>
    public const string CriticalText = "SystemFillColorCriticalBrush";
}
