// ============================================================================
// GuideSequenceAssetBuilder.cs
//
// 役割:
//   チュートリアル／動線ナビゲーション（Phase 1）の GuideSequenceData アセットを
//   手書き .asset YAML ではなく Editor スクリプト経由で生成する（レビュー B-3）。
//   PlanetSurvivalSceneBuilder.BuildSceneCore から呼ばれ、生成物が GuideManager へ配線される。
//
// 生成物:
//   Assets/ScriptableObjects/GuideSequence_Intro.asset        導入（INTRO_01〜03 + HINT_MOVE_*）
//   Assets/ScriptableObjects/GuideSequence_WaterPurification.asset
//                                                             ミッション1（M1_01〜M1_07 + M1_HINT_GRAB）
//
// 台詞は設計書 runs/neon-tutorial-design.md 2-1 / 2-2 のステップ表に準拠。
// M1_01 はレビュー A-1 により「布・砂・小石＋泥水ボトル」の 4 対象を案内する。
// 音声ファイルは Phase 3（guide_<stepid 小文字>.wav / Assets/Audio/Guide/）で割り当てるため
// ここでは audioClip を null のままにし、字幕フォールバック（Mathf.Max(2.5, 文字数*0.14) 秒）で動かす。
//
// ログ目印: [GuideSequenceAssetBuilder]
// ============================================================================

using System.Collections.Generic;
using System.IO;
using PlanetSurvival.Guidance;
using PlanetSurvival.Missions.WaterPurification;
using UnityEditor;
using UnityEngine;

namespace PlanetSurvival.EditorTools
{
    /// <summary>
    /// ガイドシーケンス（導入・ミッション1）の <see cref="GuideSequenceData"/> アセットを生成する。
    /// </summary>
    public static class GuideSequenceAssetBuilder
    {
        const string k_LogPrefix = "[GuideSequenceAssetBuilder] ";
        const string k_AssetFolder = "Assets/ScriptableObjects";
        const string k_AudioFolder = "Assets/Audio/Guide";
        const string k_IntroAssetName = "GuideSequence_Intro";
        const string k_WaterAssetName = "GuideSequence_WaterPurification";

        const string k_StepIntro01 = "INTRO_01";
        const string k_StepIntro02 = "INTRO_02";
        const string k_StepIntro03 = "INTRO_03";
        const string k_StepHintMoveVr = "HINT_MOVE_VR";
        const string k_StepHintMovePc = "HINT_MOVE_PC";
        const string k_StepAllClear = "ALL_CLEAR";

        const string k_StepM1_01 = "M1_01";
        const string k_StepM1_02 = "M1_02";
        const string k_StepM1_03 = "M1_03";
        const string k_StepM1_04 = "M1_04";
        const string k_StepM1_05 = "M1_05";
        const string k_StepM1_06 = "M1_06";
        const string k_StepM1_07 = "M1_07";
        const string k_StepM1HintGrab = "M1_HINT_GRAB";

