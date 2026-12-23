namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// ろ過装置の層種別。下から布 → 小石 → 砂。数値は保存済みの資材 ID であり、装着順ではない。
    /// </summary>
    public enum FilterLayerType
    {
        /// <summary>最下層。布フィルター。</summary>
        Cloth = 0,

        /// <summary>最上層。砂レイヤー。</summary>
        Sand = 1,

        /// <summary>中層。砂を支える小石レイヤー。</summary>
        Gravel = 2
    }
}
