mod store;

use std::fmt;
use std::path::PathBuf;

use store::Store;

use crate::text::fold_case;

/// スニペットの識別子。
///
/// 1 つの保存先の中で一意で、開き直しても、名前や本文を変えても変わらない。
/// スニペットが消えた後も同じ値は再利用されない。
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct SnippetId(u64);

uniffi::custom_newtype!(SnippetId, u64);

/// 名前を付けて取っておく、決まった文面。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct Snippet {
    pub id: SnippetId,

    /// 一覧で見分けるための名前。空でなく、前後に空白が無い。
    pub name: String,

    /// 貼り付ける文面。空でない。
    pub body: String,
}

/// スニペットの集まり。
///
/// 内容は保存先のファイルに書かれ、同じパスで開き直すと元のまま戻る。
/// 変更する操作が失敗したときは、スニペットも保存先も変わらない。
#[derive(Debug)]
pub struct Snippets {
    // 保存先の内容の写し。保存先への書き込みが成功した後にだけ更新する。名前の順に並べておく。
    snippets: Vec<Snippet>,

    store: Store,
}

impl Snippets {
    /// `path` に保存するスニペットを開く。
    ///
    /// `path` にファイルが無いときは、途中のディレクトリも含めて作り、スニペットは 1 つも無い。
    /// 履歴の保存先とは別のファイルにする。
    ///
    /// 保存先を開けない・読めないときは [`SnippetError::StorageUnavailable`]、
    /// 内容が壊れているとき、スニペットの保存先でないときは
    /// [`SnippetError::StorageCorrupted`] を返す。どちらの場合も保存先には手を加えない。
    pub fn open(path: PathBuf) -> Result<Self, SnippetError> {
        let store = Store::open(&path)?;

        let mut snippets = store.load()?;
        sort(&mut snippets);

        Ok(Self { snippets, store })
    }

    /// スニペットを追加して、追加したものを返す。
    ///
    /// `name` は、前後の空白を落として保存する。`body` は、そのまま保存する。
    /// 同じ名前のスニペットがあっても追加する。
    ///
    /// 空白を落とした `name` が空のときは [`SnippetError::EmptyName`]、`body` が
    /// 空文字列のときは [`SnippetError::EmptyBody`] を返す。両方のときは `EmptyName`。
    /// 空白だけの `body` は、空として扱わない。
    /// 保存先に書けないときは [`SnippetError::StorageUnavailable`] を返す。
    pub fn add(&mut self, name: String, body: String) -> Result<Snippet, SnippetError> {
        let name = validated(&name, &body)?;

        let id = self.store.insert(name, &body)?;
        let snippet = Snippet {
            id,
            name: name.to_string(),
            body,
        };

        self.snippets.push(snippet.clone());
        sort(&mut self.snippets);

        Ok(snippet)
    }

    /// `id` のスニペットの名前と本文を変えて、変えた後のものを返す。識別子は変わらない。
    ///
    /// `name` と `body` の扱いと、空のときのエラーは、[`Snippets::add`] と同じ。
    /// そのスニペットが無いときは [`SnippetError::SnippetNotFound`] を、
    /// 保存先に書けないときは [`SnippetError::StorageUnavailable`] を返す。
    pub fn update(
        &mut self,
        id: SnippetId,
        name: String,
        body: String,
    ) -> Result<Snippet, SnippetError> {
        let name = validated(&name, &body)?;
        let index = self.position_of(id)?;

        self.store.update(id, name, &body)?;
        let snippet = Snippet {
            id,
            name: name.to_string(),
            body,
        };

        self.snippets[index] = snippet.clone();
        sort(&mut self.snippets);

        Ok(snippet)
    }

