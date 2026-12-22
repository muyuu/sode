using Sode.Plugin;

namespace Sode.Plugins;

/// <summary>
/// ランチャーから開くフォルダの設定。
/// </summary>
/// <remarks>
/// 変える操作は、保存できたら <c>true</c> を返す。保存できなくても変更は効くが、プロセスが終わると失われる。
/// フォルダは、パスで指す。大文字と小文字、末尾の区切りの有無は区別しない。
/// </remarks>
internal sealed class OpenFolderSetting
{
    private const string FoldersKey = "folders";

    private readonly IPluginSettings _settings;
    private readonly IReadOnlyList<string> _defaults;

    /// <param name="settings">設定の保存先。</param>
    /// <param name="defaults">
    /// 保存していないときに、登録してあるものとして扱うフォルダ。空の登録を保存したときは使わない。
    /// </param>
    public OpenFolderSetting(IPluginSettings settings, IReadOnlyList<string> defaults)
    {
        _settings = settings;
        _defaults = defaults;
    }

    /// <summary>
    /// 登録されているフォルダ。登録した順。今は無いフォルダも入っている。
    /// </summary>
    public IReadOnlyList<string> Folders =>
        _settings.TryLoad<List<string?>>(FoldersKey, out var stored)
            ? [.. stored.OfType<string>().Where(path => !string.IsNullOrWhiteSpace(path))]
            : _defaults;

    /// <summary>
    /// <see cref="Folders"/> が変わった後に呼ばれる。
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// <paramref name="path"/> のフォルダを末尾に登録する。登録済みのときは何もしない。
    /// </summary>
    public bool Add(string path)
    {
        if (Folders.Any(existing => FolderPath.IsSame(existing, path)))
        {
            return true;
        }

        return Change([.. Folders, FolderPath.Normalize(path)]);
    }

    /// <summary>
    /// <paramref name="path"/> のフォルダの登録を消す。登録されていないときは何もしない。
    /// </summary>
    public bool Remove(string path)
    {
        if (!Folders.Any(folder => FolderPath.IsSame(folder, path)))
        {
            return true;
        }

        return Change([.. Folders.Where(folder => !FolderPath.IsSame(folder, path))]);
    }

    private bool Change(IReadOnlyList<string> folders)
    {
        var saved = _settings.Save(FoldersKey, folders);
        Changed?.Invoke();

        return saved;
    }
}
