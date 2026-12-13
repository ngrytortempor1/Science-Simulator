using PlanetSurvival.Feedback;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Command = PlanetSurvival.Feedback.StationButtonBinder.StationCommand;

namespace PlanetSurvival.Missions.Gravity
{
    /// <summary>
    /// 重力実験台の奥に固定する観測盤。視界に追従しない。既存シーン・再生成シーンで同じ配置。
    /// Canvas は初回開始時だけ生成し、測定・操作・状態が変化したときだけ値を差し替える。
    /// </summary>
    sealed class GravityWorkbenchView
    {
        static readonly Color Ink = new Color32(9, 19, 33, 255);
        static readonly Color Panel = new Color32(21, 40, 60, 255);
        static readonly Color Muted = new Color32(184, 207, 227, 255);
        static readonly Color Accent = new Color32(108, 229, 222, 255);
        static readonly Color Gold = new Color32(255, 211, 115, 255);
        readonly RectTransform m_Board;
        readonly RectTransform m_Keys;
        readonly RectTransform m_Ruler;
        readonly RectTransform m_WeightHint;
        readonly RectTransform m_PassCard;
        readonly TMP_Text m_PassTitle;
        readonly TMP_Text m_PassValue;
        readonly TMP_Text m_Stage;
        readonly TMP_Text m_Instruction;
        readonly TMP_Text m_Status;
        readonly TMP_Text m_DropTitle;
        readonly TMP_Text[] m_Planets = new TMP_Text[GravityNotebook.PlanetCount];
        readonly Cell[] m_Drops = new Cell[GravityNotebook.PlanetCount];
        readonly Cell[] m_Swings = new Cell[GravityNotebook.PlanetCount];

