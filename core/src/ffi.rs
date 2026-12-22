//! バインディングに出す形のインターフェイス。
//!
//! バインディングのオブジェクトは複数のスレッドから共有され、メソッドは `&self` で
//! 呼ばれる。引数と戻り値に使える型も限られる。Rust 向けの型をその都合に合わせて
//! 変えずに済むよう、ここで包んで出す。

use std::path::PathBuf;
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::SystemTime;

use crate::{AppCandidate, AppUsageError, app_usage};
use crate::{Entry, EntryId, HistoryError, history};
use crate::{
    LauncherApplication, LauncherFolder, LauncherItem, LauncherOutcome, LauncherState,
    LauncherStores, launcher,
};
use crate::{Snippet, SnippetError, SnippetId, snippets};
use crate::{SnippetManagerState, snippet_manager};

/// コピーされたテキスト・画像・ファイルの履歴。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、履歴も保存先も変わらない。
///
/// どのスレッドからでも呼べる。操作は 1 つずつ順に行われる。
#[derive(uniffi::Object)]
pub struct History {
    inner: Mutex<history::History>,
}

#[uniffi::export]
impl History {
    /// `path` に保存する履歴を、1000 件までの上限で開く。
    ///
    /// 上限のほかは `open_with_limit` と同じ。
    #[uniffi::constructor]
    pub fn open(path: String) -> Result<Self, HistoryError> {
        history::History::open(PathBuf::from(path)).map(Self::new)
    }

    /// `path` に保存する履歴を、`limit` 件までの上限で開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、空の履歴になる。
    /// `limit` が 0 のときは何も保持しない。
    ///
    /// 保存先を開けない・読めないときは `HistoryError::StorageUnavailable`、
    /// 内容が壊れているときは `HistoryError::StorageCorrupted` を返す。
    /// どちらの場合も保存先には手を加えない。
    ///
    /// 保存されている件数が `limit` を超えるときは、古い項目から保存先ごと消える。
    #[uniffi::constructor]
    pub fn open_with_limit(path: String, limit: u64) -> Result<Self, HistoryError> {
        // usize に収まらない上限は、保持できる件数より大きいので、上限が無いのと変わらない。
        let limit = usize::try_from(limit).unwrap_or(usize::MAX);

        history::History::open_with_limit(PathBuf::from(path), limit).map(Self::new)
    }

    /// `text` を履歴の先頭に入れる。`copied_at` はコピーされた時刻。
    ///
    /// 同じテキストの項目が既にあるときは、新しい項目を作らず、その項目を
    /// 識別子を保ったまま先頭に移して時刻を `copied_at` にする。
    /// 空文字列は追加しない。
    /// 件数が上限を超えたら、古い項目から消える。
    ///
    /// 保存先に書けないときは `HistoryError::StorageUnavailable` を返す。
    pub fn add(&self, text: String, copied_at: SystemTime) -> Result<(), HistoryError> {
        self.lock().add(text, copied_at)
    }

    /// PNG の画像を履歴の先頭に入れる。`copied_at` はコピーされた時刻。
    ///
    /// 幅と高さは `png` から読む。読むのは先頭の IHDR までで、その先が画像として
    /// 正しいかは確かめない。
    ///
    /// 同じデータの画像の項目が既にあるときは、新しい項目を作らず、その項目を
    /// 識別子を保ったまま先頭に移して時刻を `copied_at` にする。
    /// 件数が上限を超えたら、古い項目から消える。
    ///
    /// `png` が 20 MiB を超えるときは `HistoryError::ImageTooLarge`、
    /// PNG として読めないときは `HistoryError::InvalidImage` を返す。
    /// 保存先に書けないときは `HistoryError::StorageUnavailable` を返す。
    pub fn add_image(&self, png: Vec<u8>, copied_at: SystemTime) -> Result<(), HistoryError> {
        self.lock().add_image(png, copied_at)
    }

    /// コピーされたファイルを履歴の先頭に入れる。`copied_at` はコピーされた時刻。
    ///
    /// 入れるのは `paths` だけで、ファイルの中身は読まない。
    ///
    /// 同じ並びのパスの項目が既にあるときは、新しい項目を作らず、その項目を
    /// 識別子を保ったまま先頭に移して時刻を `copied_at` にする。
    /// `paths` が空のときは追加しない。
    /// 件数が上限を超えたら、古い項目から消える。
    ///
    /// 保存先に書けないときは `HistoryError::StorageUnavailable` を返す。
    pub fn add_files(&self, paths: Vec<String>, copied_at: SystemTime) -> Result<(), HistoryError> {
        self.lock().add_files(paths, copied_at)
    }

