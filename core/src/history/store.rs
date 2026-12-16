use std::collections::HashMap;
use std::path::Path;
use std::time::{Duration, SystemTime};

use rusqlite::{Connection, OptionalExtension, Row, Transaction, params};

use super::{Clip, Content, Entry, EntryId, HistoryError};
use crate::storage::{self, Schema, StorageError};

const SCHEMA: Schema = Schema {
    table: "entries",
    migrations: &MIGRATIONS,
};

const MIGRATIONS: [&str; 2] = [
    // id は AUTOINCREMENT にして、消えた項目の値が再利用されないようにする。
    // 並び順は position で持つ。copied_at は時計の巻き戻りで前後しうるため、順序に使わない。
    "
    CREATE TABLE entries (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        text TEXT NOT NULL,
        copied_at_secs INTEGER NOT NULL,
        copied_at_nanos INTEGER NOT NULL,
        position INTEGER NOT NULL
    );
    CREATE UNIQUE INDEX entries_position ON entries (position);
    ",
    // entries.text は、テキストの項目のほかでは空文字列にする。
    // 画像のデータは、項目の一覧を読むときに触れずに済むよう別の表に置き、その表でも
    // 幅や高さだけを読めるよう最後の列にする。
    "
    ALTER TABLE entries ADD COLUMN kind INTEGER NOT NULL DEFAULT 0;

    CREATE TABLE images (
        entry_id INTEGER PRIMARY KEY REFERENCES entries (id) ON DELETE CASCADE,
        width INTEGER NOT NULL,
        height INTEGER NOT NULL,
        byte_size INTEGER NOT NULL,
        data BLOB NOT NULL
    );

    CREATE TABLE file_paths (
        entry_id INTEGER NOT NULL REFERENCES entries (id) ON DELETE CASCADE,
        ordinal INTEGER NOT NULL,
        path TEXT NOT NULL,
        PRIMARY KEY (entry_id, ordinal)
    );
    ",
];

const KIND_TEXT: i64 = 0;
const KIND_IMAGE: i64 = 1;
const KIND_FILES: i64 = 2;

const NEXT_POSITION: &str = "(SELECT COALESCE(MAX(position), -1) + 1 FROM entries)";

/// 履歴の保存先。
#[derive(Debug)]
pub(super) struct Store {
    conn: Connection,
}

impl Store {
    /// 古い版の保存先は、今の版に移行する。移行に失敗したときは、保存先は元の版のまま変わらない。
    pub(super) fn open(path: &Path) -> Result<Self, HistoryError> {
        let conn = storage::open(path, &SCHEMA)?;

        // 項目を消したときに、その画像のデータとファイルのパスも消えるようにする。
        // SQLite は、接続ごとに有効にしないと外部キーを見ない。
        conn.pragma_update(None, "foreign_keys", true)?;

        Ok(Self { conn })
    }

    /// 全項目を新しい順に返す。
    pub(super) fn load(&self) -> Result<Vec<Entry>, HistoryError> {
        let mut paths = self.load_file_paths()?;

        let mut statement = self.conn.prepare(
            "SELECT entries.id, kind, text, width, height, byte_size,
                    copied_at_secs, copied_at_nanos
             FROM entries LEFT JOIN images ON images.entry_id = entries.id
             ORDER BY position DESC",
        )?;

        let mut rows = statement.query([])?;
        let mut entries = Vec::new();
        while let Some(row) = rows.next()? {
            entries.push(entry_from_row(row, &mut paths)?);
        }

        Ok(entries)
    }

    fn load_file_paths(&self) -> Result<HashMap<i64, Vec<String>>, HistoryError> {
        let mut statement = self
            .conn
            .prepare("SELECT entry_id, path FROM file_paths ORDER BY entry_id, ordinal")?;

        let mut rows = statement.query([])?;
        let mut paths: HashMap<i64, Vec<String>> = HashMap::new();
        while let Some(row) = rows.next()? {
            paths.entry(row.get(0)?).or_default().push(row.get(1)?);
        }

        Ok(paths)
    }

