namespace Sode.Kit;

/// <summary>
/// アプリを探すフォルダの設定。
/// </summary>
/// <remarks>
/// 変える操作は、保存できたら <c>true</c> を返す。保存できなくても変更は効くが、プロセスが終わると失われる。
/// フォルダは、パスで指す。大文字と小文字、末尾の区切りの有無は区別しない。
/// </remarks>
public sealed class AppFolderSetting
{
    private readonly SettingsStore _store;

    public AppFolderSetting(SettingsStore store)
    {
        _store = store;
    }

    /// <summary>
    /// 登録されているフォルダ。登録した順。
    /// </summary>
    public IReadOnlyList<AppFolder> Folders => _store.Current.AppFolders;

    /// <summary>
    /// <see cref="Folders"/> が変わった後に呼ばれる。
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// <paramref name="path"/> のフォルダを、下の階層を探さないものとして末尾に登録する。
    /// 登録済みのときは何もしない。
    /// </summary>
    public bool Add(string path)
    {
        var folder = new AppFolder(Normalize(path), IncludesSubfolders: false);
        if (Folders.Any(existing => IsSame(existing.Path, folder.Path)))
        {
            return true;
        }

        return Change([.. Folders, folder]);
    }

    /// <summary>
    /// <paramref name="path"/> のフォルダの登録を消す。登録されていないときは何もしない。
    /// </summary>
    public bool Remove(string path)
    {
        if (!Folders.Any(folder => IsSame(folder.Path, path)))
        {
            return true;
        }

        return Change([.. Folders.Where(folder => !IsSame(folder.Path, path))]);
    }

    /// <summary>
    /// <paramref name="path"/> のフォルダで、下の階層も探すかを変える。登録されていないときは何もしない。
    /// </summary>
    public bool SetIncludesSubfolders(string path, bool includesSubfolders)
    {
        if (!Folders.Any(
                folder => IsSame(folder.Path, path) && folder.IncludesSubfolders != includesSubfolders))
        {
            return true;
        }

        return Change(
        [
            .. Folders.Select(folder => IsSame(folder.Path, path)
                ? folder with { IncludesSubfolders = includesSubfolders }
                : folder),
        ]);
    }

    private bool Change(IReadOnlyList<AppFolder> folders)
    {
        var saved = _store.Update(settings => settings with { AppFolders = folders });
        Changed?.Invoke();

        return saved;
    }

    private static bool IsSame(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
