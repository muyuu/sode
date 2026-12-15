use std::fs;
use std::path::Path;
use std::time::{Duration, SystemTime};

use rusqlite::{Connection, ErrorCode, Row, params};

use super::{Entry, EntryId, HistoryError};

const SCHEMA_VERSION: i64 = 1;

// id は AUTOINCREMENT にして、消えた項目の値が再利用されないようにする。
// 並び順は position で持つ。copied_at は時計の巻き戻りで前後しうるため、順序に使わない。
const SCHEMA: &str = "
    BEGIN;

    CREATE TABLE entries (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        text TEXT NOT NULL,
        copied_at_secs INTEGER NOT NULL,
        copied_at_nanos INTEGER NOT NULL,
        position INTEGER NOT NULL
    );
    CREATE UNIQUE INDEX entries_position ON entries (position);

    PRAGMA user_version = 1;

    COMMIT;
";

const NEXT_POSITION: &str = "(SELECT COALESCE(MAX(position), -1) + 1 FROM entries)";

/// 履歴の保存先。
#[derive(Debug)]
pub(super) struct Store {
    conn: Connection,
}

impl Store {
    pub(super) fn open(path: &Path) -> Result<Self, HistoryError> {
        if let Some(parent) = path.parent() {
            fs::create_dir_all(parent).map_err(|e| HistoryError::StorageUnavailable {
                message: e.to_string(),
            })?;
        }

        let conn = Connection::open(path)?;

        let version: i64 = conn.query_row("PRAGMA user_version", [], |row| row.get(0))?;
        match version {
            // 版が 0 なのは、新しく作られた空のファイルか、履歴のものでない SQLite のファイル。
            0 => {
                let objects: i64 =
                    conn.query_row("SELECT COUNT(*) FROM sqlite_master", [], |row| row.get(0))?;
                if objects != 0 {
                    return Err(HistoryError::StorageCorrupted {
                        message: "not a history file".to_string(),
                    });
                }

                conn.execute_batch(SCHEMA)?;
            }
            SCHEMA_VERSION => {}
            _ => {
                return Err(HistoryError::StorageCorrupted {
                    message: format!("unknown schema version {version}"),
                });
            }
        }

        Ok(Self { conn })
    }

    /// 全項目を新しい順に返す。
    pub(super) fn load(&self) -> Result<Vec<Entry>, HistoryError> {
        let mut statement = self.conn.prepare(
            "SELECT id, text, copied_at_secs, copied_at_nanos FROM entries ORDER BY position DESC",
        )?;

        let mut rows = statement.query([])?;
        let mut entries = Vec::new();
        while let Some(row) = rows.next()? {
            entries.push(entry_from_row(row)?);
        }

        Ok(entries)
    }

    /// 新しい項目を先頭に入れて `evicted` の項目を消し、採番した識別子を返す。
    ///
    /// 失敗したときは、どちらも行われない。
    pub(super) fn insert(
        &mut self,
        text: &str,
        copied_at: SystemTime,
        evicted: &[EntryId],
    ) -> Result<EntryId, HistoryError> {
        let (secs, nanos) = encode_time(copied_at)?;

        let tx = self.conn.transaction()?;

        tx.execute(
            &format!(
                "INSERT INTO entries (text, copied_at_secs, copied_at_nanos, position)
                 VALUES (?1, ?2, ?3, {NEXT_POSITION})"
            ),
            params![text, secs, nanos],
        )?;
        let id = id_from_sql(tx.last_insert_rowid())?;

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

fn entry_from_row(row: &Row<'_>) -> Result<Entry, HistoryError> {
    Ok(Entry {
        id: id_from_sql(row.get(0)?)?,
        text: row.get(1)?,
        copied_at: decode_time(row.get(2)?, row.get(3)?)?,
    })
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

impl From<rusqlite::Error> for HistoryError {
    fn from(error: rusqlite::Error) -> Self {
        let message = error.to_string();

        let corrupted = match &error {
            rusqlite::Error::SqliteFailure(failure, _) => matches!(
                failure.code,
                ErrorCode::NotADatabase | ErrorCode::DatabaseCorrupt
            ),
            rusqlite::Error::FromSqlConversionFailure(..)
            | rusqlite::Error::InvalidColumnType(..)
            | rusqlite::Error::IntegralValueOutOfRange(..) => true,
            _ => false,
        };

        if corrupted {
            Self::StorageCorrupted { message }
        } else {
            Self::StorageUnavailable { message }
        }
    }
}
