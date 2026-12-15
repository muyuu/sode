mod store;

use std::collections::VecDeque;
use std::fmt;
use std::path::PathBuf;
use std::time::SystemTime;

use store::Store;

/// 履歴の項目の識別子。
///
/// 1 つの保存先の中で一意で、開き直しても変わらない。
/// 項目が消えた後も同じ値は再利用されない。
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct EntryId(u64);

uniffi::custom_newtype!(EntryId, u64);

/// 履歴の 1 項目。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct Entry {
    pub id: EntryId,

    pub text: String,

    /// このテキストが最後にコピーされた時刻。
    pub copied_at: SystemTime,
}

/// コピーされたテキストの履歴。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、履歴も保存先も変わらない。
#[derive(Debug)]
pub struct History {
    // 保存先の内容の写し。保存先への書き込みが成功した後にだけ更新する。
    entries: VecDeque<Entry>,
    limit: usize,

    store: Store,
}

const DEFAULT_LIMIT: usize = 1000;

impl History {
    /// `path` に保存する履歴を、1000 件までの上限で開く。
    ///
    /// 上限のほかは [`History::open_with_limit`] と同じ。
    pub fn open(path: PathBuf) -> Result<Self, HistoryError> {
        Self::open_with_limit(path, DEFAULT_LIMIT)
    }

    /// `path` に保存する履歴を、`limit` 件までの上限で開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、空の履歴になる。
    /// `limit` が 0 のときは何も保持しない。
    ///
    /// 保存先を開けない・読めないときは [`HistoryError::StorageUnavailable`]、
    /// 内容が壊れているときは [`HistoryError::StorageCorrupted`] を返す。
    /// どちらの場合も保存先には手を加えない。
    ///
    /// 保存されている件数が `limit` を超えるときは、古い項目から保存先ごと消える。
    pub fn open_with_limit(path: PathBuf, limit: usize) -> Result<Self, HistoryError> {
        let mut store = Store::open(&path)?;
        let mut entries = VecDeque::from(store.load()?);

        let overflow: Vec<EntryId> = entries.iter().skip(limit).map(|e| e.id).collect();
        if !overflow.is_empty() {
            store.delete(&overflow)?;
            entries.truncate(limit);
        }

        Ok(Self {
            entries,
            limit,
            store,
        })
    }

    /// `text` を履歴の先頭に入れる。`copied_at` はコピーされた時刻。
    ///
    /// 同じテキストの項目が既にあるときは、新しい項目を作らず、その項目を
    /// 識別子を保ったまま先頭に移して時刻を `copied_at` にする。
    /// 空文字列は追加しない。
    /// 件数が上限を超えたら、古い項目から消える。
    ///
    /// 保存先に書けないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn add(&mut self, text: String, copied_at: SystemTime) -> Result<(), HistoryError> {
        if text.is_empty() {
            return Ok(());
        }

        let entry = match self.entries.iter().position(|e| e.text == text) {
            Some(index) => {
                self.store
                    .move_to_front(self.entries[index].id, copied_at)?;

                let mut entry = self.entries.remove(index).expect("position が返した添字");
                entry.copied_at = copied_at;
                entry
            }
            None => {
                if self.limit == 0 {
                    return Ok(());
                }

                let evicted: Vec<EntryId> = self
                    .entries
                    .iter()
                    .skip(self.limit - 1)
                    .map(|e| e.id)
                    .collect();
                let id = self.store.insert(&text, copied_at, &evicted)?;

                Entry {
                    id,
                    text,
                    copied_at,
                }
            }
        };

        self.entries.push_front(entry);
        self.entries.truncate(self.limit);

