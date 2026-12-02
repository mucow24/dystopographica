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

        static bool[] Row(bool[,] cells, int z)
        {
            var row = new bool[cells.GetLength(1)];
            for (int x = 0; x < row.Length; x++) row[x] = cells[z, x];
            return row;
        }
    }
}
