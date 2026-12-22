//! ランチャーからアプリを開いた記録と、それを使った並べ方。

mod store;

use std::collections::HashMap;
use std::fmt;
use std::path::PathBuf;
use std::time::{Duration, SystemTime};

use store::Store;

use crate::names::rank_by_name_and_score;

/// 点がこの時間で半分になる。
const HALF_LIFE: Duration = Duration::from_secs(14 * 24 * 60 * 60);

/// 点がこれより小さいアプリは、開いたことのないアプリと同じに扱う。
///
/// 無くすと、ずっと前に 1 度開いただけのアプリが、名前の先頭に一致するアプリより上に残り続ける。
const FADED: f64 = 0.1;

/// [`AppUsage::rank`] で並べるアプリ。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct AppCandidate {
    /// [`AppUsage::record`] に渡すものと同じ、アプリの識別子。
    pub id: String,

    /// アプリを指す名前の並び（表示される名前と英語の名前など）。
    pub names: Vec<String>,
}

/// アプリを開いた記録。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、記録も保存先も変わらない。
#[derive(Debug)]
pub struct AppUsage {
    // 保存先の内容の写し。保存先への書き込みが成功した後にだけ更新する。
    scores: HashMap<String, Score>,

    store: Store,
}

impl AppUsage {
    /// `path` に保存する記録を開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、記録は空になる。
    /// 履歴やスニペットの保存先とは別のファイルにする。
    ///
    /// 保存先を開けない・読めないときは [`AppUsageError::StorageUnavailable`]、
    /// 内容が壊れているとき、この記録の保存先でないときは
    /// [`AppUsageError::StorageCorrupted`] を返す。どちらの場合も保存先には手を加えない。
    pub fn open(path: PathBuf) -> Result<Self, AppUsageError> {
        let store = Store::open(&path)?;
        let scores = store.load()?;

        Ok(Self { scores, store })
    }

    /// `id` のアプリを `opened_at` に開いたことを記録する。
    ///
    /// `id` は、開き直しても同じアプリを指す値にする。大文字と小文字は区別する。
    ///
    /// 保存先に書けないときは [`AppUsageError::StorageUnavailable`] を返す。
    pub fn record(&mut self, id: &str, opened_at: SystemTime) -> Result<(), AppUsageError> {
        let opened_at = secs_since_epoch(opened_at);
        let score = Score {
            value: self.score_at(id, opened_at) + 1.0,
            at: opened_at,
        };

        self.store.put(id, score)?;
        self.scores.insert(id.to_string(), score);

        Ok(())
    }

    /// `candidates` のうち `query` に一致するものの位置を、よく開くものを優先した順に返す。
    ///
    /// 一致の条件と強さは [`crate::rank_by_name`] と同じ。並べ方は次のとおり。
    ///
    /// 1. 名前か、名前の中の語の先頭に一致したものを、途中に一致しただけのものより先に並べる。
    /// 2. その中では、`now` までによく開いたものと、最近開いたものを先に並べる。
    ///    長く開いていないものは、開いたことのないものと同じに扱う。
    /// 3. 残りは、`rank_by_name` と同じ順に並べる。
    ///
    /// `query` が空か空白だけのときは、何も返さない。
    pub fn rank(&self, query: &str, candidates: &[AppCandidate], now: SystemTime) -> Vec<usize> {
        let now = secs_since_epoch(now);

        rank_by_name_and_score(
            query,
            candidates
                .iter()
                .map(|app| (app.names.as_slice(), self.score_at(&app.id, now))),
        )
    }

    fn score_at(&self, id: &str, now: i64) -> f64 {
        let Some(score) = self.scores.get(id) else {
            return 0.0;
        };

        // 時計が戻ると、最後に開いた時刻が今より後になる。
        let elapsed = now.saturating_sub(score.at).max(0) as f64;
        let value = score.value * 0.5_f64.powf(elapsed / HALF_LIFE.as_secs_f64());

        if value < FADED { 0.0 } else { value }
    }
}

/// アプリを開くたびに 1 を足し、時間とともに減っていく点。
#[derive(Debug, Clone, Copy, PartialEq)]
struct Score {
    /// `at` の時点での値。
    value: f64,

    /// 最後に開いた時刻。UNIX エポックからの秒。
    at: i64,
}

/// エポックより前は 0 にする。
fn secs_since_epoch(time: SystemTime) -> i64 {
    time.duration_since(SystemTime::UNIX_EPOCH)
        .map_or(0, |elapsed| {
            i64::try_from(elapsed.as_secs()).unwrap_or(i64::MAX)
        })
}

/// [`AppUsage`] の操作の失敗。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
pub enum AppUsageError {
    /// 保存先を開けない、読めない、または書けない。`message` は原因の説明。
    StorageUnavailable { message: String },

