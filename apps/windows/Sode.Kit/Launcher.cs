using System.Diagnostics;
using Sode.Core;

namespace Sode.Kit;

/// <summary>
/// 入力が何を絞り込むか。
/// </summary>
public enum LauncherMode
{
    /// <summary>最初の状態。入力はアプリを絞り込み、キーワードで他の状態に入る。</summary>
    Root,

    /// <summary>クリップボード履歴の一覧。</summary>
    History,

    /// <summary>スニペットの一覧。</summary>
    Snippets,
}

/// <summary>
/// 一覧に行が無い理由。
/// </summary>
public enum LauncherEmptyReason
{
    /// <summary>今のモードに、選べるものが 1 つも無い。</summary>
    NoItems,

    /// <summary>入力に一致するものが無い。</summary>
    NoMatch,

    /// <summary>今のモードで選ぶものの保存先を、開けなかった。</summary>
    Unavailable,
}

/// <summary>
/// 式の結果を出せない理由。
/// </summary>
public enum CalculationProblem
{
    /// <summary>0 で割っている。</summary>
    DivisionByZero,

    /// <summary>数か、計算の途中の値が、扱える範囲を超えている。</summary>
    OutOfRange,
}

/// <summary>
/// 最初の状態で打って確定すると、<paramref name="Mode"/> に入る語。
/// </summary>
public sealed record LauncherKeyword(string Word, LauncherMode Mode);

/// <summary>
/// 一覧の 1 行。
/// </summary>
public abstract record LauncherRow
{
    private LauncherRow() { }

    public sealed record Keyword(LauncherKeyword Value) : LauncherRow;

    public sealed record App(InstalledApp Value) : LauncherRow;

    public sealed record HistoryEntry(Entry Value) : LauncherRow;

    public sealed record SnippetEntry(Snippet Value) : LauncherRow;

    /// <summary>
    /// スニペットの管理を開く。スニペットが 1 つも無いときに、スニペットの代わりに並ぶ。
    /// </summary>
    public sealed record OpenSnippetManager : LauncherRow;

    /// <summary>入力を式として計算した結果。</summary>
    public sealed record CalculationResult(Calculation Value) : LauncherRow;

    /// <summary>入力は式だが、結果を出せない。確定できない。</summary>
    public sealed record CalculationFailure(CalculationProblem Problem) : LauncherRow;

    public sealed record Command(SystemCommand Value) : LauncherRow;
}

/// <summary>
/// ランチャーを閉じた後に行うこと。
/// </summary>
public abstract record LauncherAction
{
    private LauncherAction() { }

    /// <summary>このアプリを開く。</summary>
    public sealed record OpenApp(InstalledApp App) : LauncherAction;

    /// <summary>クリップボードの内容を、使っていたアプリに貼り付ける。</summary>
    public sealed record PasteClipboard : LauncherAction;

    /// <summary>スニペットの管理を開く。</summary>
    public sealed record OpenSnippetManager : LauncherAction;

    /// <summary>OS の操作を行う。</summary>
    public sealed record Perform(SystemCommand Command) : LauncherAction;
}

/// <summary>
/// 選ばれている履歴の項目を確定できない理由。
/// </summary>
public abstract record LauncherConfirmationFailure
{
    private LauncherConfirmationFailure() { }

    /// <summary>コピーされたファイルが、もう無い。</summary>
    /// <param name="Missing">無いもののパス。1 つ以上ある。</param>
    /// <param name="Total">項目のファイルの数。</param>
    public sealed record FilesNotFound(IReadOnlyList<string> Missing, int Total) : LauncherConfirmationFailure;

    /// <summary>画像のデータを、保存先から読めない。</summary>
    public sealed record ImageUnreadable : LauncherConfirmationFailure;
}

/// <summary>
/// 確定の結果、呼び出し側が続けて行うこと。
/// </summary>
public abstract record LauncherOutcome
{
    private LauncherOutcome() { }

    /// <summary>何も確定していない。ランチャーは出したままにする。</summary>
    public sealed record Nothing : LauncherOutcome;

    /// <summary>モードが変わり、入力が空になった。ランチャーは出したままにする。</summary>
    public sealed record EnteredMode : LauncherOutcome;

    /// <summary>
    /// ランチャーを閉じる。<paramref name="Action"/> があるときは、閉じた後にそれを行う。
    /// </summary>
    public sealed record Finished(LauncherAction? Action) : LauncherOutcome;
}