        // 左上基準。1,000 px を 1 m とする。
        public GravityWorkbenchView(Transform station, DropExperimentStation drop)
        {
            m_Board = CanvasAt(station, "GravityNotebook", new Vector3(0, 1.39f, -0.30f),
                Quaternion.Euler(0, 180, 0), 1500, 660);
            PanelAt(m_Board, "Background", 0, 0, 1500, 660, Ink);
            PanelAt(m_Board, "Band", 0, 0, 10, 660, Accent);
            m_Stage = Label(m_Board, "Stage", 36, 8, 1420, 58, 36, Accent);
            m_Instruction = Label(m_Board, "Next", 36, 66, 1420, 66, 42, Color.white);
            Label(m_Board, "Units", 40, 142, 290, 46, 26, Muted).text = "天体   m/s²";
            m_DropTitle = Label(m_Board, "Fall", 350, 142, 536, 46, 28, Accent);
            Label(m_Board, "Period", 920, 142, 544, 46, 28, Gold).text = "振り子   1.00 m・30° の 1 往復";
            for (int i = 0; i < m_Planets.Length; i++)
            {
                int top = 194 + i * 102;
                PanelAt(m_Board, "Row" + i, 28, top, 1440, 96, Panel);
                m_Planets[i] = Label(m_Board, "Planet" + i, 42, top, 286, 94, 33, Color.white);
                m_Drops[i] = new Cell(m_Board, "Drop" + i, 350, top, Accent);
                m_Swings[i] = new Cell(m_Board, "Swing" + i, 920, top, Gold);
            }
            Label(m_Board, "Legend", 40, 502, 1420, 58, 27, Muted).text =
                "平均 / 理論（秒）    横棒：計測の平均    白線：理論    棒の全長は落下 2 秒・振り子 6 秒";
            m_Status = Label(m_Board, "Status", 40, 568, 1420, 74, 36, Gold);

            if (drop != null && drop.MeasurementDistance > 0)
            {
                // 球の底が通る位置に目盛りを置く。先端の受け口は台の手前から見えにくい。
                var gate = station.InverseTransformPoint(drop.GateTop);
                float height = drop.MeasurementDistance * 1000;
                m_Ruler = CanvasAt(station, "FallScale", gate + new Vector3(0, height / 2000, .10f),
                    Quaternion.Euler(0, 180, 0), 840, height + 132);
                PanelAt(m_Ruler, "Scale", 202, 66, 5, height, Muted);
                for (int i = 0; i * 250 < height - 100; i++)
                {
                    float y = 66 + i * 250;
                    PanelAt(m_Ruler, "Tick", 202, y, i % 2 == 0 ? 62 : 32, 5, Muted);
                    if (i % 2 == 0) ScaleLabel(m_Ruler, y, i * .25f);
                }
                PanelAt(m_Ruler, "Sensor", 202, 62 + height, 432, 8, Accent);
                ScaleLabel(m_Ruler, 66 + height, drop.MeasurementDistance);
                m_WeightHint = PanelAt(m_Ruler, "WeightHere", 485, 66 + height - 996, 290, 66, Ink);
                Label(m_WeightHint, "Hint", 18, 0, 260, 66, 32, Gold).text = "← 重りはここ";

                // 実際の振り子のすぐ下。視線を表に戻さなくても、半往復か 1 往復か分かる。
                m_PassCard = PanelAt(m_Ruler, "PendulumGate", 485, 66 + height - 844, 330, 138, Ink);
                m_PassTitle = Label(m_PassCard, "Pass", 16, 4, 298, 56, 30, Gold);
                m_PassValue = Label(m_PassCard, "Time", 16, 60, 298, 74, 36, Color.white);
            }

            // 手前の 7 個のボタンと対応。操作を遮るコライダーやレイキャスターは置かない。
            m_Keys = CanvasAt(station, "GravityKeyLabels", new Vector3(0, 0.871f, 0.401f),
                Quaternion.Euler(62, 180, 0), 1500, 64);
            foreach (var key in station.GetComponentsInChildren<StationButtonBinder>(true))
            {
                string title = KeyName(key.Command);
                if (title == null) continue;
                float center = 750 - station.InverseTransformPoint(key.transform.position).x * 1000;
                PanelAt(m_Keys, "Key", center - 78, 0, 156, 64, Ink);
                var label = Label(m_Keys, key.Command.ToString(), center - 78, 0, 156, 64, 31, Color.white);
                label.alignment = TextAlignmentOptions.Center;
                label.text = title;
            }
        }

        static void ScaleLabel(RectTransform ruler, float y, float distance)
        {
            var tag = PanelAt(ruler, "ScaleLabel", 32, y - 31, 170, 62, Ink);
            Label(tag, "Distance", 18, 0, 150, 62, 32, Color.white).text =
                System.FormattableString.Invariant($"{distance:F2} m");
        }

        static string KeyName(Command command)
        {
            switch (command)
            {
                case Command.GravityEarth: return "地球";
                case Command.GravityMars: return "火星";
                case Command.GravityMoon: return "月";
                case Command.DropBall: return "落下";
                case Command.StartSwing: return "振り子";
                case Command.RecallBall: return "球を戻す";
                case Command.SpringDollJump: return "ジャンプ";
                default: return null;
            }
        }

        public void Show(bool visible)
        {
            m_Board.gameObject.SetActive(visible);
            m_Keys.gameObject.SetActive(visible);
            if (m_Ruler != null) m_Ruler.gameObject.SetActive(visible);
        }

