# 未知の惑星で生き抜け！ ― VRサバイバルで学ぶ理科実験 (`Science-Simulator`)

奥州宇宙遊学館向けグループ発表の提案デモとして制作した、Meta Quest 3S（スタンドアロン）および Windows PC VR 向け Unity 6 VR 理科体験プロジェクト（**v0.1.3**）です。

## プロジェクト概要

中学生の理科への興味を引き出すデジタル体験を目的とした、VR サバイバル形式の理科実験デモです。未知の惑星でのサバイバルというシチュエーションの中で、水・重力・化学反応をテーマにした 3 本の 3D 実験ミッションに加え、拠点コンソール上で中学理科の 14 大項目を観測できる追加 14 ミッション（全 17 ミッション）を体験できます。

外部アセットストアには依存せず、Unity 公式パッケージ（URP / OpenXR / XR Interaction Toolkit 3.x 等）のみで構成されています。

## 収録ミッション

1. **ミッション 1：水のろ過・蒸留**
   - ろ過（下から布→小石→砂）および蒸留のプロセスを比較する実験ミッションです。
   - 流体物理エンジンに依存しない数値モデル・液面表現・パーティクル等による表現を採用しています。
2. **ミッション 2：重力体感実験**
   - 地球・火星・月の重力を切り替えながら、落下・振り子・投てきの挙動の違いを体感できる実験ミッションです。
   - **重力ラボ**：実験台で、測った時間と理論値を天体ごとに比べられます（[試し方・計測条件・テスト](tools/gravity/README.md)）。
3. **ミッション 3：混ぜるなキケン実験**
   - 5 種類の薬品による 3 組の反応を、ドラフトチャンバー内で安全に観察できる実験ミッションです。
4. **追加ミッション 14 本（ありえない理科）**
   - 拠点コンソールの一覧（5 件ずつページ送り）から、中学理科の 14 大項目を予想→2 条件観測→原理解説の流れで体験できます。

## 演出・フィードバック

体験への没入感と達成感を高めるため、以下の演出・フィードバックを実装しています。

- **VFX**（視覚効果）
- **ハプティクス**（コントローラによる触覚フィードバック）
- **効果音**（オーディオ演出）
- **純水完成時の祝福演出**

## 動作環境・使用技術

| 項目 | 内容 |
| --- | --- |
| Unity バージョン | Unity `6000.3.29f1`（6.3 LTS） |
| 対象デバイス | Meta Quest 3S（スタンドアロン / Android）、PC VR（OpenXR / StandaloneWindows64） |
| XR フレームワーク | OpenXR + XR Interaction Toolkit 3.x |
| レンダーパイプライン | Universal Render Pipeline (URP) |
| 使用パッケージ（Unity 公式のみ） | `com.unity.xr.management`, `com.unity.xr.openxr`, `com.unity.xr.interaction.toolkit`, `com.unity.inputsystem`, `com.unity.ugui`, `com.unity.render-pipelines.universal` |
| 有効化済みコントローラプロファイル（Windows PC VR） | Oculus Touch / Valve Index / Microsoft Motion / HP Reverb G2 / KHR Simple（5 種） |

## ビルド済み成果物（v0.1.3）

ビルド済み成果物はリポジトリ内の `Releases/` に配置しています（リリース日：2026-12-23）。

| プラットフォーム | ファイル名・配置場所 | ファイルサイズ | SHA-256 | 備考 |
| --- | --- | --- | --- | --- |
| Android（Meta Quest 3S スタンドアロン） | `Releases/ScienceSimulator-v0.1.3.apk` | 52,858,677 bytes（50.41 MB） | `4549E9B72782E3307BAB32D80454A58A89A268E04770CA598D6CF5E17967F52C` | アプリ ID：`jp.oshuspace.planetsurvivalvr`（versionCode: 4） |
| Windows（PC VR / OpenXR） | `Releases/ScienceSimulator-v0.1.3-Windows.zip` | 46,705,067 bytes（約 44.54 MB） | `78A4AEAE410BDC42CA0C5400DC070653D71A57CAE744B3D5563C18E31727FE4A` | `ScienceSimulator.exe`、`ScienceSimulator_Data` 等一式を収録 |
| Windows（デスクトップ確認用 / 非 XR） | `Releases/ScienceSimulator-v0.1.3-WindowsDesktop.zip` | 47,047,512 bytes（約 44.87 MB） | `0EAF03EDEF1D4D94BB96C913B607154C681F97F1A58BD4DB6ADEED3A8B0BF76C` | `ScienceSimulatorDesktop.exe`、`ScienceSimulatorDesktop_Data` 等一式を収録。VR ヘッドセット無しでの確認用（DesktopTestController / XRI リグ構成） |

> **デスクトップ確認用 Windows 版の位置づけ**：VR ヘッドセット無しで Windows PC の画面上で起動・操作確認をするための確認用ビルドです。XR（OpenXR）は起動せず、マウス／キーボードで操作します。正式な体験用は Meta Quest 3S スタンドアロン版および Windows PC VR 版であり、本ビルドはあくまで確認用です。

