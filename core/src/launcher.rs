use std::path::Path;
use std::time::SystemTime;

use crate::platform::is_missing;
use crate::{AppCandidate, AppUsage, Calculation, CalculationError, Content, Entry, History};
use crate::{Snippet, Snippets, calculate, rank_by_name};

/// ランチャーを出してから、何かを確定するか閉じるまでの状態。
///
/// 出すたびに [`Launcher::open`] を呼び、入力に応じて [`Launcher::set_query`] と選択を動かし、
/// [`Launcher::confirm`] で確定する。確定せずに閉じるときは、何も呼ばなくてよい。
///
/// 保存先は持たず、操作のたびに受け取る。どの操作にも同じ保存先を渡す。
#[derive(Debug)]
pub struct Launcher {
    mode: LauncherMode,
    query: String,
    rows: Vec<LauncherRow>,
    selected_index: Option<usize>,
    empty_reason: Option<LauncherEmptyReason>,
    confirmation_failure: Option<LauncherConfirmationFailure>,

    applications: Vec<LauncherApplication>,
    folders: Vec<LauncherFolder>,

    /// プラグインの id と、その候補。最初に渡された順。
    items: Vec<(String, Vec<LauncherItem>)>,

    /// クリップボードに書くよう返した確定の、書けた後に行うこと。
    pending: Option<Pending>,

    /// 次に出したときに入れる入力。最初の状態で確定して閉じたときだけ入り、出すと消える。
    retained_query: Option<String>,
}

/// ランチャーが使う保存先。
///
/// スニペットとアプリを開いた記録は、開けなかったときに `None` を渡す。
pub struct LauncherStores<'a> {
    pub history: &'a mut History,
    pub snippets: Option<&'a Snippets>,
    pub app_usage: Option<&'a mut AppUsage>,
}

/// [`Launcher`] の、描くための状態。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LauncherState {
    pub mode: LauncherMode,

    pub query: String,

    pub rows: Vec<LauncherRow>,

    /// 選ばれている行の `rows` での位置。`rows` が空の間は無い。
    pub selected_index: Option<u32>,

    /// `rows` が空の理由。空でない間は無い。
    pub empty_reason: Option<LauncherEmptyReason>,

    /// 最後の確定で、選ばれている履歴の項目を確定できなかった理由。
    /// 選択か入力を変えるか、出し直すと無くなる。
    pub confirmation_failure: Option<LauncherConfirmationFailure>,
}

/// 入力が何を絞り込むか。
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherMode {
    /// 最初の状態。入力はアプリと OS の操作を絞り込み、キーワードで他の状態に入る。
    Root,

    /// クリップボード履歴の一覧。
    History,

    /// スニペットの一覧。
    Snippets,
}

/// 最初の状態で打って確定すると、`mode` に入る語。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LauncherKeyword {
    pub word: String,
    pub mode: LauncherMode,
}

/// ランチャーから開けるアプリ。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LauncherApplication {
    /// アプリを開くときに OS に渡す値。開き直しても同じアプリを指す。アプリを開いた記録の識別子にもなる。
    pub id: String,

    /// 一覧に見せる名前。
    pub name: String,

    /// `name` のほかに、絞り込みで一致させる名前。英語の名前など。
    pub other_names: Vec<String>,
}

/// ランチャーから開けるフォルダ。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LauncherFolder {
    /// フォルダのフル パス。開くときに OS に渡す。
    pub path: String,

    /// 一覧に見せる名前。絞り込みでは、`path` の最後の名前でも一致する。
    pub name: String,
}

/// プラグインが並べる候補。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LauncherItem {
    /// 渡し直しても同じものを指す値。1 つのプラグインの中で重ならない。確定した記録の識別子にもなる。
    pub id: String,

    /// 一覧に見せる名前。
    pub name: String,

    /// `name` のほかに、絞り込みで一致させる名前。英語の名前など。
    pub other_names: Vec<String>,

    /// 名前に添えて見せる、種類などの短い文字。
    pub detail: Option<String>,

    pub icon: LauncherIcon,
}

/// 候補のアイコン。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherIcon {
    /// OS が `path` のファイルやアプリに付けているアイコン。
    File { path: String },

    /// OS が `path` のフォルダに付けているアイコン。フォルダが無いときの見せ方は、アプリが決める。
    Folder { path: String },

    /// 単色の記号。`name` は、アプリの OS で記号を指す値。
    Symbol { name: String },
}

/// ランチャーから行える OS の操作。
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum SystemCommand {
    Sleep,
    LockScreen,
    LogOut,
    Restart,
    ShutDown,

    /// 今の出力デバイスの音を、切っていれば戻し、出ていれば切る。
    ToggleMute,
}

/// 一覧の 1 行。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherRow {
    Keyword {
        keyword: LauncherKeyword,
    },
    Application {
        application: LauncherApplication,
    },
    Folder {
        folder: LauncherFolder,
    },
    Command {
        command: SystemCommand,
    },

    /// `plugin_id` のプラグインの候補。
    Item {
        plugin_id: String,
        item: LauncherItem,
    },
    HistoryEntry {
        entry: Entry,
    },
    SnippetEntry {
        snippet: Snippet,
    },

    /// スニペットの管理を開く。スニペットが 1 つも無いときに、スニペットの代わりに並ぶ。
    OpenSnippetManager,

    /// 入力を式として計算した結果。
    CalculationResult {
        calculation: Calculation,
    },

    /// 入力は式だが、結果を出せない。確定できない。
    CalculationFailure {
        problem: CalculationProblem,
    },
}

/// 式の結果を出せない理由。
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum CalculationProblem {
    /// 0 で割っている。
    DivisionByZero,

    /// 数か、計算の途中の値が、扱える範囲を超えている。
    OutOfRange,
}

/// 一覧に行が無い理由。
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherEmptyReason {
    /// 今のモードに、選べるものが 1 つも無い。
    NoItems,

    /// 入力に一致するものが無い。
    NoMatch,

    /// 今のモードで選ぶものの保存先を、開けなかった。
    Unavailable,
}

/// 選ばれている履歴の項目を確定できない理由。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherConfirmationFailure {
    /// コピーされたファイルが、もう無い。`missing` は無いもののパスで、1 つ以上ある。
    /// `total` は項目のファイルの数。
    FilesNotFound { missing: Vec<String>, total: u32 },

    /// 画像のデータを、保存先から読めない。
    ImageUnreadable,
}

/// クリップボードに書く内容。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum ClipboardContent {
    /// プレーンテキスト。`excluded_from_history` のときは、クリップボードの履歴を取るアプリが
    /// 記録しないよう、「履歴に残さない」印を付けて書く。
    Text {
        text: String,
        excluded_from_history: bool,
    },

    /// PNG の画像。
    Image { png: Vec<u8> },

    /// ファイルのコピー。コピーされたときの並び順。
    Files { paths: Vec<String> },
}

/// ランチャーを閉じた後に行うこと。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherAction {
    /// このアプリを開く。
    OpenApplication { application: LauncherApplication },

    /// このフォルダを開く。
    OpenFolder { folder: LauncherFolder },

    /// クリップボードの内容を、使っていたアプリに貼り付ける。
    PasteClipboard,

    /// スニペットの管理を開く。
    OpenSnippetManager,

    /// OS の操作を行う。
    Perform { command: SystemCommand },

    /// `plugin_id` のプラグインに、この候補を実行させる。
    Run {
        plugin_id: String,
        item: LauncherItem,
    },
}

/// 確定の結果、呼び出し側が続けて行うこと。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LauncherOutcome {
    /// 何も確定していない。ランチャーは出したままにする。
    Nothing,

    /// モードが変わり、入力が空になった。ランチャーは出したままにする。
    EnteredMode,

    /// `content` をクリップボードに書き、書けたかを [`Launcher::complete_confirmation`] で伝える。
    /// 確定は、伝えるまで終わらない。ランチャーは出したままにする。
    WriteClipboard { content: ClipboardContent },

    /// ランチャーを閉じる。`action` があるときは、閉じた後にそれを行う。
    Finished { action: Option<LauncherAction> },
}

/// クリップボードに書けた後に行うこと。
#[derive(Debug)]
enum Pending {
    /// 確定した履歴の項目を、同じ内容を入れ直して先頭に移し、貼り付ける。
    MoveToFront(Clip),
    Paste,

    /// 最初の状態での確定として閉じる。
    CloseRetainingQuery,
}

/// 確定した履歴の項目の内容。
#[derive(Debug)]
enum Clip {
    Text(String),
    Image(Vec<u8>),
    Files(Vec<String>),
}

impl Clip {
    fn to_clipboard(&self) -> ClipboardContent {
        match self {
            Self::Text(text) => ClipboardContent::Text {
                text: text.clone(),
                excluded_from_history: false,
            },
            Self::Image(png) => ClipboardContent::Image { png: png.clone() },
            Self::Files(paths) => ClipboardContent::Files {
                paths: paths.clone(),
            },
        }
    }
}

const KEYWORDS: [(&str, LauncherMode); 2] = [
    ("cb", LauncherMode::History),
    ("sp", LauncherMode::Snippets),
];

impl SystemCommand {
    /// 同じ強さで一致したときは、この順に並ぶ。
    const ALL: [Self; 6] = [
        Self::Sleep,
        Self::LockScreen,
        Self::LogOut,
        Self::Restart,
        Self::ShutDown,
        Self::ToggleMute,
    ];

