use crate::{Snippet, SnippetError, SnippetId, Snippets};

/// スニペットを追加・編集・削除する画面の状態。
///
/// 画面は、入力を [`SnippetManager::set_name`] と [`SnippetManager::set_body`] で渡し、
/// 操作を呼んで、その後の [`SnippetManager::state`] を描く。
/// 編集した内容は、[`SnippetManager::save`] で保存する。未保存の変更があるまま他へ移る操作
/// （`select`・`start_new`・`finish_editing`）は、先に保存する。保存できなければ移らない。
///
/// 保存先は持たず、操作のたびに受け取る。どの操作にも同じ保存先を渡す。
#[derive(Debug, Default)]
pub struct SnippetManager {
    editing: Option<SnippetEditing>,
    name: String,
    body: String,
    problem: Option<SnippetProblem>,
    deletion_candidate: Option<Snippet>,

    /// 追加をやめたときに戻るスニペット。
    edited_before_new: Option<SnippetId>,
}

/// [`SnippetManager`] の、描くための状態。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct SnippetManagerState {
    /// 保存してあるスニペット。名前の順。
    pub snippets: Vec<Snippet>,

    /// 編集しているもの。何も編集していない間は無い。
    pub editing: Option<SnippetEditing>,

    /// 編集している名前。
    pub name: String,

    /// 編集している本文。
    pub body: String,

    /// 保存していない入力があるか。
    pub has_unsaved_changes: bool,

    /// 最後の保存か削除ができなかった理由。できたときと、入力を書き換えたときに無くなる。
    pub problem: Option<SnippetProblem>,

    /// 削除してよいかを確かめているスニペット。確かめていない間は無い。
    pub deletion_candidate: Option<Snippet>,
}

/// スニペットの管理の画面で、編集しているもの。
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum SnippetEditing {
    /// 保存してあるスニペット。
    Existing { id: SnippetId },

    /// まだ保存していない、追加するスニペット。
    New,
}

/// スニペットの保存や削除ができなかった理由。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum SnippetProblem {
    /// 名前が空、または空白だけ。
    EmptyName,

    /// 本文が空。
    EmptyBody,

    /// 保存先を使えない。`message` は原因の説明。
    Storage { message: String },
}

impl SnippetManager {
    /// `store` のスニペットを並べ、先頭のものを編集する。
    pub fn new(store: &Snippets) -> Self {
        let mut manager = Self::default();
        manager.edit(store.all().first());

        manager
    }

    /// 描くための状態を返す。
    pub fn state(&self, store: &Snippets) -> SnippetManagerState {
        SnippetManagerState {
            snippets: store.all(),
            editing: self.editing,
            name: self.name.clone(),
            body: self.body.clone(),
            has_unsaved_changes: self.has_unsaved_changes(store),
            problem: self.problem.clone(),
            deletion_candidate: self.deletion_candidate.clone(),
        }
    }

    /// 編集している名前を、画面の入力のとおりにする。保存できなかった理由は消える。
    pub fn set_name(&mut self, name: String) {
        self.name = name;
        self.problem = None;
    }

    /// 編集している本文を、画面の入力のとおりにする。保存できなかった理由は消える。
    pub fn set_body(&mut self, body: String) {
        self.body = body;
        self.problem = None;
    }

    /// `id` のスニペットを編集する。移れたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、移らずに `false` を返す。
    pub fn select(&mut self, store: &mut Snippets, id: SnippetId) -> bool {
        if self.editing == Some(SnippetEditing::Existing { id }) {
            return true;
        }
        if !self.save_or_discard_draft(store) {
            return false;
        }

        self.edit(find(store, id).as_ref());
        true
    }

    /// 追加するスニペットの編集を始める。始められたら `true`。
    ///
    /// 未保存の変更は、先に保存する。保存できなければ、始めずに `false` を返す。
    /// 追加するスニペットは、[`SnippetManager::save`] するまで一覧に入らない。
    pub fn start_new(&mut self, store: &mut Snippets) -> bool {
        if !self.save_or_discard_draft(store) {
            return false;
        }

        if let Some(SnippetEditing::Existing { id }) = self.editing {
            self.edited_before_new = Some(id);
        }
        self.editing = Some(SnippetEditing::New);
        self.set_name(String::new());
        self.set_body(String::new());

        true
    }

