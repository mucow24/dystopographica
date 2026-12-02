using NUnit.Framework;

namespace Dystopographika.Tests
{
    public class BuildableGroundTests
    {
        // Four samples square, so three cells square. Image rows run north to south:
        // the top row here is the northern edge of the map.
        static readonly Heightmap Map = new Heightmap(4, 4, new[]
        {
            0.5f, 0.5f, 0.5f, 0.5f,
            0.5f, 0.5f, 0.5f, 0.5f,
            0.5f, 0.5f, 0.1f, 0.5f,
            0.5f, 0.5f, 0.5f, 0.9f,
        });

        [Test]
        public void Cells_AreOneFewerEachWayThanTheSamples()
        {
            bool[,] cells = BuildableGround.Cells(Map, 0.3f);

            Assert.AreEqual(3, cells.GetLength(0));
            Assert.AreEqual(3, cells.GetLength(1));
        }

        // A cell is the square between four samples. One sample of low ground takes all
        // four cells around it out: the sheet never reaches over ground that is too low.
        [Test]
        public void Cells_AreBuildable_OnlyWhereAllFourCornersAreHighEnough()
        {
            bool[,] cells = BuildableGround.Cells(Map, 0.3f);

            // Rows from the south, as a terrain has them. The low sample is the third
            // along in the second row of samples from the south.
            Assert.AreEqual(new[] { true, false, false }, Row(cells, 0), "southern row");
            Assert.AreEqual(new[] { true, false, false }, Row(cells, 1), "middle row");
            Assert.AreEqual(new[] { true, true, true }, Row(cells, 2), "northern row");
        }

        [Test]
        public void Cells_GroundExactlyAtTheLimit_IsBuildable()
        {
            foreach (bool cell in BuildableGround.Cells(Map, 0.1f)) Assert.IsTrue(cell);
        }

        [Test]
        public void Cells_WithNoLimit_AreAllBuildable()
        {
            foreach (bool cell in BuildableGround.Cells(Map, 0f)) Assert.IsTrue(cell);
        }

        [Test]
        public void Cells_WithALimitAboveEverything_AreAllOff()
        {
            foreach (bool cell in BuildableGround.Cells(Map, 0.95f)) Assert.IsFalse(cell);
        }

        // The floor under the sheet is the terrain's own shape, for the game's red
        // crosses to lie on. Five samples square, as a terrain's heights are, [z, x].
        static readonly float[,] Heights =
        {
            { 0.00f, 0.01f, 0.02f, 0.03f, 0.04f },
            { 0.10f, 0.11f, 0.12f, 0.13f, 0.14f },
            { 0.20f, 0.21f, 0.22f, 0.23f, 0.24f },
            { 0.30f, 0.31f, 0.32f, 0.33f, 0.34f },
            { 0.40f, 0.41f, 0.42f, 0.43f, 0.44f },
        };

        [Test]
        public void Floor_IsTheGround_WhereThatIsUnderTheCeiling()
        {
            float[,] floor = BuildableGround.Floor(Heights, 0.5f, 5);

            Assert.AreEqual(Heights, floor);
        }

        // Under the solid part of the sheet the floor has to stay out of the way.
        [Test]
        public void Floor_NeverRisesAboveTheCeiling()
        {
            float[,] floor = BuildableGround.Floor(Heights, 0.22f, 5);

            Assert.AreEqual(0.21f, floor[2, 1], "under the ceiling: the ground");
            Assert.AreEqual(0.22f, floor[2, 2], "at it");
            Assert.AreEqual(0.22f, floor[2, 3], "above it: the ceiling");
            Assert.AreEqual(0.22f, floor[4, 4]);
            Assert.AreEqual(0.04f, floor[0, 4]);
        }

        // A floor as fine as the terrain would double the size of the mod. Crosses
        // do not need that: it keeps every second sample, or fourth, and so on, until
        // it is no finer than asked. The edges stay the edges.
        [Test]
        public void Floor_IsNoFinerThanAsked_AndKeepsEverySoManySamples()
        {
            float[,] floor = BuildableGround.Floor(Heights, 0.5f, 3);

            Assert.AreEqual(3, floor.GetLength(0));
            Assert.AreEqual(3, floor.GetLength(1));
            Assert.AreEqual(new[] { 0.00f, 0.02f, 0.04f }, Row(floor, 0), "southern row");
            Assert.AreEqual(new[] { 0.20f, 0.22f, 0.24f }, Row(floor, 1), "middle row");
            Assert.AreEqual(new[] { 0.40f, 0.42f, 0.44f }, Row(floor, 2), "northern row");

            Assert.AreEqual(3, BuildableGround.Floor(Heights, 0.5f, 4).GetLength(0), "a terrain is a power of two cells wide");
            Assert.AreEqual(5, BuildableGround.Floor(Heights, 0.5f, 513).GetLength(0), "a coarse terrain is left as it is");
        }

        static T[] Row<T>(T[,] cells, int z)
        {
            var row = new T[cells.GetLength(1)];
            for (int x = 0; x < row.Length; x++) row[x] = cells[z, x];
            return row;
        }    }
}
