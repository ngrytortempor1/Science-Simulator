# リリースノート v0.1.3

- **プロジェクト**：未知の惑星で生き抜け！（`Science-Simulator`）
- **バージョン**：`v0.1.3`
- **リリース日**：2026-12-23

## 概要

Unity 6 VR 理科実験体験プロジェクト（`Science-Simulator`）のアップデートリリースです。
水のろ過実験の層順を **下から「布 → 小石 → 砂」**（上から注ぐ水は **砂 → 小石 → 布** の順に通過）へ修正し、直接注水の誤達成防止・事前装着層のガイド自動スキップを実装しました。さらに、拠点コンソールから遊べる **中学理科 14 大項目の追加ミッション（ありえない理科・全 17 ミッション構成）** およびカルデラ玄武岩フィールド・観測表示キット（`SSBasalt` / `TideObservations`）を統合しています。

## 主な変更点（v0.1.2 からの更新）

### 1. 水のろ過実験の層順修正・直接注水拒否・ガイド改善
- **ろ過層順の修正（下から 布 → 小石 → 砂）**（`FilterLayerType.cs` / `FilterLayerSocket.cs` / `FiltrationUnit.cs` / `PlanetSurvivalMain.unity` / `PlanetSurvivalSceneBuilder.cs` / `GuideSequenceAssetBuilder.cs`）
  - ろ過筒ソケットの配置・前提条件・案内文・ハイライト対象を「下から布 → 小石（砂を支える）→ 砂（泥の粒をとらえる）」へ統一しました。
  - 隣接ソケットの判定重なりで正しい資材の通過が誤エラー扱いにならないよう `FiltrationUnit.HandleInvalidLayerAttempted` を改善しました。
  - 科学的な正確性に合わせて字幕・解説文を「ろ過では溶けた塩を取り除けない」「実際の実験では飲まないでね」等に更新し、変更箇所の旧音声が誤再生されないよう新録キー（`_v2`）で切り分けました。
- **ろ過水のみの正確な計量と直接注水の拒否**（`WaterContainerState.cs` / `FiltrationUnit.cs`）
  - 受けビーカー側でろ過筒を通った水量（`FilteredWaterAmount`）を独立追跡し、泥水や水を直接ビーカーへ入れてもろ過ステップが誤完了しないようにしました（満杯・泥水混入時のヒント表示も追加）。
- **事前装着層の自動スキップとキー競合解消**（`GuideManager.cs` / `MissionEventBridge.cs` / `PourDiagnostics.cs` / `DesktopTestController.cs`）
  - 資材収集完了前に布・小石などを先に装着していた場合、組立ステップ遷移時に装着済みの層ガイドを自動スキップします。
  - ガイド再再生キーを `R` → `F8`、注水診断手動ダンプを `F9` → `F7` へ変更し、デスクトップ確認操作（`R` 注水姿勢 / `F9` ガイド ON・OFF）とのキー競合を解消しました。
  - 全クリア時の祝福案内は、実装ミッション数が 3 以外のとき「すべてのミッションをクリアしたね！」の字幕案内へ自動切替します。

### 2. 追加 14 ミッション「ありえない理科」（全 17 ミッション構成）
- **拠点コンソールへの統合**（`Assets/ImpossibleScience/` / `MissionConsoleUI.cs` / `MissionRegistry.asset`）
  - 既存 3 ミッションに続き、中学理科の 14 大項目を扱う 14 ミッション（`impossible_s1-1` 〜 `impossible_s2-7`）を拠点コンソールへ追加しました。
  - ミッション一覧を 5 件ずつのページ送り表示（「次へ」ボタン）に対応し、追加ミッション中はコンソール内で「予想切替 → 条件切替・2 条件の観測記録 → 結果 → 原理解説 → 完了」まで完結する図解ボード（`ImpossibleBoard`・アニメ ON/OFF 付）を表示します。

### 3. 環境・観測表示キット統合（`SSBasalt` / `TideObservations`）
- カルデラ玄武岩フィールド（`Assets/SSBasalt/`）および蒸留・落下・ドラフト排気の観測表示リグ（`Assets/TideObservations/`・`TideMissionBridge`）を `PlanetSurvivalMain.unity` へ統合しました。

