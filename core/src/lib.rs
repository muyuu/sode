//! sode のうち OS に依存しない部分。

mod ffi;
mod history;
mod names;
mod text;

uniffi::setup_scaffolding!();

pub use history::{Content, Entry, EntryId, History, HistoryError};
pub use names::rank_by_name;