/// <summary>
/// ランチャーを出してから、何かを確定するか閉じるまでの状態。
/// </summary>
/// <remarks>
/// 出すたびに <see cref="Open"/> を呼び、入力に応じて <see cref="SetQuery"/> と選択を動かし、
/// <see cref="Confirm"/> で確定する。確定せずに閉じるときは、何も呼ばなくてよい。
/// 1 つのスレッドから使う。
/// </remarks>
public sealed class Launcher
{
    /// <summary>
    /// 最初の状態で使えるキーワード。
    /// </summary>
    public static IReadOnlyList<LauncherKeyword> Keywords { get; } =
        [new("cb", LauncherMode.History), new("sp", LauncherMode.Snippets)];

    private readonly IAppCatalog _apps;
    private readonly History _history;
    private readonly Snippets? _snippets;
    private readonly AppUsage? _appUsage;
    private readonly IClipboard _clipboard;

    /// <summary>
    /// アプリは <paramref name="apps"/> から、履歴の項目は <paramref name="history"/> から、
    /// スニペットは <paramref name="snippets"/> から並べる。
    /// 確定した履歴の項目・スニペットの本文・式の結果は <paramref name="clipboard"/> に書く。
    /// </summary>
    /// <param name="snippets">
    /// 開けなかったときは <c>null</c>。スニペットの一覧は、使えないことを示す。
    /// </param>
    /// <param name="appUsage">
    /// 確定したアプリをここに記録し、よく開くものを上に並べる。開けなかったときは <c>null</c>。
    /// アプリは、名前だけで並ぶ。
    /// </param>
    public Launcher(
        IAppCatalog apps, History history, Snippets? snippets, AppUsage? appUsage, IClipboard clipboard)
    {
        _apps = apps;
        _history = history;
        _snippets = snippets;
        _appUsage = appUsage;
        _clipboard = clipboard;

        Enter(LauncherMode.Root);
    }

    public LauncherMode Mode { get; private set; }

    public string Query { get; private set; } = "";

    public IReadOnlyList<LauncherRow> Rows { get; private set; } = [];

    /// <summary>
    /// 選ばれている行の <see cref="Rows"/> での位置。<see cref="Rows"/> が空の間は <c>null</c>。
    /// </summary>
    public int? SelectedIndex { get; private set; }

    /// <summary>
    /// <see cref="Rows"/> が空の理由。空でない間は <c>null</c>。
    /// </summary>
    public LauncherEmptyReason? EmptyReason { get; private set; }

    /// <summary>
    /// 最後の <see cref="Confirm"/> で、選ばれている履歴の項目を確定できなかった理由。
    /// 選択か入力を変えるか、<see cref="Open"/> を呼ぶと <c>null</c> に戻る。
    /// </summary>
    public LauncherConfirmationFailure? ConfirmationFailure { get; private set; }

    /// <summary>
    /// 最初の状態にして、入力を空にする。アプリの探し直しも始める。
    /// </summary>
    public void Open()
    {
        // 入れたばかりのアプリは、打ち終える頃には並ぶ。出すのを探し終わるまで待たせない。
        _apps.Reload();

        Enter(LauncherMode.Root);
    }

    /// <summary>
    /// 入力を <paramref name="query"/> にして、一覧を絞り直し、先頭を選ぶ。
    /// </summary>
    /// <remarks>
    /// 最初の状態では、アプリを名前で絞り、よく開くものを上に並べる。入力が空の間はアプリを並べず、キーワードを並べる。
    /// 入力がキーワードそのもののときは、そのキーワードをアプリより上に並べる。
    /// 入力が式のときは、その結果か、結果を出せない理由を、先頭に並べる。
    /// 履歴の一覧では、履歴の検索で絞る。
    /// スニペットの一覧では、そのときのスニペットを、名前と本文の検索で絞る。
    /// スニペットが 1 つも無いときは、入力によらず、管理を開く行だけを並べる。
    /// </remarks>
    public void SetQuery(string query)
    {
        Query = query;
        ConfirmationFailure = null;

        switch (Mode)
        {
            case LauncherMode.Root:
                Rows = RootRows(query);
                EmptyReason = Rows.Count == 0 ? LauncherEmptyReason.NoMatch : null;
                break;

            case LauncherMode.History:
                Rows = [.. _history.Search(query).Select(entry => new LauncherRow.HistoryEntry(entry))];
                EmptyReason =
                    Rows.Count > 0 ? null
                    : _history.Entries().Length == 0 ? LauncherEmptyReason.NoItems
                    : LauncherEmptyReason.NoMatch;
                break;

            case LauncherMode.Snippets when _snippets is null:
                Rows = [];
                EmptyReason = LauncherEmptyReason.Unavailable;
                break;

            case LauncherMode.Snippets:
                Rows = SnippetRows(_snippets, query);
                EmptyReason = Rows.Count == 0 ? LauncherEmptyReason.NoMatch : null;
                break;
        }

        SelectedIndex = Rows.Count == 0 ? null : 0;
    }