    /// 全項目を新しい順に返す。
    pub fn entries(&self) -> Vec<Entry> {
        self.lock().entries()
    }

    /// `id` の画像の項目の PNG のデータを返す。
    ///
    /// その項目が無いとき、画像の項目でないときは `HistoryError::EntryNotFound` を、
    /// 保存先を読めないときは `HistoryError::StorageUnavailable` を返す。
    pub fn image_data(&self, id: EntryId) -> Result<Vec<u8>, HistoryError> {
        self.lock().image_data(id)
    }

    /// `query` の語をすべて含む項目を、新しい順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語の順序や、項目の中での
    /// 位置は問わない。語が 1 つも無い（空、または空白だけの）ときは、
    /// `entries` と同じく全項目を返す。
    ///
    /// 語を探すのは、テキストの項目ではそのテキスト、ファイルの項目ではパス。
    /// ファイルの項目は、語ごとに、どれかのパスに含めば一致する。
    /// 画像の項目は、語が 1 つでもあれば一致しない。
    ///
    /// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
    /// ひらがなとカタカナ、全角と半角は区別する。
    pub fn search(&self, query: &str) -> Vec<Entry> {
        self.lock().search(query)
    }

    /// `id` の項目を削除する。
    ///
    /// その項目が無いときは `HistoryError::EntryNotFound` を、
    /// 保存先に書けないときは `HistoryError::StorageUnavailable` を返す。
    pub fn remove(&self, id: EntryId) -> Result<(), HistoryError> {
        self.lock().remove(id)
    }

    /// 全項目を削除する。
    ///
    /// 保存先に書けないときは `HistoryError::StorageUnavailable` を返す。
    pub fn clear(&self) -> Result<(), HistoryError> {
        self.lock().clear()
    }
}

impl History {
    fn new(inner: history::History) -> Self {
        Self {
            inner: Mutex::new(inner),
        }
    }

    fn lock(&self) -> MutexGuard<'_, history::History> {
        // 操作の途中でパニックした履歴は、保存先と食い違っているかもしれないので使わない。
        self.inner
            .lock()
            .expect("履歴の操作が途中でパニックしている")
    }
}

/// 名前と本文を持つスニペットの集まり。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、スニペットも保存先も変わらない。
///
/// どのスレッドからでも呼べる。操作は 1 つずつ順に行われる。
#[derive(uniffi::Object)]
pub struct Snippets {
    inner: Mutex<snippets::Snippets>,
}

#[uniffi::export]
impl Snippets {
    /// `path` に保存するスニペットを開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、スニペットは 1 つも無い。
    /// 履歴の保存先とは別のファイルにする。
    ///
    /// 保存先を開けない・読めないときは `SnippetError::StorageUnavailable`、
    /// 内容が壊れているとき、スニペットの保存先でないときは
    /// `SnippetError::StorageCorrupted` を返す。どちらの場合も保存先には手を加えない。
    #[uniffi::constructor]
    pub fn open(path: String) -> Result<Self, SnippetError> {
        let inner = snippets::Snippets::open(PathBuf::from(path))?;

        Ok(Self {
            inner: Mutex::new(inner),
        })
    }

    /// スニペットを追加して、追加したものを返す。
    ///
    /// `name` は、前後の空白を落として保存する。`body` は、そのまま保存する。
    /// 同じ名前のスニペットがあっても追加する。
    ///
    /// 空白を落とした `name` が空のときは `SnippetError::EmptyName`、`body` が
    /// 空文字列のときは `SnippetError::EmptyBody` を返す。両方のときは `EmptyName`。
    /// 空白だけの `body` は、空として扱わない。
    /// 保存先に書けないときは `SnippetError::StorageUnavailable` を返す。
    pub fn add(&self, name: String, body: String) -> Result<Snippet, SnippetError> {
        self.lock().add(name, body)
    }

    /// `id` のスニペットの名前と本文を変えて、変えた後のものを返す。識別子は変わらない。
    ///
    /// `name` と `body` の扱いと、空のときのエラーは、`add` と同じ。
    /// そのスニペットが無いときは `SnippetError::SnippetNotFound` を、
    /// 保存先に書けないときは `SnippetError::StorageUnavailable` を返す。
    pub fn update(
        &self,
        id: SnippetId,
        name: String,
        body: String,
    ) -> Result<Snippet, SnippetError> {
        self.lock().update(id, name, body)
    }