    /// 編集を終える。画面を閉じる前に呼ぶ。終えられたら `true`。
    ///
    /// 未保存の変更は、保存する。保存できなければ `false` を返し、理由が `problem` に入る。
    pub fn finish_editing(&mut self, store: &mut Snippets) -> bool {
        self.save_or_discard_draft(store)
    }

    /// 編集している名前と本文を保存する。保存できたら `true`。
    ///
    /// 名前は、前後の空白を落として保存され、`name` もその形になる。
    /// 保存できなければ `false` を返し、理由が `problem` に入る。入力は変わらない。
    pub fn save(&mut self, store: &mut Snippets) -> bool {
        let Some(editing) = self.editing else {
            return true;
        };

        let name = self.name.clone();
        let body = self.body.clone();
        let result = match editing {
            SnippetEditing::Existing { id } => store.update(id, name, body),
            SnippetEditing::New => store.add(name, body),
        };

        match result {
            Ok(saved) => {
                self.edit(Some(&saved));
                true
            }
            Err(error) => {
                self.problem = Some(problem_of(error));
                false
            }
        }
    }

    /// 入力を、保存してある名前と本文に戻す。追加するスニペットの編集は、やめる。
    pub fn revert(&mut self, store: &Snippets) {
        match self.editing {
            Some(SnippetEditing::Existing { id }) => {
                self.edit(find(store, id).as_ref());
            }
            Some(SnippetEditing::New) => {
                let back = self
                    .edited_before_new
                    .and_then(|id| find(store, id))
                    .or_else(|| store.all().into_iter().next());
                self.edit(back.as_ref());
            }
            None => {}
        }
    }

    /// 編集しているスニペットを削除してよいか、確かめ始める。
    ///
    /// 確かめている間は、`deletion_candidate` にそのスニペットが入る。
    /// [`SnippetManager::confirm_deletion`] か [`SnippetManager::cancel_deletion`] で終える。
    /// 追加するスニペットは、保存していないので、確かめずに編集をやめる。
    pub fn request_deletion(&mut self, store: &Snippets) {
        match self.editing {
            Some(SnippetEditing::Existing { id }) => {
                self.deletion_candidate = find(store, id);
            }
            Some(SnippetEditing::New) => self.revert(store),
            None => {}
        }
    }

    /// 確かめていたスニペットを削除する。削除できたら `true`。
    ///
    /// 削除した後は、その次に並んでいたスニペット（無ければ前のもの）を編集する。
    /// 未保存の変更は、保存せずに捨てる。
    /// 削除できなければ `false` を返し、理由が `problem` に入る。入力は変わらない。
    pub fn confirm_deletion(&mut self, store: &mut Snippets) -> bool {
        let Some(candidate) = self.deletion_candidate.take() else {
            return false;
        };

        let index = store
            .all()
            .iter()
            .position(|s| s.id == candidate.id)
            .unwrap_or(0);

        match store.remove(candidate.id) {
            // もう無いのなら、削除できたのと変わらない。
            Ok(()) | Err(SnippetError::SnippetNotFound) => {}
            Err(error) => {
                self.problem = Some(problem_of(error));
                return false;
            }
        }

        let snippets = store.all();
        self.edit(snippets.get(index).or(snippets.last()));

        true
    }

    /// 削除をやめる。
    pub fn cancel_deletion(&mut self) {
        self.deletion_candidate = None;
    }

    fn has_unsaved_changes(&self, store: &Snippets) -> bool {
        match self.editing {
            Some(SnippetEditing::Existing { id }) => find(store, id)
                .is_some_and(|saved| self.name != saved.name || self.body != saved.body),
            Some(SnippetEditing::New) => !self.name.is_empty() || !self.body.is_empty(),
            None => false,
        }
    }

