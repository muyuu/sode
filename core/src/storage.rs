//! SQLite のファイルへの保存のうち、何を保存するかによらない部分。

use std::fs;
use std::path::Path;

use rusqlite::{Connection, ErrorCode};

/// 保存先のファイルの形。
pub(crate) struct Schema {
    /// 版 1 以降の保存先に必ずある表。別のものの保存先を開こうとしたことを、これで見分ける。
    pub(crate) table: &'static str,

    /// 添字 n の手順が、版 n の保存先を版 n + 1 にする。版 0 は空のファイル。
    ///
    /// 手順を書き換えると、その版で作られた保存先と形が食い違う。形を変えるときは、
    /// 末尾に手順を足す。
    pub(crate) migrations: &'static [&'static str],
}

/// 保存先の操作の失敗。
#[derive(Debug)]
pub(crate) enum StorageError {
    /// 保存先を開けない、読めない、または書けない。`message` は原因の説明。
    Unavailable { message: String },

    /// 保存先の内容が壊れている、または扱えない形式である。`message` は原因の説明。
    Corrupted { message: String },
}

/// `path` の保存先を開く。ファイルが無いときは、途中のディレクトリも含めて作る。
///
/// 古い版の保存先は、今の版に移行する。移行に失敗したときは、保存先は元の版のまま変わらない。
/// `schema` が知らない版の保存先と、`schema` のものでない保存先は、手を加えずに
/// [`StorageError::Corrupted`] を返す。
pub(crate) fn open(path: &Path, schema: &Schema) -> Result<Connection, StorageError> {
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| StorageError::Unavailable {
            message: e.to_string(),
        })?;
    }

    let mut conn = Connection::open(path)?;

    let version: i64 = conn.query_row("PRAGMA user_version", [], |row| row.get(0))?;
    let version = usize::try_from(version)
        .ok()
        .filter(|version| *version <= schema.migrations.len())
        .ok_or_else(|| StorageError::Corrupted {
            message: format!("unknown schema version {version}"),
        })?;

    // 版が 0 なのは、新しく作られた空のファイルか、sode のものでない SQLite のファイル。
    let unexpected = if version == 0 {
        conn.query_row("SELECT COUNT(*) != 0 FROM sqlite_master", [], |row| {
            row.get(0)
        })?
    } else {
        conn.query_row(
            "SELECT COUNT(*) = 0 FROM sqlite_master WHERE type = 'table' AND name = ?1",
            [schema.table],
            |row| row.get(0),
        )?
    };
    if unexpected {
        return Err(StorageError::Corrupted {
            message: format!("not a file of {}", schema.table),
        });
    }

    // 版の番号も同じトランザクションで書くので、途中で失敗すると手順ごと元に戻る。
    for (from, migration) in schema.migrations.iter().enumerate().skip(version) {
        let tx = conn.transaction()?;

        tx.execute_batch(migration)?;
        tx.pragma_update(None, "user_version", from as i64 + 1)?;

        tx.commit()?;
    }

    Ok(conn)
}

impl From<rusqlite::Error> for StorageError {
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
            Self::Corrupted { message }
        } else {
            Self::Unavailable { message }
        }
    }
}
