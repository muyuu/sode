//! sode のうち OS に依存しない部分。

mod history;

pub use history::{Entry, EntryId, History, HistoryError};