        Ok(())
    }

    /// 全項目を新しい順に返す。
    pub fn entries(&self) -> Vec<Entry> {
        self.entries.iter().cloned().collect()
    }

    /// `query` の語をすべてテキストに含む項目を、新しい順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語の順序や、テキストの中での
    /// 位置は問わない。語が 1 つも無い（空、または空白だけの）ときは、
    /// [`History::entries`] と同じく全項目を返す。
    ///
    /// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
    /// ひらがなとカタカナ、全角と半角は区別する。
    pub fn search(&self, query: &str) -> Vec<Entry> {
        let terms: Vec<String> = query.split_whitespace().map(fold_case).collect();

        self.entries
            .iter()
            .filter(|e| contains_all(&e.text, &terms))
            .cloned()
            .collect()
    }

    /// `id` の項目を削除する。
    ///
    /// その項目が無いときは [`HistoryError::EntryNotFound`] を、
    /// 保存先に書けないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn remove(&mut self, id: EntryId) -> Result<(), HistoryError> {
        let index = self
            .entries
            .iter()
            .position(|e| e.id == id)
            .ok_or(HistoryError::EntryNotFound)?;

        self.store.delete(&[id])?;
        self.entries.remove(index);

        Ok(())
    }

    /// 全項目を削除する。
    ///
    /// 保存先に書けないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn clear(&mut self) -> Result<(), HistoryError> {
        self.store.clear()?;
        self.entries.clear();

        Ok(())
    }
}

/// `terms` は [`fold_case`] を通した語。
fn contains_all(text: &str, terms: &[String]) -> bool {
    let text = fold_case(text);

    terms.iter().all(|term| text.contains(term.as_str()))
}

// `str::to_lowercase` は語末の Σ だけを ς にするので、同じ文字が位置によって
// 一致しなくなる。位置に依らないよう 1 文字ずつ変換する。
fn fold_case(text: &str) -> String {
    text.chars().flat_map(char::to_lowercase).collect()
}

/// [`History`] の操作の失敗。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
pub enum HistoryError {
    /// 指定した識別子の項目が無い。上限を超えて消えた項目もこれになる。
    EntryNotFound,

    /// 保存先を開けない、読めない、または書けない。`message` は原因の説明。
    StorageUnavailable { message: String },

    /// 保存先の内容が壊れている、または扱えない形式である。`message` は原因の説明。
    StorageCorrupted { message: String },
}

impl fmt::Display for HistoryError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::EntryNotFound => f.write_str("entry not found"),
            Self::StorageUnavailable { message } => write!(f, "storage unavailable: {message}"),
            Self::StorageCorrupted { message } => write!(f, "storage corrupted: {message}"),
        }
    }
}

impl std::error::Error for HistoryError {}

#[cfg(test)]
mod tests {
    use std::path::PathBuf;
    use std::time::{Duration, SystemTime};

    use tempfile::TempDir;

    use super::*;

    fn at(secs: u64) -> SystemTime {
        SystemTime::UNIX_EPOCH + Duration::from_secs(secs)
    }

    fn texts(history: &History) -> Vec<String> {
        history.entries().into_iter().map(|e| e.text).collect()
    }

    fn store_path(dir: &TempDir) -> PathBuf {
        dir.path().join("history.db")
    }

    /// 保存先のファイルを、履歴を通さずに直接書き換える。
    fn tamper(dir: &TempDir, sql: &str) {
        rusqlite::Connection::open(store_path(dir))
            .unwrap()
            .execute_batch(sql)
            .unwrap();
    }

    /// 返した `TempDir` を捨てると保存先も消える。
    fn open_new(limit: usize) -> (TempDir, History) {
        let dir = tempfile::tempdir().unwrap();
        let history = History::open_with_limit(store_path(&dir), limit).unwrap();

        (dir, history)
    }

    /// `texts` を先頭から順に追加した履歴。後ろのものほど新しい。
    fn history_of(texts: &[&str]) -> (TempDir, History) {
        let (dir, mut history) = open_new(DEFAULT_LIMIT);
        for (i, text) in texts.iter().enumerate() {
            history.add(text.to_string(), at(i as u64)).unwrap();
        }

        (dir, history)
    }