    /// `id` のスニペットを削除する。
    ///
    /// そのスニペットが無いときは [`SnippetError::SnippetNotFound`] を、
    /// 保存先に書けないときは [`SnippetError::StorageUnavailable`] を返す。
    pub fn remove(&mut self, id: SnippetId) -> Result<(), SnippetError> {
        let index = self.position_of(id)?;

        self.store.delete(id)?;
        self.snippets.remove(index);

        Ok(())
    }

    fn position_of(&self, id: SnippetId) -> Result<usize, SnippetError> {
        self.snippets
            .iter()
            .position(|s| s.id == id)
            .ok_or(SnippetError::SnippetNotFound)
    }

    /// 全部のスニペットを、名前の順に返す。
    ///
    /// 名前は、大文字と小文字を区別せずに、文字のコードの順で比べる。数字、英字、ひらがな、
    /// カタカナ、漢字の順になり、漢字は読みの順にならない。OS の言語の設定によらない。
    /// 大文字と小文字だけが違う名前は大文字が先に、同じ名前は先に追加したものが先に並ぶ。
    pub fn all(&self) -> Vec<Snippet> {
        self.snippets.clone()
    }

    /// `query` の語をすべて含むスニペットを、名前の順に返す。
    ///
    /// `query` は空白（全角スペースを含む）で語に区切る。語は、名前か本文のどちらかに
    /// 含まれていればよく、語ごとに違うほうに含まれていてもよい。語の順序や位置は問わない。
    /// 語が 1 つも無い（空、または空白だけの）ときは、[`Snippets::all`] と同じく全部を返す。
    ///
    /// 大文字と小文字は、ASCII 以外の文字も含めて区別しない。
    /// ひらがなとカタカナ、全角と半角は区別する。
    pub fn search(&self, query: &str) -> Vec<Snippet> {
        let terms: Vec<String> = query.split_whitespace().map(fold_case).collect();

        self.snippets
            .iter()
            .filter(|snippet| {
                let name = fold_case(&snippet.name);
                let body = fold_case(&snippet.body);

                terms
                    .iter()
                    .all(|term| name.contains(term.as_str()) || body.contains(term.as_str()))
            })
            .cloned()
            .collect()
    }
}

/// 保存する形にした名前を返す。名前か本文が空のときは、エラーを返す。
fn validated<'a>(name: &'a str, body: &str) -> Result<&'a str, SnippetError> {
    let name = name.trim();

    if name.is_empty() {
        return Err(SnippetError::EmptyName);
    }
    if body.is_empty() {
        return Err(SnippetError::EmptyBody);
    }

    Ok(name)
}

fn sort(snippets: &mut [Snippet]) {
    // OS の照合順序は、OS とその言語の設定によって並びが変わるので使わない。
    snippets.sort_by_cached_key(|s| (fold_case(&s.name), s.name.clone(), s.id.0));
}

/// [`Snippets`] の操作の失敗。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
pub enum SnippetError {
    /// 指定した識別子のスニペットが無い。
    SnippetNotFound,

    /// 名前が空、または空白だけ。
    EmptyName,

    /// 本文が空。
    EmptyBody,

    /// 保存先を開けない、読めない、または書けない。`message` は原因の説明。
    StorageUnavailable { message: String },

    /// 保存先の内容が壊れている、または扱えない形式である。`message` は原因の説明。
    StorageCorrupted { message: String },
}

impl fmt::Display for SnippetError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::SnippetNotFound => f.write_str("snippet not found"),
            Self::EmptyName => f.write_str("name is empty"),
            Self::EmptyBody => f.write_str("body is empty"),
            Self::StorageUnavailable { message } => write!(f, "storage unavailable: {message}"),
            Self::StorageCorrupted { message } => write!(f, "storage corrupted: {message}"),
        }
    }
}

impl std::error::Error for SnippetError {}

#[cfg(test)]
mod tests {
    use tempfile::TempDir;

    use super::*;
    use crate::History;

    fn store_path(dir: &TempDir) -> PathBuf {
        dir.path().join("snippets.db")
    }

