using UnityEngine;

namespace Dystopographika
{
    /// <summary>What a pixel of a painted map is marked as.</summary>
    public enum Mark : byte { None, Plane, Water }

    /// <summary>
    /// A heightmap as a picture to paint on, and such a picture read back.
    ///
    /// How light a pixel is gives its height, as in any heightmap: black is the lowest
    /// point and white the highest. A green tint marks a pixel as city plane and a blue
    /// tint marks it as under water, whatever its height. Pixels with no tint are
    /// divided by the cursors, as on a heightmap.
    ///
    /// A tint as this tool paints it is the mark's colour mixed half and half with the
    /// grey under it, so the picture shows the shape of the land through the marks and
    /// keeps the heights under them. Any blue or green counts as a mark when read.
    /// </summary>
    public static class PaintedMap
    {
        // How much stronger than the other two a pixel's blue or green has to be. Low
        // enough that the soft edge of a brush stroke still counts, high enough that
        // the faint cast of a scanned or compressed grey picture does not.
        const float Tint = 0.1f;

        /// <summary>The blue of water and the green of the city plane, here and in the window's preview.</summary>
        public static readonly Color WaterColour = new Color(0.10f, 0.35f, 0.85f), PlaneColour = new Color(0.15f, 0.75f, 0.25f);

        // How much of a tinted pixel is the mark's colour. The rest is the grey under it.
        const float Mix = 0.5f;

        /// <summary>
        /// Paints a normalized map as the cursors divide it: a blue tint below `water`
        /// (nothing is, at 0) and a green tint from `planeStart` to `planeEnd`. `divided`
        /// is the map that is divided, and gives the grey of every pixel with no tint.
        /// `heights` gives the grey under the tints: it is the same map from before
        /// anything was pulled into the plane or under the water, so those heights are
        /// kept. The result holds three numbers for each pixel, red, green and blue, row
        /// by row from the top.
        /// </summary>
        public static ushort[] Paint(Heightmap heights, Heightmap divided, float water, float planeStart, float planeEnd)
        {
            var picture = new ushort[divided.Values.Length * 3];
            for (int i = 0; i < divided.Values.Length; i++)
            {
                float value = divided.Values[i], under = heights.Values[i];
                Color colour =
                    value < water ? Tinted(under, WaterColour) :
                    value >= planeStart && value <= planeEnd ? Tinted(under, PlaneColour) :
                    new Color(value, value, value);
                picture[i * 3] = Sixteen(colour.r);
                picture[i * 3 + 1] = Sixteen(colour.g);
                picture[i * 3 + 2] = Sixteen(colour.b);
            }
            return picture;
        }

        static Color Tinted(float grey, Color mark) => Color.Lerp(new Color(grey, grey, grey), mark, Mix);

        static ushort Sixteen(float value) => (ushort)Mathf.RoundToInt(Mathf.Clamp01(value) * 65535f);

        /// <summary>
        /// Reads a picture as a painted map: its heights, and a mark for each pixel.
        /// Null when nothing in it is blue or green: such a picture is a plain heightmap.
        /// The height under a tint is right for a tint this tool painted. Under any other
        /// blue or green it is a guess, which only shows if the mark is later removed.
        /// </summary>
        public static Heightmap Read(int width, int height, float[] red, float[] green, float[] blue)
        {
            var marks = new Mark[red.Length];
            var values = new float[red.Length];
            int marked = 0, asBefore = 0;
            for (int i = 0; i < values.Length; i++)
            {
                marks[i] = IsWater(red[i], green[i], blue[i]) ? Mark.Water : IsPlane(red[i], green[i], blue[i]) ? Mark.Plane : Mark.None;
                if (marks[i] == Mark.None)
                {
                    values[i] = (red[i] + green[i] + blue[i]) / 3;
                    continue;
                }
                Color mark = marks[i] == Mark.Water ? WaterColour : PlaneColour;
                // Both colours have the least of their red, so red says most about the grey.
                values[i] = Mathf.Clamp01((red[i] - Mix * mark.r) / (1f - Mix));
                marked++;
                if (Near(red[i], mark.r) && Near(green[i], mark.g) && Near(blue[i], mark.b)) asBefore++;
            }
            if (marked == 0) return null;
            return new Heightmap(width, height, values, marks, looksLegacy: asBefore * 2 >= marked);
        }

        static bool IsWater(float red, float green, float blue) => blue - Mathf.Max(red, green) > Tint;

        static bool IsPlane(float red, float green, float blue) => green - Mathf.Max(red, blue) > Tint;

        static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.005f;

        /// <summary>
        /// A painted map as a plain map of values, for the cursors given: every pixel
        /// marked as plane is put in the middle of the band, and every pixel marked as
        /// water at the bottom, below the water cursor. On a map with no water (`water`
        /// at 0) nothing can be under it, and a water mark changes nothing. A map with no
        /// marks is returned as it is.
        /// </summary>
        public static Heightmap Apply(Heightmap map, float water, float planeStart, float planeEnd)
        {
            if (!map.IsPainted) return map;

            var values = (float[])map.Values.Clone();
            for (int i = 0; i < values.Length; i++)
            {
                if (map.Marks[i] == Mark.Plane) values[i] = (planeStart + planeEnd) / 2;
                else if (map.Marks[i] == Mark.Water && water > 0f) values[i] = 0f;
            }
            return new Heightmap(map.Width, map.Height, values);
        }

        // ---- Painted maps as they were before grey meant height everywhere ----
        //
        // Blue and green were flat colours, and grey ran from black at the waterline
        // through mid-grey at the city plane to white at the peak. Such a picture was
        // read as a map with water, plane and heights at the fixed levels below, with
        // the cursors set to match. This is only here to bring those pictures over
        // (LandscapeBuilder.ImportLegacyPaintedMap), and can go when none are left.

        /// <summary>Where the cursors stand for a map read from a picture of the old kind.</summary>
        public const float LegacyWater = 0.2f, LegacyPlaneStart = 0.4f, LegacyPlaneEnd = 0.6f;

        /// <summary>
        /// Reads a painted map of the old kind as a plain map of values at the fixed
        /// levels, and says whether anything in it is water. Null when nothing in the
        /// picture is blue or green.
        /// </summary>
        public static Heightmap ReadLegacy(int width, int height, float[] red, float[] green, float[] blue, out bool anyWater)
        {
            const float midGrey = 0.5f;
            anyWater = false;
            bool anyPlane = false;
            for (int i = 0; i < red.Length && !(anyWater && anyPlane); i++)
            {
                if (IsWater(red[i], green[i], blue[i])) anyWater = true;
                else if (IsPlane(red[i], green[i], blue[i])) anyPlane = true;
            }
            if (!anyWater && !anyPlane) return null;

            // Black was the waterline, read a thousandth above it so that smoothing could not tip it under.
            float lowest = anyWater ? LegacyWater + 0.001f : 0f;
            var values = new float[red.Length];
            for (int i = 0; i < values.Length; i++)
            {
                float grey = (red[i] + green[i] + blue[i]) / 3;
                values[i] =
                    IsWater(red[i], green[i], blue[i]) ? 0f :
                    IsPlane(red[i], green[i], blue[i]) ? (LegacyPlaneStart + LegacyPlaneEnd) / 2 :
                    grey >= midGrey ? Mathf.Lerp(LegacyPlaneEnd, 1f, Mathf.InverseLerp(midGrey, 1f, grey)) :
                    Mathf.Lerp(lowest, LegacyPlaneStart, Mathf.InverseLerp(0f, midGrey, grey));
            }
            return new Heightmap(width, height, values);
        }
    }
}
