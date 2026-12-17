# AGENTS.md

sode は macOS / Windows 向けのクリップボード履歴とスニペットのアプリ。

## ドキュメントの置き場所

| 場所 | 読む人 | 内容 |
|---|---|---|
| `AGENTS.md` | エージェント | 開発の進め方 |
| `README.md` | アプリを使う人 | アプリの説明と入れ方 |
| `docs/guide/` | アプリを使う人 | OS ごとの使い方 |
| `docs/` の直下 | 開発する人 | 開発用のドキュメント |

## 進め方

- 仕様を issue に書く。issue には、満たすべき振る舞いを書く。
- issue を満たす PR を出す。PR の本文に `Closes #<issue 番号>` を書く。
- 差分を確かめたら、`gh pr merge <PR 番号> --auto --merge` でオートマージを付ける。CI が通ると、自動でマージされる。
- main へ直接コミットしない。
- コミットは、`core`・`macos`・`windows` の単位で分け、scope に書く（例: `feat(macos): …`）。同じ機能でも、macOS と Windows は別のコミットにする。
  - 分けると途中のコミットがビルドできなくなるとき（コアのインターフェイスの変更と、それに合わせたアプリの修正など）は、1 つにまとめる。

## 構成

[docs/architecture.md](docs/architecture.md) を読んでから変更する。

## コミット前に通すもの

```bash
cargo fmt --all --check
cargo clippy --workspace --all-targets -- -D warnings
cargo test --workspace
```
