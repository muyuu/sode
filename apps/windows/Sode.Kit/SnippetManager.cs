using Sode.Core;

namespace Sode.Kit;

/// <summary>
/// スニペットの管理の画面で、編集しているもの。
/// </summary>
public abstract record SnippetEditing
{
    private SnippetEditing() { }

    /// <summary>保存してあるスニペット。</summary>
    public sealed record Existing(ulong Id) : SnippetEditing;

    /// <summary>まだ保存していない、追加するスニペット。</summary>
    public sealed record New : SnippetEditing;
}

/// <summary>
/// スニペットの保存や削除ができなかった理由。
/// </summary>
public abstract record SnippetProblem
{
    private SnippetProblem() { }

    /// <summary>名前が空、または空白だけ。</summary>
    public sealed record EmptyName : SnippetProblem;

    /// <summary>本文が空。</summary>
    public sealed record EmptyBody : SnippetProblem;

    /// <summary>保存先を使えない。<paramref name="Message"/> は原因の説明。</summary>
    public sealed record Storage(string Message) : SnippetProblem;
}

/// <summary>
/// スニペットを追加・編集・削除する画面の状態。
/// </summary>
/// <remarks>
/// 画面は、入力を <see cref="Name"/> と <see cref="Body"/> に書き、操作を呼んで、その後の状態を描く。
/// 編集した内容は、<see cref="Save"/> で保存する。未保存の変更があるまま他へ移る操作
/// （<see cref="Select"/>・<see cref="StartNew"/>・<see cref="FinishEditing"/>）は、先に保存する。
/// 保存できなければ移らない。
/// 1 つのスレッドから使う。
/// </remarks>
public sealed class SnippetManager
{
    private readonly Snippets _store;

    private string _name = "";
    private string _body = "";

    /// <summary>追加をやめたときに戻るスニペット。</summary>
    private ulong? _editedBeforeNew;

    /// <summary>
    /// <paramref name="snippets"/> のスニペットを並べ、先頭のものを編集する。
    /// </summary>
    public SnippetManager(Snippets snippets)
    {
        _store = snippets;

        Snippets = _store.All();
        Edit(Snippets.FirstOrDefault());
    }

    /// <summary>
    /// 保存してあるスニペット。名前の順。
    /// </summary>
    public IReadOnlyList<Snippet> Snippets { get; private set; }

    /// <summary>
    /// 編集しているもの。何も編集していない間は <c>null</c>。
    /// </summary>
    public SnippetEditing? Editing { get; private set; }

