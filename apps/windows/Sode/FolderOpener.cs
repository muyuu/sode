using System.ComponentModel;
using System.Diagnostics;
using Sode.Kit;

namespace Sode;

/// <summary>
/// フォルダを、エクスプローラーで開く。
/// </summary>
internal static class FolderOpener
{
    /// <summary>
    /// <paramref name="path"/> のフォルダを、エクスプローラーで開く。頼めたら戻る。
    /// </summary>
    /// <exception cref="FolderProblemException">フォルダが無いか、フォルダでない。</exception>
    /// <exception cref="Win32Exception">シェルが開けなかった。</exception>
    public static void Open(string path)
    {
        // フォルダでないものを渡すと、それを開くアプリが起動してしまう。
        if (FolderCheck.Problem(path) is { } problem)
        {
            throw new FolderProblemException(problem);
        }

        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>
    /// 開く前に分かった、フォルダを開けない理由。
    /// </summary>
    public sealed class FolderProblemException(FolderProblem problem) : Exception(MessageOf(problem))
    {
        public FolderProblem Problem { get; } = problem;
    }

    /// <summary>
    /// <paramref name="problem"/> を、使う人に見せる文。
    /// </summary>
    public static string MessageOf(FolderProblem problem) => problem switch
    {
        FolderProblem.NotFound => "フォルダが見つかりません。移動したか、ドライブが外れています。",
        FolderProblem.NotFolder => "フォルダではありません。",
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };
}
