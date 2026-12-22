using Sode.Plugin;
using static Sode.Plugins.FolderPath;

namespace Sode.Plugins;

/// <summary>
/// アプリを探すフォルダ。
/// </summary>
/// <param name="Path">フォルダのフル パス。</param>
/// <param name="IncludesSubfolders">下の階層も探すか。</param>
internal sealed record AppFolder(string Path, bool IncludesSubfolders);

/// <summary>
/// アプリを探すフォルダの設定。
/// </summary>
/// <remarks>
/// 変える操作は、保存できたら <c>true</c> を返す。保存できなくても変更は効くが、プロセスが終わると失われる。
/// フォルダは、パスで指す。大文字と小文字、末尾の区切りの有無は区別しない。
/// </remarks>
internal sealed class AppFolderSetting
{
    private const string FoldersKey = "folders";

    private readonly IPluginSettings _settings;

    public AppFolderSetting(IPluginSettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// 登録されているフォルダ。登録した順。
    /// </summary>
    // 保存先は手で書き換えられていてもよいように、どの値も欠けうるものとして読む。
    public IReadOnlyList<AppFolder> Folders =>
        _settings.TryLoad<List<StoredFolder?>>(FoldersKey, out var stored)
            ?
            [
                .. stored
                    .Where(folder => !string.IsNullOrWhiteSpace(folder?.Path))
                    .Select(folder => new AppFolder(folder!.Path!, folder.IncludesSubfolders)),
            ]
            : [];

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
        var saved = _settings.Save(
            FoldersKey,
            folders.Select(folder => new StoredFolder
            {
                Path = folder.Path,
                IncludesSubfolders = folder.IncludesSubfolders,
            }).ToList());
        Changed?.Invoke();

        return saved;
    }

    private sealed class StoredFolder
    {
        public string? Path { get; set; }

        public bool IncludesSubfolders { get; set; }
    }
}
