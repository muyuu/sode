# ビルドとリリース

コマンドは、リポのルートで実行する。

## コア

```bash
cargo test --workspace
```

## macOS

[Xcode](https://apps.apple.com/jp/app/xcode/id497799835) と [Rust](https://rustup.rs) が要る。`xcode-select` が Command Line Tools を指しているときは、コマンドの前に `env DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer` を付ける。

ビルドして `/Applications` に入れる。入っているものがあれば、入れ替える。

```bash
apps/macos/install-app.sh
```

入れ替えてもアクセシビリティの許可が外れないようにするには、[許可を保つ](guide/macos.md#許可を保つ)のとおりに証明書を指定する。

`/Applications` に入れずに起動するには、次を順に実行する。

```bash
apps/macos/generate-bindings.sh
```

```bash
apps/macos/build-app.sh
```

```bash
open apps/macos/build/Sode.app
```

テストは、バインディングを生成した後に実行する。

```bash
swift test --package-path apps/macos/SodeCore
```

```bash
swift test --package-path apps/macos/Sode
```

## Windows

次のものが要る。

- [Git](https://git-scm.com/downloads/win)
- [Rust](https://rustup.rs)（MSVC のツールチェーン。rustup の既定）
- Visual Studio か Build Tools for Visual Studio の「C++ によるデスクトップ開発」
- [.NET SDK](https://dotnet.microsoft.com/download) 10

ビルドして起動する。初回のビルドは数分かかる。

```powershell
powershell -ExecutionPolicy Bypass -File apps\windows\build.ps1
```

```powershell
apps\windows\build\Sode.exe
```

テストは、ビルドした後に実行する。

```powershell
dotnet test --solution apps\windows\Sode.slnx
```

配布用の 1 つの実行ファイルは、次で `apps\windows\publish\Sode.exe` にできる。

```powershell
powershell -ExecutionPolicy Bypass -File apps\windows\publish.ps1
```

## リリース

1. `core/Cargo.toml` の `version` を上げ、`Cargo.lock` と合わせて main に入れる。
2. main のそのコミットに、同じ版のタグを付けて push する。

   ```bash
   git tag -a v0.1.0 -m v0.1.0
   ```

   ```bash
   git push origin v0.1.0
   ```

3. CI が両方の OS のアプリとライセンス表記を作り、同じ名前の Release を公開する。タグとコアの版が違うときと、片方でもビルドに失敗したときは、Release はできない。

タグを付ける前に確かめるには、GitHub の Actions の「Package」を手動で実行する。配布するファイルが、実行結果の Artifacts に入る。