    fn found(history: &History, query: &str) -> Vec<String> {
        history.search(query).into_iter().map(|e| e.text).collect()
    }

    #[test]
    fn 保存先が無いときは_作って空の履歴を開く() {
        let dir = tempfile::tempdir().unwrap();
        let path = dir.path().join("sode").join("history.db");

        let history = History::open(path.clone()).unwrap();

        assert_eq!(texts(&history), [] as [&str; 0]);
        assert!(path.is_file());
    }

    #[test]
    fn 追加した項目は_開き直しても残る() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let before = history.entries();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(texts(&reopened), ["b", "a"]);
        assert_eq!(reopened.entries(), before);
    }

    #[test]
    fn 開き直しても_順序と識別子は変わらない() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(3)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(1)).unwrap();
        history.add("a".to_string(), at(0)).unwrap();
        let before = history.entries();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(texts(&reopened), ["a", "c", "b"]);
        assert_eq!(reopened.entries(), before);
    }

    #[test]
    fn 削除した項目は_開き直しても消えたまま() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let id_of_a = history.entries()[1].id;
        history.remove(id_of_a).unwrap();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(texts(&reopened), ["b"]);
    }

    #[test]
    fn 全部消した履歴は_開き直しても空のまま() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.clear().unwrap();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(texts(&reopened), [] as [&str; 0]);
    }

    #[test]
    fn 開き直した後に追加した項目は_消えた項目と識別子が重ならない() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let ids_before: Vec<EntryId> = history.entries().into_iter().map(|e| e.id).collect();
        history.clear().unwrap();
        drop(history);

        let mut reopened = History::open(store_path(&dir)).unwrap();
        reopened.add("c".to_string(), at(3)).unwrap();

        assert!(!ids_before.contains(&reopened.entries()[0].id));
    }

    #[test]
    fn 上限を超えて消えた項目は_保存先からも消える() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open_with_limit(store_path(&dir), 2).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(3)).unwrap();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(texts(&reopened), ["c", "b"]);
    }

    #[test]
    fn 上限を下げて開くと_あふれた古い項目は保存先からも消える() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(3)).unwrap();
        drop(history);

        let lowered = History::open_with_limit(store_path(&dir), 2).unwrap();
        assert_eq!(texts(&lowered), ["c", "b"]);
        drop(lowered);

        let reopened = History::open(store_path(&dir)).unwrap();
        assert_eq!(texts(&reopened), ["c", "b"]);
    }

    #[test]
    fn 保存先を読めないときは_開くのに失敗する() {
        let dir = tempfile::tempdir().unwrap();

        let result = History::open(dir.path().to_path_buf());

        assert!(matches!(
            result,
            Err(HistoryError::StorageUnavailable { .. })
        ));
    }

    #[test]
    fn 保存先が履歴のファイルでないときは_壊れているとして失敗し_中身に触れない() {
        let dir = tempfile::tempdir().unwrap();
        let garbage = "これは履歴のファイルではない".repeat(100);
        std::fs::write(store_path(&dir), &garbage).unwrap();

        let result = History::open(store_path(&dir));

        assert!(matches!(result, Err(HistoryError::StorageCorrupted { .. })));
        assert_eq!(std::fs::read_to_string(store_path(&dir)).unwrap(), garbage);
    }

    #[test]
    fn 保存先が履歴のものでない_sqlite_のファイルのときは_壊れているとして失敗し_中身に触れない() {
        let dir = tempfile::tempdir().unwrap();
        tamper(&dir, "CREATE TABLE other (value TEXT)");
        let before = std::fs::read(store_path(&dir)).unwrap();

        let result = History::open(store_path(&dir));

        assert!(matches!(result, Err(HistoryError::StorageCorrupted { .. })));
        assert_eq!(std::fs::read(store_path(&dir)).unwrap(), before);
    }

    #[test]
    fn 保存先が知らない版のときは_壊れているとして失敗する() {
        let dir = tempfile::tempdir().unwrap();
        drop(History::open(store_path(&dir)).unwrap());
        tamper(&dir, "PRAGMA user_version = 999");

        let result = History::open(store_path(&dir));

        assert!(matches!(result, Err(HistoryError::StorageCorrupted { .. })));
    }

    #[test]
    fn 保存された項目の値が不正なときは_壊れているとして失敗する() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        drop(history);
        tamper(&dir, "UPDATE entries SET copied_at_nanos = 'x'");

        let result = History::open(store_path(&dir));

        assert!(matches!(result, Err(HistoryError::StorageCorrupted { .. })));
    }

    #[test]
    fn 保存先に書けないときは_操作が失敗し_履歴は変わらない() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open_with_limit(store_path(&dir), 2).unwrap();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let before = history.entries();
        tamper(&dir, "ALTER TABLE entries RENAME TO broken");

        let results = [
            history.add("c".to_string(), at(3)),
            history.add("a".to_string(), at(3)),
            history.remove(before[0].id),
            history.clear(),
        ];

        for result in results {
            assert!(matches!(
                result,
                Err(HistoryError::StorageUnavailable { .. })
            ));
        }
        assert_eq!(history.entries(), before);
    }

    #[test]
    fn エポックより前の時刻や_1_秒未満の端数も_開き直して同じ値に戻る() {
        let dir = tempfile::tempdir().unwrap();
        let mut history = History::open(store_path(&dir)).unwrap();
        let before_epoch = SystemTime::UNIX_EPOCH - Duration::new(1, 500);
        let with_fraction = SystemTime::UNIX_EPOCH + Duration::new(1, 500);
        history.add("a".to_string(), before_epoch).unwrap();
        history.add("b".to_string(), with_fraction).unwrap();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        let entries = reopened.entries();
        assert_eq!(entries[0].copied_at, with_fraction);
        assert_eq!(entries[1].copied_at, before_epoch);
    }

    #[test]
    fn 追加したテキストは先頭に入り_新しい順に取得できる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        assert_eq!(texts(&history), ["b", "a"]);
    }

    #[test]
    fn 項目は識別子とテキストと最後にコピーされた時刻を持つ() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        let entries = history.entries();
        assert_eq!(entries[0].text, "b");
        assert_eq!(entries[0].copied_at, at(2));
        assert_eq!(entries[1].text, "a");
        assert_eq!(entries[1].copied_at, at(1));
        assert_ne!(entries[0].id, entries[1].id);
    }

    #[test]
    fn 同じテキストを追加すると_項目を増やさず先頭に移す() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let id_of_a = history.entries()[1].id;

        history.add("a".to_string(), at(3)).unwrap();

        let entries = history.entries();
        assert_eq!(texts(&history), ["a", "b"]);
        assert_eq!(entries[0].id, id_of_a);
        assert_eq!(entries[0].copied_at, at(3));
    }

    #[test]
    fn 上限を超えると古い項目から消える() {
        let (_dir, mut history) = open_new(2);

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(3)).unwrap();

        assert_eq!(texts(&history), ["c", "b"]);
    }

    #[test]
    fn 上限に達していても_既にあるテキストの追加では何も消えない() {
        let (_dir, mut history) = open_new(2);
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        history.add("a".to_string(), at(3)).unwrap();

        assert_eq!(texts(&history), ["a", "b"]);
    }

    #[test]
    fn 上限を指定しないときは_1000_件まで保持する() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        for i in 0..1001 {
            history.add(i.to_string(), at(i)).unwrap();
        }

        let entries = history.entries();
        assert_eq!(entries.len(), 1000);
        assert_eq!(entries[0].text, "1000");
        assert_eq!(entries[999].text, "1");
    }

    #[test]
    fn 項目を_1_件削除できる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let id_of_a = history.entries()[1].id;

        let result = history.remove(id_of_a);

        assert_eq!(result, Ok(()));
        assert_eq!(texts(&history), ["b"]);
    }

    #[test]
    fn 無い項目の削除は失敗し_履歴は変わらない() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("a".to_string(), at(1)).unwrap();
        let id_of_a = history.entries()[0].id;
        history.remove(id_of_a).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        let result = history.remove(id_of_a);

        assert_eq!(result, Err(HistoryError::EntryNotFound));
        assert_eq!(texts(&history), ["b"]);
    }

    #[test]
    fn 履歴を全部消せる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        history.clear().unwrap();

        assert_eq!(texts(&history), [] as [&str; 0]);
    }

    #[test]
    fn 全部消した後に追加した項目は_消す前の項目と識別子が重ならない() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("a".to_string(), at(1)).unwrap();
        let id_before = history.entries()[0].id;
        history.clear().unwrap();

        history.add("a".to_string(), at(2)).unwrap();

        assert_ne!(history.entries()[0].id, id_before);
    }

    #[test]
    fn 空文字列は追加しない() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add(String::new(), at(1)).unwrap();

        assert_eq!(texts(&history), [] as [&str; 0]);
    }

    #[test]
    fn 空白だけのテキストは追加する() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add(" ".to_string(), at(1)).unwrap();
        history.add("\n".to_string(), at(2)).unwrap();

        assert_eq!(texts(&history), ["\n", " "]);
    }

    #[test]
    fn 文字列で検索すると_それを含む項目だけを新しい順に取得できる() {
        let (_dir, history) = history_of(&["apple pie", "banana", "pineapple"]);

        assert_eq!(found(&history, "apple"), ["pineapple", "apple pie"]);
        assert_eq!(found(&history, "cherry"), [] as [&str; 0]);
    }

    #[test]
    fn 検索は大文字と小文字を区別しない() {
        let (_dir, history) = history_of(&["Hello World", "other"]);

        assert_eq!(found(&history, "hello"), ["Hello World"]);
        assert_eq!(found(&history, "WORLD"), ["Hello World"]);
    }

    #[test]
    fn 検索は_ascii_以外の文字でも大文字と小文字を区別しない() {
        let (_dir, history) = history_of(&["École", "ＡＢＣ", "ΟΔΟΣ", "other"]);

        assert_eq!(found(&history, "école"), ["École"]);
        assert_eq!(found(&history, "ÉCOLE"), ["École"]);
        assert_eq!(found(&history, "ａｂｃ"), ["ＡＢＣ"]);
        assert_eq!(found(&history, "σ"), ["ΟΔΟΣ"]);
    }

    #[test]
    fn 空白で区切った複数の語で検索すると_すべての語を含む項目に絞る() {
        let (_dir, history) = history_of(&["git commit", "git push origin", "commit log"]);

        assert_eq!(found(&history, "git commit"), ["git commit"]);
        assert_eq!(found(&history, "origin git"), ["git push origin"]);
        assert_eq!(found(&history, "  git \t push\n"), ["git push origin"]);
        assert_eq!(found(&history, "git log"), [] as [&str; 0]);
    }

    #[test]
    fn 検索の語は全角スペースでも区切れる() {
        let (_dir, history) = history_of(&["東京都 渋谷区", "東京都 港区", "大阪府"]);

        assert_eq!(found(&history, "渋谷\u{3000}東京"), ["東京都 渋谷区"]);
    }

    #[test]
    fn 空の文字列で検索すると_全件を返す() {
        let (_dir, history) = history_of(&["a", "b", " "]);

        assert_eq!(history.search(""), history.entries());
        assert_eq!(found(&history, ""), [" ", "b", "a"]);
    }

    #[test]
    fn 空白だけの文字列で検索すると_全件を返す() {
        let (_dir, history) = history_of(&["a", "b"]);

        assert_eq!(found(&history, " \u{3000}\t"), ["b", "a"]);
    }
}
