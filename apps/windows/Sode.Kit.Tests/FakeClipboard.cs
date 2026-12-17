namespace Sode.Kit.Tests;

internal sealed class FakeClipboard : IClipboard
{
    private readonly Dictionary<string, uint> _values = [];
    private string[] _formats = [];

    public IReadOnlyCollection<string> Formats => _formats;

    public string? Text { get; private set; }

    /// <summary>
    /// <see cref="TrySetText"/> が成功した回数。
    /// </summary>
    public int WriteCount { get; private set; }

    /// <summary>
    /// <c>true</c> の間は、他のアプリがクリップボードを開いていて書けない。
    /// </summary>
    public bool IsBusy { get; set; }

    public uint? ReadUInt32(string format) =>
        _values.TryGetValue(format, out var value) ? value : null;

    public bool TrySetText(string text, bool excludedFromHistory = false)
    {
        if (IsBusy)
        {
            return false;
        }

        Copy(text, excludedFromHistory ? [ClipboardCapture.ExclusionFormat] : []);
        WriteCount++;
        return true;
    }

    /// <summary>
    /// 他のアプリがコピーしたことにする。<paramref name="text"/> が <c>null</c> なら、テキストを含まない。
    /// </summary>
    public void Copy(string? text, params string[] formats)
    {
        Text = text;
        _formats = text is null ? formats : ["UnicodeText", .. formats];
        _values.Clear();
    }

    /// <summary>
    /// 今の内容に、32 ビットの整数を持つ形式を足す。
    /// </summary>
    public void Attach(string format, uint value)
    {
        _formats = [.. _formats, format];
        _values[format] = value;
    }
}