        public void Render(GravityNotebook book, GravityType active, string stage, string instruction,
            string status, bool showWeightHint, PendulumExperimentStation swing)
        {
            if (m_WeightHint != null) m_WeightHint.gameObject.SetActive(showWeightHint);
            DrawPass(swing, book.Swing(active), showWeightHint);
            m_Stage.text = $"重力ラボ   /   {stage}     現在：{GravityNotebook.Name(active)}";
            m_Instruction.text = instruction;
            m_Status.text = status;
            m_DropTitle.text = System.FormattableString.Invariant($"落下   ゲートまで {book.Height:F2} m");
            for (int i = 0; i < m_Planets.Length; i++)
            {
                var planet = (GravityType)i;
                string pointer = planet == active ? "● " : "○ ";
                m_Planets[i].text = System.FormattableString.Invariant(
                    $"{pointer}{GravityNotebook.Name(planet)}  {GravityPresets.GetAcceleration(planet):F2}");
                m_Planets[i].color = planet == active ? Color.white : Muted;
                m_Drops[i].Set(book.Drop(planet), 2);
                m_Swings[i].Set(book.Swing(planet), 6);
            }
        }

        void DrawPass(PendulumExperimentStation swing, GravityReading result, bool missingWeight)
        {
            if (m_PassCard == null) return;
            bool visible = !missingWeight && (swing.IsMeasuring || result.Count != 0);
            m_PassCard.gameObject.SetActive(visible);
            if (!visible) return;

            if (!swing.IsMeasuring)
            {
                m_PassTitle.text = "1 往復の平均";
                m_PassValue.text = System.FormattableString.Invariant($"{result.MeanSeconds:F2} 秒");
                return;
            }

            switch (swing.CurrentPass)
            {
                case PendulumPass.Start:
                    m_PassTitle.text = "1 回目   開始";
                    m_PassValue.text = "0.00 秒";
                    break;
                case PendulumPass.Half:
                    m_PassTitle.text = "2 回目   半分";
                    m_PassValue.text = System.FormattableString.Invariant($"{swing.SecondsAtPass:F2} 秒");
                    break;
                default:
                    m_PassTitle.text = "最下点";
                    m_PassValue.text = "通過を待つ";
                    break;
            }
        }

        sealed class Cell
        {
            const int Width = 512;
            readonly TMP_Text m_Value;
            readonly TMP_Text m_Detail;
            readonly RectTransform m_Mean;
            readonly RectTransform m_Ideal;

            public Cell(RectTransform parent, string name, int left, int top, Color color)
            {
                m_Value = Label(parent, name, left, top, 236, 62, 35, Color.white);
                m_Detail = Label(parent, name + "Delta", left + 236, top, 276, 62, 26, Muted);
                m_Detail.alignment = TextAlignmentOptions.Right;
                var track = PanelAt(parent, name + "Track", left, top + 67, Width, 10, Ink);
                m_Mean = PanelAt(track, "Mean", 0, 0, 0, 10, color);
                m_Ideal = PanelAt(track, "Theory", 0, -6, 4, 22, Color.white);
            }

            public void Set(GravityReading reading, float scale)
            {
                m_Value.text = reading.Summary();
                m_Detail.text = reading.Detail();
                bool measured = reading.Count > 0;
                m_Ideal.gameObject.SetActive(measured);
                m_Mean.gameObject.SetActive(measured);
                if (!measured) return; // 予想の段階では答えを表示しない。
                m_Mean.sizeDelta = new Vector2(Width * Mathf.Clamp01((float)reading.MeanSeconds / scale), 10);
                m_Ideal.anchoredPosition = new Vector2(Width *
                    Mathf.Clamp01((float)reading.ReferenceSeconds / scale) - 2, 6);
            }
        }

        static RectTransform CanvasAt(Transform anchor, string name, Vector3 position,
            Quaternion rotation, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            var rect = (RectTransform)go.transform;
            rect.SetParent(anchor, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            rect.localPosition = position;
            rect.localRotation = rotation;
            rect.localScale = Vector3.one * .001f;
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static RectTransform PanelAt(RectTransform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rect = Rect(parent, name, x, y, w, h);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return rect;
        }

        static TMP_Text Label(RectTransform parent, string name, float x, float y, float w, float h,
            float size, Color color)
        {
            var text = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.Left;
            text.color = color;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .75f;
            text.fontSizeMax = text.fontSize = size;
            return text;
        }
    }
}