        /// <summary>
        /// 導入シーケンスを生成（または更新）して返す。
        /// </summary>
        public static GuideSequenceData BuildIntroSequence()
        {
            EnsureFolder(k_AssetFolder);
            string assetPath = k_AssetFolder + "/" + k_IntroAssetName + ".asset";

            GuideSequenceData sequence = AssetDatabase.LoadAssetAtPath<GuideSequenceData>(assetPath);
            if (sequence == null)
            {
                sequence = ScriptableObject.CreateInstance<GuideSequenceData>();
                AssetDatabase.CreateAsset(sequence, assetPath);
            }

            sequence.sequenceId = "intro";
            sequence.missionId = string.Empty;
            sequence.speakerName = "AI ナビ";
            sequence.consoleProximityRadius = 2.5f;
            sequence.introSkipRadius = 3.0f;
            sequence.consoleHintSeconds = 20f;

            var steps = new List<GuideStepData>
            {
                MakeStep(k_StepIntro01,
                    GuideCompletionSource.AutoAdvance,
                    null,
                    Lines("ここは未知の惑星だ。\n科学の力で生き抜く方法をさがそう！"),
                    null,
                    null,
                    0f,
                    0f),

                MakeStep(k_StepIntro02,
                    GuideCompletionSource.ConsoleProximity,
                    null,
                    Lines("まずは、目の前のミッションコンソールに\n近づいてみよう。"),
                    null,
                    null,
                    20f,
                    30f),

                MakeStep(k_StepIntro03,
                    GuideCompletionSource.MissionStarted,
                    null,
                    Lines("画面から「水のろ過・じょうりゅう」を\n選んで、ミッションを始めよう！"),
                    null,
                    null,
                    20f,
                    30f),

                MakeStep(k_StepHintMoveVr,
                    GuideCompletionSource.AutoAdvance,
                    null,
                    Lines("コントローラーのスティックを前に倒すと\n移動できるよ。光の柱へ向かおう。"),
                    null,
                    null,
                    0f,
                    0f),

                MakeStep(k_StepHintMovePc,
                    GuideCompletionSource.AutoAdvance,
                    null,
                    Lines("W・A・S・Dキーで移動できるよ。\n光の柱へ向かおう。"),
                    null,
                    null,
                    0f,
                    0f)
            };

            sequence.steps = steps;
            sequence.allClearedLines = Lines(
                "3つのミッションをすべてクリアしたね！\n君の科学の力で、この惑星でも生き抜けるよ。");

            TryAssignGuideAudio(sequence);

            EditorUtility.SetDirty(sequence);
            AssetDatabase.SaveAssets();

            Debug.Log(k_LogPrefix + "導入シーケンスを更新: path=" + assetPath + " / steps=" + steps.Count);
            return sequence;
        }

