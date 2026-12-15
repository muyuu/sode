use std::collections::VecDeque;
use std::fmt;
use std::time::SystemTime;

/// 履歴の項目の識別子。
///
/// 1 つの [`History`] の中で一意で、項目が消えた後も同じ値は再利用されない。
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct EntryId(u64);

/// 履歴の 1 項目。
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Entry {
    pub id: EntryId,

    pub text: String,

    /// このテキストが最後にコピーされた時刻。
    pub copied_at: SystemTime,
}

/// コピーされたテキストの履歴。
#[derive(Debug)]
pub struct History {
    entries: VecDeque<Entry>,
    limit: usize,

    next_id: u64,
}

const DEFAULT_LIMIT: usize = 1000;

impl History {
    /// 1000 件まで保持する空の履歴を作る。
    pub fn new() -> Self {
        Self::with_limit(DEFAULT_LIMIT)
    }

    /// `limit` 件まで保持する空の履歴を作る。
    ///
    /// `limit` が 0 のときは何も保持しない。
    pub fn with_limit(limit: usize) -> Self {
        Self {
            entries: VecDeque::new(),
            limit,
            next_id: 0,
        }
    }

    /// `text` を履歴の先頭に入れる。`copied_at` はコピーされた時刻。
    ///
    /// 同じテキストの項目が既にあるときは、新しい項目を作らず、その項目を
    /// 識別子を保ったまま先頭に移して時刻を `copied_at` にする。
    /// 空文字列は追加しない。
    /// 件数が上限を超えたら、古い項目から消える。
    pub fn add(&mut self, text: String, copied_at: SystemTime) -> Result<(), HistoryError> {
        if text.is_empty() {
            return Ok(());
        }

        let entry = match self.entries.iter().position(|e| e.text == text) {
            Some(index) => {
                let mut entry = self.entries.remove(index).expect("position が返した添字");
                entry.copied_at = copied_at;
                entry
            }
            None => {
                let id = EntryId(self.next_id);
                self.next_id += 1;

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

    /// `id` の項目を削除する。
    ///
    /// その項目が無いときは [`HistoryError::EntryNotFound`] を返し、履歴は変わらない。
    pub fn remove(&mut self, id: EntryId) -> Result<(), HistoryError> {
        let index = self
            .entries
            .iter()
            .position(|e| e.id == id)
            .ok_or(HistoryError::EntryNotFound)?;

        self.entries.remove(index);

        Ok(())
    }

    /// 全項目を削除する。
    pub fn clear(&mut self) -> Result<(), HistoryError> {
        self.entries.clear();

        Ok(())
    }
}

impl Default for History {
    fn default() -> Self {
        Self::new()
    }
}

/// [`History`] の操作の失敗。
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum HistoryError {
    /// 指定した識別子の項目が無い。上限を超えて消えた項目もこれになる。
    EntryNotFound,
}

impl fmt::Display for HistoryError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::EntryNotFound => f.write_str("entry not found"),
        }
    }
}

impl std::error::Error for HistoryError {}

#[cfg(test)]
mod tests {
    use std::time::{Duration, SystemTime};

    use super::*;

    fn at(secs: u64) -> SystemTime {
        SystemTime::UNIX_EPOCH + Duration::from_secs(secs)
    }

    fn texts(history: &History) -> Vec<String> {
        history.entries().into_iter().map(|e| e.text).collect()
    }

    #[test]
    fn 追加したテキストは先頭に入り_新しい順に取得できる() {
        let mut history = History::new();

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        assert_eq!(texts(&history), ["b", "a"]);
    }

    #[test]
    fn 項目は識別子とテキストと最後にコピーされた時刻を持つ() {
        let mut history = History::new();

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
        let mut history = History::new();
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
        let mut history = History::with_limit(2);

        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        history.add("c".to_string(), at(3)).unwrap();

        assert_eq!(texts(&history), ["c", "b"]);
    }

    #[test]
    fn 上限に達していても_既にあるテキストの追加では何も消えない() {
        let mut history = History::with_limit(2);
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        history.add("a".to_string(), at(3)).unwrap();

        assert_eq!(texts(&history), ["a", "b"]);
    }

    #[test]
    fn 上限を指定しないときは_1000_件まで保持する() {
        let mut history = History::new();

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
        let mut history = History::new();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();
        let id_of_a = history.entries()[1].id;

        let result = history.remove(id_of_a);

        assert_eq!(result, Ok(()));
        assert_eq!(texts(&history), ["b"]);
    }

    #[test]
    fn 無い項目の削除は失敗し_履歴は変わらない() {
        let mut history = History::new();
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
        let mut history = History::new();
        history.add("a".to_string(), at(1)).unwrap();
        history.add("b".to_string(), at(2)).unwrap();

        history.clear().unwrap();

        assert_eq!(texts(&history), [] as [&str; 0]);
    }

    #[test]
    fn 全部消した後に追加した項目は_消す前の項目と識別子が重ならない() {
        let mut history = History::new();
        history.add("a".to_string(), at(1)).unwrap();
        let id_before = history.entries()[0].id;
        history.clear().unwrap();

        history.add("a".to_string(), at(2)).unwrap();

        assert_ne!(history.entries()[0].id, id_before);
    }

    #[test]
    fn 空文字列は追加しない() {
        let mut history = History::new();

        history.add(String::new(), at(1)).unwrap();

        assert_eq!(texts(&history), [] as [&str; 0]);
    }

    #[test]
    fn 空白だけのテキストは追加する() {
        let mut history = History::new();

        history.add(" ".to_string(), at(1)).unwrap();
        history.add("\n".to_string(), at(2)).unwrap();

        assert_eq!(texts(&history), ["\n", " "]);
    }
}