    /// 保存先のファイルを、スニペットを通さずに直接書き換える。
    fn tamper(dir: &TempDir, sql: &str) {
        rusqlite::Connection::open(store_path(dir))
            .unwrap()
            .execute_batch(sql)
            .unwrap();
    }

    /// 返した `TempDir` を捨てると保存先も消える。
    fn open_new() -> (TempDir, Snippets) {
        let dir = tempfile::tempdir().unwrap();
        let snippets = Snippets::open(store_path(&dir)).unwrap();

        (dir, snippets)
    }

    /// (名前, 本文) を先頭から順に追加したスニペット。
    fn snippets_of(pairs: &[(&str, &str)]) -> (TempDir, Snippets) {
        let (dir, mut snippets) = open_new();
        for (name, body) in pairs {
            snippets.add(name.to_string(), body.to_string()).unwrap();
        }

        (dir, snippets)
    }

    /// `names` の名前のスニペットを、先頭から順に追加したもの。
    fn snippets_named(names: &[&str]) -> (TempDir, Snippets) {
        let pairs: Vec<(&str, &str)> = names.iter().map(|name| (*name, "本文")).collect();

        snippets_of(&pairs)
    }

    fn names(snippets: &[Snippet]) -> Vec<&str> {
        snippets.iter().map(|s| s.name.as_str()).collect()
    }

    fn found(snippets: &Snippets, query: &str) -> Vec<String> {
        snippets.search(query).into_iter().map(|s| s.name).collect()
    }

    #[test]
    fn 保存先が無いときは_作って_スニペットの無い状態で開く() {
        let dir = tempfile::tempdir().unwrap();
        let path = dir.path().join("sode").join("snippets.db");

        let snippets = Snippets::open(path.clone()).unwrap();

        assert_eq!(snippets.all(), []);
        assert!(path.is_file());
    }

    #[test]
    fn 追加したスニペットは_識別子と名前と本文を持つ() {
        let (_dir, mut snippets) = open_new();

        let greeting = snippets
            .add("挨拶".to_string(), "お世話になっております。\n".to_string())
            .unwrap();
        let address = snippets
            .add("住所".to_string(), "東京都".to_string())
            .unwrap();

        assert_eq!(greeting.name, "挨拶");
        assert_eq!(greeting.body, "お世話になっております。\n");
        assert_ne!(greeting.id, address.id);
        assert_eq!(snippets.all(), [address, greeting]);
    }

    #[test]
    fn 一覧は_大文字と小文字を区別せずに_名前の順に並ぶ() {
        let (_dir, snippets) = snippets_named(&["cherry", "Banana", "apple", "Écran", "eau"]);

        assert_eq!(
            names(&snippets.all()),
            ["apple", "Banana", "cherry", "eau", "Écran"]
        );
    }

    #[test]
    fn 名前は_文字のコードの順で比べる() {
        let (_dir, snippets) =
            snippets_named(&["住所", "アドレス", "あいさつ", "Zoom", "abc", "2", "10"]);

        assert_eq!(
            names(&snippets.all()),
            ["10", "2", "abc", "Zoom", "あいさつ", "アドレス", "住所"]
        );
    }

    #[test]
    fn 大文字と小文字だけが違う名前は_大文字が先に並ぶ() {
        let (_dir, snippets) = snippets_named(&["abc", "ABC", "Abc"]);

        assert_eq!(names(&snippets.all()), ["ABC", "Abc", "abc"]);
    }

    #[test]
    fn 同じ名前のスニペットを複数持て_先に追加したものが先に並ぶ() {
        let (_dir, mut snippets) = open_new();

        let first = snippets.add("署名".to_string(), "1".to_string()).unwrap();
        let second = snippets.add("署名".to_string(), "2".to_string()).unwrap();
        let third = snippets.add("署名".to_string(), "1".to_string()).unwrap();

        assert_eq!(snippets.all(), [first, second, third]);
    }