    /// <summary>
    /// 編集している名前。画面の入力をそのまま書く。
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            Problem = null;
        }
    }

    /// <summary>
    /// 編集している本文。画面の入力をそのまま書く。
    /// </summary>
    public string Body
    {
        get => _body;
        set
        {
            _body = value;
            Problem = null;
        }
    }

    /// <summary>
    /// 最後の保存か削除ができなかった理由。できたときと、入力を書き換えたときに <c>null</c> に戻る。
    /// </summary>
    public SnippetProblem? Problem { get; private set; }

    /// <summary>
    /// 削除してよいかを確かめているスニペット。確かめていない間は <c>null</c>。
    /// </summary>
    public Snippet? DeletionCandidate { get; private set; }

    /// <summary>
    /// 保存していない入力があるか。
    /// </summary>
    public bool HasUnsavedChanges => Editing switch
    {
        SnippetEditing.Existing existing =>
            Find(existing.Id) is { } saved && (Name != saved.Name || Body != saved.Body),
        SnippetEditing.New => Name.Length > 0 || Body.Length > 0,
        _ => false,
    };

    /// <summary>
    /// <paramref name="id"/> のスニペットを編集する。移れたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 未保存の変更は、先に保存する。保存できなければ、移らずに <c>false</c> を返す。
    /// </remarks>
    public bool Select(ulong id)
    {
        if (Editing == new SnippetEditing.Existing(id))
        {
            return true;
        }
        if (!SaveOrDiscardDraft())
        {
            return false;
        }

        Edit(Find(id));
        return true;
    }

    /// <summary>
    /// 追加するスニペットの編集を始める。始められたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 未保存の変更は、先に保存する。保存できなければ、始めずに <c>false</c> を返す。
    /// 追加するスニペットは、<see cref="Save"/> するまで <see cref="Snippets"/> に入らない。
    /// </remarks>
    public bool StartNew()
    {
        if (!SaveOrDiscardDraft())
        {
            return false;
        }

        if (Editing is SnippetEditing.Existing existing)
        {
            _editedBeforeNew = existing.Id;
        }
        Editing = new SnippetEditing.New();
        Name = "";
        Body = "";

        return true;
    }

    /// <summary>
    /// 編集を終える。画面を閉じる前に呼ぶ。終えられたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 未保存の変更は、保存する。保存できなければ <c>false</c> を返し、理由が <see cref="Problem"/> に入る。
    /// </remarks>
    public bool FinishEditing() => SaveOrDiscardDraft();

    /// <summary>
    /// 編集している名前と本文を保存する。保存できたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 名前は、前後の空白を落として保存され、<see cref="Name"/> もその形になる。
    /// 保存できなければ <c>false</c> を返し、理由が <see cref="Problem"/> に入る。入力は変わらない。
    /// </remarks>
    public bool Save()
    {
        if (Editing is null)
        {
            return true;
        }

        try
        {
            var saved = Editing is SnippetEditing.Existing existing
                ? _store.Update(existing.Id, Name, Body)
                : _store.Add(Name, Body);

            Snippets = _store.All();
            Edit(saved);
            return true;
        }
        catch (SnippetException error)
        {
            Problem = ProblemOf(error);
            return false;
        }
    }

    /// <summary>
    /// 入力を、保存してある名前と本文に戻す。追加するスニペットの編集は、やめる。
    /// </summary>
    public void Revert()
    {
        switch (Editing)
        {
            case SnippetEditing.Existing existing:
                Edit(Find(existing.Id));
                break;

            case SnippetEditing.New:
                Edit((_editedBeforeNew is { } id ? Find(id) : null) ?? Snippets.FirstOrDefault());
                break;
        }
    }

    /// <summary>
    /// 編集しているスニペットを削除してよいか、確かめ始める。
    /// </summary>
    /// <remarks>
    /// 確かめている間は、<see cref="DeletionCandidate"/> にそのスニペットが入る。
    /// <see cref="ConfirmDeletion"/> か <see cref="CancelDeletion"/> で終える。
    /// 追加するスニペットは、保存していないので、確かめずに編集をやめる。
    /// </remarks>
    public void RequestDeletion()
    {
        switch (Editing)
        {
            case SnippetEditing.Existing existing:
                DeletionCandidate = Find(existing.Id);
                break;

            case SnippetEditing.New:
                Revert();
                break;
        }
    }

    /// <summary>
    /// 確かめていたスニペットを削除する。削除できたら <c>true</c>。
    /// </summary>
    /// <remarks>
    /// 削除した後は、その次に並んでいたスニペット（無ければ前のもの）を編集する。
    /// 未保存の変更は、保存せずに捨てる。
    /// 削除できなければ <c>false</c> を返し、理由が <see cref="Problem"/> に入る。入力は変わらない。
    /// </remarks>
    public bool ConfirmDeletion()
    {
        if (DeletionCandidate is not { } candidate)
        {
            return false;
        }
        DeletionCandidate = null;

        try
        {
            _store.Remove(candidate.Id);
        }
        catch (SnippetException.SnippetNotFound)
        {
            // もう無いのなら、削除できたのと変わらない。
        }
        catch (SnippetException error)
        {
            Problem = ProblemOf(error);
            return false;
        }

        var index = Snippets.TakeWhile(snippet => snippet.Id != candidate.Id).Count();
        Snippets = _store.All();
        Edit(Snippets.ElementAtOrDefault(index) ?? Snippets.LastOrDefault());

        return true;
    }

    /// <summary>
    /// 削除をやめる。
    /// </summary>
    public void CancelDeletion()
    {
        DeletionCandidate = null;
    }

    private Snippet? Find(ulong id) => Snippets.FirstOrDefault(snippet => snippet.Id == id);

    /// <summary>
    /// 未保存の変更を保存する。何も書いていない追加は、やめる。
    /// </summary>
    private bool SaveOrDiscardDraft()
    {
        if (HasUnsavedChanges)
        {
            return Save();
        }

        if (Editing is SnippetEditing.New)
        {
            Revert();
        }
        return true;
    }

    private void Edit(Snippet? snippet)
    {
        Editing = snippet is null ? null : new SnippetEditing.Existing(snippet.Id);
        Name = snippet?.Name ?? "";
        Body = snippet?.Body ?? "";
        Problem = null;
    }

    private static SnippetProblem ProblemOf(SnippetException error) => error switch
    {
        SnippetException.EmptyName => new SnippetProblem.EmptyName(),
        SnippetException.EmptyBody => new SnippetProblem.EmptyBody(),
        SnippetException.StorageUnavailable unavailable => new SnippetProblem.Storage(unavailable.message),
        SnippetException.StorageCorrupted corrupted => new SnippetProblem.Storage(corrupted.message),
        _ => new SnippetProblem.Storage(error.ToString()),
    };
}