    /// `id` のスニペットを削除する。
    ///
    /// そのスニペットが無いときは `SnippetError::SnippetNotFound` を、
    /// 保存先に書けないときは `SnippetError::StorageUnavailable` を返す。
    pub fn remove(&self, id: SnippetId) -> Result<(), SnippetError> {
        self.lock().remove(id)
    }

    /// 全部のスニペットを、名前の順に返す。
    ///
    /// 名前は、大文字と小文字を区別せずに、文字のコードの順で比べる。数字、英字、ひらがな、
    /// カタカナ、漢字の順になり、漢字は読みの順にならない。OS の言語の設定によらない。
    /// 大文字と小文字だけが違う名前は大文字が先に、同じ名前は先に追加したものが先に並ぶ。
    pub fn all(&self) -> Vec<Snippet> {
        self.lock().all()
    }

    /// `query` の語をすべて含むスニペットを、名前の順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語は、名前か本文のどちらかに
    /// 含まれていればよく、語ごとに違うほうに含まれていてもよい。語の順序や位置は問わない。
    /// 語が 1 つも無い（空、または空白だけの）ときは、`all` と同じく全部を返す。
    ///
    /// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
    /// ひらがなとカタカナ、全角と半角は区別する。
    pub fn search(&self, query: &str) -> Vec<Snippet> {
        self.lock().search(query)
    }
}

impl Snippets {
    fn lock(&self) -> MutexGuard<'_, snippets::Snippets> {
        // 操作の途中でパニックしたスニペットは、保存先と食い違っているかもしれないので使わない。
        self.inner
            .lock()
            .expect("スニペットの操作が途中でパニックしている")
    }
}

/// スニペットを追加・編集・削除する画面の状態。
///
/// 画面は、入力を `set_name` と `set_body` で渡し、操作を呼んで、その後の `state` を描く。
/// 操作から戻った時点で、状態は変わり終えている。`state` で取った値は、次に描くまでの
/// 描画にだけ使い、持ち続けない。
///
/// 編集した内容は、`save` で保存する。未保存の変更があるまま他へ移る操作
/// （`select`・`start_new`・`finish_editing`）は、先に保存する。保存できなければ移らない。
/// 保存や削除ができなかった理由は、`state` の `problem` に入る。
///
/// どのスレッドからでも呼べる。操作は 1 つずつ順に行われる。
#[derive(uniffi::Object)]
pub struct SnippetManager {
    snippets: Arc<Snippets>,
    inner: Mutex<snippet_manager::SnippetManager>,
}

#[uniffi::export]
impl SnippetManager {
    /// `snippets` のスニペットを名前の順に並べ、先頭のものを編集する。
    ///
    /// 保存は `snippets` に行う。同じ `snippets` を他で使っていてもよい。
    #[uniffi::constructor]
    pub fn new(snippets: Arc<Snippets>) -> Self {
        let inner = snippet_manager::SnippetManager::new(&snippets.lock());

        Self {
            snippets,
            inner: Mutex::new(inner),
        }
    }

    /// 描くための状態を返す。
    pub fn state(&self) -> SnippetManagerState {
        self.lock().state(&self.snippets.lock())
    }

    /// 編集している名前を、画面の入力のとおりにする。保存できなかった理由は消える。
    pub fn set_name(&self, name: String) {
        self.lock().set_name(name);
    }

    /// 編集している本文を、画面の入力のとおりにする。保存できなかった理由は消える。
    pub fn set_body(&self, body: String) {
        self.lock().set_body(body);
    }

    /// `id` のスニペットを編集する。移れたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、移らずに `false` を返す。
    pub fn select(&self, id: SnippetId) -> bool {
        self.lock().select(&mut self.snippets.lock(), id)
    }

    /// 追加するスニペットの編集を始める。始められたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、始めずに `false` を返す。
    /// 追加するスニペットは、`save` するまで一覧に入らない。
    pub fn start_new(&self) -> bool {
        self.lock().start_new(&mut self.snippets.lock())
    }

    /// 編集を終える。画面を閉じる前と、終了する前に呼ぶ。終えられたら `true`。
    ///
    /// 未保存の変更は、保存する。保存できなければ `false` を返す。
    pub fn finish_editing(&self) -> bool {
        self.lock().finish_editing(&mut self.snippets.lock())
    }

    /// 編集している名前と本文を保存する。保存できたら `true`。
    ///
    /// 名前は、前後の空白を落として保存され、`state` の `name` もその形になる。
    /// 保存できなければ `false` を返す。入力は変わらない。
    pub fn save(&self) -> bool {
        self.lock().save(&mut self.snippets.lock())
    }

