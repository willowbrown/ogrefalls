namespace OgreFalls.World
{
    /// <summary>
    /// The solid shape of a map as built in 3D, in game coordinates: where feet stand, how high walls reach (for the
    /// camera) and where the roof is. Outdoors it is the terrain (WorldShape); indoors and underground a flat floor
    /// under a ceiling (RoomShape).
    /// </summary>
    abstract class MapShape
    {
        public GameMap Map { get; protected set; }

        /// <summary>Where feet stand at a point.</summary>
        public abstract float WalkHeight(float x, float z);

        /// <summary>The top of whatever stands on the tile at a point (walls), or float.MinValue if nothing does.</summary>
        public abstract float SolidTop(float x, float z);

        /// <summary>The underside of the roof, or float.MaxValue under the open sky.</summary>
        public virtual float Ceiling(float x, float z) => float.MaxValue;
    }
}
