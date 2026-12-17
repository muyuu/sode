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
}

/// <summary>
/// ファイルに保存する設定。
/// </summary>
/// <remarks>
/// ファイルが無いとき、読めないとき、内容が壊れているときは、既定の設定で始める。そのファイルは、
/// 次に設定を変えたときに置き換わる。どのスレッドからでも呼べるが、変えるのは 1 つのスレッドから。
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
                    .. (stored?.AppFolders ?? [])
                        .Where(folder => !string.IsNullOrWhiteSpace(folder?.Path))
                        .Select(folder => new AppFolder(folder!.Path!, folder.IncludesSubfolders)),
                ],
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

    private void Write(Settings settings)
    {
        var stored = new StoredSettings
        {
            AppFolders =
            [
                .. settings.AppFolders.Select(folder => new StoredAppFolder
                {
                    Path = folder.Path,
                    IncludesSubfolders = folder.IncludesSubfolders,
                }),
            ],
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
    private sealed class StoredSettings
    {
        public List<StoredAppFolder?>? AppFolders { get; set; }
    }

    private sealed class StoredAppFolder
    {
        public string? Path { get; set; }

        public bool IncludesSubfolders { get; set; }
    }
}