    #[test]
    fn 名前の前後の空白は落とし_本文はそのまま保存する() {
        let (_dir, mut snippets) = open_new();

        let added = snippets
            .add(" \u{3000}署名 1\n".to_string(), "  --\n名前\n".to_string())
            .unwrap();

        assert_eq!(added.name, "署名 1");
        assert_eq!(added.body, "  --\n名前\n");
        assert_eq!(snippets.all(), [added]);
    }

    #[test]
    fn 名前が空か空白だけのスニペットは_追加できない() {
        let (_dir, mut snippets) = open_new();

        for name in ["", " ", "\u{3000}\n\t"] {
            assert_eq!(
                snippets.add(name.to_string(), "本文".to_string()),
                Err(SnippetError::EmptyName)
            );
        }
        assert_eq!(
            snippets.add(String::new(), String::new()),
            Err(SnippetError::EmptyName)
        );

        assert_eq!(snippets.all(), []);
    }

    #[test]
    fn 本文が空のスニペットは_追加できない() {
        let (_dir, mut snippets) = open_new();

        assert_eq!(
            snippets.add("名前".to_string(), String::new()),
            Err(SnippetError::EmptyBody)
        );

        assert_eq!(snippets.all(), []);
    }

    #[test]
    fn 空白だけの本文は_追加できる() {
        let (_dir, mut snippets) = open_new();

        let added = snippets.add("改行".to_string(), "\n".to_string()).unwrap();

        assert_eq!(added.body, "\n");
    }

    #[test]
    fn 名前と本文を変えられ_識別子は変わらず_名前の順に並び直る() {
        let (_dir, mut snippets) = snippets_named(&["a", "b", "c"]);
        let before = snippets.all();

        let updated = snippets
            .update(before[0].id, " d ".to_string(), "新しい本文".to_string())
            .unwrap();

        assert_eq!(
            updated,
            Snippet {
                id: before[0].id,
                name: "d".to_string(),
                body: "新しい本文".to_string(),
            }
        );
        assert_eq!(
            snippets.all(),
            [before[1].clone(), before[2].clone(), updated]
        );
    }

    #[test]
    fn 名前か本文が空になる変更は_できない() {
        let (_dir, mut snippets) = snippets_named(&["a"]);
        let before = snippets.all();
        let id = before[0].id;

        assert_eq!(
            snippets.update(id, " ".to_string(), "本文".to_string()),
            Err(SnippetError::EmptyName)
        );
        assert_eq!(
            snippets.update(id, "a".to_string(), String::new()),
            Err(SnippetError::EmptyBody)
        );

        assert_eq!(snippets.all(), before);
    }

    #[test]
    fn 無いスニペットの変更は失敗し_何も変わらない() {
        let (_dir, mut snippets) = snippets_named(&["a", "b"]);
        let removed = snippets.all()[0].id;
        snippets.remove(removed).unwrap();
        let before = snippets.all();

        let result = snippets.update(removed, "c".to_string(), "本文".to_string());

        assert_eq!(result, Err(SnippetError::SnippetNotFound));
        assert_eq!(snippets.all(), before);
    }

    #[test]
    fn スニペットを削除できる() {
        let (_dir, mut snippets) = snippets_named(&["a", "b", "c"]);
        let before = snippets.all();

        assert_eq!(snippets.remove(before[1].id), Ok(()));

        assert_eq!(snippets.all(), [before[0].clone(), before[2].clone()]);
    }

    #[test]
    fn 無いスニペットの削除は失敗し_何も変わらない() {
        let (_dir, mut snippets) = snippets_named(&["a", "b"]);
        let removed = snippets.all()[0].id;
        snippets.remove(removed).unwrap();

        assert_eq!(snippets.remove(removed), Err(SnippetError::SnippetNotFound));

        assert_eq!(names(&snippets.all()), ["b"]);
    }