    /// 入力を、保存してある名前と本文に戻す。追加するスニペットの編集は、やめる。
    pub fn revert(&self) {
        self.lock().revert(&self.snippets.lock());
    }

    /// 編集しているスニペットを削除してよいか、確かめ始める。
    ///
    /// 確かめている間は、`state` の `deletion_candidate` にそのスニペットが入る。
    /// `confirm_deletion` か `cancel_deletion` で終える。
    /// 追加するスニペットは、保存していないので、確かめずに編集をやめる。
    pub fn request_deletion(&self) {
        self.lock().request_deletion(&self.snippets.lock());
    }

    /// 確かめていたスニペットを削除する。削除できたら `true`。
    ///
    /// 削除した後は、その次に並んでいたスニペット（無ければ前のもの）を編集する。
    /// 未保存の変更は、保存せずに捨てる。
    /// 削除できなければ `false` を返す。入力は変わらない。
    pub fn confirm_deletion(&self) -> bool {
        self.lock().confirm_deletion(&mut self.snippets.lock())
    }

    /// 削除をやめる。
    pub fn cancel_deletion(&self) {
        self.lock().cancel_deletion();
    }
}

impl SnippetManager {
    // 保存先の錠は、この錠を取った後に取る。逆の順で取る処理を作らない。
    fn lock(&self) -> MutexGuard<'_, snippet_manager::SnippetManager> {
        self.inner
            .lock()
            .expect("スニペットの管理の操作が途中でパニックしている")
    }
}

/// ランチャーを出してから、何かを確定するか閉じるまでの状態。
///
/// 画面は、出すたびに `open` を呼び、入力を `set_query` と選択の操作で渡して、その後の `state` を
/// 描く。操作から戻った時点で、状態は変わり終えている。`state` で取った値は、次に描くまでの
/// 描画にだけ使い、持ち続けない。確定せずに閉じるときは、何も呼ばなくてよい。
///
/// `confirm` が `LauncherOutcome::WriteClipboard` を返したら、その内容をクリップボードに書き、
/// 書けたかを `complete_confirmation` で伝える。確定は、そこで終わる。
///
/// どのスレッドからでも呼べる。操作は 1 つずつ順に行われる。
#[derive(uniffi::Object)]
pub struct Launcher {
    history: Arc<History>,
    snippets: Option<Arc<Snippets>>,
    app_usage: Option<Arc<AppUsage>>,
    inner: Mutex<launcher::Launcher>,
}

#[uniffi::export]
impl Launcher {
    /// 最初の状態で、入力が空のランチャーを作る。アプリは、`set_applications` で渡すまで無い。
    ///
    /// 履歴の項目は `history` から、スニペットは `snippets` から並べる。確定したアプリと OS の操作は
    /// `app_usage` に記録し、よく開くものを上に並べる。どれも、他で使っていてもよい。
    /// `snippets` と `app_usage` は、開けなかったときに無しで渡す。スニペットの一覧は使えないことを示し、
    /// アプリと OS の操作は名前だけで並ぶ。
    #[uniffi::constructor]
    pub fn new(
        history: Arc<History>,
        snippets: Option<Arc<Snippets>>,
        app_usage: Option<Arc<AppUsage>>,
    ) -> Self {
        let inner = with_stores(
            &history,
            snippets.as_deref(),
            app_usage.as_deref(),
            |stores| launcher::Launcher::new(stores, SystemTime::now()),
        );

        Self {
            history,
            snippets,
            app_usage,
            inner: Mutex::new(inner),
        }
    }

    /// 描くための状態を返す。
    pub fn state(&self) -> LauncherState {
        self.lock().state()
    }

    /// 並べるアプリを `applications` にする。並びは、同じ強さで一致したときに一覧に出す順。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、このアプリで並べる。
    /// アプリの一覧が変わるたびに呼ぶ。
    pub fn set_applications(&self, applications: Vec<LauncherApplication>) {
        self.lock().set_applications(applications);
    }

    /// 並べるフォルダを `folders` にする。並びは、同じ強さで一致したときに一覧に出す順。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、このフォルダで並べる。
    /// フォルダの登録が変わるたびに呼ぶ。
    pub fn set_folders(&self, folders: Vec<LauncherFolder>) {
        self.lock().set_folders(folders);
    }

