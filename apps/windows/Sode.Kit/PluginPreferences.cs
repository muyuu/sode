using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Sode.Plugin;

namespace Sode.Kit;

/// <summary>
/// すべてのプラグインの設定。プラグインとキーごとに分けて、<see cref="SettingsStore"/> に保存する。
/// </summary>
public sealed class PluginPreferences
{
    /// <summary>
    /// プラグインに分ける前の版の保存先と、同じ値を今置くところ。
    /// </summary>
    private static readonly (string From, string PluginId, string Key)[] MovedFolders =
    [
        ("appFolders", "app", "folders"),
        ("openFolders", "folder", "folders"),
    ];

    private readonly SettingsStore _store;

    /// <summary>
    /// 前の版で登録したフォルダが <paramref name="store"/> にあれば、プラグインの設定に写す。
    /// </summary>
    public PluginPreferences(SettingsStore store)
    {
        _store = store;

        foreach (var (from, pluginId, key) in MovedFolders)
        {
            var settings = store.Current;
            if (settings.PluginValue(pluginId, key) is null
                && settings.Unknown.TryGetValue(from, out var folders)
                && folders.ValueKind == JsonValueKind.Array)
            {
                // 前の版に戻しても使えるよう、元の値は残す。
                store.Update(current => current.WithPluginValue(pluginId, key, folders));
            }
        }
    }

    public IPluginSettings SettingsOf(string pluginId) => new StoredPluginSettings(pluginId, _store);

    private sealed class StoredPluginSettings(string pluginId, SettingsStore store) : IPluginSettings
    {
        public bool TryLoad<T>(string key, [NotNullWhen(true)] out T? value)
        {
            value = default;
            if (store.Current.PluginValue(pluginId, key) is not { } json)
            {
                return false;
            }

            try
            {
                value = json.Deserialize<T>(SettingsStore.Json);
                return value is not null;
            }
            catch (JsonException error)
            {
                Trace.TraceError($"{pluginId} の設定 {key} を読めない: {error.Message}");
                return false;
            }
        }

        public bool Save<T>(string key, T value)
        {
            JsonElement json;
            try
            {
                json = JsonSerializer.SerializeToElement(value, SettingsStore.Json);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or JsonException)
            {
                Trace.TraceError($"{pluginId} の設定 {key} を JSON にできない: {error.Message}");
                return false;
            }

            return store.Update(settings => settings.WithPluginValue(pluginId, key, json));
        }
    }
}
