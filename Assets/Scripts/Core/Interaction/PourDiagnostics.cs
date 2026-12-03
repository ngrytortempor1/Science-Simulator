using System;
using System.Reflection;
using PlanetSurvival.Missions.WaterPurification;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PlanetSurvival.Core.Interaction
{
    /// <summary>
    /// 注水（PourableContainer → WaterReceiver_Top → FiltrationUnit）の受け側不具合を切り分けるための
    /// 実行時計測コンポーネント。**計測専用**であり、本番挙動を一切変えない。
    /// <para>
    /// 出力は Debug.Log（接頭辞 <c>[PourDump]</c>）のみ。リフレクションは GetValue による読み取りのみで
    /// SetValue は一切使わない。呼ぶのは純粋な getter（CanReceive / IsPouring / IsFilterReady / hasSelection /
    /// isSelected）と GetComponent 系・Physics のキャスト／オーバーラップ系クエリに限る。
    /// ReceiveWater / AddWater / RemoveWater / TryPourTick など状態を変更しうるメソッドは呼ばない。
    /// 例外として、本番 private の <c>PourableContainer.FindReceiver()</c> をリフレクションで呼ぶが、
    /// 同メソッドは Physics クエリと GetComponent のみで構成される読み取り専用のクエリであり、
    /// 状態を変更しない（書き込みは一切行わない）。
    /// </para>
    /// 起動は静的メソッド（RuntimeInitializeOnLoadMethod）で自前の GameObject を生成するだけであり、
    /// SceneBuilder や既存コードへの組み込みは行わない。
    /// </summary>
    public class PourDiagnostics : MonoBehaviour
    {
        /// <summary>全ログ行に付ける接頭辞。</summary>
        const string k_Prefix = "[PourDump]";

        /// <summary>自動ダンプのチェック間隔（秒）。</summary>
        const float k_AutoCheckIntervalSeconds = 0.5f;

        /// <summary>自動ダンプの通算上限（打ち止め）。</summary>
        const int k_AutoDumpLimit = 60;

        /// <summary>注ぎ姿勢の閾値（PourableContainer.pourAngleThresholdDeg の既定値 55°）。</summary>
        const float k_PourAngleDeg = 55f;

        /// <summary>注ぎ姿勢判定の閾値コサイン（upDot がこれ未満なら注ぎ姿勢）。</summary>
        static readonly float s_PourThresholdCos = Mathf.Cos(k_PourAngleDeg * Mathf.Deg2Rad);

        /// <summary>自動ダンプを実行した通算回数。</summary>
        int autoDumpCount;

        /// <summary>次に自動ダンプの姿勢チェックを行ってよい時刻。</summary>
        float nextAutoCheckTime;

        /// <summary>
        /// シーンロード後に自分自身を生成する（ビルド／プレイ開始時のブートストラップ）。
        /// 既に存在する場合は二重生成しない。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var existing = FindAnyObjectByType<PourDiagnostics>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Debug.Log(k_Prefix + " bootstrap (already present)");
                return;
            }

            var host = new GameObject("PourDiagnostics");
            host.AddComponent<PourDiagnostics>();
            Debug.Log(k_Prefix + " bootstrap");
        }

        /// <summary>
        /// 手動ダンプ（F9）と自動ダンプ（注ぎ姿勢中の 0.5 秒間隔）を処理する。
        /// </summary>
        void Update()
        {
            try
            {
                TickManualKey();
            }
            catch (Exception ex)
            {
                EmitError("update/manual", ex);
            }

            try
            {
                TickAutoDump();
            }
            catch (Exception ex)
            {
                EmitError("update/auto", ex);
            }
        }

        /// <summary>F9（Keyboard.current.f9Key）の押下で手動ダンプを出す。</summary>
        void TickManualKey()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (!keyboard.f9Key.wasPressedThisFrame) return;

            DumpAll("manual");
        }

        /// <summary>
        /// 0.5 秒間隔でシーン内の PourableContainer の姿勢を確認し、注ぎ姿勢（または IsPouring）の間は
        /// 自動ダンプを出す。通算 <see cref="k_AutoDumpLimit"/> 回で打ち止め。
        /// </summary>
        void TickAutoDump()
        {
            if (autoDumpCount >= k_AutoDumpLimit) return;
            if (Time.time < nextAutoCheckTime) return;

            nextAutoCheckTime = Time.time + k_AutoCheckIntervalSeconds;

            if (!IsAnyPourableInPourPose()) return;

            autoDumpCount++;
            DumpAll("auto");
        }

        /// <summary>
        /// シーン内（inactive 含む）のいずれかの PourableContainer が注ぎ姿勢か、または IsPouring か。
        /// </summary>
        /// <returns>注ぎ姿勢の容器が 1 つでもあれば true。</returns>
        bool IsAnyPourableInPourPose()
        {
            var containers = FindObjectsByType<PourableContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < containers.Length; i++)
            {
                var pourable = containers[i];
                if (pourable == null) continue;

                if (pourable.IsPouring) return true;
                if (Vector3.Dot(pourable.transform.up, Vector3.up) < s_PourThresholdCos) return true;
            }

            return false;
        }

        /// <summary>
        /// 全節をダンプする。各節は try/catch で守り、失敗しても残りの節を続ける。
        /// </summary>
        /// <param name="reason">"manual" または "auto"。</param>
        void DumpAll(string reason)
        {
            Transform receiverTop = null;

            RunSection("header", () => EmitHeader(reason));

            RunSection("lookup/receiverTop", () => receiverTop = FindTransformByName("WaterReceiver_Top"));

            RunSection("pourables", () => DumpPourablesSection(receiverTop));
            RunSection("receiverTop", () => DumpReceiverTopSection(receiverTop));
            RunSection("filtration", () => DumpFiltrationSection());
            RunSection("receivers", () => DumpAllReceiversSection());
            RunSection("sockets", () => DumpSocketsSection());
            RunSection("distillation", () => DumpDistillationSection());

            RunSection("footer", () => Emit("==== end reason=" + reason + " time=" + F(Time.time) + " ===="));
        }

        // =====================================================================
        // 1. ヘッダ
        // =====================================================================

        /// <summary>理由・時刻・フレーム番号・自動ダンプ通算回数を出す。</summary>
        void EmitHeader(string reason)
        {
            Emit("==== dump reason=" + reason +
                 " time=" + F(Time.time) +
                 " frame=" + Time.frameCount +
                 " autoDumps=" + autoDumpCount + "/" + k_AutoDumpLimit + " ====");
        }

        // =====================================================================
        // 2. 全 PourableContainer
        // =====================================================================

        /// <summary>inactive を含む全 PourableContainer について 1 件ずつダンプする。</summary>
        void DumpPourablesSection(Transform receiverTop)
        {
            var containers = FindObjectsByType<PourableContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Emit("pourables count=" + containers.Length);

            for (int i = 0; i < containers.Length; i++)
            {
                var pourable = containers[i];
                if (pourable == null)
                {
                    Emit("pourable[" + i + "] null");
                    continue;
                }

                int index = i;
                RunSection("pourable[" + index + "] name=" + SafeName(pourable),
                    () => DumpOnePourable(index, pourable, receiverTop));
            }
        }

        /// <summary>
        /// 1 件の PourableContainer について、状態・private フィールド（読み取りのみ）・
        /// FindReceiver の全件再現・WaterReceiver_Top との水平距離を出す。
        /// </summary>
        void DumpOnePourable(int index, PourableContainer pourable, Transform receiverTop)
        {
            var body = pourable.transform;
            var state = pourable.GetComponent<WaterContainerState>();
            var grab = pourable.GetComponent<XRGrabInteractable>();

            float upDot = Vector3.Dot(body.up, Vector3.up);

            Emit("pourable[" + index + "] name=" + body.gameObject.name +
                 " activeInHierarchy=" + body.gameObject.activeInHierarchy +
                 " enabled=" + pourable.enabled +
                 " IsPouring=" + pourable.IsPouring +
                 " pos=" + V(body.position) +
                 " up=" + V(body.up) +
                 " upDot=" + F(upDot) +
                 " water=" + (state != null ? F(state.waterAmount) : "n/a") +
                 " turbidity=" + (state != null ? F(state.turbidity) : "n/a") +
                 " grabSelected=" + (grab != null ? grab.isSelected.ToString() : "n/a"));

            // private フィールドの読み取りのみ（SetValue はしない）。
            Transform pourOrigin = null;
            RunSection("pourable[" + index + "]/fields", () => pourOrigin = ReadMember(pourable, "pourOrigin") as Transform);

            float castRadius = 0.045f;
            float castDistance = 0.60f;
            int layerMask = ~0;

            RunSection("pourable[" + index + "]/castRadius", () => castRadius = ReadFloat(pourable, "pourCastRadius", castRadius));
            RunSection("pourable[" + index + "]/castDistance", () => castDistance = ReadFloat(pourable, "pourCastDistance", castDistance));
            RunSection("pourable[" + index + "]/layerMask", () => layerMask = ReadLayerMask(pourable, "receiverLayerMask", layerMask));

            Emit("  fields pourOrigin=" + (pourOrigin != null
                     ? pourOrigin.name + "@" + V(pourOrigin.position)
                     : "null") +
                 " pourCastRadius=" + F(castRadius) +
                 " pourCastDistance=" + F(castDistance) +
                 " receiverLayerMask=" + layerMask);

            Vector3 origin = pourOrigin != null ? pourOrigin.position : body.position;

            RunSection("pourable[" + index + "]/findReceiver",
                () => DumpFindReceiverRepro(origin, castRadius, castDistance, layerMask, receiverTop));

            // 「再現」ではなく本番の実物を測る節（既存の再現ダンプの直後に出す）。
            RunSection("pourable[" + index + "]/realFindReceiver",
                () => DumpRealFindReceiver(pourable, origin, castRadius, castDistance, layerMask));
        }

        /// <summary>
        /// 本番 <see cref="PourableContainer"/> の実挙動をそのまま測る節。
        /// (1) シリアライズ済みフィールドの実値、(2) private FindReceiver() の実呼び出し、
        /// (3) 本番と同一条件（同一バッファ型・同一距離ソート・同一親子除外）の SphereCastNonAlloc /
        /// OverlapSphereNonAlloc の生ヒット列を出す。状態を変更する呼び出しはしない。
        /// </summary>
        void DumpRealFindReceiver(PourableContainer pourable, Vector3 origin, float radius,
            float distance, int layerMask)
        {
            // (1) シリアライズ済みフィールドの実値（読み取りのみ）。
            float maxPourRatePerSec = ReadFloat(pourable, "maxPourRatePerSec", float.NaN);
            float pourAngleThresholdDeg = ReadFloat(pourable, "pourAngleThresholdDeg", float.NaN);

            Emit("  real maxPourRatePerSec=" + F(maxPourRatePerSec) +
                 " pourAngleThresholdDeg=" + F(pourAngleThresholdDeg));

            // (2) 本番 FindReceiver() の実呼び出し（純粋なクエリ）。
            try
            {
                var findMethod = typeof(PourableContainer).GetMethod("FindReceiver",
                    BindingFlags.Instance | BindingFlags.NonPublic);

                if (findMethod == null)
                {
                    Emit("  realFindReceiverError type=MissingMethod msg=PourableContainer.FindReceiver not found");
                }
                else
                {
                    object result = findMethod.Invoke(pourable, null);

                    if (result == null)
                    {
                        Emit("  realFindReceiver=null");
                    }
                    else if (result is WaterReceiver realReceiver)
                    {
                        Emit("  realFindReceiver=" + SafeName(realReceiver.gameObject) +
                             " canReceive=" + SafeCanReceive(realReceiver));
                    }
                    else
                    {
                        Emit("  realFindReceiverError type=UnexpectedReturn msg=" + result.GetType().Name);
                    }
                }
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                Emit("  realFindReceiverError type=" + ex.GetType().Name +
                     " msg=" + ex.Message +
                     " innerType=" + ex.InnerException.GetType().Name +
                     " innerMsg=" + ex.InnerException.Message);
            }
            catch (Exception ex)
            {
                Emit("  realFindReceiverError type=" + ex.GetType().Name + " msg=" + ex.Message);
            }

            // (3) 本番と同一条件の生キャスト列（ローカルバッファ・本番と同じ距離ソート）。
            var castHits = new RaycastHit[16];
            int castCount = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, castHits,
                distance, layerMask, QueryTriggerInteraction.Collide);

            SortHitsByDistanceLikeProduction(castHits, castCount);

            Emit("  realCast count=" + castCount);

            for (int i = 0; i < castCount; i++)
            {
                var hit = castHits[i];
                var collider = hit.collider;

                if (collider == null)
                {
                    Emit("    realCast[" + i + "] collider=null distance=" + F(hit.distance));
                    continue;
                }

                var receiver = ResolveReceiverLikeProduction(collider);

                Emit("    realCast[" + i + "] go=" + SafeName(collider.gameObject) +
                     " distance=" + F(hit.distance) +
                     " receiver=" + (receiver != null ? SafeName(receiver.gameObject) : "none") +
                     " canReceive=" + (receiver != null ? SafeCanReceive(receiver) : "n/a") +
                     " excluded=" + IsExcludedByHierarchy(pourable, receiver));
            }

            // 続けて OverlapSphereNonAlloc（本番フォールバックと同一半径・同一条件）。
            var overlapHits = new Collider[16];
            int overlapCount = Physics.OverlapSphereNonAlloc(origin, radius, overlapHits,
                layerMask, QueryTriggerInteraction.Collide);

            Emit("  realOverlap count=" + overlapCount);

            for (int i = 0; i < overlapCount; i++)
            {
                var collider = overlapHits[i];

                if (collider == null)
                {
                    Emit("    realOverlap[" + i + "] collider=null");
                    continue;
                }

                var receiver = ResolveReceiverLikeProduction(collider);

                Emit("    realOverlap[" + i + "] go=" + SafeName(collider.gameObject) +
                     " receiver=" + (receiver != null ? SafeName(receiver.gameObject) : "none") +
                     " canReceive=" + (receiver != null ? SafeCanReceive(receiver) : "n/a") +
                     " excluded=" + IsExcludedByHierarchy(pourable, receiver));
            }
        }

        /// <summary>
        /// 本番 ResolveReceiver と同じ解決（GetComponentInParent&lt;WaterReceiver&gt; のみ）。
        /// 親子除外は別途 <see cref="IsExcludedByHierarchy"/> で判定し、両方を出力できるようにする。
        /// </summary>
        static WaterReceiver ResolveReceiverLikeProduction(Collider collider)
        {
            if (collider == null) return null;

            try
            {
                return collider.GetComponentInParent<WaterReceiver>();
            }
            catch (Exception ex)
            {
                EmitError("realResolve", ex);
                return null;
            }
        }

        /// <summary>
        /// 本番 ResolveReceiver の親子除外に該当するか。receiver が null なら "n/a"。
        /// </summary>
        static string IsExcludedByHierarchy(PourableContainer pourable, WaterReceiver receiver)
        {
            if (pourable == null || receiver == null) return "n/a";

            try
            {
                var receiverTransform = receiver.transform;
                bool excluded = receiverTransform.IsChildOf(pourable.transform) ||
                                pourable.transform.IsChildOf(receiverTransform);
                return excluded.ToString();
            }
            catch (Exception ex)
            {
                EmitError("realExcluded", ex);
                return "error(" + ex.GetType().Name + ")";
            }
        }

        /// <summary>
        /// 本番 SortHitsByDistance と同じ挿入ソートをローカルバッファに適用する
        /// （本番の static バッファには触れない）。
        /// </summary>
        static void SortHitsByDistanceLikeProduction(RaycastHit[] hits, int count)
        {
            if (hits == null) return;
            if (count > hits.Length) count = hits.Length;

            for (int i = 1; i < count; i++)
            {
                RaycastHit current = hits[i];
                float currentDistance = current.distance;
                int j = i - 1;

                while (j >= 0 && hits[j].distance > currentDistance)
                {
                    hits[j + 1] = hits[j];
                    j--;
                }

                hits[j + 1] = current;
            }
        }

        /// <summary>
        /// PourableContainer.FindReceiver の全件版再現。SphereCastAll の全ヒットを距離順に出し、
        /// 続けて OverlapSphere の全件を出し、その順で最初に解決できた receiver を結論として出す。
        /// （本番の FindReceiver は自分自身・親子関係の receiver を除外するが、ここでは除外せず全件を出す）
        /// </summary>
        void DumpFindReceiverRepro(Vector3 origin, float radius, float distance, int layerMask, Transform receiverTop)
        {
            WaterReceiver resolvedFromCast = null;

            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, Vector3.down, distance, layerMask,
                QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            Emit("  sphereCastAll origin=" + V(origin) +
                 " radius=" + F(radius) +
                 " distance=" + F(distance) +
                 " mask=" + layerMask +
                 " hits=" + hits.Length);

            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                var collider = hit.collider;
                if (collider == null)
                {
                    Emit("    cast[" + i + "] collider=null");
                    continue;
                }

                WaterReceiver receiver = null;
                try
                {
                    receiver = collider.GetComponentInParent<WaterReceiver>();
                }
                catch (Exception ex)
                {
                    EmitError("cast[" + i + "]/resolve", ex);
                }

                Emit("    cast[" + i + "] go=" + SafeName(collider.gameObject) +
                     " layer=" + collider.gameObject.layer +
                     " distance=" + F(hit.distance) +
                     " point=" + V(hit.point) +
                     " receiver=" + (receiver != null ? SafeName(receiver.gameObject) : "none") +
                     " canReceive=" + (receiver != null ? SafeCanReceive(receiver) : "n/a"));

                if (resolvedFromCast == null && receiver != null) resolvedFromCast = receiver;
            }

            WaterReceiver resolvedFromOverlap = null;

            Collider[] overlaps = Physics.OverlapSphere(origin, radius, layerMask, QueryTriggerInteraction.Collide);

            Emit("  overlapSphere origin=" + V(origin) +
                 " radius=" + F(radius) +
                 " mask=" + layerMask +
                 " hits=" + overlaps.Length);

            for (int i = 0; i < overlaps.Length; i++)
            {
                var collider = overlaps[i];
                if (collider == null)
                {
                    Emit("    overlap[" + i + "] collider=null");
                    continue;
                }

                WaterReceiver receiver = null;
                try
                {
                    receiver = collider.GetComponentInParent<WaterReceiver>();
                }
                catch (Exception ex)
                {
                    EmitError("overlap[" + i + "]/resolve", ex);
                }

                Emit("    overlap[" + i + "] go=" + SafeName(collider.gameObject) +
                     " layer=" + collider.gameObject.layer +
                     " receiver=" + (receiver != null ? SafeName(receiver.gameObject) : "none") +
                     " canReceive=" + (receiver != null ? SafeCanReceive(receiver) : "n/a"));

                if (resolvedFromOverlap == null && receiver != null) resolvedFromOverlap = receiver;
            }

            WaterReceiver conclusion = resolvedFromCast != null ? resolvedFromCast : resolvedFromOverlap;

            Emit("  findReceiverEquivalent conclusion=" + (conclusion != null ? SafeName(conclusion.gameObject) : "null") +
                 " canReceive=" + (conclusion != null ? SafeCanReceive(conclusion) : "n/a"));

            if (receiverTop != null)
            {
                float horizontal = HorizontalDistance(origin, receiverTop.position);
                Emit("  horizontalDistanceToReceiverTop=" + F(horizontal) + " (XZ)");
            }
            else
            {
                Emit("  horizontalDistanceToReceiverTop=null (WaterReceiver_Top が見つからない)");
            }
        }

        // =====================================================================
        // 3. WaterReceiver_Top
        // =====================================================================

        /// <summary>WaterReceiver_Top の座標・レイヤー・WaterReceiver 状態・コライダ・購読者数を出す。</summary>
        void DumpReceiverTopSection(Transform receiverTop)
        {
            if (receiverTop == null)
            {
                Emit("receiverTop name=WaterReceiver_Top: not found");
                return;
            }

            var go = receiverTop.gameObject;

            Emit("receiverTop name=" + SafeName(go) +
                 " pos=" + V(receiverTop.position) +
                 " layer=" + go.layer +
                 " activeInHierarchy=" + go.activeInHierarchy);

            RunSection("receiverTop/waterReceiver", () =>
            {
                var receiver = receiverTop.GetComponent<WaterReceiver>();
                if (receiver == null)
                {
                    Emit("  waterReceiver=none");
                    return;
                }

                Emit("  waterReceiver=" + SafeName(receiver.gameObject) +
                     " enabled=" + receiver.enabled +
                     " isActiveAndEnabled=" + receiver.isActiveAndEnabled +
                     " canReceive=" + SafeCanReceive(receiver));

                var target = ReadMember(receiver, "targetContainer") as WaterContainerState;
                Emit("  targetContainer=" + (target != null
                         ? SafeName(target.gameObject) + " water=" + F(target.waterAmount)
                         : "null"));

                var capacity = ReadMember(receiver, "capacity");
                Emit("  capacity=" + (capacity != null ? F(Convert.ToSingle(capacity)) : "n/a"));

                // 副因B（FiltrationUnit の購読成立可否）の直接証拠: イベントのバッキングフィールドを読むだけ。
                var eventField = FindField(typeof(WaterReceiver), "OnWaterReceived");
                if (eventField == null)
                {
                    Emit("  OnWaterReceived backing field: not found");
                }
                else
                {
                    var handler = eventField.GetValue(receiver) as Delegate;
                    int subscriberCount = handler != null ? handler.GetInvocationList().Length : 0;
                    Emit("  OnWaterReceived subscribers=" + subscriberCount);
                }
            });

            RunSection("receiverTop/colliders", () =>
            {
                var colliders = receiverTop.GetComponents<Collider>();
                Emit("  colliders count=" + colliders.Length);

                for (int i = 0; i < colliders.Length; i++)
                {
                    var collider = colliders[i];
                    if (collider == null)
                    {
                        Emit("    collider[" + i + "] null");
                        continue;
                    }

                    Bounds bounds = collider.bounds;
                    Emit("    collider[" + i + "] type=" + collider.GetType().Name +
                         " enabled=" + collider.enabled +
                         " isTrigger=" + collider.isTrigger +
                         " boundsCenter=" + V(bounds.center) +
                         " boundsSize=" + V(bounds.size));

                    if (collider is CapsuleCollider capsule)
                    {
                        Emit("      capsule center=" + V(capsule.center) +
                             " radius=" + F(capsule.radius) +
                             " height=" + F(capsule.height) +
                             " direction=" + capsule.direction);
                    }
                    else if (collider is SphereCollider sphere)
                    {
                        Emit("      sphere center=" + V(sphere.center) +
                             " radius=" + F(sphere.radius));
                    }
                }
            });
        }

        // =====================================================================
        // 4. FiltrationUnit
        // =====================================================================

        /// <summary>inactive を含む全 FiltrationUnit の状態と private フィールド（読み取りのみ）を出す。</summary>
        void DumpFiltrationSection()
        {
            var units = FindObjectsByType<FiltrationUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Emit("filtrationUnits count=" + units.Length);

            for (int i = 0; i < units.Length; i++)
            {
                var unit = units[i];
                if (unit == null)
                {
                    Emit("filtrationUnit[" + i + "] null");
                    continue;
                }

                int index = i;
                RunSection("filtrationUnit[" + index + "] name=" + SafeName(unit),
                    () => DumpOneFiltrationUnit(index, unit));
            }
        }

        /// <summary>1 件の FiltrationUnit の状態と参照フィールド（読み取りのみ）を出す。</summary>
        void DumpOneFiltrationUnit(int index, FiltrationUnit unit)
        {
            Emit("filtrationUnit[" + index + "] name=" + SafeName(unit) +
                 " enabled=" + unit.enabled +
                 " activeInHierarchy=" + unit.gameObject.activeInHierarchy +
                 " IsFilterReady=" + unit.IsFilterReady);

            var topReceiver = ReadMember(unit, "topWaterReceiver") as WaterReceiver;
            Emit("  topWaterReceiver=" + (topReceiver != null
                     ? SafeName(topReceiver.gameObject) + "@" + V(topReceiver.transform.position)
                     : "null"));

            var beaker = ReadMember(unit, "receivingBeaker") as WaterContainerState;
            Emit("  receivingBeaker=" + (beaker != null
                     ? SafeName(beaker.gameObject) + " water=" + F(beaker.waterAmount)
                     : "null"));

            var nozzle = ReadMember(unit, "dripNozzle") as Transform;
            Emit("  dripNozzle=" + (nozzle != null
                     ? SafeName(nozzle.gameObject) + "@" + V(nozzle.position)
                     : "null"));

            Emit("  clothSocket=" + DescribeSocket(ReadMember(unit, "clothSocket") as FilterLayerSocket) +
                 " sandSocket=" + DescribeSocket(ReadMember(unit, "sandSocket") as FilterLayerSocket) +
                 " gravelSocket=" + DescribeSocket(ReadMember(unit, "gravelSocket") as FilterLayerSocket));
        }

        /// <summary>ソケットの null 状態と hasSelection（純粋な getter）を表す文字列。</summary>
        static string DescribeSocket(FilterLayerSocket socket)
        {
            if (socket == null) return "null";
            return SafeName(socket.gameObject) + "(hasSelection=" + socket.hasSelection + ")";
        }

        // =====================================================================
        // 5. 全 WaterReceiver
        // =====================================================================

        /// <summary>先行ヒットで受けを塞ぐ別 receiver の検出用に、inactive を含む全 WaterReceiver を出す。</summary>
        void DumpAllReceiversSection()
        {
            var receivers = FindObjectsByType<WaterReceiver>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Emit("waterReceivers count=" + receivers.Length);

            for (int i = 0; i < receivers.Length; i++)
            {
                var receiver = receivers[i];
                if (receiver == null)
                {
                    Emit("  receiver[" + i + "] null");
                    continue;
                }

                int index = i;
                RunSection("receiver[" + index + "] name=" + SafeName(receiver), () =>
                {
                    var body = receiver.transform;
                    Emit("  receiver[" + index + "] name=" + SafeName(receiver.gameObject) +
                         " pos=" + V(body.position) +
                         " layer=" + body.gameObject.layer +
                         " enabled=" + receiver.enabled +
                         " activeInHierarchy=" + body.gameObject.activeInHierarchy +
                         " canReceive=" + SafeCanReceive(receiver));
                });
            }
        }

        // =====================================================================
        // 6. ソケット（Socket_Cloth / Socket_Sand / Socket_Gravel）
        // =====================================================================

        /// <summary>3 層ソケットの座標と最初のコライダの型・bounds を出す。</summary>
        void DumpSocketsSection()
        {
            EmitSocket("Socket_Cloth");
            EmitSocket("Socket_Sand");
            EmitSocket("Socket_Gravel");
        }

        /// <summary>指定名のソケット 1 件をダンプする。</summary>
        void EmitSocket(string socketName)
        {
            RunSection("socket/" + socketName, () =>
            {
                var socket = FindTransformByName(socketName);
                if (socket == null)
                {
                    Emit("socket " + socketName + ": not found");
                    return;
                }

                Emit("socket " + socketName +
                     " pos=" + V(socket.position) +
                     " activeInHierarchy=" + socket.gameObject.activeInHierarchy);

                var collider = FirstCollider(socket.gameObject);
                if (collider == null)
                {
                    Emit("  collider=none");
                    return;
                }

                Bounds bounds = collider.bounds;
                Emit("  collider type=" + collider.GetType().Name +
                     " boundsCenter=" + V(bounds.center) +
                     " boundsSize=" + V(bounds.size));
            });
        }

        // =====================================================================
        // 7. DistillationUnit（蒸留の開始条件）
        // =====================================================================

        /// <summary>inactive を含む全 DistillationUnit の蒸留状態を出す。</summary>
        void DumpDistillationSection()
        {
            var units = FindObjectsByType<DistillationUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Emit("distillationUnits count=" + units.Length);

            for (int i = 0; i < units.Length; i++)
            {
                var unit = units[i];
                if (unit == null)
                {
                    Emit("distillation[" + i + "] null");
                    continue;
                }

                int index = i;
                RunSection("distillation[" + index + "] name=" + SafeName(unit),
                    () => DumpOneDistillationUnit(index, unit));
            }
        }

        /// <summary>
        /// 1 件の DistillationUnit について、蒸留開始条件（フラスコ装着・水量・受けビーカー位置）に
        /// 関わる値を出す。対象のフィールドは GetValue による読み取りのみ（SetValue はしない）。
        /// 取得できない項目は n/a とする。
        /// </summary>
        void DumpOneDistillationUnit(int index, DistillationUnit unit)
        {
            var heaterPlate = ReadMember(unit, "heaterPlate") as HeaterPlateController;
            var flask = ReadMember(unit, "flask") as WaterContainerState;
            var beaker = ReadMember(unit, "distillateBeaker") as WaterContainerState;
            var outlet = ReadMember(unit, "condenserOutlet") as Transform;

            // heaterPlate → flaskSocket（XRSocketInteractor）の hasSelection は純粋な getter。
            string flaskSocketSelection = "n/a";
            if (heaterPlate != null)
            {
                var flaskSocket = ReadMember(heaterPlate, "flaskSocket") as XRSocketInteractor;
                if (flaskSocket != null) flaskSocketSelection = flaskSocket.hasSelection.ToString();
            }

            Emit("distillation[" + index + "] IsDistilling=" + unit.IsDistilling +
                 " flaskSocketHasSelection=" + flaskSocketSelection +
                 " flaskWater=" + (flask != null ? F(flask.waterAmount) : "n/a") +
                 " flaskTurbidity=" + (flask != null ? F(flask.turbidity) : "n/a") +
                 " beakerWater=" + (beaker != null ? F(beaker.waterAmount) : "n/a") +
                 " beakerTurbidity=" + (beaker != null ? F(beaker.turbidity) : "n/a"));

            if (outlet == null)
            {
                Emit("  condenserOutlet=null");
                return;
            }

            Emit("  condenserOutlet=" + SafeName(outlet.gameObject) + "@" + V(outlet.position));

            if (beaker != null)
                Emit("  beakerOutletDistance=" + F(Vector3.Distance(beaker.transform.position, outlet.position)));
        }

        // =====================================================================
        // 共通ヘルパー
        // =====================================================================

        /// <summary>節を try/catch で守る。例外は ERROR 行として出し、続行する。</summary>
        static void RunSection(string scope, Action body)
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                EmitError(scope, ex);
            }
        }

        /// <summary>1 行出力する（全行に接頭辞を付ける）。</summary>
        static void Emit(string message)
        {
            Debug.Log(k_Prefix + " " + message);
        }

        /// <summary>例外を ERROR 行として出す（出力は Debug.Log のみ）。</summary>
        static void EmitError(string scope, Exception ex)
        {
            Debug.Log(k_Prefix + " ERROR scope=" + scope +
                      " type=" + ex.GetType().Name +
                      " msg=" + ex.Message);
        }

        /// <summary>名前で Transform を探す（inactive を含む）。見つからなければ null。</summary>
        static Transform FindTransformByName(string name)
        {
            var transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < transforms.Length; i++)
            {
                var candidate = transforms[i];
                if (candidate == null) continue;
                if (string.Equals(candidate.name, name, StringComparison.Ordinal)) return candidate;
            }

            return null;
        }

        /// <summary>自 GameObject、無ければ子の最初の Collider（inactive を含む）。</summary>
        static Collider FirstCollider(GameObject host)
        {
            if (host == null) return null;

            var collider = host.GetComponent<Collider>();
            if (collider != null) return collider;

            var children = host.GetComponentsInChildren<Collider>(true);
            return children.Length > 0 ? children[0] : null;
        }

        /// <summary>基底クラスを遡って private フィールドを探す。</summary>
        static FieldInfo FindField(Type type, string fieldName)
        {
            while (type != null && type != typeof(object))
            {
                var field = type.GetField(fieldName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) return field;

                type = type.BaseType;
            }

            return null;
        }

        /// <summary>private フィールドを GetValue で読むだけ（SetValue は禁止）。</summary>
        object ReadMember(object target, string fieldName)
        {
            if (target == null)
            {
                Emit("  WARN read " + fieldName + " from null");
                return null;
            }

            var field = FindField(target.GetType(), fieldName);
            if (field == null)
            {
                Emit("  WARN field not found: " + target.GetType().Name + "." + fieldName);
                return null;
            }

            return field.GetValue(target);
        }

        /// <summary>float フィールドを読む（読めなければ fallback）。</summary>
        float ReadFloat(object target, string fieldName, float fallback)
        {
            var value = ReadMember(target, fieldName);
            return value is float number ? number : fallback;
        }

        /// <summary>LayerMask（または int）フィールドを int 値として読む。</summary>
        int ReadLayerMask(object target, string fieldName, int fallback)
        {
            var value = ReadMember(target, fieldName);
            if (value is LayerMask mask) return mask.value;
            if (value is int number) return number;
            return fallback;
        }

        /// <summary>CanReceive() を例外に強く呼ぶ（純粋な getter）。</summary>
        static string SafeCanReceive(WaterReceiver receiver)
        {
            if (receiver == null) return "n/a";

            try
            {
                return receiver.CanReceive().ToString();
            }
            catch (Exception ex)
            {
                return "error(" + ex.GetType().Name + ")";
            }
        }

        /// <summary>オブジェクト名を安全に取る。</summary>
        static string SafeName(UnityEngine.Object target)
        {
            try
            {
                return target != null ? target.name : "null";
            }
            catch
            {
                return "unknown";
            }
        }

        /// <summary>2 点間の水平距離（XZ 平面）。</summary>
        static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>float を 3 桁で表記する。</summary>
        static string F(float value)
        {
            return value.ToString("F3");
        }

        /// <summary>Vector3 を 3 桁で表記する。</summary>
        static string V(Vector3 value)
        {
            return "(" + value.x.ToString("F3") + ", " + value.y.ToString("F3") + ", " + value.z.ToString("F3") + ")";
        }
    }
}
