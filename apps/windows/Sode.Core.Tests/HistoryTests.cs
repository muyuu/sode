using System.Buffers.Binary;

namespace Sode.Core.Tests;

public class HistoryTests
{
    private static DateTime At(double seconds) => DateTime.UnixEpoch.AddSeconds(seconds);

    private static void AssertItems<T>(T[] expected, IEnumerable<T> actual) =>
        Assert.Equal(expected, actual.ToArray());

    private static string[] Texts(Entry[] entries) => [.. entries.Select(e => e.Text)];

    private static ulong[] Ids(Entry[] entries) => [.. entries.Select(e => e.Id)];

    /// <summary>
    /// 内容を、比べられる文字列にする。
    /// </summary>
    /// <remarks>
    /// 生成される型は配列を参照で比べるので、ファイルの項目はそのままでは等しくならない。
    /// </remarks>
    private static string Describe(Content content) => content switch
    {
        Content.Text text => $"text:{text.TextValue}",
        Content.Image image => $"image:{image.Width}x{image.Height}:{image.ByteSize}",
        Content.Files files => $"files:{string.Join(",", files.Paths)}",
        _ => throw new ArgumentOutOfRangeException(nameof(content)),
    };

    private static string[] Contents(Entry[] entries) => [.. entries.Select(e => Describe(e.Content))];

    private static string[] Describe(Entry[] entries) =>
        [.. entries.Select(e => $"{e.Id}|{Describe(e.Content)}|{e.Text}|{e.CopiedAt.Ticks}")];

    /// <summary>
    /// <paramref name="texts"/> を先頭から順に追加した履歴。後ろのものほど新しい。
    /// </summary>
    private static History HistoryOf(TemporaryStore store, params string[] texts)
    {
        var history = History.Open(store.Path);
        for (var i = 0; i < texts.Length; i++)
        {
            history.Add(texts[i], At(i));
        }

        return history;
    }

    /// <summary>
    /// 幅と高さが <paramref name="width"/>・<paramref name="height"/> で、続きが
    /// <paramref name="body"/> の PNG の先頭部分。
    /// 履歴は PNG を先頭の IHDR までしか読まないので、画像としては完全でなくてよい。
    /// </summary>
    private static byte[] Png(uint width, uint height, byte[]? body = null)
    {
        body ??= [1, 2, 3];
        byte[] header = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8];
        var size = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(size, width);
        BinaryPrimitives.WriteUInt32BigEndian(size.AsSpan(4), height);

