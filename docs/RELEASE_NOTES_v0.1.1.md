# リリースノート v0.1.1

- **プロジェクト**：未知の惑星で生き抜け！（`Science-Simulator`）
- **バージョン**：`v0.1.1`
- **リリース日**：2026-12-09

## 概要

Unity 6 VR 理科実験体験プロジェクト（`Science-Simulator`）のアップデートリリースです。
VR 版（Meta Quest 3S スタンドアロン版 / Windows PC VR 版）で、従来のテレポート＋30°スナップターンに加えて **コントローラの左スティックによる連続移動** ができるようになりました。

## 主な変更点（v0.1.0 からの更新）

### 1. VR 版のスティック移動対応・ロコモーション改善
- **左スティック連続移動の有効化**（`VRLocomotionSetup.cs` / `PlanetSurvivalSceneBuilder.cs`）
  - **左スティック**：前後左右（ストレイフ対応・移動速度 `2.0 m/s`・重力有効・飛行無効）で移動できます。
  - **右スティック前倒し**：テレポートレイ表示 → 離してテレポート移動（従来どおり併用可能）。
  - **右スティック左右**：30° スナップターン（debounce `0.35 秒`）。
  - **連続回転（スムーズターン）**：酔い対策のため無効のまま維持。
- **XRI 3.3.1 既製リグの配線・重複防止**
  - Starter Assets の `XR Origin (XR Rig)` 配下にある `DynamicMoveProvider` / `TeleportationProvider` / `SnapTurnProvider` / `GravityProvider` / `LocomotionMediator` を正しく検出・配線し、ルートへの重複プロバイダ生成を解消しました。
  - 非推奨の `ContinuousMoveProvider.useGravity` ではなく `GravityProvider.useGravity` を直接設定するように整理しました。
- **デスクトップ確認モード干渉防止**（`DesktopTestController.cs`）
  - 非 XR 環境のデスクトップ確認用モード起動時に `ContinuousMoveProvider` / `DynamicMoveProvider` / `ContinuousTurnProvider` / `GravityProvider` / `ControllerInputActionManager` も停止するようにしました。
- **シーン遷移時の安全性向上**（`ObjectJuiceUtility.cs`）
  - `BounceRoutine` / `OvershootRoutine` 内でターゲット破棄時の null ガードを追加しました。

### 2. v0.1.0 タグ以降の反映済み機能（`main` 取り込み分）
- VOICEVOX ガイド音声・字幕・誘導マーカー／ハイライトを含むチュートリアル誘導システム
- 注水姿勢判定の修正およびデスクトップ検証支援機能

### 3. テスト・検証結果
- **Unity PlayMode 自動テスト**（`Assets/Tests/PlayMode/VRLocomotionPlayModeTests.cs`）：**3/3 合格**
  - `MainScene_LocomotionProvidersConfiguredCorrectly`（各プロバイダ・スナップターン 30° / 0.35 秒・左右 `ControllerInputActionManager` 設定の検証）
  - `MainScene_LeftStickInputMovesXROriginForwardAndStrafe`（左スティック前後・左右入力で `XROrigin` が移動することを検証）
  - `MainScene_RightStickSnapTurnAndTeleportActionsEnabled`（右スティック入力で ~30° スナップターンし、テレポートモード有効・右手連続移動無効を検証）
- **デスクトップ確認用ビルド起動スモークテスト**：`ScienceSimulatorDesktop.exe` を起動し、`[DesktopTest] デスクトップ操作モードで起動しました。` およびチュートリアル開始ログを確認（例外なし）。

## 成果物一覧

| プラットフォーム | ファイルパス | ファイルサイズ | SHA-256 | 備考 |
| --- | --- | --- | --- | --- |
| Android（Meta Quest 3S スタンドアロン） | `Releases/ScienceSimulator-v0.1.1.apk` | 52,781,861 bytes（50.34 MB） | `5287D691DEE80EE1EA1BD89D3AF512E5ADA233B97F16E52CCCEE0CB3B2867122` | アプリ ID：`jp.oshuspace.planetsurvivalvr`（versionCode: 2） |
| Windows（PC VR / OpenXR） | `Releases/ScienceSimulator-v0.1.1-Windows.zip` | 46,687,803 bytes（約 44.52 MB） | `B1B235541EA75FB054A7EF81BFF80C2CDB7FAAD1143D02754A5832E60332FD5B` | `ScienceSimulator.exe`、`ScienceSimulator_Data` 等一式を収録 |
| Windows（デスクトップ確認用 / 非 XR） | `Releases/ScienceSimulator-v0.1.1-WindowsDesktop.zip` | 47,024,412 bytes（約 44.85 MB） | `74D0F032A09F9D4ED5F463119B77E082E0767DDE9C7AE59A1D21417F5FF76DA7` | `ScienceSimulatorDesktop.exe`、`ScienceSimulatorDesktop_Data` 等一式を収録（非 XR 確認用） |

## 動作環境・操作方法

### VR 版（Quest 3S / Windows PC VR）の操作
- **左スティック**：前後左右の連続移動
- **右スティック前倒し**：テレポートレイ表示 → 離してテレポート移動
- **右スティック左右**：30° スナップターン
- **左右グリップ（Select）**：物をつかむ・はめる
- **左右トリガー（Activate / UI Press）**：UI クリック・ボタン押下

### 実行方法
- **Android 版（Meta Quest 3S スタンドアロン）**：`ScienceSimulator-v0.1.1.apk` を端末へインストールして起動します。
- **Windows 版（PC VR）**：`ScienceSimulator-v0.1.1-Windows.zip` を展開し、OpenXR ランタイム（Quest Link / SteamVR 等）有効化・HMD 接続状態で `ScienceSimulator.exe` を起動します。
- **Windows 版（デスクトップ確認用）**：`ScienceSimulator-v0.1.1-WindowsDesktop.zip` を展開し、`ScienceSimulatorDesktop.exe` を起動します。

## 注意点
- PlayMode 自動テスト（シミュレートコントローラ入力）およびデスクトップ確認用ビルドの起動スモークテストは実施済みですが、VR ヘッドセット実機での最終動作確認は未実施です。