    /// 未保存の変更を保存する。何も書いていない追加は、やめる。
    fn save_or_discard_draft(&mut self, store: &mut Snippets) -> bool {
        if self.has_unsaved_changes(store) {
            return self.save(store);
        }

        if self.editing == Some(SnippetEditing::New) {
            self.revert(store);
        }
        true
    }

    fn edit(&mut self, snippet: Option<&Snippet>) {
        self.editing = snippet.map(|s| SnippetEditing::Existing { id: s.id });
        self.name = snippet.map(|s| s.name.clone()).unwrap_or_default();
        self.body = snippet.map(|s| s.body.clone()).unwrap_or_default();
        self.problem = None;
    }
}

fn find(store: &Snippets, id: SnippetId) -> Option<Snippet> {
    store.all().into_iter().find(|s| s.id == id)
}

fn problem_of(error: SnippetError) -> SnippetProblem {
    match error {
        SnippetError::EmptyName => SnippetProblem::EmptyName,
        SnippetError::EmptyBody => SnippetProblem::EmptyBody,
        SnippetError::StorageUnavailable { message }
        | SnippetError::StorageCorrupted { message } => SnippetProblem::Storage { message },
        SnippetError::SnippetNotFound => SnippetProblem::Storage {
            message: error.to_string(),
        },
    }
}

#[cfg(test)]
mod tests {
    use tempfile::TempDir;

    use super::*;

    /// 捨てるときに消える保存先のスニペットと、その管理の画面の状態。
    struct Fixture {
        dir: TempDir,
        store: Snippets,
        manager: SnippetManager,
    }

    impl Fixture {
        /// (名前, 本文) を先頭から順に追加したスニペットで作る。
        fn new(pairs: &[(&str, &str)]) -> Self {
            let dir = tempfile::tempdir().unwrap();
            let mut store = Snippets::open(dir.path().join("snippets.db")).unwrap();
            for (name, body) in pairs {
                store.add(name.to_string(), body.to_string()).unwrap();
            }

            let manager = SnippetManager::new(&store);

            Self {
                dir,
                store,
                manager,
            }
        }

        fn state(&self) -> SnippetManagerState {
            self.manager.state(&self.store)
        }

        /// 画面に並ぶスニペットの名前。
        fn names(&self) -> Vec<String> {
            self.state().snippets.into_iter().map(|s| s.name).collect()
        }

        /// 保存先にあるスニペットの名前。
        fn stored_names(&self) -> Vec<String> {
            self.store.all().into_iter().map(|s| s.name).collect()
        }

        fn stored_bodies(&self) -> Vec<String> {
            self.store.all().into_iter().map(|s| s.body).collect()
        }

        fn id_of(&self, name: &str) -> SnippetId {
            self.store
                .all()
                .into_iter()
                .find(|s| s.name == name)
                .unwrap()
                .id
        }

        fn editing_of(&self, name: &str) -> Option<SnippetEditing> {
            Some(SnippetEditing::Existing {
                id: self.id_of(name),
            })
        }

        fn set_name(&mut self, name: &str) {
            self.manager.set_name(name.to_string());
        }

        fn set_body(&mut self, body: &str) {
            self.manager.set_body(body.to_string());
        }

        fn select(&mut self, name: &str) -> bool {
            let id = self.id_of(name);
            self.manager.select(&mut self.store, id)
        }

        fn start_new(&mut self) -> bool {
            self.manager.start_new(&mut self.store)
        }

        fn finish_editing(&mut self) -> bool {
            self.manager.finish_editing(&mut self.store)
        }

        fn save(&mut self) -> bool {
            self.manager.save(&mut self.store)
        }

        fn revert(&mut self) {
            self.manager.revert(&self.store);
        }

        fn request_deletion(&mut self) {
            self.manager.request_deletion(&self.store);
        }

        fn confirm_deletion(&mut self) -> bool {
            self.manager.confirm_deletion(&mut self.store)
        }

