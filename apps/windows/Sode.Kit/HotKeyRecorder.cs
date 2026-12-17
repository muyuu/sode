namespace Sode.Kit;

/// <summary>
/// 押されたキーの組み合わせを、ホットキーの設定に入れる。
/// </summary>
/// <remarks>
/// <see cref="Start"/> から終わるまでの間、今のホットキーは効かない。終わるのは、変えられたときと、
/// <see cref="Stop"/> を呼んだとき。終わると、そのときのホットキーが効く。
/// 組み合わせは、キーを離したときに設定に入る。押したときに入れると、押し続けている間のキーの繰り返しが、
/// 登録したばかりのホットキーとして働くことがある。
/// </remarks>
public sealed class HotKeyRecorder
{
    private const int Escape = 0x1B;

    private readonly HotKeySetting _setting;

    public HotKeyRecorder(HotKeySetting setting)
    {
        _setting = setting;
    }

    public bool IsRecording { get; private set; }

    /// <summary>
    /// 押されていて、離すと設定に入る組み合わせ。無いときは <c>null</c>。
    /// </summary>
    public HotKey? Pending { get; private set; }

    /// <summary>
    /// 最後に入れようとした組み合わせの問題。無いときは <c>null</c>。
    /// </summary>
    public HotKeyProblem? Problem { get; private set; }

    /// <summary>
    /// 記録を始める。記録しているときは何もしない。
    /// </summary>
    public void Start()
    {
        if (IsRecording)
        {
            return;
        }

        IsRecording = true;
        Pending = null;
        Problem = null;
        _setting.Suspend();
    }

    /// <summary>
    /// 何も変えずに記録をやめる。記録していないときは何もしない。
    /// </summary>
    public void Stop()
    {
        if (!IsRecording)
        {
            return;
        }

        IsRecording = false;
        Pending = null;
        Problem = null;
        _setting.Activate();
    }

    /// <summary>
    /// キーが押された。修飾キーの無い Esc は、記録をやめる。記録していないときは何もしない。
    /// </summary>
    /// <param name="modifiers">一緒に押されている修飾キー。</param>
    public void Press(HotKeyModifiers modifiers, int virtualKey)
    {
        // 修飾キーだけの間は、続けて押されるキーを待つ。
        if (!IsRecording || HotKey.IsModifierKey(virtualKey))
        {
            return;
        }

        if (virtualKey == Escape && modifiers == HotKeyModifiers.None)
        {
            Stop();
            return;
        }

        var hotKey = new HotKey(modifiers, virtualKey);
        Problem = hotKey.Problem;
        Pending = Problem is null ? hotKey : null;
    }

    /// <summary>
    /// キーが離された。<see cref="Pending"/> のキーなら、その組み合わせに変える。変えられなければ、記録を続ける。
    /// </summary>
    public void Release(int virtualKey)
    {
        if (Pending is { } hotKey && hotKey.VirtualKey == virtualKey)
        {
            Change(hotKey);
        }
    }

    /// <summary>
    /// 既定のホットキーに戻す。戻せたら、記録も終わる。
    /// </summary>
    public void Reset()
    {
        Change(HotKey.Standard);
    }

    private void Change(HotKey hotKey)
    {
        Pending = null;
        Problem = _setting.Change(hotKey);

        if (Problem is null or HotKeyProblem.NotSaved)
        {
            IsRecording = false;
        }
    }
}
