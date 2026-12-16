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

    pub content: Content,

    /// テキストの項目ではそのテキスト、ほかの項目では空文字列。
    ///
    /// `content` を見ない呼び出し側のために残している。すべてのアプリが `content` を
    /// 見るようになったら消す。
    pub text: String,

    /// この内容が最後にコピーされた時刻。
    pub copied_at: SystemTime,
}

impl Entry {
    fn new(id: EntryId, content: Content, copied_at: SystemTime) -> Self {
        let text = match &content {
            Content::Text { text } => text.clone(),
            Content::Image { .. } | Content::Files { .. } => String::new(),
        };

        Self {
            id,
            content,
            text,
            copied_at,
        }
    }
}

/// 履歴の項目の内容。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum Content {
    Text {
        text: String,
    },

    /// 画像。データは項目に持たず、[`History::image_data`] で項目ごとに取る。
    Image {
        /// ピクセル数。
        width: u32,
        height: u32,

        /// PNG のデータのバイト数。
        byte_size: u64,
    },

    /// コピーされたファイル。
    Files {
        /// コピーされたときの並び順で、1 つ以上ある。ファイルが今もあるとは限らない。
        paths: Vec<String>,
    },
}

/// 履歴に入れようとしている内容。
#[derive(Debug)]
enum Clip {
    Text(String),
    Image {
        png: Vec<u8>,
        width: u32,
        height: u32,
    },
    Files(Vec<String>),
}

impl Clip {
    fn into_content(self) -> Content {
        match self {
            Self::Text(text) => Content::Text { text },
            Self::Image { png, width, height } => Content::Image {
                width,
                height,
                byte_size: png.len() as u64,
            },
            Self::Files(paths) => Content::Files { paths },
        }
    }
}

/// コピーされたテキスト・画像・ファイルの履歴。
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

