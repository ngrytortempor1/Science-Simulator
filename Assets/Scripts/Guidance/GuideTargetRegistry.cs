using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanetSurvival.Guidance
{
    /// <summary>
    /// targetId から <see cref="GuideTargetAnchor"/> を引く静的レジストリ（設計書 §6-2）。
    /// <see cref="GuideStepData.markerTargetId"/> / highlightTargetIds / holdNextTargetId の解決に使う。
    /// </summary>
    /// <remarks>
    /// 未解決 ID は null を返すだけにし、Registry 側では例外もログも出さない。
    /// 警告は呼び出し側（<see cref="GuideManager"/>）がステップ開始時に 1 回だけ出す。
    /// 毎フレーム警告が出るとログが溢れるため。
    /// </remarks>
    public static class GuideTargetRegistry
    {
        static readonly Dictionary<string, GuideTargetAnchor> s_Targets =
            new Dictionary<string, GuideTargetAnchor>(StringComparer.Ordinal);

        /// <summary>登録済みアンカーの数（診断用）。</summary>
        public static int Count => s_Targets.Count;

        /// <summary>
        /// アンカーを登録する。targetId が空なら登録しない。重複 ID は先勝ちで警告する。
        /// </summary>
        /// <param name="anchor">登録するアンカー。</param>
        public static void Register(GuideTargetAnchor anchor)
        {
            if (anchor == null) return;

            string id = anchor.TargetId;
            if (string.IsNullOrEmpty(id))
            {
                Debug.LogWarning("[Guide] GuideTargetAnchor の targetId が空です: " + anchor.name +
                                 "（登録しません）", anchor);
                return;
            }

            GuideTargetAnchor existing;
            if (s_Targets.TryGetValue(id, out existing))
            {
                if (existing == anchor) return;

                // 先勝ち（既存を残す）。後から来たアンカーは解決対象にしない。
                Debug.LogWarning("[Guide] targetId が重複しています: '" + id + "'。既存=" + Describe(existing) +
                                 " / 無視=" + Describe(anchor) + "（先勝ちで既存を維持）", anchor);
                return;
            }

            s_Targets[id] = anchor;
        }

        /// <summary>
        /// アンカーを解除する。同じ targetId の別インスタンスが登録済みの場合は何もしない
        /// （先勝ちで無視されたアンカーが Disable されても、登録済みのものを消さない）。
        /// </summary>
        /// <param name="anchor">解除するアンカー。</param>
        public static void Unregister(GuideTargetAnchor anchor)
        {
            if (anchor == null) return;

            string id = anchor.TargetId;
            if (string.IsNullOrEmpty(id)) return;

            GuideTargetAnchor existing;
            if (!s_Targets.TryGetValue(id, out existing)) return;
            if (existing != anchor) return;

            s_Targets.Remove(id);
        }

        /// <summary>
        /// targetId からアンカーを引く。未登録・空 ID は null。
        /// </summary>
        /// <param name="targetId">検索する ID。</param>
        public static GuideTargetAnchor GetTarget(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;

            GuideTargetAnchor anchor;
            return s_Targets.TryGetValue(targetId, out anchor) ? anchor : null;
        }

        /// <summary>
        /// targetId からアンカーを引く。見つかった場合 true。
        /// </summary>
        /// <param name="targetId">検索する ID。</param>
        /// <param name="anchor">見つかったアンカー（無ければ null）。</param>
        public static bool TryGetTarget(string targetId, out GuideTargetAnchor anchor)
        {
            anchor = GetTarget(targetId);
            return anchor != null;
        }

        /// <summary>
        /// 全登録を消す（シーン再生成・テスト用）。
        /// </summary>
        public static void Clear()
        {
            s_Targets.Clear();
        }

        static string Describe(GuideTargetAnchor anchor)
        {
            if (anchor == null) return "(null)";
            return anchor.gameObject.scene.IsValid()
                ? anchor.name + "@" + anchor.gameObject.scene.name
                : anchor.name;
        }
    }
}
