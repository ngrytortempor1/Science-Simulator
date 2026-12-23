# リリースノート v0.1.2

- **プロジェクト**：未知の惑星で生き抜け！（`Science-Simulator`）
- **バージョン**：`v0.1.2`
- **リリース日**：2026-12-23

## 概要

Unity 6 VR 理科実験体験プロジェクト（`Science-Simulator`）のアップデートリリースです。
初回体験時のコンソール誘導と他ミッションへのガイド混入を修正したほか（PR #1）、重力体感実験を「実験台の観測盤で実測値と理論値を天体ごとに比較できる重力ラボ」へ刷新しました（PR #2）。

## 主な変更点（v0.1.1 からの更新）

### 1. 初回体験のコンソール案内とミッション別ガイド修正（PR #1）
- **水平距離によるコンソール接近判定**（`GuideManager.cs`）
  - カメラ高と床基準点の高さ差を距離に含めない水平距離判定に統一し、着席・立位のいずれでも同じ距離で案内が切り替わるようにしました。
  - 初期説明終了後にコンソールへの空間マーカーを表示し、20 秒移動しない場合は移動ヒントを表示します（ガイド OFF→ON の復帰にも対応）。
- **他実験への水ガイド混入防止**（`GuideManager.cs` / `MissionEventBridge.cs`）
  - 重力・化学など専用ガイドのない実験中はコンソールへの引き戻しを停止し、ステップ完了通知に選択中ミッション ID を保持するようにしました。
  - 完了時に水の実験用台詞（`M1_07`）が他の実験で再生される不具合を修正しました。
- **水ミッションの開始通知・収集カウント修正**（`MissionEventBridge.cs`）
  - 開始通知が選択時と Briefing 遷移時で二重発火しないように修正しました。
  - 泥水ボトルを先に把持した場合も含め、収集残数（4 → 3 → 2 → 1 → 0）を重複や取りこぼしなく保持し、組立ステップへ進んだ後に収集字幕が上書きされないようにしました。

### 2. 重力ラボ刷新：実測と理論の比較・誤判定修正（PR #2）
- **観測盤・距離目盛り・ボタン名表示の追加**（`GravityWorkbenchView.cs` / `GravityNotebook.cs`）
  - 重力実験台に観測盤（平均・理論値・試行回数・差・棒グラフ）、落下距離目盛り、重り装着位置案内、7 個のボタン名を追加しました。未観測の天体は「未測定」として予想段階の答えを伏せます。
  - 共通コンソールの結果・原理解説表示から固定の「飲み水完成」文言を撤去し、選択中ミッションの実測結果・天体間の比を表示するようにしました（`IMissionObservations` / `MissionConsoleUI.cs`）。
- **物理演算ベースの正確な計測と誤判定防止**（`DropExperimentStation.cs` / `PendulumExperimentStation.cs` / `TargetThrowStation.cs` / `GravityInstruments.cs` / `GravitySocket.cs`）
  - 落下は鉄球の底がゲート上端を通過するまで（実測 1.85 m）、振り子は支点角加速度駆動で最下点を同方向に 2 回通過する間隔（1.00 m・30°）を固定物理時計＋線形補間で計測し、振り子は有限振幅の理論周期と比較します。
  - 振り子の最下点通過ごとに「開始 → 半分 → 1 往復」の表示と短い補助音（`Assets/Audio/pendulum_tick.wav`・発音枠飽和時は省略）を追加しました。
  - 計測中の重力変更・把持・器具取り違えを除外し、別ミッション進行中に他ミッションのステップが進まないようにしました（`MissionManager.cs` / `WaterPurificationMissionController.cs` / `ChemicalMissionController.cs`）。
