//! 名前を持つ候補（アプリなど）の、入力での絞り込み。

use crate::text::fold_case;

/// `candidates` のうち `query` に一致するものの位置を、一致の強い順に返す。
///
/// 候補 1 つは、同じものを指す名前の並び（表示される名前と英語の名前など）。
/// `query` を空白で区切った語のすべてを、どれか 1 つの名前が含むときに一致する。
/// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
///
/// 一致の強さは、強い順に次の 3 段階。候補の強さは、その名前のうち最も強いもの。
/// 同じ強さの候補は、`candidates` での順に並ぶ。
///
/// 1. 名前が `query` で始まる。
/// 2. どの語も、名前の中のどれかの語の先頭に一致する。
///    名前の中の語は、文字と数字以外で区切ったもの。
/// 3. どの語も、名前のどこかに含まれる。
///
/// `query` が空か空白だけのときは、何も返さない。
pub fn rank_by_name(query: &str, candidates: &[Vec<String>]) -> Vec<usize> {
    rank_by_name_and_score(
        query,
        candidates.iter().map(|names| (names.as_slice(), 0.0)),
    )
}

/// [`rank_by_name`] と同じ条件で絞り、名前と点の組 `candidates` での位置を、点の高いものを優先した順に返す。
///
/// 点で順番が変わるのは、強さが 1 と 2 のものどうしと、3 のものどうし。
/// 3 のものは、点が高くても、1 と 2 のものより先に並ばない。
/// 点が同じものは、[`rank_by_name`] と同じ順に並ぶ。
pub(crate) fn rank_by_name_and_score<'a>(
    query: &str,
    candidates: impl Iterator<Item = (&'a [String], f64)>,
) -> Vec<usize> {
    let terms: Vec<String> = query.split_whitespace().map(fold_case).collect();
    if terms.is_empty() {
        return Vec::new();
    }

    let mut ranked: Vec<(Strength, f64, usize)> = candidates
        .enumerate()
        .filter_map(|(index, (names, score))| {
            let strength = names
                .iter()
                .filter_map(|name| strength(name, &terms))
                .min()?;

            Some((strength, score, index))
        })
        .collect();
    ranked.sort_by(|(a, a_score, _), (b, b_score, _)| {
        let is_substring = |strength: &Strength| *strength == Strength::Substring;

        is_substring(a)
            .cmp(&is_substring(b))
            .then(b_score.total_cmp(a_score))
            .then(a.cmp(b))
    });

    ranked.into_iter().map(|(_, _, index)| index).collect()
}

/// 一致の強さ。強いものほど小さい。
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
enum Strength {
    Prefix,
    WordPrefix,
    Substring,
}

/// `terms` は [`fold_case`] を通した、空でない語の並び。一致しないときは `None`。
fn strength(name: &str, terms: &[String]) -> Option<Strength> {
    let name = fold_case(name);

    if !terms.iter().all(|term| name.contains(term.as_str())) {
        return None;
    }

    if name.starts_with(&terms.join(" ")) {
        return Some(Strength::Prefix);
    }

    let starts_a_word = |term: &String| {
        name.split(|c: char| !c.is_alphanumeric())
            .any(|word| word.starts_with(term.as_str()))
    };
    if terms.iter().all(starts_a_word) {
        return Some(Strength::WordPrefix);
    }

    Some(Strength::Substring)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn candidates(names: &[&[&str]]) -> Vec<Vec<String>> {
        names
            .iter()
            .map(|names| names.iter().map(|name| name.to_string()).collect())
            .collect()
    }

    #[test]
    fn 空の入力では_何も返さない() {
        let candidates = candidates(&[&["Calendar"]]);

        assert_eq!(rank_by_name("", &candidates), Vec::<usize>::new());
        assert_eq!(rank_by_name("  ", &candidates), Vec::<usize>::new());
    }

    #[test]
    fn 名前に含まれる入力で絞られる() {
        let candidates = candidates(&[&["Calendar"], &["Notes"], &["Calculator"]]);

        assert_eq!(rank_by_name("cal", &candidates), vec![0, 2]);
    }

    #[test]
    fn 大文字と小文字を区別しない() {
        let candidates = candidates(&[&["TextEdit"], &["Émile"]]);

        assert_eq!(rank_by_name("TEXTEDIT", &candidates), vec![0]);
        assert_eq!(rank_by_name("émILE", &candidates), vec![1]);
    }

    #[test]
    fn どの名前でも一致する() {
        let candidates = candidates(&[&["カレンダー", "Calendar"], &["メモ", "Notes"]]);

        assert_eq!(rank_by_name("カレ", &candidates), vec![0]);
        assert_eq!(rank_by_name("calen", &candidates), vec![0]);
        assert_eq!(rank_by_name("notes", &candidates), vec![1]);
    }

    #[test]
    fn 空白で区切った語のすべてを含む名前に一致する() {
        let candidates = candidates(&[&["Google Chrome"], &["Google Drive"], &["Chromium"]]);

        assert_eq!(rank_by_name("goo chr", &candidates), vec![0]);
        assert_eq!(rank_by_name("chrome  google", &candidates), vec![0]);
    }

    #[test]
    fn 語は_1_つの名前の中で探す() {
        let candidates = candidates(&[&["カレンダー", "Calendar"]]);

        assert_eq!(rank_by_name("カレ cal", &candidates), Vec::<usize>::new());
    }

    #[test]
    fn 先頭の一致_語の先頭の一致_途中の一致の順に並ぶ() {
        let candidates = candidates(&[&["Xcode"], &["Visual Studio Code"], &["Console"]]);

        assert_eq!(rank_by_name("co", &candidates), vec![2, 1, 0]);
    }

    #[test]
    fn 記号で区切られた語の先頭にも一致する() {
        let candidates = candidates(&[&["Encode"], &["zoom.us"], &["Hex-Fiend"]]);

        assert_eq!(rank_by_name("us", &candidates), vec![1]);
        assert_eq!(rank_by_name("fi", &candidates), vec![2]);
        assert_eq!(rank_by_name("e", &candidates), vec![0, 2]);
    }

    #[test]
    fn 候補の強さは_最も強く一致した名前で決まる() {
        let candidates = candidates(&[&["Encoder"], &["設定", "Console"]]);

        assert_eq!(rank_by_name("co", &candidates), vec![1, 0]);
    }

    #[test]
    fn 同じ強さの候補は_渡した順に並ぶ() {
        let candidates = candidates(&[&["Notes"], &["Notion"], &["Notability"]]);

        assert_eq!(rank_by_name("not", &candidates), vec![0, 1, 2]);
    }

    #[test]
    fn 語をまたぐ入力は_空白の数が違っても先頭の一致になる() {
        let candidates = candidates(&[&["My App Store"], &["App Store"]]);

        assert_eq!(rank_by_name("app  st", &candidates), vec![1, 0]);
    }
}