    /// 新しい項目を先頭に入れて `evicted` の項目を消し、採番した識別子を返す。
    ///
    /// 失敗したときは、どちらも行われない。
    pub(super) fn insert(
        &mut self,
        clip: &Clip,
        copied_at: SystemTime,
        evicted: &[EntryId],
    ) -> Result<EntryId, HistoryError> {
        let (secs, nanos) = encode_time(copied_at)?;

        let tx = self.conn.transaction()?;

        let (kind, text) = match clip {
            Clip::Text(text) => (KIND_TEXT, text.as_str()),
            Clip::Image { .. } => (KIND_IMAGE, ""),
            Clip::Files(_) => (KIND_FILES, ""),
        };
        tx.execute(
            &format!(
                "INSERT INTO entries (kind, text, copied_at_secs, copied_at_nanos, position)
                 VALUES (?1, ?2, ?3, ?4, {NEXT_POSITION})"
            ),
            params![kind, text, secs, nanos],
        )?;
        let rowid = tx.last_insert_rowid();
        let id = id_from_sql(rowid)?;

        insert_details(&tx, rowid, clip)?;

        for evicted_id in evicted {
            tx.execute(
                "DELETE FROM entries WHERE id = ?1",
                params![id_to_sql(*evicted_id)],
            )?;
        }

        tx.commit()?;

        Ok(id)
    }

    /// `id` の項目を先頭に移し、時刻を `copied_at` にする。
    pub(super) fn move_to_front(
        &mut self,
        id: EntryId,
        copied_at: SystemTime,
    ) -> Result<(), HistoryError> {
        let (secs, nanos) = encode_time(copied_at)?;

        self.conn.execute(
            &format!(
                "UPDATE entries
                 SET copied_at_secs = ?1, copied_at_nanos = ?2, position = {NEXT_POSITION}
                 WHERE id = ?3"
            ),
            params![secs, nanos, id_to_sql(id)],
        )?;

        Ok(())
    }

    /// `id` の項目の画像のデータ。その項目が無い、または画像の項目でないときは `None`。
    pub(super) fn image_data(&self, id: EntryId) -> Result<Option<Vec<u8>>, HistoryError> {
        let data = self
            .conn
            .query_row(
                "SELECT data FROM images WHERE entry_id = ?1",
                params![id_to_sql(id)],
                |row| row.get(0),
            )
            .optional()?;

        Ok(data)
    }

    /// `id` の項目の画像のデータが `png` と同じかどうか。
    pub(super) fn image_data_equals(&self, id: EntryId, png: &[u8]) -> Result<bool, HistoryError> {
        let equals = self.conn.query_row(
            "SELECT EXISTS (SELECT 1 FROM images WHERE entry_id = ?1 AND data = ?2)",
            params![id_to_sql(id), png],
            |row| row.get(0),
        )?;

        Ok(equals)
    }

    /// `ids` の項目を消す。失敗したときは、どれも消えない。
    pub(super) fn delete(&mut self, ids: &[EntryId]) -> Result<(), HistoryError> {
        let tx = self.conn.transaction()?;

        for id in ids {
            tx.execute("DELETE FROM entries WHERE id = ?1", params![id_to_sql(*id)])?;
        }

        tx.commit()?;

        Ok(())
    }

    pub(super) fn clear(&mut self) -> Result<(), HistoryError> {
        self.conn.execute("DELETE FROM entries", [])?;

        Ok(())
    }
}

fn insert_details(tx: &Transaction<'_>, rowid: i64, clip: &Clip) -> Result<(), HistoryError> {
    match clip {
        Clip::Text(_) => {}
        Clip::Image { png, width, height } => {
            tx.execute(
                "INSERT INTO images (entry_id, width, height, byte_size, data)
                 VALUES (?1, ?2, ?3, ?4, ?5)",
                params![rowid, width, height, png.len() as i64, png],
            )?;
        }
        Clip::Files(paths) => {
            for (ordinal, path) in paths.iter().enumerate() {
                tx.execute(
                    "INSERT INTO file_paths (entry_id, ordinal, path) VALUES (?1, ?2, ?3)",
                    params![rowid, ordinal as i64, path],
                )?;
            }
        }
    }

    Ok(())
}

