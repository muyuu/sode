using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Sode.Kit;

/// <summary>
/// アプリを探すフォルダ。
/// </summary>
/// <param name="Path">フォルダのフル パス。</param>
/// <param name="IncludesSubfolders">下の階層も探すか。</param>
public sealed record AppFolder(string Path, bool IncludesSubfolders);

/// <summary>
/// ユーザーが変えられる設定。
/// </summary>
public sealed record Settings
{
    public IReadOnlyList<AppFolder> AppFolders { get; init; } = [];

    /// <summary>
    /// ランチャーから開くフォルダのフル パス。登録した順。保存していないときは <c>null</c>。
    /// </summary>
    public IReadOnlyList<string>? OpenFolders { get; init; }

    /// <summary>ランチャーを出すホットキー。</summary>
    public HotKey HotKey { get; init; } = HotKey.Standard;
}

/// <summary>
/// ファイルに保存する設定。
/// </summary>
/// <remarks>
/// ファイルが無いとき、読めないとき、内容が壊れているときは、既定の設定で始める。そのファイルは、
/// 次に設定を変えたときに置き換わる。一部の値だけが壊れているときは、その値だけが既定になる。
/// どのスレッドからでも呼べるが、変えるのは 1 つのスレッドから。
/// </remarks>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,

        // 既定では、日本語のパスが \u の並びになって、人が読めない。
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private readonly string _path;
    private volatile Settings _current;

    /// <summary>
    /// <paramref name="path"/> のファイルから設定を読む。
    /// </summary>
    public SettingsStore(string path)
    {
        _path = path;
        _current = Read(path);
    }

    public Settings Current => _current;

    /// <summary>
    /// 設定を <paramref name="change"/> が返すものに変えて、保存する。保存できたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 保存できなくても、<see cref="Current"/> は変わる。その変更は、プロセスが終わると失われる。
    /// </remarks>
    public bool Update(Func<Settings, Settings> change)
    {
        var settings = change(_current);
        _current = settings;

        try
        {
            Write(settings);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"設定を保存できない: {error}");
            return false;
        }
    }

    private static Settings Read(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var stored = JsonSerializer.Deserialize<StoredSettings>(file, Json);

            return new Settings
            {
                AppFolders =
                [
                    .. (Parse<List<StoredAppFolder?>>(stored?.AppFolders) ?? [])
                        .Where(folder => !string.IsNullOrWhiteSpace(folder?.Path))
                        .Select(folder => new AppFolder(folder!.Path!, folder.IncludesSubfolders)),
                ],
                OpenFolders = Parse<List<string?>>(stored?.OpenFolders) is { } openFolders
                    ? [.. openFolders.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => path!)]
                    : null,
                HotKey = HotKeyOf(Parse<StoredHotKey>(stored?.HotKey)),
            };
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new Settings();
        }
        catch (Exception error) when (
            error is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.TraceError($"設定を読めないので、既定の設定で始める: {error}");
            return new Settings();
        }
    }

    private static HotKey HotKeyOf(StoredHotKey? stored)
    {
        if (stored is null)
        {
            return HotKey.Standard;
        }

        // 知らない修飾キーの値は、登録に渡すと別の意味になりうるので、落とす。
        var modifiers = (HotKeyModifiers)stored.Modifiers
            & (HotKeyModifiers.Alt | HotKeyModifiers.Control | HotKeyModifiers.Shift | HotKeyModifiers.Windows);
        var hotKey = new HotKey(modifiers, stored.VirtualKey);

        return hotKey.Problem is null ? hotKey : HotKey.Standard;
    }

    private static T? Parse<T>(JsonElement? value)
        where T : class
    {
        try
        {
            return value?.Deserialize<T>(Json);
        }
        catch (JsonException error)
        {
            Trace.TraceError($"設定の値を読めないので、既定の値にする: {error.Message}");
            return null;
        }
    }

    private void Write(Settings settings)
    {
        var folders = settings.AppFolders.Select(folder => new StoredAppFolder
        {
            Path = folder.Path,
            IncludesSubfolders = folder.IncludesSubfolders,
        });
        var hotKey = new StoredHotKey
        {
            Modifiers = (int)settings.HotKey.Modifiers,
            VirtualKey = settings.HotKey.VirtualKey,
        };
        var stored = new StoredSettings
        {
            AppFolders = JsonSerializer.SerializeToElement(folders.ToList(), Json),
            OpenFolders = settings.OpenFolders is { } openFolders
                ? JsonSerializer.SerializeToElement(openFolders, Json)
                : null,
            HotKey = JsonSerializer.SerializeToElement(hotKey, Json),
        };

        if (Path.GetDirectoryName(_path) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }

        // 書いている途中で終わっても、前の内容か新しい内容のどちらかが残るようにする。
        var temporary = _path + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(stored, Json));
        File.Move(temporary, _path, overwrite: true);
    }

    // ファイルの形。手で書き換えられていてもよいように、どの値も欠けうるものとして読む。
    // 1 つの値の型が違うだけで全部を失わないよう、値ごとに読み取る。
    private sealed class StoredSettings
    {
        public JsonElement? AppFolders { get; set; }

        public JsonElement? OpenFolders { get; set; }

        public JsonElement? HotKey { get; set; }
    }

    private sealed class StoredAppFolder
    {
        public string? Path { get; set; }

        public bool IncludesSubfolders { get; set; }
    }

    private sealed class StoredHotKey
    {
        public int Modifiers { get; set; }

        public int VirtualKey { get; set; }
    }
}
