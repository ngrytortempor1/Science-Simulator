# リリースノート v0.1.0

- **プロジェクト**：未知の惑星で生き抜け！（`Science-Simulator`）
- **バージョン**：`v0.1.0`（初回リリース）
- **リリース日**：2026-12-02

## 概要

奥州宇宙遊学館向けグループ発表の提案デモとして制作した、Unity 6 VR 理科実験体験プロジェクトの初回リリース（`v0.1.0`）です。外部アセットストアには依存せず、Unity 公式パッケージ（URP / OpenXR / XR Interaction Toolkit 3.x 等）のみで構成しています。

本リリースでは、正式な体験用となる Meta Quest 3S 向けの **Android スタンドアロン版（APK）** および OpenXR 対応の **Windows PC VR 版（zip）** に加え、VR ヘッドセット無しで Windows PC の画面上から起動・操作確認を行うための **デスクトップ確認用 Windows 版（zip）** の 3 種類のビルド成果物を提供します。

## 収録ミッションと演出

### 収録ミッション

1. **ミッション 1：水のろ過・蒸留**
   - ろ過および蒸留によって純水を得る実験ミッションです。
2. **ミッション 2：重力体感実験**
   - 地球・火星・月の重力を切り替え、落下・振り子・投てきの挙動の違いを体感できる実験ミッションです。
3. **ミッション 3：混ぜるなキケン実験**
   - 5 種類の薬品による 3 組の反応を、ドラフトチャンバー内で観察できる実験ミッションです。

### 演出・フィードバック

- **VFX**（視覚効果）
- **ハプティクス**（コントローラによる触覚フィードバック）
- **効果音**
- **純水完成時の祝福演出**

## 成果物一覧

| プラットフォーム | ファイルパス | ファイルサイズ | SHA-256 | 備考 |
| --- | --- | --- | --- | --- |
| Android（Meta Quest 3S スタンドアロン） | `Releases/ScienceSimulator-v0.1.0.apk` | 49,625,865 bytes（47.33 MB） | `2F0173F95C4CA02C50B46660B076D75C7AEDBAB98EF77E5F6B52870B9C71A7AF` | アプリ ID：`jp.oshuspace.planetsurvivalvr` |
| Windows（PC VR / OpenXR） | `Releases/ScienceSimulator-v0.1.0-Windows.zip` | 44,032,814 bytes（約 42.0 MB） | `09A8ADFDBE6EF515EA3080353B95A3D36B9246F41C9240529CBD5312A40A8E24` | `ScienceSimulator.exe`、`ScienceSimulator_Data` 等一式を収録 |
| Windows（デスクトップ確認用 / 非 XR） | `Releases/ScienceSimulator-v0.1.0-WindowsDesktop.zip` | 44,035,361 bytes（約 42.0 MB） | `7947BC533278DC5115B303B9131B92C302707855F085C9A95B4708C4D755B23E` | `ScienceSimulatorDesktop.exe`、`ScienceSimulatorDesktop_Data` 等一式を収録。VR ヘッドセット無しでの確認用（XR Device Simulator 使用） |

## 動作環境

| 項目 | 内容 |
| --- | --- |
| Unity バージョン | Unity `6000.3.29f1`（6.3 LTS） |
| XR フレームワーク | OpenXR + XR Interaction Toolkit 3.x |
| レンダーパイプライン | Universal Render Pipeline (URP) |
| 対象プラットフォーム（Android 版） | Meta Quest 3S（スタンドアロン） |
| 対象プラットフォーム（Windows 版） | PC VR（OpenXR / StandaloneWindows64） |
| 有効化済みコントローラプロファイル（Windows 版） | Oculus Touch / Valve Index / Microsoft Motion / HP Reverb G2 / KHR Simple（5 種） |

## 実行方法

### Android 版（Meta Quest 3S スタンドアロン）

1. `Releases/ScienceSimulator-v0.1.0.apk` を Meta Quest 3S 端末へインストールします（アプリ ID：`jp.oshuspace.planetsurvivalvr`）。
2. インストール後、端末からアプリを起動します。

### Windows 版（PC VR）

1. `Releases/ScienceSimulator-v0.1.0-Windows.zip` を任意のフォルダに展開します（`ScienceSimulator.exe` と `ScienceSimulator_Data` 等一式が含まれています）。
2. PC 側に Meta Quest Link アプリをインストールし、OpenXR ランタイムとして有効化します。
3. Quest を Quest Link または Air Link で PC に接続します。
4. PC に接続した状態で `ScienceSimulator.exe` を起動します。

### Windows 版（デスクトップ確認用）

- 本ビルドは、VR ヘッドセット無しで Windows PC の画面上で起動・操作確認をするための確認用ビルドです。XR（OpenXR）は起動せず、XR Device Simulator（マウス／キーボードで HMD と両コントローラを模擬する仕組み）で操作します。正式な体験用は Meta Quest 3S スタンドアロン版と Windows PC VR 版であり、本ビルドはあくまで確認用です。

1. `Releases/ScienceSimulator-v0.1.0-WindowsDesktop.zip` を任意のフォルダに展開します（`ScienceSimulatorDesktop.exe` と `ScienceSimulatorDesktop_Data` 等一式が含まれています）。
2. 展開したフォルダ内の `ScienceSimulatorDesktop.exe` を起動します（VR ヘッドセットおよび Quest Link / Air Link の接続は不要です）。

## 既知の制限・注意点

- **実機での最終確認は未実施です。**
  - Meta Quest 3S スタンドアロン版（APK）の動作、および Windows PC VR 版の動作ともに実機での検証は行っていません。
- **デスクトップ確認用 Windows 版の起動確認状況について**
  - 開発環境でヘッドレス起動テストを実施し、起動して動作し続けることおよびログに例外が出ないことを確認済みです（2026-12-02）。
  - ただし、画面表示を伴う通常起動での最終確認は未実施です。
- 本リリースは、奥州宇宙遊学館向けグループ発表のための提案用デモとして作成したものです。