// 5K のディスプレイ全体のスクリーンショットが収まる大きさ。画像は保存先のファイルに入るので、
// 上限が大きいほど、件数の上限まで画像が入ったときのファイルも大きくなる。
const MAX_IMAGE_BYTES: usize = 20 * 1024 * 1024;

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

        self.add_clip(Clip::Text(text), copied_at)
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
    /// `png` が 20 MiB を超えるときは [`HistoryError::ImageTooLarge`]、
    /// PNG として読めないときは [`HistoryError::InvalidImage`] を返す。
    /// 保存先に書けないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn add_image(&mut self, png: Vec<u8>, copied_at: SystemTime) -> Result<(), HistoryError> {
        if png.len() > MAX_IMAGE_BYTES {
            return Err(HistoryError::ImageTooLarge {
                max_bytes: MAX_IMAGE_BYTES as u64,
            });
        }
        let (width, height) = png_dimensions(&png).ok_or(HistoryError::InvalidImage)?;

        self.add_clip(Clip::Image { png, width, height }, copied_at)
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
    /// 保存先に書けないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn add_files(
        &mut self,
        paths: Vec<String>,
        copied_at: SystemTime,
    ) -> Result<(), HistoryError> {
        if paths.is_empty() {
            return Ok(());
        }

        self.add_clip(Clip::Files(paths), copied_at)
    }

    fn add_clip(&mut self, clip: Clip, copied_at: SystemTime) -> Result<(), HistoryError> {
        let entry = match self.position_of(&clip)? {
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
                let id = self.store.insert(&clip, copied_at, &evicted)?;

                Entry::new(id, clip.into_content(), copied_at)
            }
        };

        self.entries.push_front(entry);
        self.entries.truncate(self.limit);

        Ok(())
    }

    /// `clip` と同じ内容の項目の位置。
    fn position_of(&self, clip: &Clip) -> Result<Option<usize>, HistoryError> {
        let position = match clip {
            Clip::Text(text) => self
                .entries
                .iter()
                .position(|e| matches!(&e.content, Content::Text { text: t } if t == text)),
            Clip::Files(paths) => self
                .entries
                .iter()
                .position(|e| matches!(&e.content, Content::Files { paths: p } if p == paths)),
            Clip::Image { png, width, height } => {
                // データを保存先から読んで比べるのは、幅・高さ・バイト数が同じ画像だけにする。
                let same_shape = Content::Image {
                    width: *width,
                    height: *height,
                    byte_size: png.len() as u64,
                };

                for (index, entry) in self.entries.iter().enumerate() {
                    if entry.content == same_shape && self.store.image_data_equals(entry.id, png)? {
                        return Ok(Some(index));
                    }
                }

                None
            }
        };

        Ok(position)
    }

    /// 全項目を新しい順に返す。
    pub fn entries(&self) -> Vec<Entry> {
        self.entries.iter().cloned().collect()
    }

    /// `id` の画像の項目の PNG のデータを返す。
    ///
    /// その項目が無いとき、画像の項目でないときは [`HistoryError::EntryNotFound`] を、
    /// 保存先を読めないときは [`HistoryError::StorageUnavailable`] を返す。
    pub fn image_data(&self, id: EntryId) -> Result<Vec<u8>, HistoryError> {
        self.store
            .image_data(id)?
            .ok_or(HistoryError::EntryNotFound)
    }

    /// `query` の語をすべて含む項目を、新しい順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語の順序や、項目の中での
    /// 位置は問わない。語が 1 つも無い（空、または空白だけの）ときは、
    /// [`History::entries`] と同じく全項目を返す。
    ///
    /// 語を探すのは、テキストの項目ではそのテキスト、ファイルの項目ではパス。
    /// ファイルの項目は、語ごとに、どれかのパスに含めば一致する。
    /// 画像の項目は、語が 1 つでもあれば一致しない。
    ///
    /// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
    /// ひらがなとカタカナ、全角と半角は区別する。
    pub fn search(&self, query: &str) -> Vec<Entry> {
        let terms: Vec<String> = query.split_whitespace().map(fold_case).collect();

        self.entries
            .iter()
            .filter(|e| contains_all(&e.content, &terms))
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
fn contains_all(content: &Content, terms: &[String]) -> bool {
    match content {
        Content::Text { text } => {
            let text = fold_case(text);

            terms.iter().all(|term| text.contains(term.as_str()))
        }
        Content::Image { .. } => terms.is_empty(),
        Content::Files { paths } => {
            let paths: Vec<String> = paths.iter().map(|path| fold_case(path)).collect();

            terms
                .iter()
                .all(|term| paths.iter().any(|path| path.contains(term.as_str())))
        }
    }
}

/// PNG のデータの先頭から、画像の幅と高さを読む。PNG の形でないときは `None`。
fn png_dimensions(png: &[u8]) -> Option<(u32, u32)> {
    // PNG は、8 バイトのシグネチャの直後に IHDR チャンク（長さ 4 バイト、種類 4 バイト、
    // 幅と高さが 4 バイトずつのビッグエンディアン）が来る。
    const SIGNATURE: &[u8] = b"\x89PNG\r\n\x1a\n";

    let header = png.get(..24)?;
    if &header[..8] != SIGNATURE || &header[12..16] != b"IHDR" {
        return None;
    }

    let width = u32::from_be_bytes(header[16..20].try_into().ok()?);
    let height = u32::from_be_bytes(header[20..24].try_into().ok()?);

    (width > 0 && height > 0).then_some((width, height))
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

    /// 画像のデータが大きすぎる。`max_bytes` は、入れられる最大のバイト数。
    ImageTooLarge { max_bytes: u64 },

    /// 画像のデータを PNG として読めない。
    InvalidImage,

    /// 保存先を開けない、読めない、または書けない。`message` は原因の説明。
    StorageUnavailable { message: String },

    /// 保存先の内容が壊れている、または扱えない形式である。`message` は原因の説明。
    StorageCorrupted { message: String },
}

impl fmt::Display for HistoryError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::EntryNotFound => f.write_str("entry not found"),
            Self::ImageTooLarge { max_bytes } => {
                write!(f, "image is larger than {max_bytes} bytes")
            }
            Self::InvalidImage => f.write_str("image is not a PNG"),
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

    /// 版 1 の保存先を、その版のコアが作った形で `dir` に作る。
    /// `rows` は (識別子, テキスト, 秒, ナノ秒, 並び順) で、並び順が大きいほど新しい。
    fn create_version_1(dir: &TempDir, rows: &[(i64, &str, i64, u32, i64)]) {
        tamper(
            dir,
            "BEGIN;

             CREATE TABLE entries (
                 id INTEGER PRIMARY KEY AUTOINCREMENT,
                 text TEXT NOT NULL,
                 copied_at_secs INTEGER NOT NULL,
                 copied_at_nanos INTEGER NOT NULL,
                 position INTEGER NOT NULL
             );
             CREATE UNIQUE INDEX entries_position ON entries (position);

             PRAGMA user_version = 1;

             COMMIT;",
        );

        let conn = rusqlite::Connection::open(store_path(dir)).unwrap();
        for row in rows {
            conn.execute(
                "INSERT INTO entries (id, text, copied_at_secs, copied_at_nanos, position)
                 VALUES (?1, ?2, ?3, ?4, ?5)",
                rusqlite::params![row.0, row.1, row.2, row.3, row.4],
            )
            .unwrap();
        }
    }

    fn user_version(dir: &TempDir) -> i64 {
        rusqlite::Connection::open(store_path(dir))
            .unwrap()
            .query_row("PRAGMA user_version", [], |row| row.get(0))
            .unwrap()
    }

    #[test]
    fn 版_1_の保存先は_内容と順序と識別子と時刻を保って開ける() {
        let dir = tempfile::tempdir().unwrap();
        create_version_1(
            &dir,
            &[
                (3, "古い", 10, 0, 4),
                (7, "新しい\n2 行目", 30, 500, 9),
                (5, "中ほど", -1, 999_999_500, 6),
            ],
        );

        let history = History::open(store_path(&dir)).unwrap();

        let entries = history.entries();
        assert_eq!(texts(&history), ["新しい\n2 行目", "中ほど", "古い"]);
        assert_eq!(
            entries.iter().map(|e| e.id).collect::<Vec<_>>(),
            [EntryId(7), EntryId(5), EntryId(3)]
        );
        assert_eq!(
            entries[0].copied_at,
            SystemTime::UNIX_EPOCH + Duration::new(30, 500)
        );
        assert_eq!(
            entries[1].copied_at,
            SystemTime::UNIX_EPOCH - Duration::new(0, 500)
        );
        assert_eq!(user_version(&dir), 2);
    }

    #[test]
    fn 版_1_から開いた履歴は_開き直しても同じで_消えた識別子を再利用しない() {
        let dir = tempfile::tempdir().unwrap();
        create_version_1(&dir, &[(1, "a", 1, 0, 0), (2, "b", 2, 0, 1)]);
        // 識別子 9 まで採番済みで、3〜9 の項目は消えている。
        tamper(
            &dir,
            "UPDATE sqlite_sequence SET seq = 9 WHERE name = 'entries'",
        );

        let mut history = History::open(store_path(&dir)).unwrap();
        let before = history.entries();
        drop(history);
        history = History::open(store_path(&dir)).unwrap();
        assert_eq!(history.entries(), before);

        history.add("c".to_string(), at(3)).unwrap();

        assert_eq!(texts(&history), ["c", "b", "a"]);
        assert_eq!(history.entries()[0].id, EntryId(10));
    }

    #[test]
    fn 版_1_からの移行が途中で失敗したら_保存先は版_1_のまま変わらない() {
        let dir = tempfile::tempdir().unwrap();
        create_version_1(&dir, &[(1, "a", 1, 0, 0), (2, "b", 2, 0, 1)]);
        // 移行が作る表と同じ名前の表を先に置いて、移行を途中で失敗させる。
        tamper(&dir, "CREATE TABLE images (other TEXT)");
        let before = std::fs::read(store_path(&dir)).unwrap();

        let result = History::open(store_path(&dir));

        assert!(result.is_err());
        assert_eq!(std::fs::read(store_path(&dir)).unwrap(), before);
        assert_eq!(user_version(&dir), 1);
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

    /// 幅と高さが `width`・`height` で、続きが `body` の PNG の先頭部分。
    /// 履歴は PNG を先頭の IHDR までしか読まないので、画像としては完全でなくてよい。
    fn png(width: u32, height: u32, body: &[u8]) -> Vec<u8> {
        let mut data = b"\x89PNG\r\n\x1a\n\x00\x00\x00\x0dIHDR".to_vec();
        data.extend_from_slice(&width.to_be_bytes());
        data.extend_from_slice(&height.to_be_bytes());
        data.extend_from_slice(body);

        data
    }

    fn paths(paths: &[&str]) -> Vec<String> {
        paths.iter().map(|p| p.to_string()).collect()
    }

    fn contents(history: &History) -> Vec<Content> {
        history.entries().into_iter().map(|e| e.content).collect()
    }

    fn text(text: &str) -> Content {
        Content::Text {
            text: text.to_string(),
        }
    }

    fn files(files: &[&str]) -> Content {
        Content::Files {
            paths: paths(files),
        }
    }

    /// テキスト "a"、画像（3×2）、ファイル 2 つを、この順に追加した履歴。
    fn mixed_history(limit: usize) -> (TempDir, History) {
        let (dir, mut history) = open_new(limit);
        history.add("a".to_string(), at(1)).unwrap();
        history.add_image(png(3, 2, b"pixels"), at(2)).unwrap();
        history
            .add_files(paths(&["/tmp/a.txt", "/tmp/b.txt"]), at(3))
            .unwrap();

        (dir, history)
    }

    #[test]
    fn テキストと画像とファイルの項目が_1_つの履歴に新しい順で並ぶ() {
        let (_dir, history) = mixed_history(DEFAULT_LIMIT);

        assert_eq!(
            contents(&history),
            [
                files(&["/tmp/a.txt", "/tmp/b.txt"]),
                Content::Image {
                    width: 3,
                    height: 2,
                    byte_size: png(3, 2, b"pixels").len() as u64,
                },
                text("a"),
            ]
        );
        assert_eq!(
            history
                .entries()
                .iter()
                .map(|e| e.copied_at)
                .collect::<Vec<_>>(),
            [at(3), at(2), at(1)]
        );
    }

    #[test]
    fn 項目の_text_は_テキストの項目ではそのテキストで_ほかでは空() {
        let (_dir, history) = mixed_history(DEFAULT_LIMIT);

        assert_eq!(texts(&history), ["", "", "a"]);
    }

    #[test]
    fn 画像のデータは_項目ごとに取れる() {
        let (_dir, mut history) = mixed_history(DEFAULT_LIMIT);
        history.add_image(png(1, 1, b"other"), at(4)).unwrap();
        let entries = history.entries();

        assert_eq!(history.image_data(entries[0].id), Ok(png(1, 1, b"other")));
        assert_eq!(history.image_data(entries[2].id), Ok(png(3, 2, b"pixels")));
    }

    #[test]
    fn 画像でない項目や無い項目の画像のデータは_項目が無いエラーになる() {
        let (_dir, mut history) = mixed_history(DEFAULT_LIMIT);
        let entries = history.entries();
        history.remove(entries[1].id).unwrap();

        for entry in entries {
            assert_eq!(
                history.image_data(entry.id),
                Err(HistoryError::EntryNotFound)
            );
        }
    }

    #[test]
    fn 画像とファイルの項目は_開き直しても残る() {
        let (dir, history) = mixed_history(DEFAULT_LIMIT);
        let before = history.entries();
        drop(history);

        let reopened = History::open(store_path(&dir)).unwrap();

        assert_eq!(reopened.entries(), before);
        assert_eq!(reopened.image_data(before[1].id), Ok(png(3, 2, b"pixels")));
    }

    #[test]
    fn 同じデータの画像を追加すると_項目を増やさず先頭に移す() {
        let (_dir, mut history) = mixed_history(DEFAULT_LIMIT);
        let id_of_image = history.entries()[1].id;

        history.add_image(png(3, 2, b"pixels"), at(4)).unwrap();

        let entries = history.entries();
        assert_eq!(entries.len(), 3);
        assert_eq!(entries[0].id, id_of_image);
        assert_eq!(entries[0].copied_at, at(4));
        assert_eq!(entries[1].content, files(&["/tmp/a.txt", "/tmp/b.txt"]));
    }

    #[test]
    fn 開き直した後でも_同じデータの画像は先頭に移すだけになる() {
        let (dir, history) = mixed_history(DEFAULT_LIMIT);
        let id_of_image = history.entries()[1].id;
        drop(history);
        let mut reopened = History::open(store_path(&dir)).unwrap();

        reopened.add_image(png(3, 2, b"pixels"), at(4)).unwrap();

        assert_eq!(reopened.entries().len(), 3);
        assert_eq!(reopened.entries()[0].id, id_of_image);
    }

    #[test]
    fn 幅と高さとバイト数が同じでも_データが違う画像は別の項目になる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add_image(png(3, 2, b"pixels"), at(1)).unwrap();
        history.add_image(png(3, 2, b"PIXELS"), at(2)).unwrap();

        assert_eq!(history.entries().len(), 2);
    }

    #[test]
    fn 同じ並びのパスのファイルを追加すると_項目を増やさず先頭に移す() {
        let (_dir, mut history) = mixed_history(DEFAULT_LIMIT);
        history.add("b".to_string(), at(4)).unwrap();
        let id_of_files = history.entries()[1].id;

        history
            .add_files(paths(&["/tmp/a.txt", "/tmp/b.txt"]), at(5))
            .unwrap();

        let entries = history.entries();
        assert_eq!(entries.len(), 4);
        assert_eq!(entries[0].id, id_of_files);
        assert_eq!(entries[0].copied_at, at(5));
    }

    #[test]
    fn パスの並びが違うファイルは別の項目になる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add_files(paths(&["/a", "/b"]), at(1)).unwrap();
        history.add_files(paths(&["/b", "/a"]), at(2)).unwrap();
        history.add_files(paths(&["/a"]), at(3)).unwrap();

        assert_eq!(
            contents(&history),
            [files(&["/a"]), files(&["/b", "/a"]), files(&["/a", "/b"])]
        );
    }

    #[test]
    fn パスと同じ文字列のテキストは_ファイルの項目と別の項目になる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add_files(paths(&["/a"]), at(1)).unwrap();
        history.add("/a".to_string(), at(2)).unwrap();

        assert_eq!(contents(&history), [text("/a"), files(&["/a"])]);
    }

    #[test]
    fn パスが_1_つも無いファイルは追加しない() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history.add_files(Vec::new(), at(1)).unwrap();

        assert_eq!(contents(&history), []);
    }

    #[test]
    fn 画像とファイルの項目も_同じ上限で古いものから消える() {
        let (_dir, mut history) = mixed_history(2);
        let id_of_image = history.entries()[1].id;

        history.add_image(png(1, 1, b"new"), at(4)).unwrap();

        assert_eq!(history.entries().len(), 2);
        assert_eq!(
            history.entries()[1].content,
            files(&["/tmp/a.txt", "/tmp/b.txt"])
        );
        assert_eq!(
            history.image_data(id_of_image),
            Err(HistoryError::EntryNotFound)
        );
    }

    /// 保存先に残っている、画像のデータの数とファイルのパスの数。
    fn stored_details(dir: &TempDir) -> (i64, i64) {
        let conn = rusqlite::Connection::open(store_path(dir)).unwrap();
        let count = |table: &str| {
            conn.query_row(&format!("SELECT COUNT(*) FROM {table}"), [], |row| {
                row.get(0)
            })
            .unwrap()
        };

        (count("images"), count("file_paths"))
    }

    #[test]
    fn 項目が消えると_保存した画像のデータとパスも消える() {
        let (dir, mut history) = mixed_history(DEFAULT_LIMIT);
        assert_eq!(stored_details(&dir), (1, 2));

        for entry in history.entries() {
            history.remove(entry.id).unwrap();
        }
        assert_eq!(stored_details(&dir), (0, 0));

        let (dir, mut history) = mixed_history(DEFAULT_LIMIT);
        history.clear().unwrap();
        assert_eq!(stored_details(&dir), (0, 0));

        let (dir, mut history) = mixed_history(2);
        history.add("b".to_string(), at(4)).unwrap();
        history.add("c".to_string(), at(5)).unwrap();
        assert_eq!(stored_details(&dir), (0, 0));

        let (dir, history) = mixed_history(DEFAULT_LIMIT);
        drop(history);
        drop(History::open_with_limit(store_path(&dir), 0).unwrap());
        assert_eq!(stored_details(&dir), (0, 0));
    }

    #[test]
    fn 上限を超える大きさの画像は追加されず_大きすぎるエラーになる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        let header_len = png(1, 1, b"").len();
        let at_limit = png(1, 1, &vec![0; MAX_IMAGE_BYTES - header_len]);
        let over_limit = png(1, 1, &vec![0; MAX_IMAGE_BYTES - header_len + 1]);

        assert_eq!(history.add_image(at_limit, at(1)), Ok(()));
        assert_eq!(
            history.add_image(over_limit, at(2)),
            Err(HistoryError::ImageTooLarge {
                max_bytes: 20 * 1024 * 1024
            })
        );

        assert_eq!(history.entries().len(), 1);
    }

    #[test]
    fn png_でないデータの画像は追加されず_画像として読めないエラーになる() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        let zero_width = png(0, 1, b"pixels");
        let truncated = png(3, 2, b"")[..20].to_vec();

        for data in [Vec::new(), b"GIF89a".repeat(10), zero_width, truncated] {
            assert_eq!(
                history.add_image(data, at(1)),
                Err(HistoryError::InvalidImage)
            );
        }

        assert_eq!(contents(&history), []);
    }

    #[test]
    fn 画像の幅と高さは_png_のデータから読む() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);

        history
            .add_image(png(2560, 1440, b"pixels"), at(1))
            .unwrap();

        assert!(matches!(
            history.entries()[0].content,
            Content::Image {
                width: 2560,
                height: 1440,
                ..
            }
        ));
    }

    #[test]
    fn 保存先に書けないときは_画像とファイルの追加も失敗し_履歴は変わらない() {
        let (dir, mut history) = mixed_history(2);
        let before = history.entries();
        tamper(&dir, "ALTER TABLE images RENAME TO broken");

        let results = [
            history.add_image(png(1, 1, b"new"), at(4)),
            history.add_image(png(3, 2, b"pixels"), at(4)),
        ];

        for result in results {
            assert!(matches!(
                result,
                Err(HistoryError::StorageUnavailable { .. })
            ));
        }
        assert_eq!(history.entries(), before);
        drop(history);
        tamper(&dir, "ALTER TABLE broken RENAME TO images");
        assert_eq!(History::open(store_path(&dir)).unwrap().entries(), before);
    }

    #[test]
    fn ファイルの項目は_パスに語を含めば検索に一致する() {
        let (_dir, mut history) = open_new(DEFAULT_LIMIT);
        history.add("report の下書き".to_string(), at(1)).unwrap();
        history
            .add_files(paths(&["/Users/me/Report.pdf", "/Users/me/図.png"]), at(2))
            .unwrap();
        history
            .add_files(paths(&["/tmp/other.txt"]), at(3))
            .unwrap();

        let found = |query: &str| -> Vec<Content> {
            history
                .search(query)
                .into_iter()
                .map(|e| e.content)
                .collect()
        };
        let report = files(&["/Users/me/Report.pdf", "/Users/me/図.png"]);

        assert_eq!(found("report"), [report.clone(), text("report の下書き")]);
        assert_eq!(found("図 pdf"), [report]);
        assert_eq!(found("pdf other"), []);
    }

    #[test]
    fn 画像の項目は_語が_1_つでもあれば検索に一致しない() {
        let (_dir, history) = mixed_history(DEFAULT_LIMIT);

        assert_eq!(history.search(" "), history.entries());
        assert_eq!(
            history
                .search("a")
                .into_iter()
                .map(|e| e.content)
                .collect::<Vec<_>>(),
            [files(&["/tmp/a.txt", "/tmp/b.txt"]), text("a")]
        );
        assert_eq!(history.search("png"), []);
    }

    #[test]
    fn 保存された項目の種類やパスが不正なときは_壊れているとして失敗する() {
        for sql in [
            "UPDATE entries SET kind = 9 WHERE kind = 0",
            "DELETE FROM file_paths",
            "DELETE FROM images",
        ] {
            let (dir, history) = mixed_history(DEFAULT_LIMIT);
            drop(history);
            tamper(&dir, sql);

            let result = History::open(store_path(&dir));

            assert!(
                matches!(result, Err(HistoryError::StorageCorrupted { .. })),
                "{sql}"
            );
        }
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
