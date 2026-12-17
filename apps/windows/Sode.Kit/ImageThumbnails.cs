namespace Sode.Kit;

/// <summary>
/// 履歴の画像の項目の、縮小した画像。
/// </summary>
/// <remarks>
/// 見えている項目を <see cref="Load"/> で頼むと、読めたものから <see cref="Loaded"/> で知らせる。
/// 読んだものは <see cref="Find"/> ですぐに取れる。1 つのスレッドから使う。
/// </remarks>
/// <typeparam name="T">縮小した画像の型。</typeparam>
public sealed class ImageThumbnails<T>
    where T : class
{
    private readonly int _capacity;
    private readonly Func<ulong, T?> _make;
    private readonly Action<Func<T?>, Action<T?>> _runInBackground;

    private IReadOnlyList<ulong> _wanted = [];
    private bool _isLoading;

    private readonly Dictionary<ulong, T> _thumbnails = [];
    private readonly HashSet<ulong> _failed = [];

    /// <summary><see cref="_thumbnails"/> にある項目。後ろのものほど、最近頼まれた。</summary>
    private readonly List<ulong> _recency = [];

    /// <summary>縮小した画像を読めた。項目の識別子と、その画像を渡す。</summary>
    public event Action<ulong, T>? Loaded;

    /// <param name="capacity">持っておく数。超えると、頼まれたのが最も古いものから捨てる。</param>
    /// <param name="make">識別子の項目の、縮小した画像を作る。読めないときは <c>null</c> を返す。</param>
    /// <param name="runInBackground">
    /// 1 つ目の処理を別のスレッドで行い、その結果を、このオブジェクトを使うスレッドで 2 つ目に渡す。
    /// </param>
    public ImageThumbnails(
        int capacity, Func<ulong, T?> make, Action<Func<T?>, Action<T?>> runInBackground)
    {
        _capacity = capacity;
        _make = make;
        _runInBackground = runInBackground;
    }

    /// <summary>
    /// <paramref name="id"/> の縮小した画像。まだ読んでいないときと、読めなかったときは <c>null</c>。
    /// </summary>
    public T? Find(ulong id) => _thumbnails.GetValueOrDefault(id);

    /// <summary>
    /// <paramref name="ids"/> のうちまだ読んでいないものを、並びの順に 1 つずつ読む。
    /// </summary>
    /// <remarks>
    /// 前に頼んだもののうち、<paramref name="ids"/> に無いものは読まない。
    /// 見えている項目が変わるたびに、そのときの全部を渡す。
    /// 読めなかったものは、<paramref name="ids"/> から 1 度外れるまで読み直さない。
    /// </remarks>
    public void Load(IReadOnlyList<ulong> ids)
    {
        _wanted = ids;
        _failed.IntersectWith(ids);

        foreach (var id in ids.Where(_thumbnails.ContainsKey))
        {
            MarkAsRecent(id);
        }

        LoadNext();
    }

    private void LoadNext()
    {
        if (_isLoading)
        {
            return;
        }

        foreach (var id in _wanted)
        {
            if (!_thumbnails.ContainsKey(id) && !_failed.Contains(id))
            {
                _isLoading = true;
                _runInBackground(() => _make(id), thumbnail => Finish(id, thumbnail));
                return;
            }
        }
    }

    private void Finish(ulong id, T? thumbnail)
    {
        _isLoading = false;

        if (thumbnail is null)
        {
            _failed.Add(id);
        }
        else
        {
            _thumbnails[id] = thumbnail;
            MarkAsRecent(id);
            if (_recency.Count > _capacity)
            {
                _thumbnails.Remove(_recency[0]);
                _recency.RemoveAt(0);
            }

            Loaded?.Invoke(id, thumbnail);
        }

        LoadNext();
    }

    private void MarkAsRecent(ulong id)
    {
        _recency.Remove(id);
        _recency.Add(id);
    }
}
