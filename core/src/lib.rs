//! sode のうち OS に依存しない部分。

mod ffi;
mod history;

uniffi::setup_scaffolding!();

pub use history::{Content, Entry, EntryId, History, HistoryError};
