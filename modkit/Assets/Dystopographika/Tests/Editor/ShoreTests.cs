using System;
using NUnit.Framework;
using UnityEngine;

namespace Dystopographika.Tests
{
    public class ShoreTests
    {
        const int Size = 48;
        const float Water = 0.2f;

        /// <summary>A map that is water (0) where `land` says no and plane (0.5) where it says yes.</summary>
        static Heightmap Map(Func<int, int, bool> land)
        {
            var values = new float[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    values[y * Size + x] = land(x, y) ? 0.5f : 0f;
            return new Heightmap(Size, Size, values);
        }

        [Test]
        public void Distances_WithNoWaterline_AreInfinite()
        {
            foreach (float distance in Shore.Distances(Map((x, y) => true), Water)) Assert.AreEqual(float.PositiveInfinity, distance);
            foreach (float distance in Shore.Distances(Map((x, y) => false), Water)) Assert.AreEqual(float.NegativeInfinity, distance);
        }

        [Test]
        public void Distances_AcrossAStraightCoast_CountCellsFromTheLineBetweenLandAndWater()
        {
            float[] distances = Shore.Distances(Map((x, y) => x >= 24), Water);

            int row = 20 * Size;
            Assert.AreEqual(0.5f, distances[row + 24], 1e-3f, "the first land sample is half a cell in");
            Assert.AreEqual(1.5f, distances[row + 25], 1e-3f);
            Assert.AreEqual(-0.5f, distances[row + 23], 1e-3f, "the first water sample is half a cell out");
            Assert.AreEqual(-2.5f, distances[row + 21], 1e-3f);
            Assert.AreEqual(float.PositiveInfinity, distances[row + 40], "too far inland to matter");
            Assert.AreEqual(float.NegativeInfinity, distances[row + 5], "too far out to matter");
        }

        [Test]
        public void Distances_AcrossADiagonalCoast_AreMeasuredSquareToIt()
        {
            float[] distances = Shore.Distances(Map((x, y) => x + y >= Size), Water);

            // The line between land and water runs through x + y = Size - 0.5.
            for (int y = 8; y < Size - 8; y++)
                for (int x = 8; x < Size - 8; x++)
                {
                    float expected = (x + y - Size + 0.5f) / Mathf.Sqrt(2f);
                    if (Mathf.Abs(expected) <= 2f) Assert.AreEqual(expected, distances[y * Size + x], 0.02f, $"at {x}, {y}");
                }
        }

        [Test]
        public void Distances_AlongAShallowCoast_DoNotFollowItsSteps()
        {
            // One step up for every eight samples along: a staircase in the map.
            float[] distances = Shore.Distances(Map((x, y) => y >= x / 8f + 20.3f), Water);

            for (int y = 8; y < Size - 8; y++)
                for (int x = 8; x < Size - 8; x++)
                {
                    float expected = (y - (x / 8f + 20.3f)) / Mathf.Sqrt(1f + 1f / 64f);
                    // A sample is up to half a cell from where the staircase puts the coast.
                    if (Mathf.Abs(expected) <= 1.5f) Assert.AreEqual(expected, distances[y * Size + x], 0.35f, $"at {x}, {y}");
                }
        }

        [Test]
        public void Distances_AreNegativeInWaterAndPositiveOnLand_WhereverTheWaterIsWide()
        {
            float[] distances = Shore.Distances(Map((x, y) => (x - 24) * (x - 24) + (y - 24) * (y - 24) <= 100), Water);

            Assert.Greater(distances[24 * Size + 24], 0f, "the middle of the island");
            Assert.Less(distances[24 * Size + 4], 0f, "open water");
            Assert.Less(distances[24 * Size + 13], 0f, "just off the island");
            Assert.Greater(distances[24 * Size + 15], 0f, "just on it");
        }

        const float WaterLevel = -0.062f, Bed = -0.26f;

        [Test]
        public void Height_AtTheWaterline_IsTheWaterLevel_WhateverTheLandBehindIt()
        {
            Assert.AreEqual(WaterLevel, Shore.Height(0f, 0f, WaterLevel, Bed), 1e-6f);
            Assert.AreEqual(WaterLevel, Shore.Height(0f, 5f, WaterLevel, Bed), 1e-6f);
        }

        [Test]
        public void Height_NearTheWaterline_IsOneStraightSlopeThroughIt()
        {
            float slope = Shore.Height(1f, 5f, WaterLevel, Bed) - WaterLevel;

            Assert.Greater(slope, 0f);
            foreach (float distance in new[] { -1.4f, -1f, -0.3f, 0.3f, 1f, 1.4f })
                Assert.AreEqual(WaterLevel + slope * distance, Shore.Height(distance, 5f, WaterLevel, Bed), 1e-5f, $"at {distance}");
        }

        [Test]
        public void Height_AwayFromTheWaterline_IsTheLandOrTheBed()
        {
            Assert.AreEqual(5f, Shore.Height(3f, 5f, WaterLevel, Bed));
            Assert.AreEqual(5f, Shore.Height(float.PositiveInfinity, 5f, WaterLevel, Bed));
            Assert.AreEqual(Bed, Shore.Height(-3f, 5f, WaterLevel, Bed));
            Assert.AreEqual(Bed, Shore.Height(float.NegativeInfinity, 5f, WaterLevel, Bed));
        }

        [Test]
        public void Height_OnTheCityPlane_IsExactlyTheLandOnceTheSlopeHasReachedIt()
        {
            // The plane has to come out as exactly 0: the terrain puts that on a whole step.
            foreach (float distance in new[] { 1.5f, 1.7f, 2f, 2.5f, 4f })
                Assert.AreEqual(0f, Shore.Height(distance, 0f, WaterLevel, Bed), $"at {distance}");
        }

        [Test]
        public void Height_NeverRisesGoingOutToSea_NorFallsGoingInland()
        {
            float previous = float.NegativeInfinity;
            for (float distance = -4f; distance <= 4f; distance += 0.05f)
            {
                float height = Shore.Height(distance, 5f, WaterLevel, Bed);
                Assert.GreaterOrEqual(height, previous - 1e-6f, $"at {distance}");
                Assert.That(height, Is.InRange(Bed, 5f));
                previous = height;
            }
        }

        [Test]
        public void Height_WithAShallowBed_StopsAtTheBed()
        {
            Assert.AreEqual(-0.07f, Shore.Height(-1.4f, 0f, WaterLevel, -0.07f), 1e-6f);
        }
    }
}