- **実験台レイアウトとデスクトップ確認操作の拡充**（`PlanetSurvivalMain.unity` / `PlanetSurvivalSceneBuilder.cs` / `DesktopTestController.cs`）
  - 月ボタンを投てきトレイの Trigger が覆わないように器具配置を調整しました。
  - デスクトップ確認用ビルドに `4`（重力実験台へ移動）、`M`（振り子の重りをつかむ）、`N`（投てきボールを持つ／視線方向へ投げる）を追加しました。

### 3. テスト・検証結果
- **Unity PlayMode 自動テスト**（Unity `6000.3.29f1`）：**13/13 合格**
  - `ConsoleGuidancePlayModeTests`：**8/8 合格**
  - `GravityLabPlayModeTests`：**2/2 合格**（実シーン・実 PhysX での地球／月落下・振り子計測・結果／解説遷移まで検証）
  - `VRLocomotionPlayModeTests`：**3/3 合格**
- **重力計算・計測ロジック単体検証**（`tools/gravity/GravityChecks.cs`）：**55/55 合格**
- **補助音波形再現検証**（`python tools/gravity/make_tick.py --check`）：一致を確認
- **デスクトップ確認用ビルド起動スモークテスト**：`ScienceSimulatorDesktop.exe` を起動し、`[DesktopTest] デスクトップ操作モードで起動しました。` およびチュートリアル開始ログを確認（例外なし）。

## 成果物一覧

| プラットフォーム | ファイルパス | ファイルサイズ | SHA-256 | 備考 |
| --- | --- | --- | --- | --- |
| Android（Meta Quest 3S スタンドアロン） | `Releases/ScienceSimulator-v0.1.2.apk` | 52,805,541 bytes（50.36 MB） | `AC25849EE8A6BF20D7729D3CDE5669E928291DB064226A90D148E1F761F9CDAB` | アプリ ID：`jp.oshuspace.planetsurvivalvr`（versionCode: 3） |
| Windows（PC VR / OpenXR） | `Releases/ScienceSimulator-v0.1.2-Windows.zip` | 46,697,340 bytes（約 44.53 MB） | `A898A2C26F0403C4E712E34DF6DAD86ABA93AAB795B951BE46420459DEC0EB53` | `ScienceSimulator.exe`、`ScienceSimulator_Data` 等一式を収録 |
| Windows（デスクトップ確認用 / 非 XR） | `Releases/ScienceSimulator-v0.1.2-WindowsDesktop.zip` | 47,033,672 bytes（約 44.85 MB） | `71DB54934AC1D2EDD9AC9B1E47FC2812E14F6058E21CC16AE296F3C1D22AAF8D` | `ScienceSimulatorDesktop.exe`、`ScienceSimulatorDesktop_Data` 等一式を収録（非 XR 確認用） |

## 動作環境・操作方法

### VR 版（Quest 3S / Windows PC VR）の操作
- **左スティック**：前後左右の連続移動
- **右スティック前倒し**：テレポートレイ表示 → 離してテレポート移動
- **右スティック左右**：30° スナップターン
- **左右グリップ（Select）**：物をつかむ・はめる
- **左右トリガー（Activate / UI Press）**：UI クリック・ボタン押下

### 実行方法
- **Android 版（Meta Quest 3S スタンドアロン）**：`ScienceSimulator-v0.1.2.apk` を端末へインストールして起動します。
- **Windows 版（PC VR）**：`ScienceSimulator-v0.1.2-Windows.zip` を展開し、OpenXR ランタイム（Quest Link / SteamVR 等）有効化・HMD 接続状態で `ScienceSimulator.exe` を起動します。
- **Windows 版（デスクトップ確認用）**：`ScienceSimulator-v0.1.2-WindowsDesktop.zip` を展開し、`ScienceSimulatorDesktop.exe` を起動します。

## 注意点
- Unity `6000.3.29f1` の PlayMode 自動テスト（13/13）、単体検証（55/55）、およびデスクトップ確認用ビルドの起動スモークテストは実施済みですが、VR ヘッドセット実機での最終動作確認（視認性・音量バランス・物理投てき感触等）は未実施です。