### 4. テスト・検証結果
- **Unity PlayMode 自動テスト**（Unity `6000.3.29f1`）：**18/18 合格**
  - `WaterFiltrationPlayModeTests`：**5/5 合格**（布→小石→砂の順検証・不完全ろ過拒否・直接注水拒否・事前装着層の自動スキップ・追加ミッション中の水ガイド非干渉）
  - `ConsoleGuidancePlayModeTests`：**8/8 合格**
  - `GravityLabPlayModeTests`：**2/2 合格**
  - `VRLocomotionPlayModeTests`：**3/3 合格**
- **登録簿・シーン整合性検証**（`python tools/science/check_impossible_registry.py`）：17 ミッション・GUID・14 トピック ID すべて一致（PASS）
- **重力計算・計測ロジック単体検証**（`tools/gravity/GravityChecks.cs`）：**55/55 合格**
- **補助音波形再現検証**（`python tools/gravity/make_tick.py --check`）：一致を確認
- **デスクトップ確認用ビルド起動スモークテスト**：`ScienceSimulatorDesktop.exe` を起動し、`[DesktopTest] デスクトップ操作モードで起動しました。` およびチュートリアル開始ログを確認（例外なし）。

## 成果物一覧

| プラットフォーム | ファイルパス | ファイルサイズ | SHA-256 | 備考 |
| --- | --- | --- | --- | --- |
| Android（Meta Quest 3S スタンドアロン） | `Releases/ScienceSimulator-v0.1.3.apk` | 52,858,677 bytes（50.41 MB） | `4549E9B72782E3307BAB32D80454A58A89A268E04770CA598D6CF5E17967F52C` | アプリ ID：`jp.oshuspace.planetsurvivalvr`（versionCode: 4） |
| Windows（PC VR / OpenXR） | `Releases/ScienceSimulator-v0.1.3-Windows.zip` | 46,705,067 bytes（約 44.54 MB） | `78A4AEAE410BDC42CA0C5400DC070653D71A57CAE744B3D5563C18E31727FE4A` | `ScienceSimulator.exe`、`ScienceSimulator_Data` 等一式を収録 |
| Windows（デスクトップ確認用 / 非 XR） | `Releases/ScienceSimulator-v0.1.3-WindowsDesktop.zip` | 47,047,512 bytes（約 44.87 MB） | `0EAF03EDEF1D4D94BB96C913B607154C681F97F1A58BD4DB6ADEED3A8B0BF76C` | `ScienceSimulatorDesktop.exe`、`ScienceSimulatorDesktop_Data` 等一式を収録（非 XR 確認用） |

## 動作環境・操作方法

### VR 版（Quest 3S / Windows PC VR）の操作
- **左スティック**：前後左右の連続移動
- **右スティック前倒し**：テレポートレイ表示 → 離してテレポート移動
- **右スティック左右**：30° スナップターン
- **左右グリップ（Select）**：物をつかむ・はめる
- **左右トリガー（Activate / UI Press）**：UI クリック・ボタン押下

### 実行方法
- **Android 版（Meta Quest 3S スタンドアロン）**：`ScienceSimulator-v0.1.3.apk` を端末へインストールして起動します。
- **Windows 版（PC VR）**：`ScienceSimulator-v0.1.3-Windows.zip` を展開し、OpenXR ランタイム（Quest Link / SteamVR 等）有効化・HMD 接続状態で `ScienceSimulator.exe` を起動します。
- **Windows 版（デスクトップ確認用）**：`ScienceSimulator-v0.1.3-WindowsDesktop.zip` を展開し、`ScienceSimulatorDesktop.exe` を起動します。

## 注意点
- Unity `6000.3.29f1` の PlayMode 自動テスト（18/18）、整合性・単体検証、およびデスクトップ確認用ビルドの起動スモークテストは実施済みですが、VR ヘッドセット実機での最終動作確認は未実施です。
