using System.Collections.Generic;
using System.IO.Compression;
using System.IO;
using System.Linq;
using BimGo.Format;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The class belongs to the Tests namespace
namespace BimGo.Tests
{
    /// <summary>
    /// Older files keep reading, newer ones are refused politely, damaged ones fail without throwing.
    /// The "older" files are hand-made with only the entries and fields the early (v3-era) writer produced:
    /// no links, phases, bookmarks, sun, visibility, site location or active view.
    /// </summary>
    [TestClass]
    public sealed class BimGoReaderCompatibilityTests
    {
        private const string OLD_MANIFEST = @"{
  ""format"": ""bimgo"",
  ""formatVersion"": 1,
  ""generator"": ""BimGo for Revit 2025"",
  ""generatorVersion"": ""0.3.0"",
  ""kind"": ""revit-export"",
  ""title"": ""Old Model"",
  ""createdUtc"": ""2026-10-05T00:00:00Z""
}";

        private const string OLD_MODEL = @"{
  ""originOffset"": [1, 2, 3],
  ""boundsMin"": [0, 0, 0],
  ""boundsMax"": [1, 1, 1],
  ""site"": { ""trueNorthAngle"": 0.1 },
  ""levels"": [ { ""name"": ""Ground"", ""elevation"": 0 } ],
  ""rooms"": [],
  ""categories"": [ { ""key"": ""walls"", ""loaded"": true, ""count"": 1 }, { ""key"": ""retired-category"", ""loaded"": true, ""count"": 1 } ]
}";

        private const string OLD_ELEMENTS = @"{""elements"":[
  {""id"":1,""uniqueId"":""u1"",""name"":""Wall"",""category"":0,""movable"":true,""boundsMin"":[0,0,0],""boundsMax"":[1,1,0],""opaque"":[0,3]},
  {""id"":2,""uniqueId"":""u2"",""name"":""Thing"",""category"":1,""boundsMin"":[0,0,0],""boundsMax"":[1,1,0],""opaque"":[0,3],""moveBlockReason"":""old"",""pivot"":[3,4,5]}
]}";

        private static Dictionary<string, string> OldEntries(string manifest = OLD_MANIFEST, string elements = OLD_ELEMENTS, string model = OLD_MODEL) => new()
        {
            ["manifest.json"] = manifest,
            ["model.json"] = model,
            ["elements.json"] = elements
        };

        [TestMethod]
        public void EarlyFile_WithOnlyTheOriginalEntries_Reads()
        {
            using var folder = new TempFolder();
            string path = folder.File("old.bimgo");
            TestData.WriteRawFile(path, OldEntries(), TestData.Triangle(), new uint[] { 0, 1, 2 });

            BimGoDocument document = BimGoReader.Read(path, null, out string error);

            Assert.IsNotNull(document, error);
            Assert.AreEqual("Old Model", document.Scene.ModelTitle);
            Assert.AreEqual(2, document.Scene.Elements.Length);
            Assert.AreEqual(0, document.Scene.Links.Length);
            Assert.AreEqual(0, document.Scene.Elements[0].Link);
            Assert.AreEqual(PhaseRole.Existing, document.Scene.Elements[0].Phase);
            Assert.AreEqual(-1L, document.Scene.PhaseId);
            Assert.IsNull(document.Scene.SourceView);
            Assert.AreEqual(0, document.Comments.Comments.Count);
            Assert.IsTrue(document.Bookmarks.IsEmpty);
            Assert.IsNull(document.Sun);
            Assert.IsNull(document.Visibility);
            Assert.IsFalse(document.Scene.Site.HasLocation);
            Assert.AreEqual(1, document.ReadFormatVersion);
        }

        [TestMethod]
        public void RemovedOptionalPayloads_AreDiscardedWhenResaved()
        {
            using var folder = new TempFolder();
            string source = folder.File("legacy.bimgo");
            var entries = OldEntries();
            entries["paths.json"] = "{\"paths\":[{\"name\":\"old path\"}]}";
            entries["journal.json"] = "{\"entries\":[{\"seq\":1,\"op\":\"transform\",\"elementId\":5}]}";
            entries["entourage.json"] = "{\"items\":[{\"type\":\"tree-round\",\"x\":1}]}";
            entries["entourage-slots.json"] = "{\"slots\":[{\"uniqueId\":\"plant-1\"}]}";
            entries["library.json"] = "{\"entries\":[{\"typeUniqueId\":\"family-1\"}]}";
            entries["bookmarks.json"] = "{\"bookmarks\":[{\"name\":\"View\",\"tourHold\":20,\"tourSwivel\":15,\"tourSkip\":true}],\"tour\":{\"loop\":true}}";
            entries["comments.json"] = "{\"comments\":[{\"id\":\"c1\",\"text\":\"Review note\",\"x\":1,\"y\":2,\"z\":3}]}";
            const string clashesJson = "{\"version\":1,\"tests\":[],\"clashes\":[]}";
            entries["clashes.json"] = clashesJson;
            TestData.WriteRawFile(source, entries, TestData.Triangle(), new uint[] { 0, 1, 2 });

            BimGoDocument document = BimGoReader.Read(source, null, out string error);
            Assert.IsNotNull(document, error);
            Assert.AreEqual(1, document.Bookmarks.Bookmarks.Count);
            Assert.AreEqual("View", document.Bookmarks.Bookmarks[0].Name);
            Assert.AreEqual("Review note", document.Comments.Comments[0].Text);
            Assert.AreEqual(clashesJson, System.Text.Encoding.UTF8.GetString(document.Clashes));
            Assert.AreEqual(2, document.Scene.Elements.Length);
            string saved = folder.File("resaved.bimgo");
            Assert.IsTrue(BimGoWriter.Write(saved, document, TestData.Writer, FileKinds.SAVE, out error), error);

            using ZipArchive zip = ZipFile.OpenRead(saved);
            Assert.IsNull(zip.GetEntry("paths.json"));
            Assert.IsNull(zip.GetEntry("journal.json"));
            Assert.IsNull(zip.GetEntry("entourage.json"));
            Assert.IsNull(zip.GetEntry("entourage-slots.json"));
            Assert.IsNull(zip.GetEntry("library.json"));
            Assert.IsNotNull(zip.GetEntry("comments.json"));
            Assert.IsNotNull(zip.GetEntry("clashes.json"));
            Assert.IsNotNull(zip.GetEntry("geometry.bin"));
            using (StreamReader elementsReader = new(zip.GetEntry("elements.json").Open()))
            {
                string elements = elementsReader.ReadToEnd();
                Assert.IsFalse(elements.Contains("movable", System.StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(elements.Contains("moveBlockReason", System.StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(elements.Contains("pivot", System.StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(elements.Contains("library", System.StringComparison.OrdinalIgnoreCase));
            }
            BimGoDocument resaved = BimGoReader.Read(saved, null, out error);
            Assert.IsNotNull(resaved, error);
            Assert.AreEqual(clashesJson, System.Text.Encoding.UTF8.GetString(resaved.Clashes));
            Assert.AreEqual("Review note", resaved.Comments.Comments[0].Text);
            Assert.AreEqual("View", resaved.Bookmarks.Bookmarks[0].Name);
            using StreamReader reader = new(zip.GetEntry("bookmarks.json").Open());
            string bookmarks = reader.ReadToEnd();
            StringAssert.Contains(bookmarks, "View");
            Assert.IsFalse(bookmarks.Contains("tour", System.StringComparison.OrdinalIgnoreCase));
        }

        [TestMethod]
        public void LegacyLibraryTemplates_AreRemovedWithoutShiftingRealModelPayloads()
        {
            using var folder = new TempFolder();
            string source = folder.File("legacy-template.bimgo");
            var entries = OldEntries(
                model: OLD_MODEL.Replace(
                    "{ \"key\": \"retired-category\", \"loaded\": true, \"count\": 1 }",
                    "{ \"key\": \"entourage\", \"loaded\": true, \"count\": 1 }, { \"key\": \"retired-category\", \"loaded\": true, \"count\": 1 }"),
                elements: """
                {"elements":[
                  {"id":0,"name":"Old placement template A","category":0,"boundsMin":[-2000,-2000,-2000],"boundsMax":[-1999,-1999,-1999],"opaque":[0,3],"isLibraryTemplate":true},
                  {"id":11,"uniqueId":"wall-uid","name":"Wall","category":0,"boundsMin":[0,0,0],"boundsMax":[1,1,0],"opaque":[3,3]},
                  {"id":22,"uniqueId":"plant-uid","name":"Plant","category":1,"categoryName":"Entourage","boundsMin":[2,0,0],"boundsMax":[3,1,0],"opaque":[6,3]},
                  {"id":0,"name":"Old placement template B","category":0,"boundsMin":[-3000,-3000,-3000],"boundsMax":[-2999,-2999,-2999],"opaque":[9,3],"library":true}
                ]}
                """);
            entries["parameters.json"] = """{"names":["Mark"],"values":["template-a","wall","plant","template-b"],"rows":[[0,0],[0,1],[0,2],[0,3]]}""";
            entries["lighting.json"] = """{"emissive":[[0,3,4278190335],[3,3,4278190335],[6,3,4278190335],[9,3,4278190335]],"lights":[{"element":0,"position":[-2000,0,0]},{"element":1,"position":[0,0,0]},{"element":2,"position":[1,0,0]},{"element":3,"position":[-3000,0,0]}]}""";
            entries["materials.json"] = """{"materials":[{},{}]}""";
            entries["bookmarks.json"] = """{"bookmarks":[{"name":"Keep me","eye":[0,0,0]}]}""";
            entries["comments.json"] = """{"comments":[{"id":"keep","text":"Review note","x":1,"y":2,"z":3}]}""";
            const string clashesJson = "{\"version\":1,\"tests\":[],\"clashes\":[]}";
            entries["clashes.json"] = clashesJson;

            SceneVertex[] vertices = Enumerable.Range(0, 12).Select(i => new SceneVertex(
                new System.Numerics.Vector3(i < 3 ? -2000 + i : i < 6 ? i - 3 : i < 9 ? i - 4 : -3000 + i - 9, 0, 0),
                System.Numerics.Vector3.UnitZ, 0xFFFFFFFF)).ToArray();
            TestData.WriteRawFile(source, entries, vertices, Enumerable.Range(0, 12).Select(i => (uint)i).ToArray());
            using (ZipArchive zip = ZipFile.Open(source, ZipArchiveMode.Update))
            using (BinaryWriter material = new(zip.CreateEntry("material.bin").Open()))
            {
                material.Write(0x54414D42u); material.Write(1); material.Write(12); material.Write(1);
                for (ushort i = 0; i < 12; i++) { material.Write((ushort)(i < 3 ? 2 : i < 6 ? 0 : i < 9 ? 1 : 2)); }
                for (int i = 0; i < 12; i++) { material.Write((float)i); material.Write((float)-i); }
            }

            BimGoDocument document = BimGoReader.Read(source, null, out string error);
            Assert.IsNotNull(document, error);
            Assert.AreEqual(2, document.Scene.Elements.Length);
            Assert.AreEqual(6, document.Scene.Indices.Length);
            Assert.AreEqual(6, document.Scene.Vertices.Length);
            Assert.AreEqual("wall-uid", document.Scene.Elements[0].UniqueId);
            Assert.AreEqual("plant-uid", document.Scene.Elements[1].UniqueId);
            Assert.AreEqual(1, document.Scene.CategoryElementCounts[CategoryCatalog.Find("entourage").Index]);
            CollectionAssert.AreEqual(new[] { 1 }, BimGo.Clashes.SearchSets.ElementsIn(
                BimGo.Clashes.SearchSets.SetOfCatalog("Entourage", new[] { "entourage" }), document.Scene));
            Assert.AreEqual("wall", document.Scene.Parameters.ValueOf(0, document.Scene.Parameters.IndexOfName("Mark")));
            Assert.AreEqual("plant", document.Scene.Parameters.ValueOf(1, document.Scene.Parameters.IndexOfName("Mark")));
            Assert.AreEqual(2, document.Scene.Lighting.Lights.Length);
            Assert.AreEqual(0, document.Scene.Lighting.Lights[0].Element);
            Assert.AreEqual(1, document.Scene.Lighting.Lights[1].Element);
            Assert.AreEqual(1, document.Scene.Lighting.Emissive.Length);
            Assert.IsTrue(document.Scene.Bounds.Min.X >= 0f);
            CollectionAssert.AreEqual(new ushort[] { 0, 0, 0, 1, 1, 1 }, document.Scene.Materials.VertexMaterial);
            CollectionAssert.AreEqual(Enumerable.Range(3, 6).Select(i => new System.Numerics.Vector2(i, -i)).ToArray(), document.Scene.Materials.VertexUv);
            Assert.AreEqual("Review note", document.Comments.Comments[0].Text);
            Assert.AreEqual("Keep me", document.Bookmarks.Bookmarks[0].Name);
            Assert.AreEqual(clashesJson, System.Text.Encoding.UTF8.GetString(document.Clashes));

            string saved = folder.File("template-resaved.bimgo");
            Assert.IsTrue(BimGoWriter.Write(saved, document, TestData.Writer, FileKinds.SAVE, out error), error);
            BimGoDocument resaved = BimGoReader.Read(saved, null, out error);
            Assert.IsNotNull(resaved, error);
            Assert.AreEqual(2, resaved.Scene.Elements.Length);
            Assert.AreEqual(6, resaved.Scene.Indices.Length);
            Assert.AreEqual(6, resaved.Scene.Vertices.Length);
            Assert.AreEqual("plant-uid", resaved.Scene.Elements[1].UniqueId);
            Assert.AreEqual("plant", resaved.Scene.Parameters.ValueOf(1, resaved.Scene.Parameters.IndexOfName("Mark")));
            CollectionAssert.AreEqual(new ushort[] { 0, 0, 0, 1, 1, 1 }, resaved.Scene.Materials.VertexMaterial);
            CollectionAssert.AreEqual(Enumerable.Range(3, 6).Select(i => new System.Numerics.Vector2(i, -i)).ToArray(), resaved.Scene.Materials.VertexUv);
            Assert.AreEqual("Review note", resaved.Comments.Comments[0].Text);
            Assert.AreEqual("Keep me", resaved.Bookmarks.Bookmarks[0].Name);
            Assert.AreEqual(clashesJson, System.Text.Encoding.UTF8.GetString(resaved.Clashes));
        }

        [TestMethod]
        public void ElementsJson_CommentsAndTrailingCommasRemainReadableAndResaveCleanly()
        {
            using var folder = new TempFolder();
            string source = folder.File("commented-elements.bimgo");
            var entries = OldEntries(elements: """
                {
                  // Comments and a trailing comma were accepted by the previous reader.
                  "elements": [
                    {"id":31,"uniqueId":"wall-uid","name":"Wall","category":0,"boundsMin":[0,0,0],"boundsMax":[1,1,0],"opaque":[0,3]},
                  ],
                }
                """);
            TestData.WriteRawFile(source, entries, TestData.Triangle(), new uint[] { 0, 1, 2 });

            BimGoDocument document = BimGoReader.Read(source, null, out string error);
            Assert.IsNotNull(document, error);
            Assert.AreEqual(1, document.Scene.Elements.Length);
            Assert.AreEqual("wall-uid", document.Scene.Elements[0].UniqueId);
            Assert.AreEqual(3, document.Scene.Indices.Length);

            string saved = folder.File("commented-elements-resaved.bimgo");
            Assert.IsTrue(BimGoWriter.Write(saved, document, TestData.Writer, FileKinds.SAVE, out error), error);
            BimGoDocument resaved = BimGoReader.Read(saved, null, out error);
            Assert.IsNotNull(resaved, error);
            Assert.AreEqual(1, resaved.Scene.Elements.Length);
            Assert.AreEqual("wall-uid", resaved.Scene.Elements[0].UniqueId);
            Assert.AreEqual(3, resaved.Scene.Indices.Length);
        }

        [TestMethod]
        public void UnknownCategoryKey_ReadsAsGenericModels()
        {
            using var folder = new TempFolder();
            string path = folder.File("old.bimgo");
            TestData.WriteRawFile(path, OldEntries(), TestData.Triangle(), new uint[] { 0, 1, 2 });

            BimGoDocument document = BimGoReader.Read(path, null, out string error);
            Assert.IsNotNull(document, error);
            Assert.AreEqual(CategoryCatalog.Find("walls").Index, document.Scene.Elements[0].CategoryIndex);
            Assert.AreEqual(CategoryCatalog.Find(CategoryCatalog.KEY_GENERIC).Index, document.Scene.Elements[1].CategoryIndex);
        }

        [TestMethod]
        public void EarlyFile_SunFallsBackToAssumedSydney()
        {
            using var folder = new TempFolder();
            string path = folder.File("old.bimgo");
            TestData.WriteRawFile(path, OldEntries(), TestData.Triangle(), new uint[] { 0, 1, 2 });

            BimGoDocument document = BimGoReader.Read(path, null, out string error);
            Assert.IsNotNull(document, error);
            GeoLocation location = SolarPosition.LocationOf(document.Scene.Site, out bool known);
            Assert.IsFalse(known);
            Assert.AreEqual(GeoLocation.Fallback, location);
        }

        [TestMethod]
        public void NewerFormatVersion_IsRefusedWithUpdateMessage()
        {
            using var folder = new TempFolder();
            string path = folder.File("newer.bimgo");
            string manifest = OLD_MANIFEST.Replace("\"formatVersion\": 1", $"\"formatVersion\": {BimGoFormat.FORMAT_VERSION + 1}");
            TestData.WriteRawFile(path, OldEntries(manifest), TestData.Triangle(), new uint[] { 0, 1, 2 });

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.IsTrue(error.Contains("newer BimGo"), error);
        }

        [TestMethod]
        public void NewerGeometryLayout_IsRefused()
        {
            using var folder = new TempFolder();
            string path = folder.File("newer-geometry.bimgo");
            TestData.WriteRawFile(path, OldEntries(), TestData.Triangle(), new uint[] { 0, 1, 2 }, geometryVersion: 2);

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.IsTrue(error.Contains("newer BimGo"), error);
        }

        [TestMethod]
        public void NotABimGoFile_IsRefused()
        {
            using var folder = new TempFolder();
            string path = folder.File("other.bimgo");
            TestData.WriteRawFile(path, OldEntries(OLD_MANIFEST.Replace("\"bimgo\"", "\"something-else\"")), TestData.Triangle(), new uint[] { 0, 1, 2 });

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.AreEqual("This is not a BimGo model.", error);
        }

        [TestMethod]
        public void MissingGeometry_FailsWithReason()
        {
            using var folder = new TempFolder();
            string path = folder.File("no-geometry.bimgo");
            TestData.WriteRawFile(path, OldEntries(), null, null);

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.AreEqual("The file has no geometry.", error);
        }

        [TestMethod]
        public void MissingModelEntry_FailsWithReason()
        {
            using var folder = new TempFolder();
            string path = folder.File("incomplete.bimgo");
            var entries = OldEntries();
            entries.Remove("model.json");
            TestData.WriteRawFile(path, entries, TestData.Triangle(), new uint[] { 0, 1, 2 });

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.IsTrue(error.Contains("model.json"), error);
        }

        [TestMethod]
        public void IndexOutOfRange_IsReportedAsDamaged()
        {
            using var folder = new TempFolder();
            string path = folder.File("damaged.bimgo");
            TestData.WriteRawFile(path, OldEntries(), TestData.Triangle(), new uint[] { 0, 1, 9 });

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.IsTrue(error.Contains("index out of range"), error);
        }

        [TestMethod]
        public void BadElementRanges_AreClampedNotFatal()
        {
            using var folder = new TempFolder();
            string path = folder.File("ranges.bimgo");
            string elements = @"{""elements"":[
  {""id"":1,""category"":0,""opaque"":[0,99],""transparent"":[-3,3]},
  {""id"":2,""category"":0,""opaque"":[0,5]}
]}";
            TestData.WriteRawFile(path, OldEntries(elements: elements), TestData.Triangle(), new uint[] { 0, 1, 2, 2, 1, 0 });

            BimGoDocument document = BimGoReader.Read(path, null, out string error);
            Assert.IsNotNull(document, error);
            Assert.AreEqual(0, document.Scene.Elements[0].OpaqueCount);      // past the end: dropped
            Assert.AreEqual(0, document.Scene.Elements[0].TransparentCount); // negative start: dropped
            Assert.AreEqual(3, document.Scene.Elements[1].OpaqueCount);      // trimmed to whole triangles
            Assert.AreEqual("(unnamed)", document.Scene.Elements[0].Name);
        }

        [TestMethod]
        public void MissingFile_FailsWithReason()
        {
            using var folder = new TempFolder();
            Assert.IsNull(BimGoReader.Read(folder.File("nope.bimgo"), null, out string error));
            Assert.AreEqual("The file does not exist.", error);
        }

        [TestMethod]
        public void GarbageFile_FailsWithoutThrowing()
        {
            using var folder = new TempFolder();
            string path = folder.File("garbage.bimgo");
            System.IO.File.WriteAllText(path, "this is not a zip");

            Assert.IsNull(BimGoReader.Read(path, null, out string error));
            Assert.IsFalse(string.IsNullOrEmpty(error));
            Assert.IsNull(BimGoReader.ReadManifest(path, out error));
            Assert.IsFalse(string.IsNullOrEmpty(error));
        }
    }
}
