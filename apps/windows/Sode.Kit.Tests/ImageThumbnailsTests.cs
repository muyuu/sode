namespace Sode.Kit.Tests;

public class ImageThumbnailsTests
{
    /// <summary>
    /// 読む処理を、<see cref="FinishOne"/> を呼ぶまで進めない縮小画像。
    /// </summary>
    private sealed class Fixture
    {
        private readonly Queue<Action> _running = new();

        public HashSet<ulong> Unreadable { get; } = [];

        /// <summary>読んだ項目。読んだ順。</summary>
        public List<ulong> Read { get; } = [];

        public List<string> Loaded { get; } = [];

        public ImageThumbnails<string> Thumbnails { get; }

        public Fixture(int capacity = 10)
        {
            Thumbnails = new ImageThumbnails<string>(
                capacity,
                id =>
                {
                    Read.Add(id);
                    return Unreadable.Contains(id) ? null : $"image{id}";
                },
                (make, finish) => _running.Enqueue(() => finish(make())));
            Thumbnails.Loaded += (id, thumbnail) => Loaded.Add($"{id}:{thumbnail}");
        }

        public void FinishOne() => _running.Dequeue()();

        public void FinishAll()
        {
            while (_running.Count > 0)
            {
                FinishOne();
            }
        }
    }

    private static void AssertRead(Fixture fixture, params ulong[] expected) =>
        Assert.Equal(expected, fixture.Read.ToArray());

    [Fact]
    public void 頼んだ項目を_並びの順に読み_読めるたびに知らせる()
    {
        var fixture = new Fixture();

        fixture.Thumbnails.Load([2, 1]);
        Assert.Null(fixture.Thumbnails.Find(2));

        fixture.FinishOne();
        Assert.Equal("image2", fixture.Thumbnails.Find(2));
        Assert.Null(fixture.Thumbnails.Find(1));

        fixture.FinishAll();
        Assert.Equal(new[] { "2:image2", "1:image1" }, fixture.Loaded.ToArray());
    }

    [Fact]
    public void 読む前に見えなくなった項目は_読まない()
    {
        var fixture = new Fixture();
        fixture.Thumbnails.Load([1, 2, 3]);

        fixture.Thumbnails.Load([3, 4]);
        fixture.FinishAll();

        AssertRead(fixture, 1, 3, 4);
    }

    [Fact]
    public void 読んだものは_もう一度頼んでも読み直さない()
    {
        var fixture = new Fixture();
        fixture.Thumbnails.Load([1]);
        fixture.FinishAll();

        fixture.Thumbnails.Load([]);
        fixture.Thumbnails.Load([1]);
        fixture.FinishAll();

        AssertRead(fixture, 1);
    }

    [Fact]
    public void 読めなかったものは_飛ばして次を読み_1_度見えなくなるまで読み直さない()
    {
        var fixture = new Fixture();
        fixture.Unreadable.Add(1);

        fixture.Thumbnails.Load([1, 2]);
        fixture.FinishAll();
        fixture.Thumbnails.Load([1, 2]);
        fixture.FinishAll();
        AssertRead(fixture, 1, 2);
        Assert.Null(fixture.Thumbnails.Find(1));

        fixture.Thumbnails.Load([2]);
        fixture.Thumbnails.Load([1, 2]);
        fixture.FinishAll();
        AssertRead(fixture, 1, 2, 1);
    }

    [Fact]
    public void 持っておく数を超えると_頼まれたのが最も古いものから捨てる()
    {
        var fixture = new Fixture(capacity: 2);
        fixture.Thumbnails.Load([1, 2]);
        fixture.FinishAll();
        fixture.Thumbnails.Load([1]);

        fixture.Thumbnails.Load([3]);
        fixture.FinishAll();

        Assert.NotNull(fixture.Thumbnails.Find(1));
        Assert.Null(fixture.Thumbnails.Find(2));
        Assert.NotNull(fixture.Thumbnails.Find(3));
    }
}