fn entry_from_row(
    row: &Row<'_>,
    paths: &mut HashMap<i64, Vec<String>>,
) -> Result<Entry, HistoryError> {
    let rowid: i64 = row.get(0)?;
    let kind: i64 = row.get(1)?;

    let content = match kind {
        KIND_TEXT => Content::Text { text: row.get(2)? },
        KIND_IMAGE => Content::Image {
            width: row.get(3)?,
            height: row.get(4)?,
            byte_size: {
                let byte_size: i64 = row.get(5)?;

                u64::try_from(byte_size).map_err(|_| HistoryError::StorageCorrupted {
                    message: format!("invalid image byte size {byte_size}"),
                })?
            },
        },
        KIND_FILES => Content::Files {
            paths: paths
                .remove(&rowid)
                .ok_or_else(|| HistoryError::StorageCorrupted {
                    message: format!("files entry {rowid} has no paths"),
                })?,
        },
        _ => {
            return Err(HistoryError::StorageCorrupted {
                message: format!("unknown entry kind {kind}"),
            });
        }
    };

    Ok(Entry::new(
        id_from_sql(rowid)?,
        content,
        decode_time(row.get(6)?, row.get(7)?)?,
    ))
}

fn id_from_sql(id: i64) -> Result<EntryId, HistoryError> {
    u64::try_from(id)
        .map(EntryId)
        .map_err(|_| HistoryError::StorageCorrupted {
            message: format!("invalid entry id {id}"),
        })
}

fn id_to_sql(id: EntryId) -> i64 {
    i64::try_from(id.0).expect("識別子は SQLite の rowid から作るので i64 に収まる")
}

/// UNIX エポックからの秒（エポックより前は負）と、その秒の中のナノ秒に分ける。
fn encode_time(time: SystemTime) -> Result<(i64, u32), HistoryError> {
    let out_of_range = || HistoryError::StorageUnavailable {
        message: "copied_at is out of the storable range".to_string(),
    };

    match time.duration_since(SystemTime::UNIX_EPOCH) {
        Ok(after) => {
            let secs = i64::try_from(after.as_secs()).map_err(|_| out_of_range())?;

            Ok((secs, after.subsec_nanos()))
        }
        Err(error) => {
            let before = error.duration();
            let secs = i64::try_from(before.as_secs()).map_err(|_| out_of_range())?;

            if before.subsec_nanos() == 0 {
                Ok((-secs, 0))
            } else {
                Ok((-secs - 1, 1_000_000_000 - before.subsec_nanos()))
            }
        }
    }
}

fn decode_time(secs: i64, nanos: u32) -> Result<SystemTime, HistoryError> {
    let whole = Duration::from_secs(secs.unsigned_abs());
    let base = if secs >= 0 {
        SystemTime::UNIX_EPOCH.checked_add(whole)
    } else {
        SystemTime::UNIX_EPOCH.checked_sub(whole)
    };

    base.filter(|_| nanos < 1_000_000_000)
        .and_then(|base| base.checked_add(Duration::from_nanos(nanos.into())))
        .ok_or_else(|| HistoryError::StorageCorrupted {
            message: format!("invalid copied_at {secs}.{nanos:09}"),
        })
}

impl From<StorageError> for HistoryError {
    fn from(error: StorageError) -> Self {
        match error {
            StorageError::Unavailable { message } => Self::StorageUnavailable { message },
            StorageError::Corrupted { message } => Self::StorageCorrupted { message },
        }
    }
}

impl From<rusqlite::Error> for HistoryError {
    fn from(error: rusqlite::Error) -> Self {
        StorageError::from(error).into()
    }
}