    /// 絞り込みで一致させる名前。両方の OS で一覧に見せる名前を含む。
    fn names(self) -> &'static [&'static str] {
        match self {
            Self::Sleep => &["スリープ", "Sleep"],
            Self::LockScreen => &["画面をロック", "ロック", "Lock Screen", "Lock"],
            Self::LogOut => &[
                "ログアウト",
                "サインアウト",
                "Log Out",
                "Logout",
                "Sign Out",
            ],
            Self::Restart => &["再起動", "Restart"],
            Self::ShutDown => &["シャットダウン", "Shut Down", "Shutdown"],
            Self::ToggleMute => &[
                "ミュートの切り替え",
                "ミュート",
                "ミュート解除",
                "Mute",
                "Unmute",
            ],
        }
    }

    /// アプリを開いた記録に使う識別子。アプリの識別子（パスやシェルの名前）とは重ならない。
    fn usage_id(self) -> &'static str {
        match self {
            Self::Sleep => "system:sleep",
            Self::LockScreen => "system:lock-screen",
            Self::LogOut => "system:log-out",
            Self::Restart => "system:restart",
            Self::ShutDown => "system:shut-down",
            Self::ToggleMute => "system:toggle-mute",
        }
    }
}

impl Launcher {
    /// 最初の状態で、入力が空のランチャーを作る。アプリは、[`Launcher::set_applications`] で渡すまで無い。
    pub fn new(stores: &mut LauncherStores, now: SystemTime) -> Self {
        let mut launcher = Self {
            mode: LauncherMode::Root,
            query: String::new(),
            rows: Vec::new(),
            selected_index: None,
            empty_reason: None,
            confirmation_failure: None,
            applications: Vec::new(),
            folders: Vec::new(),
            items: Vec::new(),
            pending: None,
            retained_query: None,
        };
        launcher.enter(LauncherMode::Root, stores, now);

        launcher
    }

    /// 描くための状態を返す。
    pub fn state(&self) -> LauncherState {
        LauncherState {
            mode: self.mode,
            query: self.query.clone(),
            rows: self.rows.clone(),
            selected_index: self.selected_index.map(|index| index as u32),
            empty_reason: self.empty_reason,
            confirmation_failure: self.confirmation_failure.clone(),
        }
    }

    /// 並べるアプリを `applications` にする。並びは、同じ強さで一致したときに一覧に出す順。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、このアプリで並べる。
    pub fn set_applications(&mut self, applications: Vec<LauncherApplication>) {
        self.applications = applications;
    }

    /// 並べるフォルダを `folders` にする。並びは、同じ強さで一致したときに一覧に出す順。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、このフォルダで並べる。
    pub fn set_folders(&mut self, folders: Vec<LauncherFolder>) {
        self.folders = folders;
    }

    /// `plugin_id` のプラグインの候補を `items` にする。ほかのプラグインの候補は変えない。
    ///
    /// 同じ強さで一致した候補は、プラグインを最初に渡した順に、その中では `items` の順に並ぶ。
    /// 候補がまだ無いプラグインも、空で渡しておくと、その順に並ぶ。`plugin_id` に `:` は使えない。
    ///
    /// 一覧は変えない。次に入力を変えるか出し直したときに、この候補で並べる。
    pub fn set_items(&mut self, plugin_id: String, items: Vec<LauncherItem>) {
        match self.items.iter_mut().find(|(id, _)| *id == plugin_id) {
            Some((_, current)) => *current = items,
            None => self.items.push((plugin_id, items)),
        }
    }

    /// 最初の状態にする。
    ///
    /// 前に出したときに、最初の状態の行（アプリ・フォルダ・OS の操作・プラグインの候補・式の結果）を確定して閉じていれば、
    /// そのときの入力を入れ、一覧を絞って先頭を選ぶ。それ以外は、入力を空にする。
    /// 入れた入力は、その次に出すときには残らない。
    pub fn open(&mut self, stores: &mut LauncherStores, now: SystemTime) {
        self.mode = LauncherMode::Root;
        let query = self.retained_query.take().unwrap_or_default();

        self.set_query(stores, query, now);
    }

    /// 入力を `query` にして、一覧を絞り直し、先頭を選ぶ。確定できなかった理由は消える。
    ///
    /// 最初の状態では、アプリやプラグインの候補などを名前で絞り、よく開くものを上に並べる。入力が空の間は
    /// それらを並べず、キーワードを並べる。入力がキーワードそのもののときは、そのキーワードを
    /// アプリより上に並べる。入力が式のときは、その結果か、結果を出せない理由を、先頭に並べる。
    /// 履歴の一覧では、履歴の検索で絞る。
    /// スニペットの一覧では、そのときのスニペットを、名前と本文の検索で絞る。
    /// スニペットが 1 つも無いときは、入力によらず、管理を開く行だけを並べる。
    pub fn set_query(&mut self, stores: &mut LauncherStores, query: String, now: SystemTime) {
        self.query = query;
        self.confirmation_failure = None;
        self.pending = None;

        let (rows, empty_reason) = match self.mode {
            LauncherMode::Root => {
                let rows = self.root_rows(stores, now);
                let empty_reason = rows.is_empty().then_some(LauncherEmptyReason::NoMatch);
                (rows, empty_reason)
            }

            LauncherMode::History => {
                let rows: Vec<_> = stores
                    .history
                    .search(&self.query)
                    .into_iter()
                    .map(|entry| LauncherRow::HistoryEntry { entry })
                    .collect();
                let empty_reason = if !rows.is_empty() {
                    None
                } else if stores.history.entries().is_empty() {
                    Some(LauncherEmptyReason::NoItems)
                } else {
                    Some(LauncherEmptyReason::NoMatch)
                };
                (rows, empty_reason)
            }

            LauncherMode::Snippets => match stores.snippets {
                None => (Vec::new(), Some(LauncherEmptyReason::Unavailable)),
                Some(snippets) => {
                    let matched = snippets.search(&self.query);
                    let rows = if matched.is_empty() && snippets.all().is_empty() {
                        vec![LauncherRow::OpenSnippetManager]
                    } else {
                        matched
                            .into_iter()
                            .map(|snippet| LauncherRow::SnippetEntry { snippet })
                            .collect()
                    };
                    let empty_reason = rows.is_empty().then_some(LauncherEmptyReason::NoMatch);
                    (rows, empty_reason)
                }
            },
        };

        self.selected_index = (!rows.is_empty()).then_some(0);
        self.rows = rows;
        self.empty_reason = empty_reason;
    }

    /// 選択を 1 つ下の行へ動かす。最後の行を選んでいるときは動かない。
    pub fn select_next(&mut self) {
        if let Some(index) = self.selected_index {
            self.select(index + 1);
        }
    }

    /// 選択を 1 つ上の行へ動かす。先頭の行を選んでいるときは動かない。
    pub fn select_previous(&mut self) {
        if let Some(index) = self.selected_index.and_then(|index| index.checked_sub(1)) {
            self.select(index);
        }
    }

    /// `index` の位置の行を選ぶ。範囲の外のときは何もしない。確定できなかった理由は消える。
    pub fn select(&mut self, index: usize) {
        if index < self.rows.len() {
            self.selected_index = Some(index);
            self.confirmation_failure = None;
            self.pending = None;
        }
    }

    /// 選ばれている行を確定する。行が無いときは、何もせずに [`LauncherOutcome::Nothing`] を返す。
    ///
    /// 確定したアプリやプラグインの候補などは、開いた記録に入れる。記録できなくても確定する。
    /// 履歴の項目・スニペット・式の結果は、クリップボードに書く内容を返す。確定は
    /// [`Launcher::complete_confirmation`] で終わる。
    /// 履歴の項目のファイルが 1 つでも無いとき、画像のデータを読めないときは、何も変えずに
    /// `Nothing` を返し、理由を状態に持つ。結果を出せない式の行も、`Nothing` を返す。
    pub fn confirm(&mut self, stores: &mut LauncherStores, now: SystemTime) -> LauncherOutcome {
        self.pending = None;
        let Some(index) = self.selected_index else {
            return LauncherOutcome::Nothing;
        };

        match self.rows[index].clone() {
            LauncherRow::Keyword { keyword } => {
                self.enter(keyword.mode, stores, now);
                LauncherOutcome::EnteredMode
            }

            LauncherRow::Application { application } => {
                record_opening(stores, &usage_id("app", &application.id), now);
                self.retain_query();
                finished(LauncherAction::OpenApplication { application })
            }

            LauncherRow::Folder { folder } => {
                record_opening(stores, &usage_id("folder", &folder.path), now);
                self.retain_query();
                finished(LauncherAction::OpenFolder { folder })
            }

            LauncherRow::Command { command } => {
                record_opening(stores, command.usage_id(), now);
                self.retain_query();
                finished(LauncherAction::Perform { command })
            }

            LauncherRow::Item { plugin_id, item } => {
                record_opening(stores, &usage_id(&plugin_id, &item.id), now);
                self.retain_query();
                finished(LauncherAction::Run { plugin_id, item })
            }

            LauncherRow::HistoryEntry { entry } => self.confirm_entry(entry, stores.history),

            LauncherRow::SnippetEntry { snippet } => {
                self.pending = Some(Pending::Paste);
                LauncherOutcome::WriteClipboard {
                    content: ClipboardContent::Text {
                        text: snippet.body,
                        excluded_from_history: true,
                    },
                }
            }

            LauncherRow::OpenSnippetManager => finished(LauncherAction::OpenSnippetManager),

            LauncherRow::CalculationResult { calculation } => {
                self.pending = Some(Pending::CloseRetainingQuery);
                LauncherOutcome::WriteClipboard {
                    content: ClipboardContent::Text {
                        text: calculation.value,
                        excluded_from_history: false,
                    },
                }
            }

            LauncherRow::CalculationFailure { .. } => LauncherOutcome::Nothing,
        }
    }