        /// <summary>
        /// ミッション1「水のろ過・蒸留」のシーケンスを生成（または更新）して返す。
        /// </summary>
        public static GuideSequenceData BuildWaterPurificationSequence()
        {
            EnsureFolder(k_AssetFolder);
            string assetPath = k_AssetFolder + "/" + k_WaterAssetName + ".asset";

            GuideSequenceData sequence = AssetDatabase.LoadAssetAtPath<GuideSequenceData>(assetPath);
            if (sequence == null)
            {
                sequence = ScriptableObject.CreateInstance<GuideSequenceData>();
                AssetDatabase.CreateAsset(sequence, assetPath);
            }

            sequence.sequenceId = "water_purification";
            sequence.missionId = "water_purification";
            sequence.speakerName = "AI ナビ";
            sequence.consoleProximityRadius = 2.5f;
            sequence.introSkipRadius = 3.0f;
            sequence.consoleHintSeconds = 20f;

            var steps = new List<GuideStepData>();

            // M1_01: 収集（レビュー A-1：布・砂・小石＋泥水ボトルの 4 対象）
            var gather = MakeStep(k_StepM1_01,
                GuideCompletionSource.MissionStepEvent,
                WaterPurificationMissionController.StepGatherMaterials,
                Lines("ろ過と蒸留を比べよう！遠くの資材エリアで\n布・小石・砂と泥水ボトルを集めよう。"),
                Lines("光っているものを、手を近づけて\nグリップボタンで掴んでみよう。"),
                Lines("泥水のボトルも忘れずに！\n光っている場所を順番に回ろう。"),
                25f,
                30f);
            gather.progressTotal = 4;
            gather.progressFormat = "あと{0}つ";
            gather.markerTargetId = "MaterialArea";
            gather.highlightTargetIds = new[] { "Item_Cloth", "Item_Sand", "Item_Pebble", "Item_MuddyBottle" };
            steps.Add(gather);

            // M1_02〜M1_04: 装着（socket 購読で分割進行。レビュー A-2）
            var cloth = MakeLayerStep(k_StepM1_02, FilterLayerType.Cloth,
                "集まったね！作業台へ戻って、\nまず一番下に「布」をセットしよう。",
                "ろ過筒の上の印を目指そう。\n布を一番下に近づけて離してね。");
            cloth.markerTargetId = "FilterTube";
            cloth.highlightTargetIds = new[] { "FilterTubeOpening", "Item_Cloth" };
            steps.Add(cloth);

            var gravel = MakeLayerStep(k_StepM1_03, FilterLayerType.Gravel,
                "次は布の上に「小石」を置こう。\n小石は上に重ねる砂を支えるよ。",
                "下から布→小石→砂の順だよ。\n小石をろ過筒に近づけよう。");
            gravel.markerTargetId = "FilterTube";
            gravel.highlightTargetIds = new[] { "FilterTubeOpening", "Item_Pebble" };
            steps.Add(gravel);

            var sand = MakeLayerStep(k_StepM1_04, FilterLayerType.Sand,
                "最後は一番上に「砂」を置こう。\n砂の層が泥の粒をとらえるよ。",
                "小石の上に砂を重ねよう。\n水は砂→小石→布の順に流れるよ。");
            sand.markerTargetId = "FilterTube";
            sand.highlightTargetIds = new[] { "FilterTubeOpening", "Item_Sand" };
            steps.Add(sand);

            var pour = MakeStep(k_StepM1_05,
                GuideCompletionSource.MissionStepEvent,
                WaterPurificationMissionController.StepPourFilter,
                Lines("ろ過そうちが完成！泥水を上から\n注いで、ゴミを取りのぞこう。"),
                Lines("泥水ボトルを掴んで、\nろ過筒の上で傾けてみよう。"),
                Lines("ろ過筒の真上にボトルの口を合わせて、\n少しずつ傾けよう。"),
                25f,
                30f);
            pour.markerTargetId = "FilterTube";
            pour.highlightTargetIds = new[] { "Item_MuddyBottle", "FilterTubeOpening" };
            steps.Add(pour);

            var distill = MakeStep(k_StepM1_06,
                GuideCompletionSource.MissionStepEvent,
                WaterPurificationMissionController.StepDistillWater,
                Lines("ろ過では溶けた塩を取り除けないよ。\n次は蒸留（じょうりゅう）を試そう！"),
                Lines("ろ過した水をフラスコに移して加熱台へ。\n電源ボタンを押そう。"),
                Lines("蒸留し直そう。フラスコに水を入れ直して\nもう一度ボタンを押してみよう。"),
                25f,
                30f);
            distill.markerTargetId = "DistillationUnit";
            distill.highlightTargetIds = new[] { "PowerButton" };
            steps.Add(distill);

            var completed = MakeStep(k_StepM1_07,
                GuideCompletionSource.MissionCompleted,
                null,
                Lines("蒸留できたね。実際の実験では飲まないでね。\nコンソールに戻って次の実験を選ぼう。"),
                null,
                null,
                0f,
                0f);
            completed.markerTargetId = "Console";
            steps.Add(completed);

            var hintGrab = MakeStep(k_StepM1HintGrab,
                GuideCompletionSource.AutoAdvance,
                null,
                Lines("物に手を近づけてグリップボタンで\n掴めるよ。光っている場所に入れよう。"),
                null,
                null,
                0f,
                0f);
            steps.Add(hintGrab);

            sequence.steps = steps;
            sequence.allClearedLines = Lines(
                "3つのミッションをすべてクリアしたね！\n君の科学の力で、この惑星でも生き抜けるよ。");

            TryAssignGuideAudio(sequence);

            EditorUtility.SetDirty(sequence);
            AssetDatabase.SaveAssets();

            Debug.Log(k_LogPrefix + "ミッション1 シーケンスを更新: path=" + assetPath + " / steps=" + steps.Count);
            return sequence;
        }

        // ------------------------------------------------------------------
        // 生成ヘルパー
        // ------------------------------------------------------------------

        static GuideStepData MakeStep(string stepId, GuideCompletionSource source, string completionId,
            GuideLine[] mainLines, GuideLine[] hint1, GuideLine[] hint2, float hintDelay, float hint2Extra)
        {
            return new GuideStepData
            {
                stepId = stepId,
                completionSource = source,
                completionId = completionId ?? string.Empty,
                mainLines = mainLines,
                hintLines1 = hint1,
                hintLines2 = hint2,
                hintDelaySeconds = hintDelay > 0f ? hintDelay : 25f,
                hint2AdditionalSeconds = hint2Extra > 0f ? hint2Extra : 30f,
                progressTotal = 0,
                progressFormat = "あと{0}つ",
                highlightTargetIds = new string[0]
            };
        }

