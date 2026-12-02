namespace PlanetSurvival.Missions.WaterPurification
{
    /// <summary>
    /// ろ過装置の層種別。装着順は <see cref="Cloth"/> → <see cref="Sand"/> → <see cref="Gravel"/>（下から上）。
    /// </summary>
    public enum FilterLayerType
    {
        /// <summary>最下層。布フィルター。</summary>
        Cloth = 0,

        /// <summary>中層。砂レイヤー。</summary>
        Sand = 1,

        /// <summary>最上層。小石レイヤー。</summary>
        Gravel = 2
    }
}
