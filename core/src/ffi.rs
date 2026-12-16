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
    fn 開けないときは_コアのエラーをそのまま返す() {
        let dir = tempfile::tempdir().unwrap();

        let result = History::open(dir.path().to_str().unwrap().to_string());

        assert!(matches!(
            result,
            Err(HistoryError::StorageUnavailable { .. })
        ));
    }
}
