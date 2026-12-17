namespace Sode.Kit.Tests;

internal sealed class FakeClipboard : IClipboard
{
    private readonly Dictionary<string, uint> _values = [];
    private string[] _formats = [];
    private byte[]? _image;

    public IReadOnlyCollection<string> Formats => _formats;

    public string? Text { get; private set; }

    public byte[]? ImageData
    {
        get
        {
            ImageReadCount++;
            return _image;
        }
    }

    public IReadOnlyList<string> FilePaths { get; private set; } = [];

    public string? LinkAddress { get; private set; }

    /// <summary>
    /// <see cref="ImageData"/> を読んだ回数。
    /// </summary>
    public int ImageReadCount { get; private set; }

    /// <summary>
    /// 内容を置き換えるのに成功した回数。
    /// </summary>
    public int WriteCount { get; private set; }

    /// <summary>
    /// <c>true</c> の間は、他のアプリがクリップボードを開いていて書けない。
    /// </summary>
    public bool IsBusy { get; set; }

    public uint? ReadUInt32(string format) =>
        _values.TryGetValue(format, out var value) ? value : null;

    public bool TrySetText(string text, bool excludedFromHistory = false) =>
        TryWrite(() => Copy(text, excludedFromHistory ? [ClipboardCapture.ExclusionFormat] : []));

    public bool TrySetImage(byte[] png) => TryWrite(() => CopyImage(png));

    public bool TrySetFiles(IReadOnlyList<string> paths) => TryWrite(() => CopyFiles([.. paths]));

    /// <summary>
    /// 他のアプリがコピーしたことにする。<paramref name="text"/> が <c>null</c> なら、テキストを含まない。
    /// </summary>
    public void Copy(string? text, params string[] formats)
    {
        Text = text;
        _image = null;
        FilePaths = [];
        LinkAddress = null;
        _formats = text is null ? formats : ["UnicodeText", .. formats];
        _values.Clear();
    }

    /// <summary>
    /// 他のアプリが画像をコピーしたことにする。<paramref name="text"/> と <paramref name="link"/> は、画像に添えたもの。
    /// </summary>
    public void CopyImage(byte[] image, string? text = null, string? link = null)
    {
        Copy(text, "DeviceIndependentBitmap");
        _image = image;
        LinkAddress = link;
    }

    /// <summary>
    /// 他のアプリがファイルをコピーしたことにする。<paramref name="text"/> と <paramref name="image"/> は、添えたもの。
    /// </summary>
    public void CopyFiles(string[] paths, string? text = null, byte[]? image = null)
    {
        Copy(text, "FileDrop");
        _image = image;
        FilePaths = paths;
    }

    /// <summary>
    /// 今の内容に、32 ビットの整数を持つ形式を足す。
    /// </summary>
    public void Attach(string format, uint value)
    {
        _formats = [.. _formats, format];
        _values[format] = value;
    }

    private bool TryWrite(Action write)
    {
        if (IsBusy)
        {
            return false;
        }

        write();
        WriteCount++;
        return true;
    }
}