        /// 保存先の表の名前を変えて、書き込みを失敗させる。`false` で元に戻す。
        fn break_storage(&self, is_broken: bool) {
            let sql = if is_broken {
                "ALTER TABLE snippets RENAME TO broken"
            } else {
                "ALTER TABLE broken RENAME TO snippets"
            };

            rusqlite::Connection::open(self.dir.path().join("snippets.db"))
                .unwrap()
                .execute_batch(sql)
                .unwrap();
        }
    }

    // 一覧と選択

    #[test]
    fn スニペットが無いときは_何も編集していない() {
        let fixture = Fixture::new(&[]);

        let state = fixture.state();
        assert!(state.snippets.is_empty());
        assert_eq!(state.editing, None);
        assert!(!state.has_unsaved_changes);
    }

    #[test]
    fn スニペットが名前の順に並び_先頭を編集している() {
        let fixture = Fixture::new(&[("b", "2"), ("a", "1")]);

        let state = fixture.state();
        assert_eq!(fixture.names(), ["a", "b"]);
        assert_eq!(state.editing, fixture.editing_of("a"));
        assert_eq!(state.name, "a");
        assert_eq!(state.body, "1");
        assert!(!state.has_unsaved_changes);
    }

    #[test]
    fn 別のスニペットを選ぶと_その名前と本文を編集する() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2\n3")]);

        assert!(fixture.select("b"));

