using Sode.Core;
using Sode.Core.Tests;

namespace Sode.Kit.Tests;

public class HistoryRecorderTests
{
    private static DateTime At(double seconds) => DateTime.UnixEpoch.AddSeconds(seconds);

    private static string Describe(Entry entry) => entry.Content switch
    {
        Content.Text text => $"text:{text.TextValue}",
        Content.Image image => $"image:{image.Width}x{image.Height}",
        Content.Files files => $"files:{string.Join(",", files.Paths)}",
        _ => throw new ArgumentOutOfRangeException(nameof(entry)),
    };

    private static string[] Contents(History history) => [.. history.Entries().Select(Describe)];

    [Fact]
    public void テキストと画像とファイルを_それぞれの項目として_コピーされた時刻で入れる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        var png = TestImages.Png(3, 2);

        using (var recorder = new HistoryRecorder(history, image => image))
        {
            recorder.Record(new CopiedContent.Text("a"), At(1));
            recorder.Record(new CopiedContent.Image(png), At(2));
            recorder.Record(new CopiedContent.Files([@"C:\a.txt", @"C:\b.txt"]), At(3));
        }

        Assert.Equal(new[] { @"files:C:\a.txt,C:\b.txt", "image:3x2", "text:a" }, Contents(history));
        Assert.Equal(
            new[] { At(3), At(2), At(1) }, history.Entries().Select(entry => entry.CopiedAt).ToArray());
        Assert.Equal(png, history.ImageData(history.Entries()[1].Id));
    }

    [Fact]
    public void 画像は_PNG_に変換したものを入れる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        using (var recorder = new HistoryRecorder(history, image => TestImages.Png(image[0], image[1])))
        {
            recorder.Record(new CopiedContent.Image([4, 5]), At(1));
        }

        Assert.Equal(new[] { "image:4x5" }, Contents(history));
    }

    [Fact]
    public void 画像の変換を待つ間に次のコピーが来ても_呼び出し側を止めず_コピーした順に入る()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);
        using var canConvert = new ManualResetEventSlim();

        using (var recorder = new HistoryRecorder(
            history,
            image =>
            {
                canConvert.Wait();
                return image;
            }))
        {
            recorder.Record(new CopiedContent.Image(TestImages.Png(3, 2)), At(1));
            recorder.Record(new CopiedContent.Text("a"), At(2));
            Assert.Empty(history.Entries());

            canConvert.Set();
        }

        Assert.Equal(new[] { "text:a", "image:3x2" }, Contents(history));
    }

    [Fact]
    public void 上限を超える画像と_画像として読めないデータは入れず_次のコピーは入れる()
    {
        using var store = new TemporaryStore();
        using var history = History.Open(store.Path);

        using (var recorder = new HistoryRecorder(history, image => image.Length == 0 ? null : image))
        {
            recorder.Record(new CopiedContent.Image(TestImages.Png(3, 2, bodyLength: 20 * 1024 * 1024)), At(1));
            recorder.Record(new CopiedContent.Image([]), At(2));
            recorder.Record(new CopiedContent.Text("a"), At(3));
        }

        Assert.Equal(new[] { "text:a" }, Contents(history));
    }
}
