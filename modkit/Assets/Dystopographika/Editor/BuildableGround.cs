namespace Dystopographika
{
    /// <summary>
    /// Where buildings may stand, when that is not the whole map.
    ///
    /// The game stands a building wherever a landscape's colliders are at city level,
    /// and ours is one flat sheet there. Under the whole map, that lets the game's own
    /// small buildings stand in the air over a valley. So the sheet can be kept to the
    /// ground that is near city level: the city plane, everything above it, and the
    /// ground no more than a set depth below it. The curve only ever climbs, so that
    /// depth is one value of the heightmap, and ground is buildable from there up.
    /// </summary>
    public static class BuildableGround
    {
        /// <summary>
        /// The cells of a terrain that buildings may stand on. A cell is the square
        /// between four samples, and it is buildable when all four are at or above
        /// `lowestValue`, so the sheet never reaches over ground that is too low.
        /// Indexed [z, x] from the south-west corner, as a terrain's holes are.
        /// </summary>
        public static bool[,] Cells(Heightmap normalized, float lowestValue)
        {
            int width = normalized.Width, height = normalized.Height;
            float[] values = normalized.Values;
            var cells = new bool[height - 1, width - 1];
            for (int y = 0; y < height - 1; y++)
            {
                for (int x = 0; x < width - 1; x++)
                {
                    int corner = y * width + x;
                    // Image rows run north to south, terrain rows south to north.
                    cells[height - 2 - y, x] =
                        values[corner] >= lowestValue && values[corner + 1] >= lowestValue
                        && values[corner + width] >= lowestValue && values[corner + width + 1] >= lowestValue;
                }
            }
            return cells;
        }
    }
}
