# sode

macOS / Windows 向けのクリップボード履歴とスニペットのアプリ。

## macOS

macOS 13 以降で動く。

### ビルドして起動する

Xcode と Rust が要る。

```bash
apps/macos/generate-bindings.sh
```

```bash
apps/macos/build-app.sh
```

```bash
open apps/macos/build/Sode.app
```

### 使い方

- 起動すると、メニューバーに常駐する。
- 他のアプリでコピーしたテキストが、履歴に入る。履歴は、終了しても残る。
- パスワードマネージャーなどが「履歴に残さない」印を付けたコピーと、テキスト以外のコピーは、履歴に入らない。
- 終了するには、メニューバーのアイコンから「sode を終了」を選ぶ。