    /// `plugin_id` のプラグインの候補を `items` にする。ほかのプラグインの候補は変えない。
    ///
    /// 同じ強さで一致した候補は、プラグインを最初に渡した順に、その中では `items` の順に並ぶ。
    /// 候補がまだ無いプラグインも、空で渡しておくと、その順に並ぶ。`plugin_id` に `:` は使えない。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、この候補で並べる。
    pub fn set_items(&self, plugin_id: String, items: Vec<LauncherItem>) {
        self.lock().set_items(plugin_id, items);
    }

    /// 最初の状態にする。確定できなかった理由は消える。
    ///
    /// 前に出したときに、最初の状態の行（アプリ・フォルダ・OS の操作・プラグインの候補・式の結果）を確定して閉じていれば、
    /// そのときの入力を入れ、一覧を絞って先頭を選ぶ。それ以外は、入力を空にする。
    /// 入れた入力は、その次に出すときには残らない。
    pub fn open(&self) {
        self.update(|launcher, stores, now| launcher.open(stores, now));
    }

    /// 入力を `query` にして、一覧を絞り直し、先頭を選ぶ。確定できなかった理由は消える。
    ///
    /// 最初の状態では、アプリやプラグインの候補などを名前で絞り、よく開くものを上に並べる。入力が空の間は
    /// それらを並べず、キーワードを並べる。入力がキーワードそのもののときは、そのキーワードを
    /// アプリより上に並べる。入力が式のときは、その結果か、結果を出せない理由を、先頭に並べる。
    /// 履歴の一覧では、履歴の検索で絞る。
    /// スニペットの一覧では、そのときのスニペットを、名前と本文の検索で絞る。
    /// スニペットが 1 つも無いときは、入力によらず、管理を開く行だけを並べる。
    pub fn set_query(&self, query: String) {
        self.update(|launcher, stores, now| launcher.set_query(stores, query, now));
    }

    /// 選択を 1 つ下の行へ動かす。最後の行を選んでいるときは動かない。
    pub fn select_next(&self) {
        self.lock().select_next();
    }

    /// 選択を 1 つ上の行へ動かす。先頭の行を選んでいるときは動かない。
    pub fn select_previous(&self) {
        self.lock().select_previous();
    }

    /// `index` の位置の行を選ぶ。範囲の外のときは何もしない。確定できなかった理由は消える。
    pub fn select(&self, index: u32) {
        self.lock().select(index as usize);
    }

    /// 選ばれている行を確定する。行が無いときは、何もせずに `LauncherOutcome::Nothing` を返す。
    ///
    /// 確定したアプリやプラグインの候補などは、開いた記録に入れる。記録できなくても確定する。
    /// 履歴の項目・スニペット・式の結果は、クリップボードに書く内容を返す。
    /// 履歴の項目のファイルが 1 つでも無いとき、画像のデータを読めないときは、何も変えずに
    /// `Nothing` を返し、理由が `state` の `confirmation_failure` に入る。
    /// あるかを確かめられないだけのファイルは、あるものとして扱う。
    /// 結果を出せない式の行も、`Nothing` を返す。
    pub fn confirm(&self) -> LauncherOutcome {
        self.update(|launcher, stores, now| launcher.confirm(stores, now))
    }

    /// `LauncherOutcome::WriteClipboard` の内容を書けたかを受け取り、確定を終える。
    ///
    /// 書けたときは、確定した履歴の項目を先頭に移し、閉じることを返す。先頭に移せなくても閉じる。
    /// 書けなかったときと、書くよう返した後に他の操作をしたときは、何も変えずに
    /// `LauncherOutcome::Nothing` を返す。
    pub fn complete_confirmation(&self, clipboard_written: bool) -> LauncherOutcome {
        self.update(|launcher, stores, now| {
            launcher.complete_confirmation(stores, clipboard_written, now)
        })
    }

    /// 入力が空のときに、最初の状態へ戻る。戻ったら `true`。
    ///
    /// 入力が残っているときと、最初の状態にいるときは、何もせずに `false` を返す。
    pub fn leave_mode(&self) -> bool {
        self.update(|launcher, stores, now| launcher.leave_mode(stores, now))
    }
}

impl Launcher {
    // 保存先の錠は、この錠を取った後に取る。逆の順で取る処理を作らない。
    fn lock(&self) -> MutexGuard<'_, launcher::Launcher> {
        self.inner
            .lock()
            .expect("ランチャーの操作が途中でパニックしている")
    }

    fn update<R>(
        &self,
        operation: impl FnOnce(&mut launcher::Launcher, &mut LauncherStores, SystemTime) -> R,
    ) -> R {
        let mut launcher = self.lock();

        with_stores(
            &self.history,
            self.snippets.as_deref(),
            self.app_usage.as_deref(),
            |stores| operation(&mut launcher, stores, SystemTime::now()),
        )
    }
}