        static GuideStepData MakeLayerStep(string stepId, FilterLayerType layer, string mainText, string hintText)
        {
            var step = MakeStep(stepId, GuideCompletionSource.LayerSocketInserted, string.Empty,
                Lines(mainText), Lines(hintText), null, 25f, 30f);
            step.completionLayer = layer;
            return step;
        }

        /// <summary>1 台詞だけの GuideLine 配列を作る（Phase 1 は音声なし）。</summary>
        static GuideLine[] Lines(string text)
        {
            return new[]
            {
                new GuideLine
                {
                    text = text,
                    audioClip = null,
                    postDelay = 1.2f
                }
            };
        }

        /// <summary>
        /// Phase 3 の TTS 音声が既にあれば各ステップの先頭台詞・ヒント・全クリア台詞へ割り当てる。
        /// ファイル名規約: guide_&lt;stepid 小文字&gt;.wav / guide_&lt;stepid 小文字&gt;_hint1.wav /
        /// guide_&lt;stepid 小文字&gt;_hint2.wav / guide_all_clear.wav。
        /// 無ければ何もしない（null のまま＝字幕フォールバック）。
        /// </summary>
        static void TryAssignGuideAudio(GuideSequenceData sequence)
        {
            if (sequence == null) return;
            if (!AssetDatabase.IsValidFolder(k_AudioFolder)) return;

            int assigned = 0;

            int stepCount = sequence.steps != null ? sequence.steps.Count : 0;
            for (int i = 0; i < stepCount; i++)
            {
                var step = sequence.steps[i];
                if (step == null || string.IsNullOrEmpty(step.stepId)) continue;

                string stepKey = "guide_" + step.stepId.ToLowerInvariant();
                // 旧音声は逆順。新録版（例: guide_m1_03_v2_hint1.wav）がなければ字幕だけを使う。
                if (step.stepId == k_StepM1_03 || step.stepId == k_StepM1_04)
                    stepKey += "_v2";
                // 字幕を変更した台詞だけを新録待ちにし、内容の合う既存音声は残す。
                string mainKey = step.stepId == k_StepM1_01 || step.stepId == k_StepM1_06 ||
                    step.stepId == k_StepM1_07 ? stepKey + "_v2" : stepKey;
                string hint1Key = step.stepId == k_StepM1_02 || step.stepId == k_StepM1_06 ? stepKey + "_v2" : stepKey;
                string hint2Key = step.stepId == k_StepM1_05 ? stepKey + "_v2" : stepKey;
                if (TryAssignLine(step.mainLines, mainKey + ".wav")) assigned++;
                if (TryAssignLine(step.hintLines1, hint1Key + "_hint1.wav")) assigned++;
                if (TryAssignLine(step.hintLines2, hint2Key + "_hint2.wav")) assigned++;
            }

            string allClearFile = "guide_" + k_StepAllClear.ToLowerInvariant() + ".wav";
            if (TryAssignLine(sequence.allClearedLines, allClearFile)) assigned++;

            if (assigned > 0)
            {
                Debug.Log(k_LogPrefix + "既存のガイド音声を割り当て: " + assigned + " 件（" + k_AudioFolder + "）");
            }
        }

        /// <summary>
        /// <paramref name="lines"/> の先頭台詞へ <paramref name="fileName"/> の音声を割り当てる。
        /// <see cref="GuideLine"/> は struct なので配列要素へ書き戻す。
        /// 割り当てたら true、対象なし・音声なしは false。
        /// </summary>
        static bool TryAssignLine(GuideLine[] lines, string fileName)
        {
            if (lines == null || lines.Length == 0) return false;

            string path = k_AudioFolder + "/" + fileName;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) return false;

            var line = lines[0];
            line.audioClip = clip;
            lines[0] = line;
            return true;
        }

        static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;

            string parent = Path.GetDirectoryName(folderPath);
            string leaf = Path.GetFileName(folderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            parent = parent.Replace('\\', '/');

            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