    #[test]
    fn 削除した後に追加したスニペットは_消えたものと識別子が重ならない() {
        let (dir, mut snippets) = snippets_named(&["a", "b"]);
        let ids_before: Vec<SnippetId> = snippets.all().into_iter().map(|s| s.id).collect();
        for id in &ids_before {
            snippets.remove(*id).unwrap();
        }

        let added = snippets.add("c".to_string(), "本文".to_string()).unwrap();
        assert!(!ids_before.contains(&added.id));

        snippets.remove(added.id).unwrap();
        drop(snippets);
        let mut reopened = Snippets::open(store_path(&dir)).unwrap();
        let added_after_reopen = reopened.add("d".to_string(), "本文".to_string()).unwrap();

        assert!(!ids_before.contains(&added_after_reopen.id));
        assert_ne!(added_after_reopen.id, added.id);
    }

    #[test]
    fn 検索すると_名前か本文に語を含むスニペットを_名前の順に取得できる() {
        let (_dir, snippets) = snippets_of(&[
            ("住所", "東京都渋谷区"),
            ("挨拶", "お世話になっております。"),
            ("会社の住所", "東京都港区"),
            ("東京の天気", "晴れ"),
        ]);

        assert_eq!(found(&snippets, "住所"), ["会社の住所", "住所"]);
        assert_eq!(found(&snippets, "世話"), ["挨拶"]);
        assert_eq!(
            found(&snippets, "東京"),
            ["会社の住所", "住所", "東京の天気"]
        );
        assert_eq!(found(&snippets, "大阪"), [] as [&str; 0]);
    }

    #[test]
    fn 検索の語は_名前と本文に分かれて含まれていてもよい() {
        let (_dir, snippets) = snippets_of(&[
            ("住所", "東京都渋谷区"),
            ("会社の住所", "東京都港区"),
            ("渋谷の店", "ラーメン"),
        ]);

        assert_eq!(found(&snippets, "住所 渋谷"), ["住所"]);
        assert_eq!(found(&snippets, "港区\u{3000}会社"), ["会社の住所"]);
        assert_eq!(found(&snippets, "  渋谷 \t 住所\n"), ["住所"]);
        assert_eq!(found(&snippets, "住所 ラーメン"), [] as [&str; 0]);
    }

    #[test]
    fn 検索は_大文字と小文字を区別しない() {
        let (_dir, snippets) = snippets_of(&[("Git", "git commit --amend"), ("École", "ＡＢＣ")]);

        assert_eq!(found(&snippets, "GIT"), ["Git"]);
        assert_eq!(found(&snippets, "AMEND"), ["Git"]);
        assert_eq!(found(&snippets, "école ａｂｃ"), ["École"]);
    }

    #[test]
    fn 語の無い検索は_全部を返す() {
        let (_dir, snippets) = snippets_named(&["b", "a"]);

        assert_eq!(snippets.search(""), snippets.all());
        assert_eq!(snippets.search(" \u{3000}\t"), snippets.all());
    }

    #[test]
    fn 追加と変更と削除は_開き直しても残り_識別子も変わらない() {
        let (dir, mut snippets) = snippets_named(&["a", "b", "c"]);
        let all = snippets.all();
        snippets
            .update(all[0].id, "z".to_string(), "変えた本文\n".to_string())
            .unwrap();
        snippets.remove(all[1].id).unwrap();
        let before = snippets.all();
        drop(snippets);

        let reopened = Snippets::open(store_path(&dir)).unwrap();

        assert_eq!(names(&reopened.all()), ["c", "z"]);
        assert_eq!(reopened.all(), before);
    }

    #[test]
    fn 保存先を読めないときは_開くのに失敗する() {
        let dir = tempfile::tempdir().unwrap();

        let result = Snippets::open(dir.path().to_path_buf());

        assert!(matches!(
            result,
            Err(SnippetError::StorageUnavailable { .. })
        ));
    }