    /// 保存先の内容が壊れている、または扱えない形式である。`message` は原因の説明。
    StorageCorrupted { message: String },
}

impl fmt::Display for AppUsageError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::StorageUnavailable { message } => write!(f, "storage unavailable: {message}"),
            Self::StorageCorrupted { message } => write!(f, "storage corrupted: {message}"),
        }
    }
}

impl std::error::Error for AppUsageError {}

#[cfg(test)]
mod tests {
    use tempfile::TempDir;

    use super::*;
    use crate::{Snippets, rank_by_name};

    const START: u64 = 1_800_000_000;

    /// 基準の日から `days` 日後。
    fn day(days: u64) -> SystemTime {
        SystemTime::UNIX_EPOCH + Duration::from_secs(START + days * 24 * 60 * 60)
    }

    fn store_path(dir: &TempDir) -> PathBuf {
        dir.path().join("usage.db")
    }

    /// 保存先のファイルを、記録を通さずに直接書き換える。
    fn tamper(dir: &TempDir, sql: &str) {
        rusqlite::Connection::open(store_path(dir))
            .unwrap()
            .execute_batch(sql)
            .unwrap();
    }

    /// 返した `TempDir` を捨てると保存先も消える。
    fn open_new() -> (TempDir, AppUsage) {
        let dir = tempfile::tempdir().unwrap();
        let usage = AppUsage::open(store_path(&dir)).unwrap();

        (dir, usage)
    }

    /// 識別子も名前も `names` のアプリ。
    fn apps(names: &[&str]) -> Vec<AppCandidate> {
        names
            .iter()
            .map(|name| AppCandidate {
                id: name.to_string(),
                names: vec![name.to_string()],
            })
            .collect()
    }