    /// [`LauncherOutcome::WriteClipboard`] の内容を書けたかを受け取り、確定を終える。
    ///
    /// 書けたときは、確定した履歴の項目を先頭に移し、閉じることを返す。先頭に移せなくても閉じる。
    /// 書けなかったときと、書くよう返した後に他の操作をしたときは、何も変えずに
    /// [`LauncherOutcome::Nothing`] を返す。
    pub fn complete_confirmation(
        &mut self,
        stores: &mut LauncherStores,
        clipboard_written: bool,
        now: SystemTime,
    ) -> LauncherOutcome {
        let Some(pending) = self.pending.take() else {
            return LauncherOutcome::Nothing;
        };
        if !clipboard_written {
            return LauncherOutcome::Nothing;
        }

        match pending {
            Pending::MoveToFront(clip) => {
                // クリップボードの監視が気付くのを待つと、すぐに開き直した一覧が古い並びのままになる。
                // 監視が後から同じ内容を入れても、先頭にあるものを先頭に移すだけで、並びは変わらない。
                let history = &mut *stores.history;
                let _ = match clip {
                    Clip::Text(text) => history.add(text, now),
                    Clip::Image(png) => history.add_image(png, now),
                    Clip::Files(paths) => history.add_files(paths, now),
                };
                finished(LauncherAction::PasteClipboard)
            }
            Pending::Paste => finished(LauncherAction::PasteClipboard),
            Pending::CloseRetainingQuery => {
                self.retain_query();
                LauncherOutcome::Finished { action: None }
            }
        }
    }

    /// 入力が空のときに、最初の状態へ戻る。戻ったら `true`。
    ///
    /// 入力が残っているときと、最初の状態にいるときは、何もせずに `false` を返す。
    pub fn leave_mode(&mut self, stores: &mut LauncherStores, now: SystemTime) -> bool {
        if self.mode == LauncherMode::Root || !self.query.is_empty() {
            return false;
        }

        self.enter(LauncherMode::Root, stores, now);
        true
    }

    fn enter(&mut self, mode: LauncherMode, stores: &mut LauncherStores, now: SystemTime) {
        self.mode = mode;

        self.set_query(stores, String::new(), now);
    }

    fn retain_query(&mut self) {
        self.retained_query = Some(self.query.clone());
    }

    fn root_rows(&self, stores: &LauncherStores, now: SystemTime) -> Vec<LauncherRow> {
        let word = self.query.trim();
        let keywords = KEYWORDS
            .iter()
            .filter(|(keyword, _)| word.is_empty() || keyword.eq_ignore_ascii_case(word))
            .map(|&(word, mode)| LauncherRow::Keyword {
                keyword: LauncherKeyword {
                    word: word.to_string(),
                    mode,
                },
            });
        if word.is_empty() {
            return keywords.collect();
        }

        let (candidates, rows): (Vec<AppCandidate>, Vec<LauncherRow>) =
            self.candidates().into_iter().unzip();
        let ranked = match stores.app_usage.as_deref() {
            Some(app_usage) => app_usage.rank(&self.query, &candidates, now),
            None => {
                let names: Vec<_> = candidates.into_iter().map(|c| c.names).collect();
                rank_by_name(&self.query, &names)
            }
        };
        let matched = ranked.into_iter().map(|index| rows[index].clone());

        calculation_rows(&self.query)
            .into_iter()
            .chain(keywords)
            .chain(matched)
            .collect()
    }

    /// 名前で絞る行と、絞り込みと並べ替えに使う値。並びは、同じ強さで一致したときに一覧に出す順。
    fn candidates(&self) -> Vec<(AppCandidate, LauncherRow)> {
        let applications = self.applications.iter().map(|application| {
            let candidate = AppCandidate {
                id: usage_id("app", &application.id),
                names: names(&application.name, &application.other_names),
            };
            let row = LauncherRow::Application {
                application: application.clone(),
            };
            (candidate, row)
        });

        let folders = self.folders.iter().map(|folder| {
            let candidate = AppCandidate {
                id: usage_id("folder", &folder.path),
                names: std::iter::once(folder.name.clone())
                    .chain(last_name(&folder.path))
                    .collect(),
            };
            let row = LauncherRow::Folder {
                folder: folder.clone(),
            };
            (candidate, row)
        });

        // OS の操作をプラグインが渡すアプリで、同じ操作を 2 つ並べない。
        let has_system_plugin = self.items.iter().any(|(id, _)| id == "system");
        let commands = SystemCommand::ALL
            .iter()
            .filter(|_| !has_system_plugin)
            .map(|&command| {
                let candidate = AppCandidate {
                    id: command.usage_id().to_string(),
                    names: command.names().iter().map(|n| n.to_string()).collect(),
                };
                (candidate, LauncherRow::Command { command })
            });

        let items = self.items.iter().flat_map(|(plugin_id, items)| {
            items.iter().map(move |item| {
                let candidate = AppCandidate {
                    id: usage_id(plugin_id, &item.id),
                    names: names(&item.name, &item.other_names),
                };
                let row = LauncherRow::Item {
                    plugin_id: plugin_id.clone(),
                    item: item.clone(),
                };
                (candidate, row)
            })
        });

        applications
            .chain(folders)
            .chain(commands)
            .chain(items)
            .collect()
    }

    fn confirm_entry(&mut self, entry: Entry, history: &History) -> LauncherOutcome {
        let clip = match entry.content {
            Content::Text { text } => Clip::Text(text),

            Content::Image { .. } => match history.image_data(entry.id) {
                Ok(png) => Clip::Image(png),
                Err(_) => {
                    self.confirmation_failure = Some(LauncherConfirmationFailure::ImageUnreadable);
                    return LauncherOutcome::Nothing;
                }
            },

            Content::Files { paths } => {
                let missing: Vec<String> = paths
                    .iter()
                    .filter(|path| is_missing(Path::new(path)))
                    .cloned()
                    .collect();
                if !missing.is_empty() {
                    self.confirmation_failure = Some(LauncherConfirmationFailure::FilesNotFound {
                        missing,
                        total: paths.len() as u32,
                    });
                    return LauncherOutcome::Nothing;
                }

                Clip::Files(paths)
            }
        };

        let content = clip.to_clipboard();
        self.pending = Some(Pending::MoveToFront(clip));

        LauncherOutcome::WriteClipboard { content }
    }
}

fn finished(action: LauncherAction) -> LauncherOutcome {
    LauncherOutcome::Finished {
        action: Some(action),
    }
}

fn record_opening(stores: &mut LauncherStores, id: &str, now: SystemTime) {
    if let Some(app_usage) = stores.app_usage.as_deref_mut() {
        // 記録できなくても、並びに効かないだけなので、確定する。
        let _ = app_usage.record(id, now);
    }
}

/// 開いた記録に使う識別子。プラグインが違えば、`id` が同じでも重ならない。
fn usage_id(plugin_id: &str, id: &str) -> String {
    format!("{plugin_id}:{id}")
}

fn names(name: &str, other_names: &[String]) -> Vec<String> {
    std::iter::once(name)
        .chain(other_names.iter().map(String::as_str))
        .map(str::to_string)
        .collect()
}

/// `path` の最後の名前。ドライブやボリュームの直下のように、名前の無いパスでは無い。
fn last_name(path: &str) -> Option<String> {
    Path::new(path)
        .file_name()
        .map(|name| name.to_string_lossy().into_owned())
}

fn calculation_rows(query: &str) -> Vec<LauncherRow> {
    let row = match calculate(query) {
        Ok(calculation) => LauncherRow::CalculationResult { calculation },
        Err(CalculationError::DivisionByZero) => LauncherRow::CalculationFailure {
            problem: CalculationProblem::DivisionByZero,
        },
        Err(CalculationError::OutOfRange) => LauncherRow::CalculationFailure {
            problem: CalculationProblem::OutOfRange,
        },
        Err(CalculationError::NotAnExpression) => return Vec::new(),
    };

    vec![row]
}

#[cfg(test)]
#[allow(non_snake_case)] // テストの名前の「OS」
mod tests {
    use std::path::PathBuf;
    use std::time::Duration;

    use tempfile::TempDir;

    use super::*;

    fn at(secs: u64) -> SystemTime {
        SystemTime::UNIX_EPOCH + Duration::from_secs(secs)
    }

    fn app(name: &str) -> LauncherApplication {
        app_with(name, &[])
    }

    fn app_with(name: &str, other_names: &[&str]) -> LauncherApplication {
        LauncherApplication {
            id: format!("/Applications/{}.app", other_names.first().unwrap_or(&name)),
            name: name.to_string(),
            other_names: other_names.iter().map(|n| n.to_string()).collect(),
        }
    }

    fn folder(name: &str, path: &str) -> LauncherFolder {
        LauncherFolder {
            path: path.to_string(),
            name: name.to_string(),
        }
    }

    /// `id` も名前も `name` の候補。
    fn item(name: &str) -> LauncherItem {
        LauncherItem {
            id: name.to_string(),
            name: name.to_string(),
            other_names: vec![],
            detail: None,
            icon: LauncherIcon::Symbol {
                name: "star".to_string(),
            },
        }
    }

    fn png(width: u8, height: u8) -> Vec<u8> {
        let mut png = b"\x89PNG\r\n\x1a\n\x00\x00\x00\x0dIHDR".to_vec();
        png.extend_from_slice(&[0, 0, 0, width, 0, 0, 0, height]);
        png
    }

    fn describe_entry(entry: &Entry) -> String {
        match &entry.content {
            Content::Text { text } => format!("entry:{text}"),
            Content::Image { width, height, .. } => format!("image:{width}x{height}"),
            Content::Files { paths } => format!("files:{}", paths.join(",")),
        }
    }

