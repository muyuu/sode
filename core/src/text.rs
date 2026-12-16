//! 文字列の比べ方のうち、検索と絞り込みで共通のもの。

/// 大文字と小文字を区別せずに比べるための形にする。ASCII 以外の文字も対象。
// `str::to_lowercase` は語末の Σ だけを ς にするので、同じ文字が位置によって
// 一致しなくなる。位置に依らないよう 1 文字ずつ変換する。
pub(crate) fn fold_case(text: &str) -> String {
    text.chars().flat_map(char::to_lowercase).collect()
}
