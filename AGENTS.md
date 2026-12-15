# AGENTS.md

sode は macOS / Windows 向けのクリップボード履歴とスニペットのアプリ。

## ドキュメントの置き場所

| 場所 | 読む人 | 内容 |
|---|---|---|
| `AGENTS.md` | エージェント | 開発の進め方 |
| `README.md` | アプリを使う人 | アプリの説明と使い方 |
| `docs/` | 開発する人 | 開発用のドキュメント |

使う人向けのドキュメントが README に収まらなくなったら、`docs/` の下に種類ごとのディレクトリを切って置く。

## 進め方

- 仕様を issue に書く。issue には、満たすべき振る舞いを書く。
- issue を満たす PR を出す。PR の本文に `Closes #<issue 番号>` を書く。
- main へ直接コミットしない。

## 構成

[docs/architecture.md](docs/architecture.md) を読んでから変更する。

## コミット前に通すもの

```bash
cargo fmt --all --check
cargo clippy --workspace --all-targets -- -D warnings
cargo test --workspace
```
