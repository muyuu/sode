namespace Sode.Kit;

/// <summary>
/// コピーされた内容のうち、履歴に入れるもの。
/// </summary>
public abstract record CopiedContent
{
    private CopiedContent() { }

    public sealed record Text(string Value) : CopiedContent;

    /// <param name="Data">PNG か BMP のファイルの内容。</param>
    public sealed record Image(byte[] Data) : CopiedContent;

    /// <param name="Paths">コピーされたときの並び順で、1 つ以上ある。</param>
    public sealed record Files(IReadOnlyList<string> Paths) : CopiedContent;
}
