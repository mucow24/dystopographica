using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dystopographika
{
    /// <summary>Turns settings and a heightmap into the assets of a landscape mod.</summary>
    public static class LandscapeBuilder
    {
        const int ThumbnailWidth = 1024, ThumbnailHeight = 512;
        const string WaterShader = "Dystopographika/Water";
        const string TerrainShader = "Universal Render Pipeline/Terrain/Lit";
        const int RippleTextureSize = 256;
        static readonly Color WaterColour = new Color(0.23f, 0.59f, 0.55f);

        // Mods made while each map size had a landscape of its own still hold these.
        static readonly string[] FilesOfTheOldScheme =
        {
            "Landscape 200.prefab", "Landscape 400.prefab", "Terrain Data 200.asset", "Terrain Data 400.asset",
            "Landscape Definition 200.asset", "Landscape Definition 400.asset",
        };

        /// <summary>
        /// A smoothed copy of the heightmap, small enough to repaint while a cursor is
        /// dragged. Smoothing is in pixels of the full-size map.
        /// </summary>
        public static Heightmap PreviewMap(Heightmap normalized, float smoothing, int maxSize)
        {
            int factor = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(normalized.Width, normalized.Height) / (float)maxSize));
            return Smoothing.Gaussian(Resample.Shrink(normalized, factor), smoothing / factor);
        }

        /// <summary>
        /// A map with the small holes in its city plane filled. The size limit in the
        /// settings is an area in pixels of the heightmap file; `map` may be a resized
        /// copy of that file, originally `originalWidth` wide, so the limit is converted.
        /// </summary>
        public static Heightmap WithoutSpecks(Heightmap map, int originalWidth, LandscapeSettings settings)
        {
            float scale = map.Width / (float)originalWidth;
            int limit = Mathf.RoundToInt(settings.speckSize * scale * scale);
            return Specks.FillPlane(map, settings.planeStart, settings.planeEnd, limit);
        }

        /// <summary>The smoothed heightmap at the resolution the terrain will have.</summary>
        public static Heightmap TerrainMap(Heightmap normalized, float smoothing)
        {
            int resolution = Resample.TerrainResolution(normalized.Width);
            return Smoothing.Gaussian(Resample.Bilinear(normalized, resolution), smoothing * resolution / normalized.Width);
        }

        /// <summary>
        /// Writes the mod into Assets/[mod name], or rewrites it in place. Asset files
        /// and ids stay the same from one run to the next.
        /// </summary>
        public static void Make(LandscapeSettings asEntered, Heightmap source)
        {
            List<string> problems = asEntered.Problems(source);
            if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));

            // The preset folder goes in first. It marks the mod folder as ours to overwrite.
            Directory.CreateDirectory(asEntered.PresetFolder);
            AssetDatabase.Refresh();

            // A painted map brings its own cursors and its own answer to "is there water".
            LandscapeSettings settings = asEntered.For(source);

            string folder = settings.Folder;
            Heightmap normalized = source.Normalized();
            Heightmap terrainMap = WithoutSpecks(TerrainMap(normalized, settings.smoothing), normalized.Width, settings);
            TerrainShape shape = TerrainHeights.Build(terrainMap, settings.Curve(), settings.peakHeight, settings.BedDrop, settings.smoothShore);
            TerrainData terrainData = WriteTerrainData(folder + "/Terrain Data.asset", shape, settings.WorldSize, FindOrCreateTerrainLayer(folder));
            Material terrainMaterial = WriteTerrainMaterial(folder + "/Terrain.mat");

            // Where buildings may stand, when that is not the whole map. Otherwise the
            // file goes: everything in the folder is bundled.
            string buildablePath = folder + "/Buildable Ground.asset";
            float buildableFrom = settings.BuildableFrom;
            TerrainData buildable = buildableFrom > 0f
                ? WriteBuildableGround(buildablePath, BuildableGround.Cells(terrainMap, buildableFrom), settings.WorldSize)
                : null;
            if (buildable == null && File.Exists(buildablePath)) AssetDatabase.DeleteAsset(buildablePath);

            // Under the holes lies a floor (see WritePrefab). On a dry map it has the
            // shape of the ground, which is one more file.
            string floorPath = folder + "/Off Limits Ground.asset";
            TerrainData floor = buildable != null && !settings.waterPlane
                ? WriteOffLimitsGround(floorPath, shape, settings.WorldSize)
                : null;
            if (floor == null && File.Exists(floorPath)) AssetDatabase.DeleteAsset(floorPath);

            // One terrain, and a landscape for each kind of water asked for on it.
            var prefabs = new Dictionary<WaterKind, GameObject>();
            foreach (WaterKind kind in new[] { WaterKind.Normal, WaterKind.Custom })
            {
                string path = $"{folder}/Landscape{LandscapeSettings.FileSuffix(kind)}.prefab";
                if (!settings.Landscapes().Contains(kind))
                {
                    // Left over from a run that asked for it. Everything in the folder is bundled.
                    if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                    continue;
                }

                Material water = !settings.waterPlane ? null
                    : kind == WaterKind.Custom ? WriteCustomWater(folder)
                    : FindOrCreateMaterial(folder + "/Water.mat", WaterColour, 0.07f);
                prefabs[kind] = WritePrefab(path, settings, shape, terrainData, terrainMaterial, water, buildable, floor);
            }
            foreach (string leftover in FilesOfTheOldScheme)
                if (File.Exists(folder + "/" + leftover)) AssetDatabase.DeleteAsset(folder + "/" + leftover);

            Texture2D thumbnail = WriteThumbnail(folder + "/Thumbnail.png", settings, normalized);
            ModKitBridge.WriteMod(folder, settings, prefabs, thumbnail);

            AssetDatabase.SaveAssets();
            asEntered.Save();
        }

        /// <summary>
        /// Writes the map as a picture to paint on: blue under water, green on the city
        /// plane, grey elsewhere (see PaintedMap). It is the map the preview shows,
        /// smoothed and with its specks filled, at the heightmap's full size. Chosen as
        /// the heightmap, the picture is made into a landscape as it is painted.
        /// </summary>
        public static void ExportPaintedMap(LandscapeSettings asEntered, Heightmap source, string path)
        {
            LandscapeSettings settings = asEntered.For(source);
            Heightmap normalized = source.Normalized();
            Heightmap map = WithoutSpecks(Smoothing.Gaussian(normalized, settings.smoothing), normalized.Width, settings);
            File.WriteAllBytes(path, HeightmapFile.EncodeRgb16(map.Width, map.Height, PaintedMap.Paint(map, settings)));
        }

        /// <summary>
        /// Makes the landscape, compiles the mod and copies it into installFolder. It is
        /// always made afresh: skipping that when the settings looked unchanged let a newer
        /// tool, or a newer heightmap under the same name, go uncompiled.
        /// </summary>
        public static void CompileAndInstall(LandscapeSettings settings, Heightmap source, string installFolder)
        {
            Make(settings, source);
            ModKitBridge.Install(ModKitBridge.Compile(settings.Folder), installFolder);
        }

        static TerrainData WriteTerrainData(string path, TerrainShape shape, float worldSize, TerrainLayer layer)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool isNew = data == null;
            if (isNew) data = new TerrainData();

            // Resolution goes first: setting it resets the size.
            data.heightmapResolution = shape.Heights.GetLength(0);
            data.size = new Vector3(worldSize, shape.SizeY, worldSize);
            data.SetHeights(0, 0, shape.Heights);

            // One layer over the whole map. The maps that say where each layer goes are
            // kept as small as Unity allows: with one layer they say nothing.
            data.terrainLayers = new[] { layer };
            data.alphamapResolution = 16;
            data.baseMapResolution = 16;
            var everywhere = new float[data.alphamapHeight, data.alphamapWidth, 1];
            for (int y = 0; y < data.alphamapHeight; y++)
                for (int x = 0; x < data.alphamapWidth; x++)
                    everywhere[y, x, 0] = 1f;
            data.SetAlphamaps(0, 0, everywhere);

            Save(data, path, isNew);
            return data;
        }

        /// <summary>Saved at once. A change that waits in memory can be lost if Unity reloads the file first.</summary>
        static void Save(TerrainData data, string path, bool isNew)
        {
            if (isNew)
            {
                AssetDatabase.CreateAsset(data, path);
            }
            else
            {
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssetIfDirty(data);
            }
        }

        /// <summary>
        /// The sheet buildings stand on, with holes where they may not: a second terrain,
        /// flat, as wide as the map, with a hole for every cell that is off limits. Only
        /// a collider uses it, so nothing of it is drawn. Holes are part of Unity's
        /// terrain, and a ray dropped on a terrain collider goes through them, onto
        /// the floor the prefab puts underneath (see WritePrefab).
        /// </summary>
        static TerrainData WriteBuildableGround(string path, bool[,] cells, float worldSize)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool isNew = data == null;
            if (isNew) data = new TerrainData();

            // Resolution goes first: setting it resets the size. Every height stays at
            // zero, which the collider's place in the prefab puts at y = 0.
            data.heightmapResolution = cells.GetLength(0) + 1;
            data.size = new Vector3(worldSize, 1f, worldSize);
            data.SetHoles(0, 0, cells);

            Save(data, path, isNew);
            return data;
        }

        /// <summary>
        /// The floor under the sheet's holes on a dry map: a third terrain, with the
        /// shape of the one that is drawn (see BuildableGround.Floor). Only a collider
        /// uses it. The game marks ground it refuses with red crosses, at the height
        /// of the collider it found there, so the collider is where the ground is.
        /// </summary>
        static TerrainData WriteOffLimitsGround(string path, TerrainShape shape, float worldSize)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool isNew = data == null;
            if (isNew) data = new TerrainData();

            // The ceiling in the terrain's own measure: 0 at its base, 1 at its top.
            float ceiling = Mathf.Max(0f, (-OffLimitsFloorGap - shape.BaseY) / shape.SizeY);
            float[,] heights = BuildableGround.Floor(shape.Heights, ceiling, OffLimitsFloorResolution);

            // Resolution goes first: setting it resets the size.
            data.heightmapResolution = heights.GetLength(0);
            data.size = new Vector3(worldSize, shape.SizeY, worldSize);
            data.SetHeights(0, 0, heights);

            Save(data, path, isNew);
            return data;
        }

        /// <summary>
        /// The terrain's look: black, and barely shiny. Unity's terrain shader takes its
        /// colour from terrain layers and not from the material, so the look is a layer
        /// with a black picture. Made once and then left alone, so the user's edits to it
        /// survive.
        /// </summary>
        static TerrainLayer FindOrCreateTerrainLayer(string folder)
        {
            string path = folder + "/Terrain Layer.terrainlayer", picturePath = folder + "/Terrain Layer.png";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer != null) return layer;

            var picture = new Texture2D(4, 4, TextureFormat.RGB24, false);
            picture.SetPixels32(new Color32[16]);
            File.WriteAllBytes(picturePath, picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
            AssetDatabase.ImportAsset(picturePath, ImportAssetOptions.ForceUpdate);

            layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(picturePath),
                metallic = 0f,
                smoothness = 0.03f,
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        /// <summary>
        /// The terrain's material. Drawn the ordinary way, every patch of a terrain is a
        /// draw call of its own, thousands of them on a large map, and those cost more
        /// than the triangles do. Instanced, the patches go out in a few dozen calls.
        /// That needs Unity's terrain shader: under any other, instanced terrain is not
        /// drawn at all. So a material left by an older version of the tool is moved to
        /// it. Instancing is switched on in the material as well, or the compiled mod
        /// leaves out the instanced half of the shader.
        /// </summary>
        static Material WriteTerrainMaterial(string path)
        {
            Shader shader = Shader.Find(TerrainShader);
            if (shader == null) throw new InvalidOperationException($"The shader \"{TerrainShader}\" is missing. It is part of Unity's Universal Render Pipeline.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { enableInstancing = true };
                AssetDatabase.CreateAsset(material, path);
                return material;
            }

            material.shader = shader;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>The normal water's material is made once and then left alone, so the user's edits to it survive.</summary>
        static Material FindOrCreateMaterial(string path, Color colour, float smoothness)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// The custom water's material and its ripple texture. Unlike the other materials
        /// this one is put back to the shader's own settings on every run: the water's
        /// look belongs to the tool, and a material keeps a copy of every setting, so one
        /// left alone would keep the look of whichever version of the tool first made
        /// it. The shader itself stays in the package; the compile pulls it into the mod
        /// because the material uses it.
        /// </summary>
        static Material WriteCustomWater(string folder)
        {
            Shader shader = Shader.Find(WaterShader);
            if (shader == null) throw new InvalidOperationException($"The shader \"{WaterShader}\" is missing. It is part of the Dystopographika package.");
            var ripples = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/Ripples.png");
            if (ripples == null) ripples = WriteRipples(folder + "/Ripples.png");

            string path = folder + "/Custom Water.mat";
            var asShipped = new Material(shader);
            asShipped.SetTexture("_Ripples", ripples);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                AssetDatabase.CreateAsset(asShipped, path);
                return asShipped;
            }

            material.shader = shader;
            material.CopyPropertiesFromMaterial(asShipped);
            UnityEngine.Object.DestroyImmediate(asShipped);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static Texture2D WriteRipples(string path)
        {
            var picture = new Texture2D(RippleTextureSize, RippleTextureSize, TextureFormat.RGBA32, false);
            picture.SetPixels32(Ripples.NormalMap(RippleTextureSize));
            File.WriteAllBytes(path, picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// How far under city level the floor lies on a map with water, in units. A hole
        /// in the sheet is not enough to keep buildings off: seen in the game, they go
        /// up where a landscape has no collider at all. They do not where the first
        /// collider under them is below city level, and the game marks such ground with
        /// red crosses at the collider's height. A unit down, those are under the sea
        /// bed, which is drawn, and out of sight. On a floor shaped like the bed they
        /// would lie just under the water, all over it.
        /// </summary>
        public const float OffLimitsFloorDepth = 1f;

        /// <summary>
        /// On a dry map the floor has the shape of the ground, so the crosses lie on
        /// the ground: on a flat floor they hung in the air over a valley. This is how
        /// far under city level it stays at the least, in units (10 m), which keeps it
        /// under the sheet where the sheet is solid.
        /// </summary>
        public const float OffLimitsFloorGap = 0.05f;

        /// <summary>The most samples each way a floor shaped like the ground has. See BuildableGround.Floor.</summary>
        public const int OffLimitsFloorResolution = 513;

        /// <summary>
        /// The same layout as the ModKit's example landscape: a root at the origin, the
        /// terrain and a water plane under it.
        ///
        /// The game lets a building stand where a landscape's colliders are at city
        /// level. In the example the terrain and the water carry colliders of their
        /// own, so the ground decides, and a large building cannot overlap a shore.
        /// Here, as in the Night City mod, they carry none and one flat sheet at city
        /// level takes their place: buildings can stand anywhere. Or, given
        /// `buildable`, anywhere that sheet has no hole (see WriteBuildableGround):
        /// under the holes lies a floor, below city level. It has the shape `floor`
        /// (see WriteOffLimitsGround), or without one it is flat.
        /// </summary>
        static GameObject WritePrefab(string path, LandscapeSettings settings, TerrainShape shape, TerrainData terrainData, Material terrainMaterial, Material waterMaterial, TerrainData buildable, TerrainData floor)
        {
            var root = new GameObject("Landscape");
            try
            {
                var ground = new GameObject("Terrain");
                ground.transform.SetParent(root.transform, false);
                // Everything drawn is raised by the ground lift. The sheet below is not.
                ground.transform.localPosition = new Vector3(-settings.WorldSize / 2, shape.BaseY + settings.GroundLift, -settings.WorldSize / 2);
                var terrain = ground.AddComponent<Terrain>();
                terrain.terrainData = terrainData;
                terrain.materialTemplate = terrainMaterial;
                terrain.drawInstanced = true;
                terrain.shadowCastingMode = ShadowCastingMode.TwoSided;
                // Unity draws distant terrain with fewer triangles, as long as that moves
                // nothing up or down by more than this many pixels. At Night City's levels
                // the shore is a step of a quarter of a unit, which is under Unity's usual
                // five pixels from quite near, and blurring the step moves the waterline a
                // long way sideways. So there the terrain gets the finest setting.
                if (settings.GroundLift > 0f) terrain.heightmapPixelError = 1f;

                if (waterMaterial != null)
                {
                    GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    water.name = "Water";
                    water.transform.SetParent(root.transform, false);
                    water.transform.localPosition = new Vector3(0f, settings.GroundLift - settings.WaterDrop, 0f);
                    // Unity's plane is 10 units wide.
                    water.transform.localScale = new Vector3(settings.WorldSize / 10, 1f, settings.WorldSize / 10);
                    water.GetComponent<MeshRenderer>().sharedMaterial = waterMaterial;
                    UnityEngine.Object.DestroyImmediate(water.GetComponent<Collider>());
                }

                // A box whose top is at y = 0, exactly. Unity's plane mesh was the sheet at
                // first, and a ray dropped on it lands a hair under zero on the northern
                // half of the map (-5e-17). The game kept its small fill-in buildings off
                // that half.
                var sheet = new GameObject("Buildable Plane");
                sheet.transform.SetParent(root.transform, false);
                if (buildable == null)
                {
                    var box = sheet.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, -0.5f, 0f);
                    box.size = new Vector3(settings.WorldSize, 1f, settings.WorldSize);
                }
                else
                {
                    // A terrain starts at its south-west corner.
                    sheet.transform.localPosition = new Vector3(-settings.WorldSize / 2, 0f, -settings.WorldSize / 2);
                    sheet.AddComponent<TerrainCollider>().terrainData = buildable;

                    // What a building over a hole comes down on, and is refused for.
                    var under = new GameObject("Off Limits Floor");
                    under.transform.SetParent(root.transform, false);
                    if (floor != null)
                    {
                        // Where the drawn terrain is. A dry map is not lifted.
                        under.transform.localPosition = new Vector3(-settings.WorldSize / 2, shape.BaseY, -settings.WorldSize / 2);
                        under.AddComponent<TerrainCollider>().terrainData = floor;
                    }
                    else
                    {
                        var box = under.AddComponent<BoxCollider>();
                        box.center = new Vector3(0f, -OffLimitsFloorDepth - 0.5f, 0f);
                        box.size = new Vector3(settings.WorldSize, 1f, settings.WorldSize);
                    }
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// The picture the game shows for the landscape and the mod: the user's own file,
        /// or else the preview. The ModKit reads it back at compile time, so it has to be
        /// imported readable.
        /// </summary>
        static Texture2D WriteThumbnail(string path, LandscapeSettings settings, Heightmap normalized)
        {
            if (File.Exists(settings.thumbnailPath))
            {
                File.Copy(settings.thumbnailPath, path, true);
            }
            else
            {
                Heightmap map = WithoutSpecks(PreviewMap(normalized, settings.smoothing, ThumbnailWidth), normalized.Width, settings);
                Color32[] painted = Preview.Paint(map, settings.PaintedWater, settings.planeStart, settings.planeEnd);
                var picture = new Texture2D(ThumbnailWidth, ThumbnailHeight, TextureFormat.RGBA32, false);
                picture.SetPixels32(Preview.Crop(painted, map.Width, map.Height, ThumbnailWidth, ThumbnailHeight));
                File.WriteAllBytes(path, picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