fn with_stores<R>(
    history: &History,
    snippets: Option<&Snippets>,
    app_usage: Option<&AppUsage>,
    operation: impl FnOnce(&mut LauncherStores) -> R,
) -> R {
    let mut history = history.lock();
    let snippets = snippets.map(Snippets::lock);
    let mut app_usage = app_usage.map(AppUsage::lock);

    operation(&mut LauncherStores {
        history: &mut history,
        snippets: snippets.as_deref(),
        app_usage: app_usage.as_deref_mut(),
    })
}

/// ランチャーからアプリを開いた記録。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、記録も保存先も変わらない。
///
/// どのスレッドからでも呼べる。操作は 1 つずつ順に行われる。
#[derive(uniffi::Object)]
pub struct AppUsage {
    inner: Mutex<app_usage::AppUsage>,
}

#[uniffi::export]
impl AppUsage {
    /// `path` に保存する記録を開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、記録は空になる。
    /// 履歴やスニペットの保存先とは別のファイルにする。
    ///
    /// 保存先を開けない・読めないときは `AppUsageError::StorageUnavailable`、
    /// 内容が壊れているとき、この記録の保存先でないときは
    /// `AppUsageError::StorageCorrupted` を返す。どちらの場合も保存先には手を加えない。
    #[uniffi::constructor]
    pub fn open(path: String) -> Result<Self, AppUsageError> {
        let inner = app_usage::AppUsage::open(PathBuf::from(path))?;

        Ok(Self {
            inner: Mutex::new(inner),
        })
    }

    /// `id` のアプリを `opened_at` に開いたことを記録する。
    ///
    /// `id` は、開き直しても同じアプリを指す値にする。大文字と小文字は区別する。
    ///
    /// 保存先に書けないときは `AppUsageError::StorageUnavailable` を返す。
    pub fn record(&self, id: &str, opened_at: SystemTime) -> Result<(), AppUsageError> {
        self.lock().record(id, opened_at)
    }

    /// `candidates` のうち `query` に一致するものの位置を、よく開くものを優先した順に返す。
    ///
    /// 一致の条件と強さは `rank_by_name` と同じ。並べ方は次のとおり。
    ///
    /// 1. 名前か、名前の中の語の先頭に一致したものを、途中に一致しただけのものより先に並べる。
    /// 2. その中では、`now` までによく開いたものと、最近開いたものを先に並べる。
    ///    長く開いていないものは、開いたことのないものと同じに扱う。
    /// 3. 残りは、`rank_by_name` と同じ順に並べる。
    ///
    /// `query` が空か空白だけのときは、何も返さない。
    pub fn rank(&self, query: &str, candidates: Vec<AppCandidate>, now: SystemTime) -> Vec<u64> {
        self.lock()
            .rank(query, &candidates, now)
            .into_iter()
            .map(|index| index as u64)
            .collect()
    }
}

impl AppUsage {
    fn lock(&self) -> MutexGuard<'_, app_usage::AppUsage> {
        // 操作の途中でパニックした記録は、保存先と食い違っているかもしれないので使わない。
        self.inner
            .lock()
            .expect("アプリを開いた記録の操作が途中でパニックしている")
    }
}

/// `candidates` のうち `query` に一致するものの位置を、一致の強い順に返す。
///
/// 候補 1 つは、同じものを指す名前の並び（表示される名前と英語の名前など）。
/// `query` を空白で区切った語のすべてを、どれか 1 つの名前が含むときに一致する。
/// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
///
/// 一致の強さは、強い順に次の 3 段階。候補の強さは、その名前のうち最も強いもの。
/// 同じ強さの候補は、`candidates` での順に並ぶ。
///
/// 1. 名前が `query` で始まる。
/// 2. どの語も、名前の中のどれかの語の先頭に一致する。
///    名前の中の語は、文字と数字以外で区切ったもの。
/// 3. どの語も、名前のどこかに含まれる。
///
/// `query` が空か空白だけのときは、何も返さない。
#[uniffi::export]
pub fn rank_by_name(query: &str, candidates: Vec<Vec<String>>) -> Vec<u64> {
    crate::names::rank_by_name(query, &candidates)
        .into_iter()
        .map(|index| index as u64)
        .collect()
}

#[cfg(test)]
mod tests {
    use std::time::Duration;

    use tempfile::TempDir;

    use super::*;
    use crate::Content;

    fn at(secs: u64) -> SystemTime {
        SystemTime::UNIX_EPOCH + Duration::from_secs(secs)
    }

