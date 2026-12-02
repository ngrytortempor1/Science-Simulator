namespace PlanetSurvival.Feedback
{
    /// <summary>
    /// 材質別 SE・バウンス演出の対象となる表面材質（設計 3-2 の「材質別ピック音」区分）。
    /// </summary>
    public enum SurfaceMaterialType
    {
        /// <summary>ガラス（高音のコツン）。</summary>
        Glass = 0,

        /// <summary>金属（重めのコン）。</summary>
        Metal = 1,

        /// <summary>岩（重めのコン）。</summary>
        Rock = 2,

        /// <summary>布（ソフトなパサッ）。</summary>
        Fabric = 3,

        /// <summary>プラスチック（ソフトなパサッ〜やや硬い）。</summary>
        Plastic = 4,

        /// <summary>ゴム（弾力のあるコツン）。</summary>
        Rubber = 5,

        /// <summary>水・液体（着水音）。</summary>
        Water = 6,

        /// <summary>警告系（電子音）。</summary>
        Warning = 7
    }

    /// <summary>
    /// 操作イベント種別。設計 3-2 の操作行と 1 対 1 で対応する。
    /// </summary>
    public enum InteractionSoundType
    {
        /// <summary>ホバー（触れる・狙う）。</summary>
        Hover = 0,

        /// <summary>掴む。</summary>
        Grab = 1,

        /// <summary>離す。</summary>
        Release = 2,

        /// <summary>ソケットにはめる。</summary>
        Snap = 3,

        /// <summary>ボタンを押す。</summary>
        Press = 4,

        /// <summary>傾けて注ぐ（継続）。</summary>
        Pour = 5,

        /// <summary>失敗・無効操作。</summary>
        Failure = 6,

        /// <summary>危険反応検知の警告アラーム。</summary>
        Alarm = 7,

        /// <summary>強制排気ファン。</summary>
        Exhaust = 8,

        /// <summary>ファンファーレ（成功チャイムの豪華版）。</summary>
        Fanfare = 9,

        /// <summary>飲水。</summary>
        Drink = 10
    }
}