    fn describe(row: &LauncherRow) -> String {
        match row {
            LauncherRow::Keyword { keyword } => format!("keyword:{}", keyword.word),
            LauncherRow::Application { application } => format!("app:{}", application.name),
            LauncherRow::Folder { folder } => format!("folder:{}", folder.name),
            LauncherRow::Command { command } => format!("system:{command:?}"),
            LauncherRow::Item { plugin_id, item } => format!("{plugin_id}/{}", item.name),
            LauncherRow::HistoryEntry { entry } => describe_entry(entry),
            LauncherRow::SnippetEntry { snippet } => format!("snippet:{}", snippet.name),
            LauncherRow::OpenSnippetManager => "openSnippetManager".to_string(),
            LauncherRow::CalculationResult { calculation } => {
                format!("calculation:{}", calculation.value)
            }
            LauncherRow::CalculationFailure { problem } => {
                format!("calculationFailure:{problem:?}")
            }
        }
    }

    const NOW: u64 = 1_000_000;

    /// 捨てるときに消える保存先の履歴・スニペット・アプリを開いた記録と、それを使うランチャー。
    struct Fixture {
        dir: TempDir,
        history: History,
        snippets: Snippets,
        app_usage: AppUsage,
        has_snippets: bool,
        has_app_usage: bool,
        launcher: Launcher,
    }

    macro_rules! stores {
        ($fixture:expr) => {
            LauncherStores {
                history: &mut $fixture.history,
                snippets: $fixture.has_snippets.then_some(&$fixture.snippets),
                app_usage: $fixture.has_app_usage.then_some(&mut $fixture.app_usage),
            }
        };
    }