    fn store_path(dir: &TempDir) -> String {
        dir.path().join("history.db").to_str().unwrap().to_string()
    }

    fn texts(entries: Vec<Entry>) -> Vec<String> {
        entries.into_iter().map(|e| e.text).collect()
    }

    #[test]
    fn 開いた履歴に_追加と検索と削除と全消去ができる() {
        let dir = tempfile::tempdir().unwrap();
        let history = History::open(store_path(&dir)).unwrap();

        history.add("apple".to_string(), at(1)).unwrap();
        history.add("banana".to_string(), at(2)).unwrap();
        assert_eq!(texts(history.entries()), ["banana", "apple"]);
        assert_eq!(texts(history.search("app")), ["apple"]);

        let id_of_apple = history.entries()[1].id;
        history.remove(id_of_apple).unwrap();
        assert_eq!(texts(history.entries()), ["banana"]);
        assert_eq!(
            history.remove(id_of_apple),
            Err(HistoryError::EntryNotFound)
        );

        history.clear().unwrap();
        assert_eq!(texts(history.entries()), [] as [&str; 0]);
    }

    #[test]
    fn 開いた履歴に_画像とファイルの追加と_画像のデータの取得ができる() {
        let dir = tempfile::tempdir().unwrap();
        let history = History::open(store_path(&dir)).unwrap();
        let mut png = b"\x89PNG\r\n\x1a\n\x00\x00\x00\x0dIHDR".to_vec();
        png.extend_from_slice(&[0, 0, 0, 3, 0, 0, 0, 2]);

        history.add_image(png.clone(), at(1)).unwrap();
        history
            .add_files(vec!["/tmp/a.txt".to_string()], at(2))
            .unwrap();

        let entries = history.entries();
        assert_eq!(
            entries.iter().map(|e| &e.content).collect::<Vec<_>>(),
            [
                &Content::Files {
                    paths: vec!["/tmp/a.txt".to_string()]
                },
                &Content::Image {
                    width: 3,
                    height: 2,
                    byte_size: 24
                },
            ]
        );
        assert_eq!(history.image_data(entries[1].id), Ok(png));
        assert_eq!(
            history.image_data(entries[0].id),
            Err(HistoryError::EntryNotFound)
        );
        assert_eq!(
            history.add_image(b"not a png".to_vec(), at(3)),
            Err(HistoryError::InvalidImage)
        );
    }

    #[test]
    fn 上限を指定して開くと_超えた古い項目から消える() {
        let dir = tempfile::tempdir().unwrap();
        let history = History::open_with_limit(store_path(&dir), 2).unwrap();

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(3)).unwrap();

