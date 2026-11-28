using UnityEngine;

namespace Dystopographica
{
    /// <summary>
    /// Where the land meets the water.
    ///
    /// A map says of each sample only whether it is under water, so a coast drawn
    /// straight from the samples follows their grid in steps. The terrain between
    /// samples is a straight line, though, and it meets the water wherever that line
    /// crosses the water's level. So the samples beside the coast are given heights that
    /// say how far from the waterline they are, and the waterline then runs between
    /// them, as smooth as those distances.
    /// </summary>
    public static class Shore
    {
        // How much the edge of the water is blurred before the waterline is found on it,
        // in samples. The blur is what turns a staircase into a line. More of it rounds
        // off more: at 1, water or land a single sample wide is lost and anything
        // two wide survives.
        const float Softening = 1f;

        // How far from a sample a waterline is looked for, in samples along a row or a
        // column. Enough to see one that is End away on a diagonal.
        const int Reach = 4;

        // Out to Straight samples either side of the waterline the shore is one straight
        // slope, which reaches the city plane at its upper end. That covers every sample
        // the terrain uses to draw the waterline. From there to End the slope gives way
        // to the land on one side and to the sea bed on the other.
        const float Straight = 1.5f, End = 2.5f;

        /// <summary>
        /// How far each sample is from the waterline, in samples: positive on land,
        /// negative in the water, and infinite where no waterline is near. Water is
        /// every value below `water`.
        /// </summary>
        public static float[] Distances(Heightmap map, float water)
        {
            int width = map.Width, height = map.Height;
            var wet = new float[map.Values.Length];
            for (int i = 0; i < wet.Length; i++) wet[i] = map.Values[i] < water ? 1f : 0f;
            // Above zero on land, below it in the water, and zero on the waterline.
            float[] side = Smoothing.Gaussian(new Heightmap(width, height, wet), Softening).Values;
            for (int i = 0; i < side.Length; i++) side[i] = 0.5f - side[i];

            var distances = new float[side.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float along = Mathf.Min(Crossing(side, width, height, x, y, 1, 0), Crossing(side, width, height, x, y, -1, 0));
                    float down = Mathf.Min(Crossing(side, width, height, x, y, 0, 1), Crossing(side, width, height, x, y, 0, -1));
                    // A line that cuts the row `along` away and the column `down` away
                    // passes this close. One it never meets is infinitely far.
                    float distance = 1f / Mathf.Sqrt(1f / (along * along) + 1f / (down * down));
                    distances[y * width + x] = side[y * width + x] >= 0f ? distance : -distance;
                }
            }
            return distances;
        }

        /// <summary>How far from a sample, going one way along its row or column, the map changes sides. Infinite if it does not within reach.</summary>
        static float Crossing(float[] side, int width, int height, int x, int y, int stepX, int stepY)
        {
            float previous = side[y * width + x];
            bool land = previous >= 0f;
            for (int step = 1; step <= Reach; step++)
            {
                x += stepX;
                y += stepY;
                if (x < 0 || y < 0 || x >= width || y >= height) break;

                float next = side[y * width + x];
                // Between the two samples the map is a straight line, which crosses zero here.
                if (next >= 0f != land) return Mathf.Max(step - 1 + previous / (previous - next), 1e-6f);
                previous = next;
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// The height of a sample `distance` from the waterline (see Distances), given the
        /// height the land has there. Heights are measured from the city plane, so the
        /// water level and the bed are below zero.
        /// </summary>
        public static float Height(float distance, float land, float waterLevel, float bed)
        {
            float slope = -waterLevel / Straight;
            if (distance >= End) return land;
            if (distance >= Straight) return Mathf.Lerp(0f, land, (distance - Straight) / (End - Straight));
            if (distance <= -End) return bed;
            if (distance <= -Straight) return Mathf.Lerp(Mathf.Max(bed, waterLevel - slope * Straight), bed, (-distance - Straight) / (End - Straight));
            return Mathf.Max(bed, waterLevel + slope * distance);
        }
    }
}
