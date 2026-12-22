use std::collections::HashMap;
use std::path::Path;

use rusqlite::{Connection, params};

use super::{AppUsageError, Score};
use crate::storage::{self, Schema, StorageError};

const SCHEMA: Schema = Schema {
    table: "app_usage",
    migrations: &MIGRATIONS,
};

const MIGRATIONS: [&str; 2] = [
    // score は opened_at の時点での値。
    "
    CREATE TABLE app_usage (
        app TEXT PRIMARY KEY,
        score REAL NOT NULL,
        opened_at INTEGER NOT NULL
    );
    ",
    // app は「プラグインの id:候補の id」にする。版 1 では、アプリの識別子だけがこの形でない。
    "
    UPDATE app_usage SET app = 'app:' || app
    WHERE app NOT LIKE 'folder:%' AND app NOT LIKE 'system:%';
    ",
];

/// アプリを開いた記録の保存先。
#[derive(Debug)]
pub(super) struct Store {
    conn: Connection,
}

impl Store {
    /// 古い版の保存先は、今の版に移行する。移行に失敗したときは、保存先は元の版のまま変わらない。
    pub(super) fn open(path: &Path) -> Result<Self, AppUsageError> {
        let conn = storage::open(path, &SCHEMA)?;

        Ok(Self { conn })
    }

    pub(super) fn load(&self) -> Result<HashMap<String, Score>, AppUsageError> {
        let mut statement = self
            .conn
            .prepare("SELECT app, score, opened_at FROM app_usage")?;

        let mut rows = statement.query([])?;
        let mut scores = HashMap::new();
        while let Some(row) = rows.next()? {
            let score = Score {
                value: row.get(1)?,
                at: row.get(2)?,
            };
            scores.insert(row.get(0)?, score);
        }

        Ok(scores)
    }

    /// `app` の点を入れる。既にあるときは置き換える。
    pub(super) fn put(&mut self, app: &str, score: Score) -> Result<(), AppUsageError> {
        self.conn.execute(
            "INSERT OR REPLACE INTO app_usage (app, score, opened_at) VALUES (?1, ?2, ?3)",
            params![app, score.value, score.at],
        )?;

        Ok(())
    }
}

impl From<StorageError> for AppUsageError {
    fn from(error: StorageError) -> Self {
        match error {
            StorageError::Unavailable { message } => Self::StorageUnavailable { message },
            StorageError::Corrupted { message } => Self::StorageCorrupted { message },
        }
    }
}

impl From<rusqlite::Error> for AppUsageError {
    fn from(error: rusqlite::Error) -> Self {
        StorageError::from(error).into()
    }
}
