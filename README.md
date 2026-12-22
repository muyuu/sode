# sode

キーボードから使う、macOS / Windows 向けのランチャー。クリップボードの履歴とスニペットを、使っているアプリにそのまま貼り付けられる。

ホットキー（macOS は ⌥Space、Windows は Alt+Space）を押して、打つだけで使える。

| 打つもの | できること |
|---|---|
| アプリの名前 | アプリを起動する |
| 登録したフォルダの名前（最初はダウンロード・デスクトップ・書類） | フォルダを開く |
| `スリープ` `再起動` `シャットダウン` `ロック` `ログアウト` `ミュート`（英語でも打てる） | パソコンを操作する |
| `ディスプレイ` `Bluetooth` `サウンド` などの、OS の設定の項目の名前（英語でも打てる） | 設定のその項目を開く |
| `終了`（`quit` でもよい） | sode を終了する |
| `1 + 2 * 3` のような式 | 計算して、結果をコピーする |
| `cb` + Enter | クリップボードの履歴から選んで貼り付ける |
| `sp` + Enter | 登録したスニペットから選んで貼り付ける |

ホットキーの変更、ログイン時の自動起動、アプリを探すフォルダと開くフォルダの登録は、設定からできる。

## macOS に入れる

Apple シリコンの Mac で、macOS 13 以降で動く。

1. [Sode-macos-arm64.zip](https://github.com/muyuu/sode/releases/latest/download/Sode-macos-arm64.zip) をダウンロードして展開し、`Sode.app` を「アプリケーション」フォルダに入れる。
2. `Sode.app` を開く。Apple の確認を受けていないアプリなので、警告が出て止まる。警告を閉じ、「システム設定」の「プライバシーとセキュリティ」の下のほうにある「このまま開く」を押す。この操作は、入れた後の 1 回だけでよい。
3. メニューバーにアイコンが出たら、「システム設定」の「プライバシーとセキュリティ」>「アクセシビリティ」で、「+」から `Sode.app` を追加してオンにする。使っているアプリに貼り付けるために要る。

[macOS 版の使い方](docs/guide/macos.md)に、操作と設定、新しい版への入れ替え方、消し方がある。

## Windows に入れる

64 ビット（x64）の Windows 10 / 11 向け。

1. [Sode-windows-x64.zip](https://github.com/muyuu/sode/releases/latest/download/Sode-windows-x64.zip) をダウンロードして展開し、`Sode.exe` を決まったフォルダに置く。ほかに入れるものは無い。
2. `Sode.exe` を開く。「Windows によって PC が保護されました」と出たら、「詳細情報」>「実行」を押す。署名の無いアプリなので出る。
3. タスクバーの通知領域に、アイコンが出る。

[Windows 版の使い方](docs/guide/windows.md)に、操作と設定、新しい版への入れ替え方、消し方がある。

## 履歴の扱い

- 履歴とスニペット、ランチャーで開いたアプリの記録は、使っているパソコンの中だけに保存する。sode は外部と通信しない。
- 履歴は、新しいものから 1000 件まで残る。
- パスワードマネージャーなどが「履歴に残さない」印を付けたコピーは、履歴に入らない。印を付けないアプリからコピーしたパスワードは、履歴に入る。
- 保存したファイルは、暗号化しない。

## 開発

Issue と Pull Request は、メンテナだけが作成できる。

自分でビルドする方法は [docs/development.md](docs/development.md) に、構成は [docs/architecture.md](docs/architecture.md) にある。

## ライセンス

[MIT](LICENSE)

配布するファイルが含むソフトウェアのライセンスは、[THIRD-PARTY-NOTICES.md](https://github.com/muyuu/sode/releases/latest/download/THIRD-PARTY-NOTICES.md) にある。macOS 版では、`Sode.app` の `Contents/Resources/` にも入っている。