### VR 版の操作（Meta Quest 3S / PC VR）

- **左スティック**：前後左右の連続移動
- **右スティック前倒し**：テレポートレイ表示 → 離して移動
- **右スティック左右**：30° スナップターン
- **左右グリップ**：物をつかむ・はめる
- **左右トリガー**：UI クリック・ボタン押下

### Windows 版（PC VR）の実行方法

1. `Releases/ScienceSimulator-v0.1.3-Windows.zip` を任意のフォルダに展開します。
2. PC 側に Meta Quest Link アプリをインストールし、OpenXR ランタイムとして有効化します。
3. Quest を Quest Link または Air Link で PC に接続します。
4. 接続された状態で、展開したフォルダ内の `ScienceSimulator.exe` を起動します。

### Windows 版（デスクトップ確認用）の実行方法

1. `Releases/ScienceSimulator-v0.1.3-WindowsDesktop.zip` を任意のフォルダに展開します。
2. 展開したフォルダ内の `ScienceSimulatorDesktop.exe` を起動します（VR ヘッドセットや Quest Link / Air Link の接続は不要です）。
3. 起動後はマウス／キーボードで操作します。

### デスクトップ版の簡易操作

- クリックでカーソルロック
- マウスで視点移動
- WASD／矢印キーで移動（Shift で速く移動）
- 中央の照準を合わせて左クリックでボタンを押す・物をつかむ・離す
- Esc でカーソル解放
- 数字キー 1／2／3／4 でコンソール前／水作業台前／資材エリア／重力実験台前へ移動
- M で振り子の重りをつかむ、F で近くの受け口に取り付け、N で投てきボールを持つ・視線方向へ投げる

## チュートリアル

ミッション開始後は、字幕ガイドと誘導マーカー・ハイライトが手順を案内します。音声ナビは今後追加予定です。

リリース内容の詳細は [`docs/RELEASE_NOTES_v0.1.3.md`](./docs/RELEASE_NOTES_v0.1.3.md)（旧版は [`docs/RELEASE_NOTES_v0.1.2.md`](./docs/RELEASE_NOTES_v0.1.2.md) / [`docs/RELEASE_NOTES_v0.1.1.md`](./docs/RELEASE_NOTES_v0.1.1.md) / [`docs/RELEASE_NOTES_v0.1.0.md`](./docs/RELEASE_NOTES_v0.1.0.md)）、その他ドキュメントの一覧は [`docs/INDEX.md`](./docs/INDEX.md) を参照してください。

## フォルダ構成

```text
Science-Simulator/
├── Assets/            # Unity アセット一式（スクリプト、シーン、マテリアル等）
├── Packages/          # Unity パッケージ定義
├── ProjectSettings/   # Unity プロジェクト設定
├── docs/              # 設計書・仕様書・リリースノート等のドキュメント
├── tools/             # 補助ツール類
├── Releases/          # ビルド済み成果物（APK / Windows zip）
├── README.md          # 本ファイル
└── .gitignore         # Git 除外設定
```

## ビルド方法

Unity `6000.3.29f1`（6.3 LTS）で本プロジェクトを開き、以下のいずれかの方法でビルドを実行できます。

### Unity エディタメニューからビルド

- **Android 版（Quest APK）**：メニューバーの `PlanetSurvival/Build Quest APK` を実行
- **Windows 版（PC VR）**：メニューバーの `PlanetSurvival/Build Windows PC VR` を実行
- **Windows 版（デスクトップ確認用）**：メニューバーの `PlanetSurvival/Build Windows Desktop (確認用)` を実行

### batchmode（コマンドライン）からビルド

- **Android 版（Quest APK）**：
  ```text
  -executeMethod PlanetSurvival.EditorTools.QuestBuildPipeline.BuildAndroidApk
  ```
- **Windows 版（PC VR）**：
  ```text
  -executeMethod PlanetSurvival.EditorTools.WindowsBuildPipeline.BuildWindowsPlayer
  ```
- **Windows 版（デスクトップ確認用）**：
  ```text
  -executeMethod PlanetSurvival.EditorTools.DesktopBuildPipeline.BuildWindowsDesktop
  ```

## 注意点

- 本プロジェクトは、奥州宇宙遊学館向けグループ発表のための提案用デモです。
- **実機での最終確認は未実施**です（Meta Quest 3S スタンドアロンでの動作、Windows PC VR での動作とも未検証です）。
- **デスクトップ確認用 Windows 版**については、開発環境の実セッションで起動し、日本語表示（文字化けなし）、マウスによる視点移動、拠点コンソールのミッション一覧表示まで確認済みです（2026-12-02）。初回ビルドで見つかった日本語フォントの文字化け、XR リグ（頭部追従・コントローラ入力）、コンソールの登録簿参照の不具合は修正し、全成果物を再ビルドして差し替えました。