        assert_eq!(texts(history.entries()), ["c", "b"]);
    }

    #[test]
    fn usize_に収まらない上限でも開ける() {
        let dir = tempfile::tempdir().unwrap();

        let history = History::open_with_limit(store_path(&dir), u64::MAX).unwrap();

        history.add("a".to_string(), at(1)).unwrap();
        assert_eq!(texts(history.entries()), ["a"]);
    }

    #[test]
    fn 開いたスニペットに_追加と変更と検索と削除ができる() {
        let dir = tempfile::tempdir().unwrap();
        let path = dir.path().join("snippets.db");
        let snippets = Snippets::open(path.to_str().unwrap().to_string()).unwrap();

        let b = snippets.add("b".to_string(), "本文".to_string()).unwrap();
        let a = snippets.add("a".to_string(), "住所".to_string()).unwrap();
        assert_eq!(snippets.all(), [a.clone(), b.clone()]);
        assert_eq!(snippets.search("住所"), std::slice::from_ref(&a));

        let c = snippets
            .update(a.id, "c".to_string(), "本文".to_string())
            .unwrap();
        assert_eq!(snippets.all(), [b.clone(), c.clone()]);
        assert_eq!(
            snippets.add(" ".to_string(), "本文".to_string()),
            Err(SnippetError::EmptyName)
        );

        snippets.remove(b.id).unwrap();
        assert_eq!(snippets.all(), [c]);
        assert_eq!(snippets.remove(b.id), Err(SnippetError::SnippetNotFound));
    }

    #[test]
    fn スニペットの管理で保存したものは_共有している保存先から読める() {
        let dir = tempfile::tempdir().unwrap();
        let path = dir.path().join("snippets.db");
        let snippets = Arc::new(Snippets::open(path.to_str().unwrap().to_string()).unwrap());
        snippets.add("a".to_string(), "1".to_string()).unwrap();
        let manager = SnippetManager::new(Arc::clone(&snippets));

        manager.set_body("2".to_string());
        assert!(manager.state().has_unsaved_changes);
        assert!(manager.save());

        assert_eq!(snippets.all()[0].body, "2");
        assert!(!manager.state().has_unsaved_changes);
    }

    #[test]
    fn ランチャーで確定した履歴の項目は_書けたと伝えると_共有している履歴の先頭に移る() {
        let dir = tempfile::tempdir().unwrap();
        let history = Arc::new(History::open(store_path(&dir)).unwrap());
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let launcher = Launcher::new(Arc::clone(&history), None, None);

        launcher.set_query("cb".to_string());
        assert_eq!(launcher.confirm(), LauncherOutcome::EnteredMode);
        launcher.select_next();
        assert_eq!(
            launcher.confirm(),
            LauncherOutcome::WriteClipboard {
                content: crate::ClipboardContent::Text {
                    text: "a".to_string(),
                    excluded_from_history: false
                }
            }
        );
        assert_eq!(texts(history.entries()), ["b", "a"]);

        assert_eq!(
            launcher.complete_confirmation(true),
            LauncherOutcome::Finished {
                action: Some(crate::LauncherAction::PasteClipboard)
            }
        );
        assert_eq!(texts(history.entries()), ["a", "b"]);
    }

    #[test]
    fn ランチャーは_渡したアプリと_開いた記録で並べる() {
        let dir = tempfile::tempdir().unwrap();
        let history = Arc::new(History::open(store_path(&dir)).unwrap());
        let path = dir.path().join("usage.db");
        let usage = Arc::new(AppUsage::open(path.to_str().unwrap().to_string()).unwrap());
        usage
            .record("app:/Applications/Notion.app", SystemTime::now())
            .unwrap();
        let launcher = Launcher::new(history, None, Some(usage));

        launcher.set_applications(
            ["Notes", "Notion"]
                .map(|name| LauncherApplication {
                    id: format!("/Applications/{name}.app"),
                    name: name.to_string(),
                    other_names: vec![],
                })
                .to_vec(),
        );
        launcher.set_query("no".to_string());

        let names: Vec<_> = launcher
            .state()
            .rows
            .into_iter()
            .map(|row| match row {
                crate::LauncherRow::Application { application } => application.name,
                row => panic!("アプリでない: {row:?}"),
            })
            .collect();
        assert_eq!(names, ["Notion", "Notes"]);
    }

    #[test]
    fn ランチャーは_渡したフォルダを並べ_確定するとそのフォルダを開くことになる() {
        let dir = tempfile::tempdir().unwrap();
        let history = Arc::new(History::open(store_path(&dir)).unwrap());
        let launcher = Launcher::new(history, None, None);
        let downloads = LauncherFolder {
            path: "/Users/someone/Downloads".to_string(),
            name: "ダウンロード".to_string(),
        };

        launcher.set_folders(vec![downloads.clone()]);
        launcher.set_query("downl".to_string());

        assert_eq!(
            launcher.state().rows,
            [crate::LauncherRow::Folder {
                folder: downloads.clone()
            }]
        );
        assert_eq!(
            launcher.confirm(),
            LauncherOutcome::Finished {
                action: Some(crate::LauncherAction::OpenFolder { folder: downloads })
            }
        );
    }

    #[test]
    fn 開いた記録に_アプリを開いたことを入れて_よく開く順に並べられる() {
        let dir = tempfile::tempdir().unwrap();
        let path = dir.path().join("usage.db");
        let usage = AppUsage::open(path.to_str().unwrap().to_string()).unwrap();
        let candidates = ["Notes", "Notion", "Mail"].map(|name| AppCandidate {
            id: format!("/Applications/{name}.app"),
            names: vec![name.to_string()],
        });

        usage.record("/Applications/Notion.app", at(1)).unwrap();

        assert_eq!(usage.rank("no", candidates.to_vec(), at(2)), [1, 0]);
    }

    #[test]
    fn スニペットを開けないときは_コアのエラーをそのまま返す() {
        let dir = tempfile::tempdir().unwrap();

        let result = Snippets::open(dir.path().to_str().unwrap().to_string());

        assert!(matches!(
            result,
            Err(SnippetError::StorageUnavailable { .. })
        ));
    }

    #[test]
    fn 開けないときは_コアのエラーをそのまま返す() {
        let dir = tempfile::tempdir().unwrap();

        let result = History::open(dir.path().to_str().unwrap().to_string());

        assert!(matches!(
            result,
            Err(HistoryError::StorageUnavailable { .. })
        ));
    }
}