    struct Options<'a> {
        apps: Vec<LauncherApplication>,
        history: &'a [&'a str],
        snippets: &'a [(&'a str, &'a str)],
        has_snippets: bool,
        has_app_usage: bool,
    }

    impl Default for Options<'_> {
        fn default() -> Self {
            Self {
                apps: vec![],
                history: &[],
                snippets: &[],
                has_snippets: true,
                has_app_usage: true,
            }
        }
    }

    impl Fixture {
        fn new() -> Self {
            Self::with(Options::default())
        }

        fn apps(apps: Vec<LauncherApplication>) -> Self {
            Self::with(Options {
                apps,
                ..Options::default()
            })
        }

        /// `history` を先頭から順に追加した履歴で作る。後ろのものほど新しい。
        fn history(history: &[&str]) -> Self {
            Self::with(Options {
                history,
                ..Options::default()
            })
        }

        fn snippets(snippets: &[(&str, &str)]) -> Self {
            Self::with(Options {
                snippets,
                ..Options::default()
            })
        }

        fn with(options: Options) -> Self {
            let dir = tempfile::tempdir().unwrap();

            let mut history = History::open(dir.path().join("history.db")).unwrap();
            for (i, text) in options.history.iter().enumerate() {
                history.add(text.to_string(), at(i as u64)).unwrap();
            }

            let mut snippets = Snippets::open(dir.path().join("snippets.db")).unwrap();
            for (name, body) in options.snippets {
                snippets.add(name.to_string(), body.to_string()).unwrap();
            }

            let mut app_usage = AppUsage::open(dir.path().join("usage.db")).unwrap();

            let launcher = Launcher::new(
                &mut LauncherStores {
                    history: &mut history,
                    snippets: options.has_snippets.then_some(&snippets),
                    app_usage: options.has_app_usage.then_some(&mut app_usage),
                },
                at(NOW),
            );

            let mut fixture = Self {
                dir,
                history,
                snippets,
                app_usage,
                has_snippets: options.has_snippets,
                has_app_usage: options.has_app_usage,
                launcher,
            };
            fixture.launcher.set_applications(options.apps);
            fixture
        }

        fn state(&self) -> LauncherState {
            self.launcher.state()
        }

        fn set_items(&mut self, plugin_id: &str, names: &[&str]) {
            self.launcher.set_items(
                plugin_id.to_string(),
                names.iter().map(|name| item(name)).collect(),
            );
        }

        /// 一覧の行を、種類が分かる文字列にしたもの。
        fn shown(&self) -> Vec<String> {
            self.state().rows.iter().map(describe).collect()
        }

        fn selected(&self) -> Option<String> {
            let state = self.state();
            state
                .selected_index
                .map(|index| describe(&state.rows[index as usize]))
        }

        fn contents(&self) -> Vec<String> {
            self.history.entries().iter().map(describe_entry).collect()
        }

        fn open(&mut self) {
            self.launcher.open(&mut stores!(self), at(NOW));
        }

        fn set_query(&mut self, query: &str) {
            self.launcher
                .set_query(&mut stores!(self), query.to_string(), at(NOW));
        }

        fn confirm(&mut self) -> LauncherOutcome {
            self.launcher.confirm(&mut stores!(self), at(NOW))
        }

        /// 確定し、クリップボードに書くよう返されたら、書けたと伝える。書く内容と、最後の結果を返す。
        fn confirm_and_write(&mut self) -> (Option<ClipboardContent>, LauncherOutcome) {
            self.confirm_and_report(true)
        }

        /// 確定し、クリップボードに書くよう返されたら、`written` を伝える。
        fn confirm_and_report(
            &mut self,
            written: bool,
        ) -> (Option<ClipboardContent>, LauncherOutcome) {
            match self.confirm() {
                LauncherOutcome::WriteClipboard { content } => {
                    let outcome =
                        self.launcher
                            .complete_confirmation(&mut stores!(self), written, at(NOW));
                    (Some(content), outcome)
                }
                outcome => (None, outcome),
            }
        }

        fn leave_mode(&mut self) -> bool {
            self.launcher.leave_mode(&mut stores!(self), at(NOW))
        }

        /// 最初の状態から、キーワードで履歴の一覧に入る。
        fn enter_history(&mut self) {
            self.open();
            self.set_query("cb");
            self.confirm();
        }

        /// 最初の状態から、キーワードでスニペットの一覧に入る。
        fn enter_snippets(&mut self) {
            self.open();
            self.set_query("sp");
            self.confirm();
        }

        /// 保存先と一緒に消えるフォルダの中の、`name` のパス。ファイルは作らない。
        fn path_of(&self, name: &str) -> String {
            let path: PathBuf = self.dir.path().join(name);
            path.to_str().unwrap().to_string()
        }

        fn create_file(&self, name: &str) -> String {
            std::fs::write(self.path_of(name), "").unwrap();
            self.path_of(name)
        }
    }

    fn finished(action: Option<LauncherAction>) -> LauncherOutcome {
        LauncherOutcome::Finished { action }
    }

    fn paste() -> LauncherOutcome {
        finished(Some(LauncherAction::PasteClipboard))
    }

    fn text(text: &str, excluded_from_history: bool) -> Option<ClipboardContent> {
        Some(ClipboardContent::Text {
            text: text.to_string(),
            excluded_from_history,
        })
    }

    // 最初の状態

    #[test]
    fn 開くと_最初の状態で_アプリは並ばず_キーワードが並ぶ() {
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Notes")],
            history: &["a"],
            ..Options::default()
        });

        fixture.open();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Root);
        assert_eq!(state.query, "");
        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
        assert_eq!(fixture.selected().as_deref(), Some("keyword:cb"));
        assert_eq!(state.empty_reason, None);
    }

    #[test]
    fn 文字を打つと_アプリが名前で絞られ_先頭が選ばれる() {
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Calculator"), app("Calendar"), app("Notes")],
            snippets: &[("Call", "calling")],
            ..Options::default()
        });
        fixture.open();

        fixture.set_query("CAL");

        assert_eq!(fixture.state().query, "CAL");
        assert_eq!(fixture.shown(), ["app:Calculator", "app:Calendar"]);
        assert_eq!(fixture.selected().as_deref(), Some("app:Calculator"));
    }

    #[test]
    fn アプリは_表示される名前でも_ほかの名前でも一致する() {
        let mut fixture = Fixture::apps(vec![
            app_with("カレンダー", &["Calendar"]),
            app_with("メモ", &["Notes"]),
        ]);
        fixture.open();

        fixture.set_query("カレ");
        assert_eq!(fixture.shown(), ["app:カレンダー"]);

        fixture.set_query("calen");
        assert_eq!(fixture.shown(), ["app:カレンダー"]);
    }

    #[test]
    fn アプリは_日本語の名前でも絞られる() {
        let mut fixture = Fixture::apps(vec![app("メモ帳"), app("電卓")]);
        fixture.open();

        fixture.set_query("メモ");

        assert_eq!(fixture.shown(), ["app:メモ帳"]);
    }

    #[test]
    fn アプリは_一致の強い順に並ぶ() {
        let mut fixture = Fixture::apps(vec![
            app("Console"),
            app("Visual Studio Code"),
            app("Xcode"),
        ]);
        fixture.open();

        fixture.set_query("code");

        assert_eq!(fixture.shown(), ["app:Visual Studio Code", "app:Xcode"]);
    }

    #[test]
    fn 入力を消すと_アプリは並ばず_キーワードに戻る() {
        let mut fixture = Fixture::apps(vec![app("Notes")]);
        fixture.open();
        fixture.set_query("no");

        fixture.set_query("");

        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn 一致するアプリが無いときは_一致が無いことが分かる() {
        let mut fixture = Fixture::apps(vec![app("Notes")]);
        fixture.open();

        fixture.set_query("zzz");

        let state = fixture.state();
        assert!(state.rows.is_empty());
        assert_eq!(state.selected_index, None);
        assert_eq!(state.empty_reason, Some(LauncherEmptyReason::NoMatch));
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn 絞り込みは_そのときのアプリの一覧で行う() {
        let mut fixture = Fixture::apps(vec![app("Notes")]);
        fixture.open();
        fixture.set_query("no");

        fixture
            .launcher
            .set_applications(vec![app("Notes"), app("Notion")]);
        assert_eq!(fixture.shown(), ["app:Notes"]);
        fixture.set_query("not");

        assert_eq!(fixture.shown(), ["app:Notes", "app:Notion"]);
    }

    #[test]
    fn 行の選択は_上下で動き_端では止まる() {
        let mut fixture = Fixture::apps(vec![app("Notability"), app("Notes"), app("Notion")]);
        fixture.open();
        fixture.set_query("not");

        fixture.launcher.select_previous();
        assert_eq!(fixture.selected().as_deref(), Some("app:Notability"));

        fixture.launcher.select_next();
        fixture.launcher.select_next();
        fixture.launcher.select_next();
        assert_eq!(fixture.selected().as_deref(), Some("app:Notion"));

        fixture.launcher.select(1);
        assert_eq!(fixture.selected().as_deref(), Some("app:Notes"));

        fixture.launcher.select(3);
        assert_eq!(fixture.selected().as_deref(), Some("app:Notes"));
    }

    #[test]
    fn アプリを確定すると_そのアプリを開くことになる() {
        let notes = app("Notes");
        let mut fixture = Fixture::apps(vec![app("Notability"), notes.clone()]);
        fixture.open();
        fixture.set_query("not");
        fixture.launcher.select_next();

        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::OpenApplication { application: notes }))
        );
    }

    #[test]
    fn 開いたアプリは_次から上に並ぶ() {
        let mut fixture = Fixture::apps(vec![
            app("Console"),
            app("Visual Studio Code"),
            app("Xcode"),
        ]);
        fixture.open();
        fixture.set_query("co");
        assert_eq!(
            fixture.shown(),
            ["app:Console", "app:Visual Studio Code", "app:Xcode"]
        );

        fixture.launcher.select_next();
        fixture.confirm();
        fixture.open();
        fixture.set_query("co");

        assert_eq!(
            fixture.shown(),
            ["app:Visual Studio Code", "app:Console", "app:Xcode"]
        );
        assert_eq!(
            fixture.selected().as_deref(),
            Some("app:Visual Studio Code")
        );
    }

    #[test]
    fn 選んだだけで確定しなければ_並びは変わらない() {
        let mut fixture = Fixture::apps(vec![app("Notes"), app("Notion")]);
        fixture.open();
        fixture.set_query("no");
        fixture.launcher.select_next();

        fixture.open();
        fixture.set_query("no");

        assert_eq!(fixture.shown(), ["app:Notes", "app:Notion"]);
    }

    #[test]
    fn 開いた記録を使えないときも_アプリは名前で並び_開ける() {
        let notes = app_with("Notes", &["Memo"]);
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Emacs"), notes.clone()],
            has_app_usage: false,
            ..Options::default()
        });

        for _ in 0..2 {
            fixture.open();
            fixture.set_query("m");

            assert_eq!(
                fixture.shown(),
                ["app:Notes", "system:ToggleMute", "app:Emacs"]
            );
            assert_eq!(
                fixture.confirm(),
                finished(Some(LauncherAction::OpenApplication {
                    application: notes.clone()
                }))
            );
        }
    }

    // 開くフォルダ

    #[test]
    fn フォルダは_名前に一致すると_アプリとOS_の操作と並ぶ() {
        let mut fixture = Fixture::apps(vec![app("Downie")]);
        fixture
            .launcher
            .set_folders(vec![folder("Downloads", "/Users/someone/Downloads")]);
        fixture.open();

        fixture.set_query("dow");

        assert_eq!(
            fixture.shown(),
            ["app:Downie", "folder:Downloads", "system:ShutDown"]
        );
    }

    #[test]
    fn フォルダは_見せる名前でも_パスの最後の名前でも一致する() {
        let mut fixture = Fixture::new();
        fixture
            .launcher
            .set_folders(vec![folder("ダウンロード", "/Users/someone/Downloads")]);
        fixture.open();

        fixture.set_query("ダウンロ");
        assert_eq!(fixture.shown(), ["folder:ダウンロード"]);

        fixture.set_query("downloads");
        assert_eq!(fixture.shown(), ["folder:ダウンロード"]);
    }

    #[test]
    fn 入力が空のときは_フォルダは並ばない() {
        let mut fixture = Fixture::new();
        fixture
            .launcher
            .set_folders(vec![folder("Downloads", "/Users/someone/Downloads")]);
        fixture.open();

        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn フォルダを確定すると_閉じてそのフォルダを開くことになる() {
        let downloads = folder("Downloads", "/Users/someone/Downloads");
        let mut fixture = Fixture::new();
        fixture.launcher.set_folders(vec![downloads.clone()]);
        fixture.open();
        fixture.set_query("downl");

        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::OpenFolder { folder: downloads }))
        );
    }

    #[test]
    fn 開いたフォルダは_次から上に並ぶ() {
        let mut fixture = Fixture::apps(vec![app("Downie")]);
        fixture
            .launcher
            .set_folders(vec![folder("Downloads", "/Users/someone/Downloads")]);
        fixture.open();
        fixture.set_query("dow");
        fixture.launcher.select_next();
        fixture.confirm();

        fixture.open();
        fixture.set_query("dow");

        assert_eq!(
            fixture.shown(),
            ["folder:Downloads", "app:Downie", "system:ShutDown"]
        );
    }

    #[test]
    fn フォルダを開いた記録は_同じパスのアプリの並びに効かない() {
        let tools = LauncherApplication {
            id: "/Users/someone/Tools".to_string(),
            name: "Tools".to_string(),
            other_names: vec![],
        };
        let mut fixture = Fixture::apps(vec![tools]);
        fixture
            .launcher
            .set_folders(vec![folder("Tools", "/Users/someone/Tools")]);
        fixture.open();
        fixture.set_query("tools");
        assert_eq!(fixture.shown(), ["app:Tools", "folder:Tools"]);

        fixture.launcher.select_next();
        fixture.confirm();
        fixture.open();
        fixture.set_query("tools");

        assert_eq!(fixture.shown(), ["folder:Tools", "app:Tools"]);
    }

    #[test]
    fn 開いた記録を使えないときも_フォルダは名前で並び_開ける() {
        let downloads = folder("Downloads", "/Users/someone/Downloads");
        let mut fixture = Fixture::with(Options {
            has_app_usage: false,
            ..Options::default()
        });
        fixture.launcher.set_folders(vec![downloads.clone()]);
        fixture.open();
        fixture.set_query("downl");

        assert_eq!(fixture.shown(), ["folder:Downloads"]);
        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::OpenFolder { folder: downloads }))
        );
    }

    // プラグインの候補

    #[test]
    fn 渡した候補は_名前でも_ほかの名前でも一致する() {
        let mut fixture = Fixture::new();
        fixture.launcher.set_items(
            "folder".to_string(),
            vec![LauncherItem {
                other_names: vec!["Downloads".to_string()],
                ..item("ダウンロード")
            }],
        );
        fixture.open();

        fixture.set_query("ダウンロ");
        assert_eq!(fixture.shown(), ["folder/ダウンロード"]);

        fixture.set_query("downl");
        assert_eq!(fixture.shown(), ["folder/ダウンロード"]);
    }

    #[test]
    fn 複数のプラグインの候補は_一致の強い順に_1_つの並びになる() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Xcode", "Visual Studio Code"]);
        fixture.set_items("two", &["Codex"]);
        fixture.open();

        fixture.set_query("code");

        assert_eq!(
            fixture.shown(),
            ["two/Codex", "one/Visual Studio Code", "one/Xcode"]
        );
    }

    #[test]
    fn 同じ強さで一致した候補は_プラグインを最初に渡した順に並び_渡し直しても変わらない() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &[]);
        fixture.set_items("two", &["Notes"]);
        fixture.set_items("one", &["Notes"]);
        fixture.open();

        fixture.set_query("notes");

        assert_eq!(fixture.shown(), ["one/Notes", "two/Notes"]);
    }

    #[test]
    fn 候補を渡し直すと_そのプラグインの候補だけが_次の入力から入れ替わる() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Notes"]);
        fixture.set_items("two", &["Notion"]);
        fixture.open();
        fixture.set_query("no");

        fixture.set_items("one", &["Nova"]);
        assert_eq!(fixture.shown(), ["one/Notes", "two/Notion"]);
        fixture.set_query("no");

        assert_eq!(fixture.shown(), ["one/Nova", "two/Notion"]);
    }

    #[test]
    fn 入力が空のときは_候補は並ばない() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Notes"]);

        fixture.open();

        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn 候補を確定すると_閉じて_渡したプラグインに実行させることになる() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Notes"]);
        fixture.set_items("two", &["Notion"]);
        fixture.open();
        fixture.set_query("no");
        fixture.launcher.select_next();

        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::Run {
                plugin_id: "two".to_string(),
                item: item("Notion")
            }))
        );
    }

    #[test]
    fn 確定した候補は_次から上に並び_別のプラグインの同じ識別子の候補には効かない() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Notes"]);
        fixture.set_items("two", &["Nova", "Notes"]);
        fixture.open();
        fixture.set_query("no");
        assert_eq!(fixture.shown(), ["one/Notes", "two/Nova", "two/Notes"]);
        fixture.launcher.select(2);
        fixture.confirm();

        fixture.open();
        fixture.set_query("no");

        assert_eq!(fixture.shown(), ["two/Notes", "one/Notes", "two/Nova"]);
    }

    #[test]
    fn 開いた記録を使えないときも_候補は名前で並び_実行できる() {
        let mut fixture = Fixture::with(Options {
            has_app_usage: false,
            ..Options::default()
        });
        fixture.set_items("one", &["Notes"]);
        fixture.open();
        fixture.set_query("no");

        assert_eq!(fixture.shown(), ["one/Notes"]);
        assert!(matches!(
            fixture.confirm(),
            LauncherOutcome::Finished { action: Some(_) }
        ));
    }

    #[test]
    fn アプリ_フォルダ_OS_の操作を開いた記録は_同じものをプラグインの候補にしても効く() {
        let mut fixture = Fixture::apps(vec![app("Sleep Cycle")]);
        fixture
            .launcher
            .set_folders(vec![folder("Sleeping", "/Users/someone/Sleeping")]);
        for (query, times) in [("sleep cycle", 1), ("sleeping", 2), ("スリープ", 3)] {
            for _ in 0..times {
                fixture.open();
                fixture.set_query(query);
                fixture.confirm();
            }
        }
        fixture.launcher.set_applications(vec![]);
        fixture.launcher.set_folders(vec![]);

        let with_id = |id: &str, name: &str| LauncherItem {
            id: id.to_string(),
            ..item(name)
        };
        fixture.launcher.set_items(
            "app".to_string(),
            vec![with_id("/Applications/Sleep Cycle.app", "Sleep Cycle")],
        );
        fixture.launcher.set_items(
            "folder".to_string(),
            vec![with_id("/Users/someone/Sleeping", "Sleeping")],
        );
        fixture
            .launcher
            .set_items("system".to_string(), vec![with_id("sleep", "Sleep")]);
        fixture.open();
        fixture.set_query("sleep");

        assert_eq!(
            fixture.shown(),
            ["system/Sleep", "folder/Sleeping", "app/Sleep Cycle"]
        );
    }

    #[test]
    fn 候補を確定して閉じると_次に出したとき_その入力が残る() {
        let mut fixture = Fixture::new();
        fixture.set_items("one", &["Notes"]);
        fixture.open();
        fixture.set_query("no");
        fixture.confirm();

        fixture.open();

        assert_eq!(fixture.state().query, "no");
        assert_eq!(fixture.selected().as_deref(), Some("one/Notes"));
    }

    // OS の操作

    #[test]
    fn OS_の操作は_名前に一致するとアプリと並ぶ() {
        let mut fixture = Fixture::apps(vec![app("Sleep Cycle"), app("Notes")]);
        fixture.open();

        fixture.set_query("スリ");
        assert_eq!(fixture.shown(), ["system:Sleep"]);

        fixture.set_query("sleep");
        assert_eq!(fixture.shown(), ["app:Sleep Cycle", "system:Sleep"]);
    }

    #[test]
    fn OS_の操作は_日本語の名前でも英語の名前でも一致する() {
        use SystemCommand::*;
        let cases = [
            ("再起動", Restart),
            ("restart", Restart),
            ("シャット", ShutDown),
            ("shut down", ShutDown),
            ("shutdown", ShutDown),
            ("ログアウト", LogOut),
            ("log out", LogOut),
            ("logout", LogOut),
            ("サインアウト", LogOut),
            ("sign out", LogOut),
            ("ロック", LockScreen),
            ("画面をロック", LockScreen),
            ("lock", LockScreen),
            ("ミュート", ToggleMute),
            ("mute", ToggleMute),
            ("unmute", ToggleMute),
        ];
        let mut fixture = Fixture::new();

        for (query, command) in cases {
            fixture.open();
            fixture.set_query(query);

            assert_eq!(fixture.shown(), [format!("system:{command:?}")], "{query}");
        }
    }

    #[test]
    fn 入力が空のときは_OS_の操作は並ばない() {
        let mut fixture = Fixture::new();

        fixture.open();

        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn OS_の操作を確定すると_閉じてその操作を行うことになる() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("sleep");

        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::Perform {
                command: SystemCommand::Sleep
            }))
        );
    }

    #[test]
    fn 確定した_OS_の操作は_次から上に並ぶ() {
        let mut fixture = Fixture::apps(vec![app("Sleep Cycle")]);
        fixture.open();
        fixture.set_query("sl");
        assert_eq!(fixture.shown(), ["app:Sleep Cycle", "system:Sleep"]);

        fixture.launcher.select_next();
        fixture.confirm();
        fixture.open();
        fixture.set_query("sl");

        assert_eq!(fixture.shown(), ["system:Sleep", "app:Sleep Cycle"]);
    }

    #[test]
    fn 開いた記録を使えないときも_OS_の操作は名前で並び_行える() {
        let mut fixture = Fixture::with(Options {
            has_app_usage: false,
            ..Options::default()
        });
        fixture.open();

        fixture.set_query("sleep");

        assert_eq!(fixture.shown(), ["system:Sleep"]);
        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::Perform {
                command: SystemCommand::Sleep
            }))
        );
    }

    // キーワード

    #[test]
    fn キーワードを打つと_キーワードがアプリより上に並ぶ() {
        let mut fixture = Fixture::apps(vec![app("CB Radio")]);
        fixture.open();

        fixture.set_query("cb");
        assert_eq!(fixture.shown(), ["keyword:cb", "app:CB Radio"]);
        assert_eq!(fixture.selected().as_deref(), Some("keyword:cb"));

        fixture.set_query(" CB ");
        assert_eq!(fixture.shown(), ["keyword:cb", "app:CB Radio"]);
    }

    #[test]
    fn キーワードの途中までや_続きのある入力では_キーワードは並ばない() {
        let mut fixture = Fixture::apps(vec![app("CB Radio")]);
        fixture.open();

        fixture.set_query("c");
        assert_eq!(fixture.shown(), ["app:CB Radio", "system:LockScreen"]);

        fixture.set_query("cb r");
        assert_eq!(fixture.shown(), ["app:CB Radio"]);
    }

    #[test]
    fn キーワードを確定すると_履歴の一覧に切り替わり_入力は空になる() {
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Notes")],
            history: &["a", "b"],
            ..Options::default()
        });
        fixture.open();
        fixture.set_query("cb");

        assert_eq!(fixture.confirm(), LauncherOutcome::EnteredMode);

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::History);
        assert_eq!(state.query, "");
        assert_eq!(fixture.shown(), ["entry:b", "entry:a"]);
        assert_eq!(fixture.selected().as_deref(), Some("entry:b"));
    }

    #[test]
    fn 何も打たずに並んだキーワードを確定しても_履歴の一覧に切り替わる() {
        let mut fixture = Fixture::history(&["a"]);
        fixture.open();

        assert_eq!(fixture.confirm(), LauncherOutcome::EnteredMode);

        assert_eq!(fixture.state().mode, LauncherMode::History);
    }

    // 式の計算

    #[test]
    fn 式を打つと_結果が先頭に並び_アプリがその下に並ぶ() {
        let mut fixture = Fixture::apps(vec![app("1+1 Math"), app("Notes")]);
        fixture.open();

        fixture.set_query("1+1");

        assert_eq!(fixture.shown(), ["calculation:2", "app:1+1 Math"]);
        assert_eq!(fixture.selected().as_deref(), Some("calculation:2"));
        assert_eq!(fixture.state().empty_reason, None);
    }

    #[test]
    fn 数だけの入力や_途中の式では_結果は並ばない() {
        let mut fixture = Fixture::apps(vec![app("42 Notes")]);
        fixture.open();

        fixture.set_query("42");
        assert_eq!(fixture.shown(), ["app:42 Notes"]);

        fixture.set_query("1 +");
        assert!(fixture.shown().is_empty());
        assert_eq!(
            fixture.state().empty_reason,
            Some(LauncherEmptyReason::NoMatch)
        );
    }

    #[test]
    fn 結果を確定すると_桁区切りの無い数がクリップボードに入り_閉じるだけになる() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("1000 * 1.2345");

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(written, text("1234.5", false));
        assert_eq!(outcome, finished(None));
    }

    #[test]
    fn 結果をクリップボードに入れられないときは_確定しない() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("1+1");

        let (written, outcome) = fixture.confirm_and_report(false);

        assert!(written.is_some());
        assert_eq!(outcome, LauncherOutcome::Nothing);
        assert_eq!(fixture.selected().as_deref(), Some("calculation:2"));
    }

    #[test]
    fn _0_で割る式は_結果の代わりに_割れないことが並び_確定できない() {
        let mut fixture = Fixture::new();
        fixture.open();

        fixture.set_query("1 / 0");

        assert_eq!(fixture.shown(), ["calculationFailure:DivisionByZero"]);
        assert_eq!(fixture.state().empty_reason, None);
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn 扱える範囲を超える式は_結果の代わりに_超えていることが並ぶ() {
        let mut fixture = Fixture::new();
        fixture.open();

        fixture.set_query("99999999999999999999 * 99999999999999999999");

        assert_eq!(fixture.shown(), ["calculationFailure:OutOfRange"]);
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn 履歴の一覧では_式を計算しない() {
        let mut fixture = Fixture::history(&["1+1", "a"]);
        fixture.enter_history();

        fixture.set_query("1+1");

        assert_eq!(fixture.shown(), ["entry:1+1"]);
    }

    // 履歴の一覧

    #[test]
    fn 履歴の一覧では_入力で履歴が絞られ_アプリもキーワードも並ばない() {
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Apple Music")],
            history: &["apple pie", "banana", "cb", "pineapple"],
            ..Options::default()
        });
        fixture.enter_history();

        fixture.set_query("APPLE");
        assert_eq!(fixture.shown(), ["entry:pineapple", "entry:apple pie"]);
        assert_eq!(fixture.selected().as_deref(), Some("entry:pineapple"));

        fixture.set_query("cb");
        assert_eq!(fixture.shown(), ["entry:cb"]);
    }

    #[test]
    fn 検索語を消すと_全件に戻る() {
        let mut fixture = Fixture::history(&["apple", "banana"]);
        fixture.enter_history();
        fixture.set_query("apple");

        fixture.set_query("");

        assert_eq!(fixture.shown(), ["entry:banana", "entry:apple"]);
    }

    #[test]
    fn 履歴の項目を確定すると_クリップボードに入り_履歴の先頭に移り_貼り付けることになる() {
        let mut fixture = Fixture::history(&["a", "b", "c"]);
        fixture.enter_history();
        fixture.launcher.select_next();
        fixture.launcher.select_next();

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(written, text("a", false));
        assert_eq!(outcome, paste());
        assert_eq!(fixture.contents(), ["entry:a", "entry:c", "entry:b"]);
    }

    #[test]
    fn 確定した項目は_識別子を保ったまま履歴の先頭に移る() {
        let mut fixture = Fixture::history(&["a", "b", "c"]);
        let id_of_a = fixture.history.entries()[2].id;
        fixture.enter_history();
        fixture.launcher.select(2);

        fixture.confirm_and_write();

        assert_eq!(fixture.history.entries()[0].id, id_of_a);
    }

    #[test]
    fn 絞り込んだ一覧で確定しても_選んだ項目が先頭に移る() {
        let mut fixture = Fixture::history(&["apple pie", "banana", "pineapple"]);
        fixture.enter_history();
        fixture.set_query("apple");
        fixture.launcher.select_next();

        let (written, _) = fixture.confirm_and_write();

        assert_eq!(written, text("apple pie", false));
        assert_eq!(
            fixture.contents(),
            ["entry:apple pie", "entry:pineapple", "entry:banana"]
        );
    }

    #[test]
    fn 書けたと伝えるまでは_履歴は変わらない() {
        let mut fixture = Fixture::history(&["a", "b"]);
        fixture.enter_history();
        fixture.launcher.select_next();

        assert!(matches!(
            fixture.confirm(),
            LauncherOutcome::WriteClipboard { .. }
        ));

        assert_eq!(fixture.contents(), ["entry:b", "entry:a"]);
    }

    #[test]
    fn クリップボードに入れられないときは_確定せず_履歴も変わらない() {
        let mut fixture = Fixture::history(&["a", "b"]);
        fixture.enter_history();
        fixture.launcher.select_next();

        let (_, outcome) = fixture.confirm_and_report(false);

        assert_eq!(outcome, LauncherOutcome::Nothing);
        assert_eq!(fixture.contents(), ["entry:b", "entry:a"]);
        assert_eq!(fixture.selected().as_deref(), Some("entry:a"));
    }

    #[test]
    fn 確定を返していないときに書けたと伝えても_何も起きない() {
        let mut fixture = Fixture::history(&["a", "b"]);
        fixture.enter_history();
        fixture.confirm();
        fixture.launcher.select_next();

        let outcome = fixture
            .launcher
            .complete_confirmation(&mut stores!(fixture), true, at(NOW));

        assert_eq!(outcome, LauncherOutcome::Nothing);
        assert_eq!(fixture.contents(), ["entry:b", "entry:a"]);
    }

    #[test]
    fn 履歴の一覧は_履歴が空のとき_空であることが分かる() {
        let mut fixture = Fixture::new();
        fixture.enter_history();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::History);
        assert!(state.rows.is_empty());
        assert_eq!(state.empty_reason, Some(LauncherEmptyReason::NoItems));

        fixture.set_query("a");
        assert_eq!(
            fixture.state().empty_reason,
            Some(LauncherEmptyReason::NoItems)
        );
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn 履歴の検索に一致する項目が無いときは_一致が無いことが分かる() {
        let mut fixture = Fixture::history(&["apple"]);
        fixture.enter_history();

        fixture.set_query("cherry");

        assert!(fixture.shown().is_empty());
        assert_eq!(
            fixture.state().empty_reason,
            Some(LauncherEmptyReason::NoMatch)
        );
    }

    #[test]
    fn 項目が無い間は_上下も確定も何もしない() {
        let mut fixture = Fixture::history(&["apple"]);
        fixture.enter_history();
        fixture.set_query("cherry");

        fixture.launcher.select_next();
        fixture.launcher.select_previous();

        assert_eq!(fixture.state().selected_index, None);
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
        assert_eq!(fixture.contents(), ["entry:apple"]);
    }

    // 履歴の画像とファイル

    #[test]
    fn 画像を確定すると_同じデータの画像がクリップボードに入り_先頭に移る() {
        let mut fixture = Fixture::new();
        fixture.history.add_image(png(3, 2), at(1)).unwrap();
        fixture.history.add("a".to_string(), at(2)).unwrap();
        fixture.enter_history();
        assert_eq!(fixture.shown(), ["entry:a", "image:3x2"]);
        fixture.launcher.select_next();

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(written, Some(ClipboardContent::Image { png: png(3, 2) }));
        assert_eq!(outcome, paste());
        assert_eq!(fixture.contents(), ["image:3x2", "entry:a"]);
        assert_eq!(fixture.state().confirmation_failure, None);
    }

    #[test]
    fn ファイルを確定すると_ファイルとしてクリップボードに入り_先頭に移る() {
        let mut fixture = Fixture::new();
        std::fs::create_dir(fixture.path_of("folder")).unwrap();
        let paths = vec![
            fixture.create_file("メモ #1.txt"),
            fixture.path_of("folder"),
        ];
        fixture.history.add_files(paths.clone(), at(1)).unwrap();
        fixture.history.add("a".to_string(), at(2)).unwrap();
        fixture.enter_history();
        fixture.launcher.select_next();

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(
            written,
            Some(ClipboardContent::Files {
                paths: paths.clone()
            })
        );
        assert_eq!(outcome, paste());
        assert_eq!(
            fixture.contents(),
            [format!("files:{}", paths.join(",")), "entry:a".to_string()]
        );
    }

    #[cfg(unix)]
    #[test]
    fn フォルダと_リンク先の無いリンクは_あるものとして確定できる() {
        let mut fixture = Fixture::new();
        let paths = vec![fixture.path_of("folder"), fixture.path_of("link")];
        std::fs::create_dir(&paths[0]).unwrap();
        std::os::unix::fs::symlink(fixture.path_of("nothing"), &paths[1]).unwrap();
        fixture.history.add_files(paths.clone(), at(1)).unwrap();
        fixture.enter_history();

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(written, Some(ClipboardContent::Files { paths }));
        assert_eq!(outcome, paste());
    }

    #[test]
    fn 無いファイルがあるときは_一部だけでも確定せず_理由が分かり_何も変わらない() {
        let mut fixture = Fixture::new();
        let file = fixture.create_file("a.txt");
        let paths = vec![
            file.clone(),
            fixture.path_of("b.txt"),
            Path::new(&fixture.path_of("nothing"))
                .join("c.txt")
                .to_str()
                .unwrap()
                .to_string(),
            Path::new(&file).join("d.txt").to_str().unwrap().to_string(),
        ];
        fixture.history.add_files(paths.clone(), at(1)).unwrap();
        fixture.history.add("a".to_string(), at(2)).unwrap();
        let before = fixture.contents();
        fixture.enter_history();
        fixture.launcher.select_next();

        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);

        let state = fixture.state();
        assert_eq!(
            state.confirmation_failure,
            Some(LauncherConfirmationFailure::FilesNotFound {
                missing: paths[1..].to_vec(),
                total: 4
            })
        );
        assert_eq!(fixture.contents(), before);
        assert_eq!(state.mode, LauncherMode::History);
    }

    #[test]
    fn 画像のデータを読めないときは_確定せず_理由が分かる() {
        let mut fixture = Fixture::new();
        fixture.history.add_image(png(3, 2), at(1)).unwrap();
        fixture.enter_history();

        fixture.history.clear().unwrap();

        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
        assert_eq!(
            fixture.state().confirmation_failure,
            Some(LauncherConfirmationFailure::ImageUnreadable)
        );
    }

    #[test]
    fn 確定できない理由は_選択か入力を変えるか_出し直すと消える() {
        let mut fixture = Fixture::new();
        fixture.history.add("a".to_string(), at(1)).unwrap();
        fixture
            .history
            .add_files(vec![fixture.path_of("nothing.txt")], at(2))
            .unwrap();

        let fail_to_confirm = |fixture: &mut Fixture| {
            fixture.enter_history();
            fixture.confirm();
            assert!(fixture.state().confirmation_failure.is_some());
        };

        fail_to_confirm(&mut fixture);
        fixture.launcher.select_next();
        assert_eq!(fixture.state().confirmation_failure, None);

        fail_to_confirm(&mut fixture);
        fixture.set_query("a");
        assert_eq!(fixture.state().confirmation_failure, None);

        fail_to_confirm(&mut fixture);
        fixture.open();
        assert_eq!(fixture.state().confirmation_failure, None);
    }

    // スニペットの一覧

    #[test]
    fn sp_を確定すると_スニペットの一覧に切り替わり_名前の順に並ぶ() {
        let mut fixture = Fixture::with(Options {
            apps: vec![app("Spotify")],
            history: &["a"],
            snippets: &[("挨拶", "こんにちは"), ("Address", "東京都")],
            ..Options::default()
        });
        fixture.open();

        fixture.set_query("sp");
        assert_eq!(fixture.shown(), ["keyword:sp", "app:Spotify"]);
        assert_eq!(fixture.confirm(), LauncherOutcome::EnteredMode);

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Snippets);
        assert_eq!(state.query, "");
        assert_eq!(fixture.shown(), ["snippet:Address", "snippet:挨拶"]);
        assert_eq!(fixture.selected().as_deref(), Some("snippet:Address"));
        assert_eq!(state.empty_reason, None);
    }

    #[test]
    fn スニペットの一覧では_名前と本文で絞られる() {
        let mut fixture = Fixture::snippets(&[
            ("住所", "東京都渋谷区"),
            ("会社の住所", "東京都港区"),
            ("1+1", "式"),
            ("mail", "a@example.com"),
            ("署名", "Mail: b@example.com"),
        ]);
        fixture.enter_snippets();

        fixture.set_query("住所 渋谷");
        assert_eq!(fixture.shown(), ["snippet:住所"]);

        fixture.set_query("1+1");
        assert_eq!(fixture.shown(), ["snippet:1+1"]);

        fixture.set_query("MAIL");
        assert_eq!(fixture.shown(), ["snippet:mail", "snippet:署名"]);

        fixture.set_query("大阪");
        assert!(fixture.shown().is_empty());
        assert_eq!(
            fixture.state().empty_reason,
            Some(LauncherEmptyReason::NoMatch)
        );
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn スニペットを確定すると_本文が履歴に残さない印つきでクリップボードに入り_貼り付けることになる()
     {
        let mut fixture = Fixture::with(Options {
            history: &["h"],
            snippets: &[("a", "1"), ("b", "2\r\n\t3\n")],
            ..Options::default()
        });
        fixture.enter_snippets();
        fixture.launcher.select_next();

        let (written, outcome) = fixture.confirm_and_write();

        assert_eq!(written, text("2\r\n\t3\n", true));
        assert_eq!(outcome, paste());
        assert_eq!(fixture.contents(), ["entry:h"]);
    }

    #[test]
    fn 本文をクリップボードに入れられないときは_確定しない() {
        let mut fixture = Fixture::snippets(&[("a", "1")]);
        fixture.enter_snippets();

        let (_, outcome) = fixture.confirm_and_report(false);

        assert_eq!(outcome, LauncherOutcome::Nothing);
        assert_eq!(fixture.selected().as_deref(), Some("snippet:a"));
    }

    #[test]
    fn スニペットが無いときは_管理を開く行だけが並び_確定すると管理を開くことになる() {
        let mut fixture = Fixture::new();
        fixture.enter_snippets();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Snippets);
        assert_eq!(fixture.shown(), ["openSnippetManager"]);
        assert_eq!(state.empty_reason, None);

        fixture.set_query("a");
        assert_eq!(fixture.shown(), ["openSnippetManager"]);

        assert_eq!(
            fixture.confirm(),
            finished(Some(LauncherAction::OpenSnippetManager))
        );
    }

    #[test]
    fn スニペットを開けなかったときは_一覧に入れるが_使えないことが分かる() {
        let mut fixture = Fixture::with(Options {
            has_snippets: false,
            ..Options::default()
        });
        fixture.open();
        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);

        fixture.enter_snippets();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Snippets);
        assert!(state.rows.is_empty());
        assert_eq!(state.empty_reason, Some(LauncherEmptyReason::Unavailable));

        fixture.set_query("a");
        assert_eq!(
            fixture.state().empty_reason,
            Some(LauncherEmptyReason::Unavailable)
        );
        assert_eq!(fixture.confirm(), LauncherOutcome::Nothing);
    }

    #[test]
    fn スニペットの一覧で_入力が空のときに戻ると_最初の状態になる() {
        let mut fixture = Fixture::snippets(&[("挨拶", "こんにちは")]);
        fixture.enter_snippets();

        fixture.set_query("挨");
        assert!(!fixture.leave_mode());

        fixture.set_query("");
        assert!(fixture.leave_mode());
        assert_eq!(fixture.state().mode, LauncherMode::Root);
    }

    #[test]
    fn 入り直したスニペットの一覧には_その間に変えた内容が並ぶ() {
        let mut fixture = Fixture::snippets(&[("挨拶", "こんにちは")]);
        fixture.enter_snippets();

        let added = fixture
            .snippets
            .add("住所".to_string(), "東京都".to_string())
            .unwrap();
        fixture.enter_snippets();
        assert_eq!(fixture.shown(), ["snippet:住所", "snippet:挨拶"]);

        fixture.snippets.remove(added.id).unwrap();
        fixture.set_query("");
        assert_eq!(fixture.shown(), ["snippet:挨拶"]);
    }

    // 戻る・出し直す

    #[test]
    fn 履歴の一覧で_入力が空のときに戻ると_最初の状態になる() {
        let mut fixture = Fixture::history(&["a"]);
        fixture.enter_history();

        assert!(fixture.leave_mode());

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Root);
        assert_eq!(state.query, "");
        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn 入力が残っている間は_戻らない() {
        let mut fixture = Fixture::history(&["a"]);
        fixture.enter_history();
        fixture.set_query("a");

        assert!(!fixture.leave_mode());

        assert_eq!(fixture.state().mode, LauncherMode::History);
        assert_eq!(fixture.shown(), ["entry:a"]);
    }

    #[test]
    fn 最初の状態では_戻る先が無い() {
        let mut fixture = Fixture::new();
        fixture.open();

        assert!(!fixture.leave_mode());
        assert_eq!(fixture.state().mode, LauncherMode::Root);
    }

    #[test]
    fn 出し直すと_最初の状態から始まる() {
        let mut fixture = Fixture::history(&["a", "b"]);
        fixture.enter_history();
        fixture.set_query("a");

        fixture.open();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Root);
        assert_eq!(state.query, "");
        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
        assert_eq!(fixture.selected().as_deref(), Some("keyword:cb"));
    }

    // 前回の入力を残す

    #[test]
    fn アプリを確定して閉じると_次に出したとき_その入力で絞られ先頭が選ばれる() {
        let mut fixture = Fixture::apps(vec![app("Notability"), app("Notes"), app("Notion")]);
        fixture.open();
        fixture.set_query("not");
        fixture.launcher.select_next();
        fixture.confirm();

        fixture.open();

        let state = fixture.state();
        assert_eq!(state.mode, LauncherMode::Root);
        assert_eq!(state.query, "not");
        assert_eq!(fixture.shown()[0], "app:Notes");
        assert_eq!(fixture.selected().as_deref(), Some("app:Notes"));
    }

    #[test]
    fn フォルダを確定して閉じると_次に出したとき_その入力が残る() {
        let mut fixture = Fixture::new();
        fixture
            .launcher
            .set_folders(vec![folder("Downloads", "/Users/someone/Downloads")]);
        fixture.open();
        fixture.set_query("downl");
        fixture.confirm();

        fixture.open();

        assert_eq!(fixture.state().query, "downl");
        assert_eq!(fixture.selected().as_deref(), Some("folder:Downloads"));
    }

    #[test]
    fn OS_の操作を確定して閉じると_次に出したとき_その入力が残る() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("sleep");
        fixture.confirm();

        fixture.open();

        assert_eq!(fixture.state().query, "sleep");
        assert_eq!(fixture.selected().as_deref(), Some("system:Sleep"));
    }

    #[test]
    fn 式の結果を確定して閉じると_次に出したとき_その入力が残る() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("1+1");
        fixture.confirm_and_write();

        fixture.open();

        assert_eq!(fixture.state().query, "1+1");
        assert_eq!(fixture.selected().as_deref(), Some("calculation:2"));
    }

    #[test]
    fn 式の結果をクリップボードに書けなかったときは_入力を残さない() {
        let mut fixture = Fixture::new();
        fixture.open();
        fixture.set_query("1+1");
        fixture.confirm_and_report(false);

        fixture.open();

        assert_eq!(fixture.state().query, "");
    }

    #[test]
    fn 確定せずに出し直すと_空の入力から始まる() {
        let mut fixture = Fixture::apps(vec![app("Notes")]);
        fixture.open();
        fixture.set_query("no");

        fixture.open();

        assert_eq!(fixture.state().query, "");
        assert_eq!(fixture.shown(), ["keyword:cb", "keyword:sp"]);
    }

    #[test]
    fn 残した入力は_一度出すと消える() {
        let mut fixture = Fixture::apps(vec![app("Notes")]);
        fixture.open();
        fixture.set_query("no");
        fixture.confirm();
        fixture.open();

        fixture.open();

        assert_eq!(fixture.state().query, "");
    }

    #[test]
    fn 履歴の項目を確定して閉じても_入力を残さない() {
        let mut fixture = Fixture::history(&["apple"]);
        fixture.enter_history();
        fixture.set_query("app");
        fixture.confirm_and_write();

        fixture.open();

        assert_eq!(fixture.state().mode, LauncherMode::Root);
        assert_eq!(fixture.state().query, "");
    }

    #[test]
    fn スニペットを確定して閉じても_入力を残さない() {
        let mut fixture = Fixture::snippets(&[("挨拶", "こんにちは")]);
        fixture.enter_snippets();
        fixture.set_query("挨");
        fixture.confirm_and_write();

        fixture.open();

        assert_eq!(fixture.state().mode, LauncherMode::Root);
        assert_eq!(fixture.state().query, "");
    }

    #[test]
    fn キーワードで一覧に入ってから閉じても_入力を残さず_最初の状態から始まる() {
        let mut fixture = Fixture::history(&["a"]);
        fixture.enter_history();

        fixture.open();

        assert_eq!(fixture.state().mode, LauncherMode::Root);
        assert_eq!(fixture.state().query, "");
    }

    #[test]
    fn 入り直した履歴の一覧には_その間に入った項目も並ぶ() {
        let mut fixture = Fixture::history(&["a"]);
        fixture.enter_history();

        fixture.history.add("b".to_string(), at(NOW)).unwrap();
        fixture.enter_history();

        assert_eq!(fixture.shown(), ["entry:b", "entry:a"]);
    }
}
