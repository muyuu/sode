using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Sode.Kit;

namespace Sode;

/// <summary>
/// Windows のクリップボード。UI のスレッドから使う。
/// </summary>
internal sealed class SystemClipboard : IClipboard
{
    /// <summary>PNG のファイルの内容をそのまま入れる形式。Windows は定めていないが、多くのアプリが使う。</summary>
    private const string PngFormat = "PNG";

    /// <summary>リンクのアドレスを、UTF-16 で入れる形式。</summary>
    private const string LinkFormat = "UniformResourceLocatorW";

    /// <summary>ファイルのコピーか移動かを、貼り付ける側に伝える形式。</summary>
    private const string DropEffectFormat = "Preferred DropEffect";

    public IReadOnlyCollection<string> Formats
    {
        get
        {
            try
            {
                // 変換して得られる形式は含めない。含めると、テキストだけのコピーにも別の形式が並ぶ。
                return Clipboard.GetDataObject()?.GetFormats(autoConvert: false) ?? [];
            }
            catch (ExternalException)
            {
                return [];
            }
        }
    }

    public string? Text
    {
        get
        {
            try
            {
                return Clipboard.ContainsText(TextDataFormat.UnicodeText)
                    ? Clipboard.GetText(TextDataFormat.UnicodeText)
                    : null;
            }
            catch (ExternalException)
            {
                return null;
            }
        }
    }

    public byte[]? ImageData
    {
        get
        {
            if (ReadBytes(PngFormat) is { } png && ImageFormats.TrimPng(png) is { } trimmed)
            {
                return trimmed;
            }

            // ほかの形式のビットマップだけが付いているときも、Windows が DIB に変換して渡す。
            return ReadBytes(DataFormats.Dib) is { } dib ? ImageFormats.BmpFromDib(dib) : null;
        }
    }

    public IReadOnlyList<string> FilePaths => Read(DataFormats.FileDrop) as string[] ?? [];

    public string? LinkAddress
    {
        get
        {
            if (ReadBytes(LinkFormat) is not { } bytes)
            {
                return null;
            }

            // アドレスの前の行に、ページの題を入れるアプリがある。
            var lines = Encoding.Unicode.GetString(bytes).Split('\0')[0].Split(
                '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return lines.LastOrDefault();
        }
    }

    public uint? ReadUInt32(string format) =>
        ReadBytes(format) is { Length: >= sizeof(uint) } bytes ? BitConverter.ToUInt32(bytes, 0) : null;

    public bool TrySetText(string text, bool excludedFromHistory = false)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        if (excludedFromHistory)
        {
            data.SetData(ClipboardCapture.ExclusionFormat, new MemoryStream(new byte[sizeof(uint)]));
        }

        return TrySet(data);
    }

    public bool TrySetImage(byte[] png)
    {
        var data = new DataObject();
        data.SetData(PngFormat, new MemoryStream(png));

        // PNG を読まないアプリがある。DIB があれば、ほかの形式のビットマップには Windows が変換する。
        if (ImageConversion.ToDib(png) is { } dib)
        {
            data.SetData(DataFormats.Dib, new MemoryStream(dib));
        }

        return TrySet(data);
    }

    public bool TrySetFiles(IReadOnlyList<string> paths)
    {
        var data = new DataObject();

        var list = new StringCollection();
        list.AddRange([.. paths]);
        data.SetFileDropList(list);

        // 元が切り取りだったファイルも、貼り付けで移動させない。
        data.SetData(DropEffectFormat, new MemoryStream(BitConverter.GetBytes((uint)DragDropEffects.Copy)));

        return TrySet(data);
    }

    private static bool TrySet(DataObject data)
    {
        try
        {
            // copy を true にしないと、sode を終了したときに内容が消える。
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    // 登録された形式と DIB のデータは、バイト列のストリームで得られる。
    private static byte[]? ReadBytes(string format) => (Read(format) as MemoryStream)?.ToArray();

    private static object? Read(string format)
    {
        try
        {
            return Clipboard.GetDataObject()?.GetData(format, autoConvert: false);
        }
        catch (ExternalException)
        {
            return null;
        }
    }
}