    /// <summary>
    /// 選択を 1 つ下の行へ動かす。最後の行を選んでいるときは動かない。
    /// </summary>
    public void SelectNext()
    {
        if (SelectedIndex is { } index)
        {
            Select(index + 1);
        }
    }

    /// <summary>
    /// 選択を 1 つ上の行へ動かす。先頭の行を選んでいるときは動かない。
    /// </summary>
    public void SelectPrevious()
    {
        if (SelectedIndex is { } index)
        {
            Select(index - 1);
        }
    }

    /// <summary>
    /// <see cref="Rows"/> の <paramref name="index"/> の位置の行を選ぶ。範囲の外のときは何もしない。
    /// </summary>
    public void Select(int index)
    {
        if (index >= 0 && index < Rows.Count)
        {
            SelectedIndex = index;
            ConfirmationFailure = null;
        }
    }

    /// <summary>
    /// 選ばれている行を確定する。行が無いときは、何もせずに <see cref="LauncherOutcome.Nothing"/> を返す。
    /// </summary>
    /// <remarks>
    /// 履歴の項目は、返す前に、コピーしたときと同じ種類の内容でクリップボードに入り、履歴の先頭に移っている。
    /// ファイルが 1 つでも無いときと、画像のデータを読めないときは、何も変えずに
    /// <see cref="LauncherOutcome.Nothing"/> を返し、理由が <see cref="ConfirmationFailure"/> に入る。
    /// スニペットは、返す前に、本文がクリップボードに入っている。履歴には入らない。
    /// 式の結果は、返す前に、桁区切りの無い数でクリップボードに入っている。
    /// 結果を出せない式の行は確定できず、<see cref="LauncherOutcome.Nothing"/> を返す。
    /// クリップボードに入れられなかったときは、何も変えずに <see cref="LauncherOutcome.Nothing"/> を返す。
    /// 履歴の先頭に移せなかったときも、クリップボードには入れて、貼り付けることにする。
    /// </remarks>
    public LauncherOutcome Confirm()
    {
        if (SelectedIndex is not { } index)
        {
            return new LauncherOutcome.Nothing();
        }

        switch (Rows[index])
        {
            case LauncherRow.Keyword keyword:
                Enter(keyword.Value.Mode);
                return new LauncherOutcome.EnteredMode();

            case LauncherRow.App app:
                RecordOpening(app.Value.Id);
                return new LauncherOutcome.Finished(new LauncherAction.OpenApp(app.Value));

            case LauncherRow.Command command:
                RecordOpening(command.Value.UsageId());
                return new LauncherOutcome.Finished(new LauncherAction.Perform(command.Value));

            case LauncherRow.HistoryEntry entry:
                return Paste(entry.Value);

            case LauncherRow.SnippetEntry snippet:
                return _clipboard.TrySetText(snippet.Value.Body, excludedFromHistory: true)
                    ? new LauncherOutcome.Finished(new LauncherAction.PasteClipboard())
                    : new LauncherOutcome.Nothing();

            case LauncherRow.OpenSnippetManager:
                return new LauncherOutcome.Finished(new LauncherAction.OpenSnippetManager());

            case LauncherRow.CalculationResult result:
                return _clipboard.TrySetText(result.Value.Value)
                    ? new LauncherOutcome.Finished(null)
                    : new LauncherOutcome.Nothing();

            case LauncherRow.CalculationFailure:
                return new LauncherOutcome.Nothing();

            default:
                throw new InvalidOperationException($"知らない行: {Rows[index]}");
        }
    }

    /// <summary>
    /// 入力が空のときに、最初の状態へ戻る。戻ったら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 入力が残っているときと、最初の状態にいるときは、何もせずに <c>false</c> を返す。
    /// </remarks>
    public bool LeaveMode()
    {
        if (Mode == LauncherMode.Root || Query.Length > 0)
        {
            return false;
        }

        Enter(LauncherMode.Root);
        return true;
    }

    private void Enter(LauncherMode mode)
    {
        Mode = mode;

        SetQuery("");
    }

