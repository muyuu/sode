# sode

キーボードから使う、macOS / Windows 向けのランチャー。クリップボードの履歴とスニペットを、使っているアプリにそのまま貼り付けられる。

ホットキー（macOS は ⌥Space、Windows は Alt+Space）を押して、打つだけで使える。

| 打つもの | できること |
|---|---|
| アプリの名前 | アプリを起動する |
| `1 + 2 * 3` のような式 | 計算して、結果をコピーする |
| `cb` + Enter | クリップボードの履歴から選んで貼り付ける |
| `sp` + Enter | 登録したスニペットから選んで貼り付ける |

ホットキーの変更、ログイン時の自動起動、アプリを探すフォルダの追加は、設定からできる。

## macOS に入れる

macOS 13 以降で動く。ビルドするので、[Xcode](https://apps.apple.com/jp/app/xcode/id497799835) と [Rust](https://rustup.rs) が要る。

1. リポを取得する。

   ```bash
   git clone https://github.com/muyuu/sode.git
   ```

   ```bash
   cd sode
   ```

2. ビルドして、`/Applications` に入れる。

   ```bash
   env DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer apps/macos/install-app.sh
   ```

3. 起動する。メニューバーにアイコンが出る。

   ```bash
   open /Applications/Sode.app
   ```

4. 「システム設定」の「プライバシーとセキュリティ」>「アクセシビリティ」で、「+」から `Sode.app` を追加してオンにする。使っているアプリに貼り付けるために要る。

[macOS 版の使い方](docs/guide/macos.md)に、操作と設定、新しい版への入れ替え方、消し方がある。新しい版に入れ替えても許可が外れないようにするには、[許可を保つ](docs/guide/macos.md#許可を保つ)を見る。

## Windows に入れる

Windows 10 / 11 向け。自動テストだけで確かめていて、実際の画面や貼り付けは未確認。ビルドするので、次のものが要る。

- [Git](https://git-scm.com/downloads/win)
- [Rust](https://rustup.rs)（MSVC のツールチェーン。rustup の既定）
- Visual Studio か Build Tools for Visual Studio の「C++ によるデスクトップ開発」
- [.NET SDK](https://dotnet.microsoft.com/download) 10

1. リポを取得する。

   ```powershell
   git clone https://github.com/muyuu/sode.git
   ```

   ```powershell
   cd sode
   ```

2. ビルドする。初回は数分かかる。

   ```powershell
   powershell -ExecutionPolicy Bypass -File apps\windows\build.ps1
   ```

3. 起動する。タスクバーの通知領域にアイコンが出る。

   ```powershell
   apps\windows\build\Sode.exe
   ```

操作と設定は、[Windows 版の使い方](docs/guide/windows.md)にある。

## 履歴の扱い

- 履歴とスニペットは、使っているパソコンの中だけに保存する。sode は外部と通信しない。
- 履歴は、新しいものから 1000 件まで残る。
- パスワードマネージャーなどが「履歴に残さない」印を付けたコピーは、履歴に入らない。印を付けないアプリからコピーしたパスワードは、履歴に入る。
- 保存したファイルは、暗号化しない。

## 開発

Issue と Pull Request は、メンテナだけが作成できる。

開発用のドキュメントは、[docs/development.md](docs/development.md) と [docs/architecture.md](docs/architecture.md) にある。

## ライセンス

[MIT](LICENSE)