    fn ranked<'a>(
        usage: &AppUsage,
        query: &str,
        names: &[&'a str],
        now: SystemTime,
    ) -> Vec<&'a str> {
        usage
            .rank(query, &apps(names), now)
            .into_iter()
            .map(|index| names[index])
            .collect()
    }

    #[test]
    fn 開いたことが無ければ_名前だけで並べたときと同じ順になる() {
        let (_dir, usage) = open_new();
        let names = ["Xcode", "Visual Studio Code", "Console", "Contacts"];
        let candidates = apps(&names);
        let only_names: Vec<Vec<String>> = candidates.iter().map(|a| a.names.clone()).collect();

        assert_eq!(
            usage.rank("co", &candidates, day(0)),
            rank_by_name("co", &only_names)
        );
        assert_eq!(ranked(&usage, " ", &names, day(0)), [] as [&str; 0]);
    }

    #[test]
    fn 開いたアプリは_開いたことのないアプリより上に並ぶ() {
        let (_dir, mut usage) = open_new();

        usage.record("Notion", day(0)).unwrap();

        assert_eq!(
            ranked(&usage, "no", &["Notes", "Notion"], day(0)),
            ["Notion", "Notes"]
        );
    }

    #[test]
    fn よく開くアプリほど上に並ぶ() {
        let (_dir, mut usage) = open_new();

        for app in ["Notion", "Notes", "Notion"] {
            usage.record(app, day(0)).unwrap();
        }

        assert_eq!(
            ranked(&usage, "no", &["Nova", "Notes", "Notion"], day(0)),
            ["Notion", "Notes", "Nova"]
        );
    }

    #[test]
    fn 回数が同じなら_最近開いたアプリが上に並ぶ() {
        let (_dir, mut usage) = open_new();

        usage.record("Notes", day(0)).unwrap();
        usage.record("Notion", day(1)).unwrap();

        assert_eq!(
            ranked(&usage, "no", &["Notes", "Notion"], day(1)),
            ["Notion", "Notes"]
        );
    }

    #[test]
    fn 前によく開いたアプリより_最近開くようになったアプリが上に並ぶ() {
        let (_dir, mut usage) = open_new();
        for _ in 0..10 {
            usage.record("Notes", day(0)).unwrap();
        }
        for _ in 0..3 {
            usage.record("Notion", day(60)).unwrap();
        }

        assert_eq!(
            ranked(&usage, "no", &["Notes", "Notion"], day(60)),
            ["Notion", "Notes"]
        );
    }

    #[test]
    fn 名前の先頭と_語の先頭の一致では_よく開くものが上に並ぶ() {
        let (_dir, mut usage) = open_new();

        usage.record("Visual Studio Code", day(0)).unwrap();

        assert_eq!(
            ranked(&usage, "co", &["Console", "Visual Studio Code"], day(0)),
            ["Visual Studio Code", "Console"]
        );
    }

    #[test]
    fn 途中に一致しただけのアプリは_よく開いても_先頭に一致したアプリより上に並ばない() {
        let (_dir, mut usage) = open_new();
        for _ in 0..10 {
            usage.record("Slack", day(0)).unwrap();
        }

        assert_eq!(
            ranked(
                &usage,
                "c",
                &["Discord", "Slack", "Google Chrome", "Calendar"],
                day(0)
            ),
            ["Calendar", "Google Chrome", "Slack", "Discord"]
        );
    }

    #[test]
    fn 長く開いていないアプリは_元の並びに戻る() {
        let (_dir, mut usage) = open_new();
        usage.record("Visual Studio Code", day(0)).unwrap();
        let names = ["Visual Studio Code", "Console"];

        assert_eq!(
            ranked(&usage, "co", &names, day(30)),
            ["Visual Studio Code", "Console"]
        );
        assert_eq!(
            ranked(&usage, "co", &names, day(60)),
            ["Console", "Visual Studio Code"]
        );
    }

    #[test]
    fn 時計が戻っても_記録と並べ替えができる() {
        let (_dir, mut usage) = open_new();
        usage.record("Notes", day(100)).unwrap();

        for _ in 0..2 {
            usage.record("Notion", day(0)).unwrap();
        }

        assert_eq!(
            ranked(&usage, "no", &["Notes", "Notion"], day(0)),
            ["Notion", "Notes"]
        );
    }

    #[test]
    fn 同じ名前のアプリは_識別子で見分ける() {
        let (_dir, mut usage) = open_new();
        let candidates = ["/a/Notes", "/b/Notes"].map(|id| AppCandidate {
            id: id.to_string(),
            names: vec!["Notes".to_string()],
        });

        usage.record("/b/Notes", day(0)).unwrap();

        assert_eq!(usage.rank("no", &candidates, day(0)), [1, 0]);
    }

    #[test]
    fn 記録は_開き直しても残る() {
        let (dir, mut usage) = open_new();
        for app in ["Nova", "Notion", "Notion"] {
            usage.record(app, day(0)).unwrap();
        }
        drop(usage);

        let reopened = AppUsage::open(store_path(&dir)).unwrap();

        assert_eq!(
            ranked(&reopened, "no", &["Notes", "Nova", "Notion"], day(0)),
            ["Notion", "Nova", "Notes"]
        );
    }

    #[test]
    fn 前の版のアプリの記録は_プラグインの_id_が付いて引き継がれる() {
        let (dir, mut usage) = open_new();
        let before = [
            "/Applications/Notes.app",
            r"shell:AppsFolder\Notes",
            r"C:\Apps\Notes.exe",
            "folder:/Users/someone/Notes",
            "system:sleep",
        ];
        for id in before {
            usage.record(id, day(0)).unwrap();
        }
        drop(usage);
        tamper(&dir, "PRAGMA user_version = 1");

        let migrated = AppUsage::open(store_path(&dir)).unwrap();

        let mut ids: Vec<_> = migrated.scores.keys().map(String::as_str).collect();
        ids.sort();
        assert_eq!(
            ids,
            [
                "app:/Applications/Notes.app",
                r"app:C:\Apps\Notes.exe",
                r"app:shell:AppsFolder\Notes",
                "folder:/Users/someone/Notes",
                "system:sleep",
            ]
        );
    }

    #[test]
    fn 保存先を読めないときは_開くのに失敗する() {
        let dir = tempfile::tempdir().unwrap();

        let result = AppUsage::open(dir.path().to_path_buf());

        assert!(matches!(
            result,
            Err(AppUsageError::StorageUnavailable { .. })
        ));
    }

    #[test]
    fn ほかの保存先と_値の壊れた保存先は_壊れているとして失敗する() {
        let dir = tempfile::tempdir().unwrap();
        let snippets_path = dir.path().join("snippets.db");
        drop(Snippets::open(snippets_path.clone()).unwrap());
        assert!(matches!(
            AppUsage::open(snippets_path),
            Err(AppUsageError::StorageCorrupted { .. })
        ));

        let (dir, mut usage) = open_new();
        usage.record("Notes", day(0)).unwrap();
        drop(usage);
        tamper(&dir, "UPDATE app_usage SET score = 'many'");
        assert!(matches!(
            AppUsage::open(store_path(&dir)),
            Err(AppUsageError::StorageCorrupted { .. })
        ));
    }

    #[test]
    fn 保存先に書けないときは_記録に失敗し_並びは変わらない() {
        let (dir, mut usage) = open_new();
        tamper(&dir, "ALTER TABLE app_usage RENAME TO broken");

        let result = usage.record("Notion", day(0));

        assert!(matches!(
            result,
            Err(AppUsageError::StorageUnavailable { .. })
        ));
        assert_eq!(
            ranked(&usage, "no", &["Notes", "Notion"], day(0)),
            ["Notes", "Notion"]
        );
    }
}
