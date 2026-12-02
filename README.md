> **配置先：リポジトリ直下（`README.md`）**
> 本ファイルは GitHub リポジトリ「Science-Simulator」のトップに配置する想定で作成しています。

# 未知の惑星で生き抜け！ ― VRサバイバルで学ぶ理科実験 (`Science-Simulator`)

奥州宇宙遊学館向けグループ発表の提案デモとして制作した、Meta Quest 3S 向け Unity 6 VR 理科体験プロジェクト（**v0.1.0**）です。

## プロジェクト概要

中学生の理科への興味を引き出すデジタル体験を目的とした、VR サバイバル形式の理科実験デモです。未知の惑星でのサバイバルというシチュエーションの中で、水・重力・化学反応をテーマにした 3 本の実験ミッションを体験できます。

外部アセットストアには依存せず、Unity 公式パッケージ（URP / OpenXR / XR Interaction Toolkit 3.x 等）のみで構成されています。

## 収録ミッション

1. **ミッション 1：水のろ過・蒸留**
   - ろ過および蒸留のプロセスを通じて純水を得る実験ミッションです。
   - 流体物理エンジンに依存しない数値モデル・液面表現・パーティクル等による表現を採用しています。
2. **ミッション 2：重力体感実験**
   - 地球・火星・月の重力を切り替えながら、落下・振り子・投てきの挙動の違いを体感できる実験ミッションです。
3. **ミッション 3：混ぜるなキケン実験**
   - 5 種類の薬品による反応を、ドラフトチャンバー内で安全に観察できる実験ミッションです。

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
| 対象デバイス | Meta Quest 3S（スタンドアロン / Android） |
| XR フレームワーク | OpenXR + XR Interaction Toolkit 3.x |
| レンダーパイプライン | Universal Render Pipeline (URP) |
| 使用パッケージ（Unity 公式のみ） | `com.unity.xr.management`, `com.unity.xr.openxr`, `com.unity.xr.interaction.toolkit`, `com.unity.inputsystem`, `com.unity.ugui`, `com.unity.render-pipelines.universal` |

## ビルド済み APK 情報（v0.1.0）

| 項目 | 値 |
| --- | --- |
| ファイル名 | `ScienceSimulator-v0.1.0.apk` |
| ファイルサイズ | 47.33 MB |
| アプリ ID | `jp.oshuspace.planetsurvivalvr` |
| SHA-256 | `2F0173F95C4CA02C50B46660B076D75C7AEDBAB98EF77E5F6B52870B9C71A7AF` |

## フォルダ構成
