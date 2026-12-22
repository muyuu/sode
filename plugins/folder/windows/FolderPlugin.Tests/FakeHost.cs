using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Sode.Plugin;

namespace Sode.Plugins.Tests;

/// <summary>
/// 渡された候補と、保存した値を持っておく sode。
/// </summary>
internal sealed class FakeHost : IPluginHost, IPluginSettings
{
    private readonly Dictionary<string, string> _values = [];
    private volatile IReadOnlyList<PluginItem> _items = [];

    /// <summary>保存できないことにする。変更は、本物と同じく効く。</summary>
    public bool FailsToSave { get; set; }

    public IPluginSettings Settings => this;

    /// <summary>最後に渡された候補。</summary>
    public IReadOnlyList<PluginItem> Items => _items;

    public void SetItems(IReadOnlyList<PluginItem> items) => _items = items;

    /// <summary><paramref name="key"/> の値を、保存先の <paramref name="json"/> にする。</summary>
    public void SetJson(string key, string json) => _values[key] = json;

    public bool TryLoad<T>(string key, [NotNullWhen(true)] out T? value)
    {
        value = default;
        if (!_values.TryGetValue(key, out var json))
        {
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
            return value is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public bool Save<T>(string key, T value)
    {
        _values[key] = JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
        return !FailsToSave;
    }
}
