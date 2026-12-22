namespace Sode.Plugins;

internal static class StaThread
{
    /// <summary>
    /// <paramref name="work"/> を、シングルスレッド アパートメントのスレッドで実行して、結果を返す。
    /// 終わるまで戻らない。<paramref name="work"/> が投げた例外は、そのまま投げる。
    /// </summary>
    /// <remarks>
    /// シェルの COM オブジェクトには、スレッド プールのスレッド（マルチスレッド アパートメント）から
    /// 呼ぶと動かないものがある。
    /// </remarks>
    public static T Run<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>();

        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return completion.Task.GetAwaiter().GetResult();
    }
}