    #[test]
    fn 保存先が_sqlite_のファイルでないときは_壊れているとして失敗し_中身に触れない() {
        let dir = tempfile::tempdir().unwrap();
        let garbage = "これはスニペットのファイルではない".repeat(100);
        std::fs::write(store_path(&dir), &garbage).unwrap();

        let result = Snippets::open(store_path(&dir));

        assert!(matches!(result, Err(SnippetError::StorageCorrupted { .. })));
        assert_eq!(std::fs::read_to_string(store_path(&dir)).unwrap(), garbage);
    }

    #[test]
    fn 保存先がスニペットのものでない_sqlite_のファイルのときは_壊れているとして失敗し_中身に触れない()
     {
        for sql in [
            "CREATE TABLE other (value TEXT)",
            "CREATE TABLE other (value TEXT); PRAGMA user_version = 1",
        ] {
            let dir = tempfile::tempdir().unwrap();
            tamper(&dir, sql);
            let before = std::fs::read(store_path(&dir)).unwrap();

            let result = Snippets::open(store_path(&dir));

            assert!(
                matches!(result, Err(SnippetError::StorageCorrupted { .. })),
                "{sql}"
            );
            assert_eq!(std::fs::read(store_path(&dir)).unwrap(), before);
        }
    }

    #[test]
    fn 履歴の保存先は_スニペットとして開けず_スニペットの保存先は_履歴として開けない() {
        let dir = tempfile::tempdir().unwrap();
        let history_path = dir.path().join("history.db");
        drop(History::open(history_path.clone()).unwrap());
        drop(Snippets::open(store_path(&dir)).unwrap());
        let history_before = std::fs::read(&history_path).unwrap();
        let snippets_before = std::fs::read(store_path(&dir)).unwrap();

        assert!(matches!(
            Snippets::open(history_path.clone()),
            Err(SnippetError::StorageCorrupted { .. })
        ));
        assert!(matches!(
            History::open(store_path(&dir)),
            Err(crate::HistoryError::StorageCorrupted { .. })
        ));

        assert_eq!(std::fs::read(&history_path).unwrap(), history_before);
        assert_eq!(std::fs::read(store_path(&dir)).unwrap(), snippets_before);
    }

    #[test]
    fn 保存先が知らない版のときは_壊れているとして失敗する() {
        let (dir, snippets) = open_new();
        drop(snippets);
        tamper(&dir, "PRAGMA user_version = 999");

        let result = Snippets::open(store_path(&dir));

        assert!(matches!(result, Err(SnippetError::StorageCorrupted { .. })));
    }

    #[test]
    fn 保存された値が不正なときは_壊れているとして失敗する() {
        let (dir, snippets) = snippets_named(&["a"]);
        drop(snippets);
        tamper(&dir, "UPDATE snippets SET body = X'00FF'");

        let result = Snippets::open(store_path(&dir));

        assert!(matches!(result, Err(SnippetError::StorageCorrupted { .. })));
    }

    #[test]
    fn 保存先に書けないときは_操作が失敗し_スニペットは変わらない() {
        let (dir, mut snippets) = snippets_named(&["a", "b"]);
        let before = snippets.all();
        tamper(&dir, "ALTER TABLE snippets RENAME TO broken");

        let results = [
            snippets.add("c".to_string(), "本文".to_string()).map(drop),
            snippets
                .update(before[0].id, "z".to_string(), "本文".to_string())
                .map(drop),
            snippets.remove(before[0].id),
        ];

        for result in results {
            assert!(matches!(
                result,
                Err(SnippetError::StorageUnavailable { .. })
            ));
        }
        assert_eq!(snippets.all(), before);
        drop(snippets);
        tamper(&dir, "ALTER TABLE broken RENAME TO snippets");
        assert_eq!(Snippets::open(store_path(&dir)).unwrap().all(), before);
    }
}