        return [.. header, .. size, .. body];
    }

    [Fact]
    public void 保存先が無いときは_作って空の履歴を開く()
    {
        using var store = new TemporaryStore();

        using var history = History.Open(store.Path);

        Assert.Empty(history.Entries());
        Assert.True(File.Exists(store.Path));
    }

    [Fact]
    public void 追加した項目を_新しい順に取得できる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        history.Add("a", At(1));
        history.Add("b", At(2));

        var entries = history.Entries();
        AssertItems(["b", "a"], Texts(entries));
        AssertItems([At(2), At(1)], entries.Select(e => e.CopiedAt));
        Assert.NotEqual(entries[0].Id, entries[1].Id);
    }

    [Fact]
    public void 時刻は_UTC_で受け取る()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        history.Add("a", At(1.5));

        var copiedAt = history.Entries()[0].CopiedAt;
        Assert.Equal(DateTimeKind.Utc, copiedAt.Kind);
        Assert.Equal(At(1.5), copiedAt);
    }

    [Fact]
    public void 追加した項目は_開き直しても残る()
    {
        using var store = new TemporaryStore();
        string[] before;
        using (var history = HistoryOf(store, "a", "b"))
        {
            before = Describe(history.Entries());
        }

        using var reopened = History.Open(store.Path);

        Assert.Equal(before, Describe(reopened.Entries()));
    }

    [Fact]
    public void 上限を指定して開くと_超えた古い項目から消える()
    {
        using var store = new TemporaryStore();
        using var history = History.OpenWithLimit(store.Path, 2);

        history.Add("a", At(1));
        history.Add("b", At(2));
        history.Add("c", At(3));

        AssertItems(["c", "b"], Texts(history.Entries()));
    }

    [Fact]
    public void 検索すると_語をすべて含む項目だけを取得できる()
    {
        using var store = new TemporaryStore();
        using var history = HistoryOf(store, "git commit", "git push origin", "Commit log");

        AssertItems(["Commit log", "git commit"], Texts(history.Search("commit")));
        AssertItems(["git push origin"], Texts(history.Search("origin git")));
        Assert.Equal(Describe(history.Entries()), Describe(history.Search("")));
    }

    [Fact]
    public void テキストと画像とファイルの項目を_内容ごとに取得できる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        var image = Png(3, 2);

        history.Add("a", At(1));
        history.AddImage(image, At(2));
        history.AddFiles(["/tmp/a.txt", "/tmp/b.txt"], At(3));

        var entries = history.Entries();
        AssertItems(
            ["files:/tmp/a.txt,/tmp/b.txt", $"image:3x2:{image.Length}", "text:a"],
            Contents(entries));
        AssertItems(["", "", "a"], Texts(entries));
        AssertItems([At(3), At(2), At(1)], entries.Select(e => e.CopiedAt));
    }

    [Fact]
    public void 画像のデータは_項目ごとに取れ_開き直しても残る()
    {
        using var store = new TemporaryStore();
        var image = Png(3, 2);
        Entry[] before;
        using (var history = History.Open(store.Path))
        {
            history.AddImage(image, At(1));
            history.Add("a", At(2));
            before = history.Entries();
        }

        using var reopened = History.Open(store.Path);

        Assert.Equal(Describe(before), Describe(reopened.Entries()));
        Assert.Equal(image, reopened.ImageData(before[1].Id));
        Assert.Throws<HistoryException.EntryNotFound>(() => reopened.ImageData(before[0].Id));
    }

    [Fact]
    public void 同じ内容の画像とファイルを追加すると_項目を増やさず先頭に移す()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        history.AddImage(Png(3, 2), At(1));
        history.AddFiles(["/tmp/a.txt"], At(2));
        var ids = Ids(history.Entries());

        history.AddImage(Png(3, 2), At(3));
        AssertItems([ids[1], ids[0]], Ids(history.Entries()));

        history.AddFiles(["/tmp/a.txt"], At(4));
        Assert.Equal(ids, Ids(history.Entries()));
    }

    [Fact]
    public void 上限を超える大きさの画像は_大きすぎるエラーになる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        var tooLarge = Png(1, 1, new byte[20 * 1024 * 1024]);

        var error = Assert.Throws<HistoryException.ImageTooLarge>(
            () => history.AddImage(tooLarge, At(1)));

        Assert.Equal(20UL * 1024 * 1024, error.maxBytes);
        Assert.Empty(history.Entries());
    }

    [Fact]
    public void png_でないデータの画像は_画像として読めないエラーになる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        Assert.Throws<HistoryException.InvalidImage>(
            () => history.AddImage("not a png"u8.ToArray(), At(1)));
    }

    [Fact]
    public void 検索では_ファイルはパスで一致し_画像は語があれば一致しない()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        history.Add("report", At(1));
        history.AddImage(Png(3, 2), At(2));
        history.AddFiles(["/Users/me/Report.pdf"], At(3));

        AssertItems(
            ["files:/Users/me/Report.pdf", "text:report"],
            Contents(history.Search("report")));
        Assert.Equal(3, history.Search(" ").Length);
    }

    [Fact]
    public void 画像とファイルの項目も_削除と全消去ができる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        history.AddImage(Png(3, 2), At(1));
        history.AddFiles(["/tmp/a.txt"], At(2));
        var idOfImage = history.Entries()[1].Id;

        history.Remove(idOfImage);
        AssertItems(["files:/tmp/a.txt"], Contents(history.Entries()));
        Assert.Throws<HistoryException.EntryNotFound>(() => history.ImageData(idOfImage));

        history.Clear();
        Assert.Empty(history.Entries());
    }

    [Fact]
    public void 項目を_1_件削除できる()
    {
        using var store = new TemporaryStore();
        using var history = HistoryOf(store, "a", "b");
        var idOfA = history.Entries()[1].Id;

        history.Remove(idOfA);

        AssertItems(["b"], Texts(history.Entries()));
    }

    [Fact]
    public void 無い項目の削除は_項目が無いエラーになる()
    {
        using var store = new TemporaryStore();
        using var history = HistoryOf(store, "a");
        var idOfA = history.Entries()[0].Id;
        history.Remove(idOfA);

        Assert.Throws<HistoryException.EntryNotFound>(() => history.Remove(idOfA));
    }

    [Fact]
    public void 履歴を全部消せる()
    {
        using var store = new TemporaryStore();
        using var history = HistoryOf(store, "a", "b");

        history.Clear();

        Assert.Empty(history.Entries());
    }

    [Fact]
    public void 保存先を読めないときは_保存先を使えないエラーになる()
    {
        using var store = new TemporaryStore();

        var error = Assert.Throws<HistoryException.StorageUnavailable>(
            () => History.Open(store.Directory));

        Assert.NotEmpty(error.message);
    }

    [Fact]
    public void 保存先が履歴のファイルでないときは_壊れているエラーになる()
    {
        using var store = new TemporaryStore();
        File.WriteAllText(
            store.Path,
            string.Concat(Enumerable.Repeat("これは履歴のファイルではない", 100)));

        Assert.Throws<HistoryException.StorageCorrupted>(() => History.Open(store.Path));
    }

    [Fact]
    public void エラーは_どれも_HistoryException_として受け取れる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        Assert.ThrowsAny<HistoryException>(() => history.Remove(1));
    }

    [Fact]
    public void 別のスレッドから同時に呼べる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        Parallel.For(0, 50, i => history.Add($"{i}", At(i)));

        Assert.Equal(50, history.Entries().Length);
    }
}
