# ビルドとテスト

コマンドは、リポのルートで実行する。

## コア

```bash
cargo test --workspace
```

## macOS

Xcode と Rust が要る。`xcode-select` が Command Line Tools を指しているときは、コマンドの前に `env DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer` を付ける。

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

要るものとビルドの仕方は、[README](../README.md#windows-に入れる) と同じ。テストは、ビルドした後に実行する。

```powershell
dotnet test --solution apps\windows\Sode.slnx
```
