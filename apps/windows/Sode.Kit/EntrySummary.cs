using System.Globalization;
using System.Text;

namespace Sode.Kit;

/// <summary>
/// 履歴の項目のテキストを、一覧の 1 行に収めて見せるための要約。
/// </summary>
/// <param name="Line">
/// テキストを 1 行につなげたもの。改行を含む空白の並びは空白 1 つになり、前後の空白は落ちる。
/// 先頭の 300 文字まで。空白だけのテキストでは空になる。
/// </param>
/// <param name="LineCount">テキストの行数。末尾の空白と改行は数えない。</param>
public readonly record struct EntrySummary(string Line, int LineCount)
{
    internal const int LengthLimit = 300;

    public static EntrySummary Of(string text) => new(LineOf(text), LineCountOf(text));

    // 一覧に出るのは先頭だけなので、巨大なテキストでも全体を作り直さずに済むよう、
    // 上限に達したところで読むのをやめる。
    private static string LineOf(string text)
    {
        var line = new StringBuilder();
        var length = 0;
        var needsSpace = false;

        // 絵文字や結合文字を途中で切らないよう、見た目の 1 文字ずつ読む。
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            var character = rest[..StringInfo.GetNextTextElementLength(rest)];
            rest = rest[character.Length..];

            if (char.IsWhiteSpace(character[0]))
            {
                needsSpace = line.Length > 0;
                continue;
            }

            if (needsSpace)
            {
                line.Append(' ');
                length++;
                needsSpace = false;
            }
            line.Append(character);
            length++;

            if (length >= LengthLimit)
            {
                break;
            }
        }

        return line.ToString();
    }

    private static int LineCountOf(string text)
    {
        var body = text.AsSpan().TrimEnd();

        var breaks = 0;
        for (var i = 0; i < body.Length; i++)
        {
            switch (body[i])
            {
                // CR LF は、2 文字で 1 つの改行。
                case '\r' when i + 1 < body.Length && body[i + 1] == '\n':
                    break;

                case '\n' or '\r' or '\u000B' or '\u000C' or '\u0085' or '\u2028' or '\u2029':
                    breaks++;
                    break;
            }
        }

        return breaks + 1;
    }
}
