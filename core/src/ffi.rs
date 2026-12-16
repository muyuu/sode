//! バインディングに出す形のインターフェイス。
//!
//! バインディングのオブジェクトは複数のスレッドから共有され、メソッドは `&self` で
//! 呼ばれる。引数と戻り値に使える型も限られる。Rust 向けの型をその都合に合わせて
//! 変えずに済むよう、ここで包んで出す。

use std::path::PathBuf;
use std::sync::{Mutex, MutexGuard};
use std::time::SystemTime;

use crate::history;
use crate::{Entry, EntryId, HistoryError};

/// コピーされたテキストの履歴。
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

    /// 全項目を新しい順に返す。
    pub fn entries(&self) -> Vec<Entry> {
        self.lock().entries()
    }

    /// `query` の語をすべてテキストに含む項目を、新しい順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語の順序や、テキストの中での
    /// 位置は問わない。語が 1 つも無い（空、または空白だけの）ときは、
    /// `entries` と同じく全項目を返す。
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

#[cfg(test)]
mod tests {
    use std::time::Duration;

    use tempfile::TempDir;

    use super::*;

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
    fn 開けないときは_コアのエラーをそのまま返す() {
        let dir = tempfile::tempdir().unwrap();

        let result = History::open(dir.path().to_str().unwrap().to_string());

        assert!(matches!(
            result,
            Err(HistoryError::StorageUnavailable { .. })
        ));
    }
}
