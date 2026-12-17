using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Sode.Kit;

namespace Sode;

/// <summary>
/// Windows のクリップボード。UI のスレッドから使う。
/// </summary>
internal sealed class SystemClipboard : IClipboard
{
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

    public uint? ReadUInt32(string format)
    {
        try
        {
            // 登録された形式のデータは、バイト列のストリームで得られる。
            if (Clipboard.GetDataObject()?.GetData(format, autoConvert: false) is not MemoryStream data)
            {
                return null;
            }

            var bytes = data.ToArray();
            return bytes.Length >= sizeof(uint) ? BitConverter.ToUInt32(bytes, 0) : null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    public bool TrySetText(string text, bool excludedFromHistory = false)
    {
        try
        {
            var data = new DataObject();
            data.SetText(text, TextDataFormat.UnicodeText);
            if (excludedFromHistory)
            {
                data.SetData(ClipboardCapture.ExclusionFormat, new MemoryStream(new byte[sizeof(uint)]));
            }

            // copy を true にしないと、sode を終了したときに内容が消える。
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
