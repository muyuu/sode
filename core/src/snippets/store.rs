use std::path::Path;

use rusqlite::{Connection, params};

use super::{Snippet, SnippetError, SnippetId};
use crate::storage::{self, Schema, StorageError};

const SCHEMA: Schema = Schema {
    table: "snippets",
    migrations: &MIGRATIONS,
};

const MIGRATIONS: [&str; 1] = [
    // id は AUTOINCREMENT にして、消えたスニペットの値が再利用されないようにする。
    "
    CREATE TABLE snippets (
        id INTEGER PRIMARY KEY AUTOINCREMENT,
        name TEXT NOT NULL,
        body TEXT NOT NULL
    );
    ",
];

/// スニペットの保存先。
#[derive(Debug)]
pub(super) struct Store {
    conn: Connection,
}

impl Store {
    /// 古い版の保存先は、今の版に移行する。移行に失敗したときは、保存先は元の版のまま変わらない。
    pub(super) fn open(path: &Path) -> Result<Self, SnippetError> {
        let conn = storage::open(path, &SCHEMA)?;

        Ok(Self { conn })
    }

    /// 全部のスニペットを返す。順序は決まっていない。
    pub(super) fn load(&self) -> Result<Vec<Snippet>, SnippetError> {
        let mut statement = self.conn.prepare("SELECT id, name, body FROM snippets")?;

        let mut rows = statement.query([])?;
        let mut snippets = Vec::new();
        while let Some(row) = rows.next()? {
            snippets.push(Snippet {
                id: id_from_sql(row.get(0)?)?,
                name: row.get(1)?,
                body: row.get(2)?,
            });
        }

        Ok(snippets)
    }

    /// 新しいスニペットを入れて、採番した識別子を返す。
    pub(super) fn insert(&mut self, name: &str, body: &str) -> Result<SnippetId, SnippetError> {
        self.conn.execute(
            "INSERT INTO snippets (name, body) VALUES (?1, ?2)",
            params![name, body],
        )?;

        id_from_sql(self.conn.last_insert_rowid())
    }

    pub(super) fn update(
        &mut self,
        id: SnippetId,
        name: &str,
        body: &str,
    ) -> Result<(), SnippetError> {
        self.conn.execute(
            "UPDATE snippets SET name = ?1, body = ?2 WHERE id = ?3",
            params![name, body, id_to_sql(id)],
        )?;

        Ok(())
    }

    pub(super) fn delete(&mut self, id: SnippetId) -> Result<(), SnippetError> {
        self.conn
            .execute("DELETE FROM snippets WHERE id = ?1", params![id_to_sql(id)])?;

        Ok(())
    }
}

fn id_from_sql(id: i64) -> Result<SnippetId, SnippetError> {
    u64::try_from(id)
        .map(SnippetId)
        .map_err(|_| SnippetError::StorageCorrupted {
            message: format!("invalid snippet id {id}"),
        })
}

fn id_to_sql(id: SnippetId) -> i64 {
    i64::try_from(id.0).expect("識別子は SQLite の rowid から作るので i64 に収まる")
}

impl From<StorageError> for SnippetError {
    fn from(error: StorageError) -> Self {
        match error {
            StorageError::Unavailable { message } => Self::StorageUnavailable { message },
            StorageError::Corrupted { message } => Self::StorageCorrupted { message },
        }
    }
}

impl From<rusqlite::Error> for SnippetError {
    fn from(error: rusqlite::Error) -> Self {
        StorageError::from(error).into()
    }
}
