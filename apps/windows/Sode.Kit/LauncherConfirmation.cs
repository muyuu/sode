using Sode.Core;

namespace Sode.Kit;

public static class LauncherConfirmation
{
    /// <summary>
    /// 内容を <paramref name="content"/> に置き換える。置き換えられなかったら <c>false</c>。
    /// </summary>
    public static bool TrySet(this IClipboard clipboard, ClipboardContent content) => content switch
    {
        ClipboardContent.Text text => clipboard.TrySetText(text.TextValue, text.ExcludedFromHistory),
        ClipboardContent.Image image => clipboard.TrySetImage(image.Png),
        ClipboardContent.Files files => clipboard.TrySetFiles(files.Paths),
        _ => throw new ArgumentOutOfRangeException(nameof(content)),
    };

    /// <summary>
    /// 選ばれている行を確定する。クリップボードに書くものは <paramref name="clipboard"/> に書いて、確定を終える。
    /// </summary>
    /// <remarks>
    /// <see cref="LauncherOutcome.WriteClipboard"/> は返さない。書けなかったときは、何も変えずに
    /// <see cref="LauncherOutcome.Nothing"/> を返す。それ以外は <see cref="Launcher.Confirm()"/> と同じ。
    /// </remarks>
    public static LauncherOutcome Confirm(this Launcher launcher, IClipboard clipboard)
    {
        var outcome = launcher.Confirm();

        return outcome is LauncherOutcome.WriteClipboard write
            ? launcher.CompleteConfirmation(clipboard.TrySet(write.Content))
            : outcome;
    }
}