        let state = fixture.state();
        assert_eq!(state.editing, fixture.editing_of("b"));
        assert_eq!(state.name, "b");
        assert_eq!(state.body, "2\n3");
    }

    // 変更と保存

    #[test]
    fn 名前か本文を書き換えると_未保存の変更がある() {
        let mut fixture = Fixture::new(&[("a", "1")]);

        fixture.set_body("1 と 2");
        assert!(fixture.state().has_unsaved_changes);

        fixture.set_body("1");
        assert!(!fixture.state().has_unsaved_changes);

        fixture.set_name("A");
        assert!(fixture.state().has_unsaved_changes);
    }

    #[test]
    fn 保存すると_スニペットが変わり_並び直り_未保存の変更が無くなる() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);
        let id = fixture.id_of("a");
        fixture.set_name(" c ");
        fixture.set_body("\t3\n");

        assert!(fixture.save());

        let state = fixture.state();
        assert_eq!(fixture.stored_names(), ["b", "c"]);
        assert_eq!(fixture.names(), ["b", "c"]);
        assert_eq!(state.editing, Some(SnippetEditing::Existing { id }));
        assert_eq!(state.name, "c");
        assert_eq!(state.body, "\t3\n");
        assert!(!state.has_unsaved_changes);
        assert_eq!(state.problem, None);
    }

    #[test]
    fn 名前か本文が空のままでは保存できず_理由が分かり_入力は残る() {
        let mut fixture = Fixture::new(&[("a", "1")]);

        fixture.set_name("  ");
        assert!(!fixture.save());
        assert_eq!(fixture.state().problem, Some(SnippetProblem::EmptyName));
        assert_eq!(fixture.state().name, "  ");

        fixture.set_name("b");
        fixture.set_body("");
        assert!(!fixture.save());
        let state = fixture.state();
        assert_eq!(state.problem, Some(SnippetProblem::EmptyBody));
        assert_eq!(state.name, "b");
        assert!(state.has_unsaved_changes);

        assert_eq!(fixture.stored_names(), ["a"]);
    }

    #[test]
    fn 書き換えると_前に保存できなかった理由は消える() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.set_body("");
        fixture.save();

        fixture.set_body("2");

        assert_eq!(fixture.state().problem, None);
    }

    #[test]
    fn 保存に失敗したときは_理由が分かり_入力は残り_直れば保存できる() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.set_name("b");
        fixture.set_body("2");
        fixture.break_storage(true);

        assert!(!fixture.save());

        let state = fixture.state();
        let Some(SnippetProblem::Storage { message }) = &state.problem else {
            panic!("保存先のエラーではない: {:?}", state.problem);
        };
        assert!(!message.is_empty());
        assert_eq!(state.name, "b");
        assert_eq!(state.body, "2");
        assert!(state.has_unsaved_changes);
        assert_eq!(fixture.names(), ["a"]);

        fixture.break_storage(false);
        assert!(fixture.save());
        assert_eq!(fixture.names(), ["b"]);
        assert_eq!(fixture.state().problem, None);
    }

    #[test]
    fn 変更を取り消すと_保存してある名前と本文に戻る() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.set_name("");
        fixture.set_body("2");
        fixture.save();

        fixture.revert();

        let state = fixture.state();
        assert_eq!(state.name, "a");
        assert_eq!(state.body, "1");
        assert!(!state.has_unsaved_changes);
        assert_eq!(state.problem, None);
    }

    // 未保存のまま離れる

    #[test]
    fn 未保存の変更があるまま別のスニペットを選ぶと_保存してから移る() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);
        fixture.set_body("1 と 2");

        assert!(fixture.select("b"));

        let state = fixture.state();
        assert_eq!(fixture.stored_bodies(), ["1 と 2", "2"]);
        assert_eq!(state.name, "b");
        assert!(!state.has_unsaved_changes);
    }

    #[test]
    fn 保存できない変更があるままでは_別のスニペットに移れない() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);
        let editing_a = fixture.editing_of("a");
        fixture.set_body("");

        assert!(!fixture.select("b"));

        let state = fixture.state();
        assert_eq!(state.editing, editing_a);
        assert_eq!(state.body, "");
        assert_eq!(state.problem, Some(SnippetProblem::EmptyBody));
    }

    #[test]
    fn 離れるときは_未保存の変更を保存し_保存できなければ離れられない() {
        let mut fixture = Fixture::new(&[("a", "1")]);

        assert!(fixture.finish_editing());

        fixture.set_body("2");
        assert!(fixture.finish_editing());
        assert_eq!(fixture.stored_bodies(), ["2"]);

        fixture.set_name("");
        assert!(!fixture.finish_editing());
        assert_eq!(fixture.state().problem, Some(SnippetProblem::EmptyName));
    }

    // 追加

    #[test]
    fn 追加を始めると_空の名前と本文を編集する() {
        let mut fixture = Fixture::new(&[("a", "1")]);

        assert!(fixture.start_new());

        let state = fixture.state();
        assert_eq!(state.editing, Some(SnippetEditing::New));
        assert_eq!(state.name, "");
        assert_eq!(state.body, "");
        assert!(!state.has_unsaved_changes);
        assert_eq!(fixture.names(), ["a"]);
    }

    #[test]
    fn 追加したものを保存すると_スニペットが増え_それを編集している() {
        let mut fixture = Fixture::new(&[("b", "2")]);
        fixture.start_new();
        fixture.set_name("a");
        fixture.set_body("1");
        assert!(fixture.state().has_unsaved_changes);

        assert!(fixture.save());

        let state = fixture.state();
        assert_eq!(fixture.names(), ["a", "b"]);
        assert_eq!(state.editing, fixture.editing_of("a"));
        assert!(!state.has_unsaved_changes);
    }

    #[test]
    fn 何も書いていない追加は_離れると無かったことになる() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.start_new();

        assert!(fixture.select("a"));

        let state = fixture.state();
        assert_eq!(fixture.names(), ["a"]);
        assert_eq!(state.editing, fixture.editing_of("a"));
        assert_eq!(state.problem, None);
    }

    #[test]
    fn 何も書いていない追加は_保存できず_理由が分かる() {
        let mut fixture = Fixture::new(&[]);
        fixture.start_new();

        assert!(!fixture.save());

        let state = fixture.state();
        assert_eq!(state.problem, Some(SnippetProblem::EmptyName));
        assert_eq!(state.editing, Some(SnippetEditing::New));
    }

    #[test]
    fn 書きかけの追加があるまま追加を始めると_保存してから次を始める() {
        let mut fixture = Fixture::new(&[]);
        fixture.start_new();
        fixture.set_name("a");
        fixture.set_body("1");

        assert!(fixture.start_new());

        let state = fixture.state();
        assert_eq!(fixture.names(), ["a"]);
        assert_eq!(state.editing, Some(SnippetEditing::New));
        assert_eq!(state.name, "");
    }

    #[test]
    fn 書きかけの追加を取り消すと_追加をやめて_元のスニペットに戻る() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);
        fixture.select("b");
        fixture.start_new();
        fixture.set_name("c");

        fixture.revert();

        let state = fixture.state();
        assert_eq!(fixture.names(), ["a", "b"]);
        assert_eq!(state.editing, fixture.editing_of("b"));
        assert_eq!(state.name, "b");
        assert!(!state.has_unsaved_changes);
    }

    // 削除

    #[test]
    fn 削除は_確認してから行う() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);

        fixture.request_deletion();
        assert_eq!(
            fixture.state().deletion_candidate.map(|s| s.name),
            Some("a".to_string())
        );
        assert_eq!(fixture.names(), ["a", "b"]);

        assert!(fixture.confirm_deletion());
        assert_eq!(fixture.state().deletion_candidate, None);
        assert_eq!(fixture.stored_names(), ["b"]);
        assert_eq!(fixture.names(), ["b"]);
    }

    #[test]
    fn 削除をやめると_何も変わらない() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.set_body("2");
        fixture.request_deletion();

        fixture.manager.cancel_deletion();

        let state = fixture.state();
        assert_eq!(state.deletion_candidate, None);
        assert_eq!(fixture.names(), ["a"]);
        assert_eq!(state.body, "2");
    }

    #[test]
    fn 削除すると_次のスニペットを編集し_最後のものを消すと前のものを編集する() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2"), ("c", "3")]);
        fixture.select("b");

        fixture.request_deletion();
        fixture.confirm_deletion();
        assert_eq!(fixture.state().editing, fixture.editing_of("c"));
        assert_eq!(fixture.state().name, "c");

        fixture.request_deletion();
        fixture.confirm_deletion();
        assert_eq!(fixture.state().editing, fixture.editing_of("a"));

        fixture.request_deletion();
        fixture.confirm_deletion();
        assert_eq!(fixture.state().editing, None);
        assert!(fixture.state().snippets.is_empty());
    }

    #[test]
    fn 未保存の変更があっても_削除できる() {
        let mut fixture = Fixture::new(&[("a", "1"), ("b", "2")]);
        fixture.set_body("");

        fixture.request_deletion();
        assert!(fixture.confirm_deletion());

        let state = fixture.state();
        assert_eq!(fixture.names(), ["b"]);
        assert_eq!(state.name, "b");
        assert!(!state.has_unsaved_changes);
        assert_eq!(state.problem, None);
    }

    #[test]
    fn 書きかけの追加の削除は_確認なしで追加をやめる() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.start_new();
        fixture.set_name("b");

        fixture.request_deletion();

        let state = fixture.state();
        assert_eq!(state.deletion_candidate, None);
        assert_eq!(state.editing, fixture.editing_of("a"));
        assert_eq!(fixture.names(), ["a"]);
    }

    #[test]
    fn 何も編集していないときの削除は_何もしない() {
        let mut fixture = Fixture::new(&[]);

        fixture.request_deletion();

        assert_eq!(fixture.state().deletion_candidate, None);
        assert!(!fixture.confirm_deletion());
    }

    #[test]
    fn 削除に失敗したときは_理由が分かり_スニペットも入力も残る() {
        let mut fixture = Fixture::new(&[("a", "1")]);
        fixture.set_body("2");
        fixture.request_deletion();
        fixture.break_storage(true);

        assert!(!fixture.confirm_deletion());

        let state = fixture.state();
        assert!(
            matches!(state.problem, Some(SnippetProblem::Storage { .. })),
            "保存先のエラーではない: {:?}",
            state.problem
        );
        assert_eq!(fixture.names(), ["a"]);
        assert_eq!(state.body, "2");
        assert_eq!(state.deletion_candidate, None);
    }
}
