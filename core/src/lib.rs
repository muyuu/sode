//! sode のうち OS に依存しない部分。

mod app_usage;
mod calculation;
mod ffi;
mod history;
mod launcher;
mod names;
mod platform;
mod snippet_manager;
mod snippets;
mod storage;
mod text;

uniffi::setup_scaffolding!();

pub use app_usage::{AppCandidate, AppUsage, AppUsageError};
pub use calculation::{Calculation, CalculationError, calculate};
pub use history::{Content, Entry, EntryId, History, HistoryError};
pub use launcher::{
    CalculationProblem, ClipboardContent, Launcher, LauncherAction, LauncherApplication,
    LauncherConfirmationFailure, LauncherEmptyReason, LauncherFolder, LauncherIcon, LauncherItem,
    LauncherKeyword, LauncherMode, LauncherOutcome, LauncherRow, LauncherState, LauncherStores,
    SystemCommand,
};
pub use names::rank_by_name;
pub use snippet_manager::{SnippetEditing, SnippetManager, SnippetManagerState, SnippetProblem};
pub use snippets::{Snippet, SnippetError, SnippetId, Snippets};
