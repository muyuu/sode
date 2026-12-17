namespace Sode.Kit;

/// <summary>
/// ランチャーを出すホットキーの設定。今の組み合わせと、それが効いているかを持つ。
/// </summary>
/// <remarks>
/// 1 つのスレッドから使う。
/// </remarks>
public sealed class HotKeySetting
{
    private readonly SettingsStore _store;
    private readonly Func<HotKey, IDisposable?> _register;

    private IDisposable? _registration;

    /// <summary>
    /// 保存してあるホットキーで作る。<see cref="Activate"/> を呼ぶまで、ホットキーは効かない。
    /// </summary>
    /// <param name="register">
    /// 組み合わせをホットキーとして登録する。登録できたら、捨てると登録が外れるものを返す。
    /// 登録できなければ <c>null</c> を返す。
    /// </param>
    public HotKeySetting(SettingsStore store, Func<HotKey, IDisposable?> register)
    {
        _store = store;
        _register = register;
    }

    /// <summary>
    /// 設定されているホットキー。
    /// </summary>
    public HotKey HotKey => _store.Current.HotKey;

    /// <summary>
    /// 設定されているホットキーが、今効くか。
    /// </summary>
    public bool IsActive => _registration is not null;

    /// <summary>
    /// <see cref="HotKey"/> が変わった後に呼ばれる。
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// 設定されているホットキーを効くようにする。もう効いているときは何もしない。効いていれば <c>true</c>。
    /// 登録できなくても、設定は変わらない。
    /// </summary>
    public bool Activate()
    {
        _registration ??= _register(HotKey);

        return IsActive;
    }

    /// <summary>
    /// 設定は変えずに、ホットキーを効かなくする。<see cref="Activate"/> で戻す。
    /// </summary>
    /// <remarks>
    /// 止めている間は、今のホットキーの組み合わせも、普通のキー入力としてこのアプリに届く。
    /// </remarks>
    public void Suspend()
    {
        _registration?.Dispose();
        _registration = null;
    }

    /// <summary>
    /// ホットキーを <paramref name="hotKey"/> に変えて、保存する。変えた後は、止めていたときでも効く。
    /// </summary>
    /// <returns>
    /// 変えて保存できたら <c>null</c>。<see cref="HotKeyProblem.NotSaved"/> のときは、変わっている。
    /// ほかの理由のときは、設定は変わらず、前のホットキーが効いていればそのまま効く。
    /// </returns>
    public HotKeyProblem? Change(HotKey hotKey)
    {
        if (hotKey.Problem is { } problem)
        {
            return problem;
        }

        // 効いているものと同じ組み合わせは、二重には登録できない。
        if (hotKey == HotKey && IsActive)
        {
            return null;
        }

        // 登録できないときに前のものを失わないよう、新しいものを登録してから、前のものを外す。
        if (_register(hotKey) is not { } registration)
        {
            return HotKeyProblem.NotRegistered;
        }
        _registration?.Dispose();
        _registration = registration;

        if (hotKey == HotKey)
        {
            return null;
        }

        var saved = _store.Update(settings => settings with { HotKey = hotKey });
        Changed?.Invoke();

        return saved ? null : HotKeyProblem.NotSaved;
    }
}