    private IReadOnlyList<LauncherRow> RootRows(string query)
    {
        var word = query.Trim();
        if (word.Length == 0)
        {
            return [.. Keywords.Select(keyword => new LauncherRow.Keyword(keyword))];
        }

        var keywords = Keywords.Where(
            keyword => string.Equals(keyword.Word, word, StringComparison.OrdinalIgnoreCase));

        // 同じ強さで一致したときは、この並びのまま出る。
        (LauncherRow Row, string Id, string[] Names)[] candidates =
        [
            .. _apps.Apps.Select(app => ((LauncherRow)new LauncherRow.App(app), app.Id, new[] { app.Name })),
            .. Enum.GetValues<SystemCommand>().Select(command => (
                (LauncherRow)new LauncherRow.Command(command), command.UsageId(), command.Names())),
        ];
        var ranked = _appUsage is null
            ? SodeCore.RankByName(query, [.. candidates.Select(candidate => candidate.Names)])
            : _appUsage.Rank(
                query, [.. candidates.Select(candidate => new AppCandidate(candidate.Id, candidate.Names))],
                DateTime.UtcNow);

        return
        [
            .. CalculationRows(query),
            .. keywords.Select(keyword => new LauncherRow.Keyword(keyword)),
            .. ranked.Select(position => candidates[(int)position].Row),
        ];
    }

    private void RecordOpening(string id)
    {
        try
        {
            _appUsage?.Record(id, DateTime.UtcNow);
        }
        catch (AppUsageException error)
        {
            // 並びに効かないだけなので、アプリは開く。
            Trace.TraceError($"アプリを開いたことを記録できない: {error}");
        }
    }

    private static LauncherRow[] SnippetRows(Snippets snippets, string query)
    {
        var matched = snippets.Search(query);
        if (matched.Length == 0 && snippets.All().Length == 0)
        {
            return [new LauncherRow.OpenSnippetManager()];
        }

        return [.. matched.Select(snippet => new LauncherRow.SnippetEntry(snippet))];
    }

    private static LauncherRow[] CalculationRows(string query)
    {
        try
        {
            return [new LauncherRow.CalculationResult(SodeCore.Calculate(query))];
        }
        catch (CalculationException.DivisionByZero)
        {
            return [new LauncherRow.CalculationFailure(CalculationProblem.DivisionByZero)];
        }
        catch (CalculationException.OutOfRange)
        {
            return [new LauncherRow.CalculationFailure(CalculationProblem.OutOfRange)];
        }
        catch (CalculationException.NotAnExpression)
        {
            return [];
        }
    }

    private LauncherOutcome Paste(Entry entry)
    {
        switch (entry.Content)
        {
            case Content.Text text:
                return Paste(
                    _clipboard.TrySetText(text.TextValue), at => _history.Add(text.TextValue, at));

            case Content.Image:
                byte[] png;
                try
                {
                    png = _history.ImageData(entry.Id);
                }
                catch (HistoryException error)
                {
                    Trace.TraceError($"画像を読めない: {error}");
                    ConfirmationFailure = new LauncherConfirmationFailure.ImageUnreadable();
                    return new LauncherOutcome.Nothing();
                }

                return Paste(_clipboard.TrySetImage(png), at => _history.AddImage(png, at));

            case Content.Files files:
                var missing = files.Paths.Where(IsMissing).ToList();
                if (missing.Count > 0)
                {
                    ConfirmationFailure =
                        new LauncherConfirmationFailure.FilesNotFound(missing, files.Paths.Length);
                    return new LauncherOutcome.Nothing();
                }

                return Paste(_clipboard.TrySetFiles(files.Paths), at => _history.AddFiles(files.Paths, at));

            default:
                throw new InvalidOperationException($"知らない内容: {entry.Content}");
        }
    }

    /// <param name="written">項目の内容を、クリップボードに書けたか。</param>
    /// <param name="moveToFront">渡した時刻にコピーされたものとして、項目を履歴の先頭に移す。</param>
    private static LauncherOutcome Paste(bool written, Action<DateTime> moveToFront)
    {
        if (!written)
        {
            return new LauncherOutcome.Nothing();
        }

        // クリップボードの監視が気付くのを待つと、すぐに開き直した一覧が古い並びのままになる。
        // 監視が後から同じ内容を入れても、先頭にあるものを先頭に移すだけで、並びは変わらない。
        try
        {
            moveToFront(DateTime.UtcNow);
        }
        catch (HistoryException error)
        {
            Trace.TraceError($"確定した項目を先頭に移せない: {error}");
        }

        return new LauncherOutcome.Finished(new LauncherAction.PasteClipboard());
    }

    // 確かめられないだけのとき（読む権限が無い、ネットワークにつながらない）は、無いとは言わない。
    // リンクは、リンク先ではなくリンクがあるかを見る。
    private static bool IsMissing(string path)
    {
        try
        {
            File.GetAttributes(path);
            return false;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
