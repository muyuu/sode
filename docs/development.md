# ビルドとリリース

コマンドは、リポのルートで実行する。

## 手元で動かす

[mise](https://mise.jdx.dev) と、下の OS ごとのものが要る。macOS でも Windows でも、次でビルドして起動する。動いている sode は、終了してから入れ替わる。

```bash
mise run dev
```

- 初めて実行するときは、先に `mise trust` で、このリポの `mise.toml` を許可する。
- macOS では、`/Applications` に入れたアプリは変えない。元に戻すには、起動したものを終了してから、`/Applications` の sode を開く。Xcode が `/Applications/Xcode.app` にあれば、`DEVELOPER_DIR` の指定は要らない。
- Windows では、スニペットの管理か設定のウインドウが開いていると、終了せずに止まる。閉じてから、もう一度実行する。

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

テストは、バインディングを生成した後に実行する。生成は `mise run dev` か、次で行う。

```bash
apps/macos/generate-bindings.sh
```

```bash
apps/macos/test.sh
```

1 つのパッケージだけを実行することもできる。プラグインのテストには、バインディングは要らない。

```bash
swift test --package-path plugins/app/macos/AppPlugin
```

## Windows

次のものが要る。

- [Git](https://git-scm.com/downloads/win)
- [Rust](https://rustup.rs)（MSVC のツールチェーン。rustup の既定）
- Visual Studio か Build Tools for Visual Studio の「C++ によるデスクトップ開発」
- [.NET SDK](https://dotnet.microsoft.com/download) 10

起動せずにビルドだけするには、次を実行する。初回のビルドは数分かかる。

```powershell
powershell -ExecutionPolicy Bypass -File apps\windows\build.ps1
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
2. Apple シリコンの Mac で、main のそのコミットを `mise run dev` で起動し、ランチャーが出ることを確かめる。CI が macOS 版の起動を確かめるのは、公開した後になる。
3. main のそのコミットに、同じ版のタグを付けて push する。

   ```bash
   git tag -a v0.1.0 -m v0.1.0
   ```

   ```bash
   git push origin v0.1.0
   ```

4. CI が両方の OS のアプリとライセンス表記を作り、同じ名前の Release を公開する。タグとコアの版が違うときと、片方でもビルドに失敗したときは、Release はできない。
5. 公開した後の `launch-macos` が通ったことを確かめる。Apple シリコンのマシンが割り当てられずに止まったときは、そのジョブだけを流し直す。

タグを付ける前に確かめるには、GitHub の Actions の「Package」を手動で実行する。配布するファイルが、実行結果の Artifacts に入る。
