# 画面の作り方

macOS と Windows の画面に共通する作り方。画面ごとの振る舞いは [architecture.md](architecture.md) に書く。

## 状態とビュー

画面は、状態を持つクラス（以下、状態）と、それを描くビューに分ける。

| | 状態 | ビュー |
|---|---|---|
| 置き場所 | コア。OS 連携の判断と組むものは `SodeKit`（macOS）、`Sode.Kit`（Windows） | `Sode` |
| 持つもの | 並べるもの、選んでいるもの、入力、確定したら行うこと、できない理由 | 文言、色、配置、行の見た目 |
| 画面のフレームワーク | 参照しない | AppKit（macOS）、WPF（Windows） |
| 確認 | テスト | 実際に動かす |

- ビューは判断をしない。入力を状態に渡し、状態を描くだけにする。
- ビューは、描くたびに状態から取り直す。取った値は、次に描くまでの描画にだけ使う。
- コアの状態は、描くための値を 1 回で取る操作（`state`）を持つ。
- 閉じた後に OS に頼むこと（アプリを開く、貼り付ける）は、状態が操作の結果として返し、ビューを持つ側が行う。状態は OS に頼まない。

## 1 回の入力の流れ

1. ビューが入力（キー、クリック、入力欄の変更）を受ける。
2. ビューが状態の操作（`setQuery`、`selectNext`、`confirm` など）を呼ぶ。操作から戻った時点で、状態は変わり終えている。
3. ビューが `render`（Windows では `Render`）で、状態のすべてを描き直す。変わった部分だけを直すことはしない。
4. 操作の結果が閉じることなら、ビューは閉じてから、閉じた後に行うことを呼び出し側に渡す。

非同期で届くもの（縮小した画像、アプリの一覧、アイコン）は、届いたときに、それを見せる部分だけを直す。

## 画面と、その状態とビュー

| 画面 | 状態 | macOS のビュー | Windows のビュー |
|---|---|---|---|
| ランチャー | コアの `Launcher` | `LauncherPanelController`、行は `LauncherRowCells` | `LauncherWindow`、行は `LauncherRowList` |
| スニペットの管理 | コアの `SnippetManager` | `SnippetManagerView` | `SnippetManagerWindow` |
| 設定 | 設定ごと（`HotKeySetting`、`LaunchAtLogin` など）。選んでいる項目は、ビューが持つ | `SettingsViewController` が、項目ごとに、設定ごとのビュー（`HotKeySettingView` など）を並べる。プラグインの設定のビューは、[プラグイン](architecture.md#プラグイン)が作る | `SettingsWindow` が、項目ごとに、設定ごとのビュー（`HotKeySection` など）を並べる。プラグインの設定のビューは、[プラグイン](architecture.md#プラグインwindows)が作る |

## ファイルの分け方

- 画面 1 つに、ビューのファイル 1 つ。
- 一覧の行のように、種類の多い部品は、別のファイルにまとめる。
- 複数の画面で使う小さな部品は、部品ごとのファイルにする（`Badge`）。

## macOS

- AppKit を、コードで組む。Interface Builder のファイル（xib、storyboard）は持たない。
- 配置は Auto Layout の制約で書く。
- 一覧は `NSTableView` で出す。
  - 行の種類ごとに `RowCellView` の下位クラスを作る。中身は `show(...)` で入れ、選ばれているかによる色は `updateColors()` で変える。
  - 選択は状態が持つ。`NSTableView` の選択は、状態の選択を映すだけで、クリックで変えさせない。

## Windows

- WPF を、XAML を使わずに C# で組む。
- データバインディングは使わない。描くのは `Render` で、状態から値を読んで入れる。
- 色は [色](architecture.md#色) のとおり、Fluent テーマの色の名前で参照する。
- 一覧の行の見た目は、画面に入る行の分だけ作る。
