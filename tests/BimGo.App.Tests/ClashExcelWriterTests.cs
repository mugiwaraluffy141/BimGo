using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BimGo.Reports;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BimGo.Tests
{
    [TestClass]
    public sealed class ClashExcelWriterTests
    {
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private string _directory;

        [TestInitialize]
        public void Initialize() => _directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "BimGoExcelTests-" + Guid.NewGuid().ToString("N"))).FullName;

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_directory, recursive: true); // Only the unique directory owned by this test.

        private string Destination => Path.Combine(_directory, "report.xlsx");
        private static ClashExcelRow Row(string id = "CL-001") => new(id, "Ống gió", "Group 1", "Resolved", "Reviewer", "Notes",
            long.MaxValue, "Host.rvt", "Ducts", "Duct type", "Level 1", 0, "Link.rvt", null, null, null, "C-4", 1.25, -2.5, 3, 0.025, true);
        private static ClashExcelSnapshot Snapshot(params ClashExcelRow[] rows) => new("Model & <title>", "Selection", new DateTime(2026, 11, 20, 1, 2, 3, DateTimeKind.Utc), Array.AsReadOnly(rows));
        private static XDocument Part(ZipArchive zip, string name)
        {
            using var stream = zip.GetEntry(name).Open();
            return XDocument.Load(stream);
        }
        private static XElement Cell(XDocument sheet, string address) => sheet.Descendants(S + "c").Single(c => (string)c.Attribute("r") == address);
        private static string Text(XDocument sheet, string address) => Cell(sheet, address).Descendants(S + "t").Single().Value;

        [TestMethod]
        public void PackageIncludesFullRowsMetadataTableFreezeAndOnlyInternalRelationships()
        {
            ClashExcelWriter.Write(Destination, Snapshot(Row("INTERNAL-CL-second") with { ModelA = "FirstHost.rvt", ModelB = "FirstLink.rvt" },
                Row("INTERNAL-CL-first") with { Status = "New", Notes = "Different", Crossing = false, ModelA = "SecondHost.rvt", ModelB = "SecondLink.rvt" }));
            using var zip = ZipFile.OpenRead(Destination);
            Assert.AreEqual(10, zip.Entries.Count);
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                var xml = XDocument.Load(stream);
                Assert.IsFalse(xml.Descendants().Any(e => e.Name.LocalName is "f" or "hyperlink"));
                Assert.IsFalse(xml.Descendants().Attributes("TargetMode").Any());
            }
            var workbook = Part(zip, "xl/workbook.xml");
            CollectionAssert.AreEqual(new[] { "Metadata", "Clashes" }, workbook.Descendants(S + "sheet").Select(s => (string)s.Attribute("name")).ToArray());
            Assert.AreEqual("1", (string)workbook.Descendants(S + "workbookView").Single().Attribute("activeTab"));
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            Assert.AreEqual(3, sheet.Descendants(S + "row").Count());
            Assert.IsTrue(sheet.Descendants(S + "row").All(r => r.Elements(S + "c").Count() == 5));
            Assert.AreEqual("Ducts [9223372036854775807]", Text(sheet, "A2"));
            Assert.AreEqual("FirstHost.rvt", Text(sheet, "B2"));
            Assert.AreEqual("", Text(sheet, "C2"));
            Assert.AreEqual("FirstLink.rvt", Text(sheet, "D2"));
            Assert.AreEqual("SecondHost.rvt", Text(sheet, "B3"));
            Assert.AreEqual("SecondLink.rvt", Text(sheet, "D3"));
            Assert.IsFalse(zip.Entries.Any(e => { using var stream = e.Open(); return new StreamReader(stream).ReadToEnd().Contains("INTERNAL-CL-", StringComparison.Ordinal); }));
            CollectionAssert.AreEqual(new[] { "Category A [ID A]", "Model A", "Category B [ID B]", "Model B", "Done" },
                sheet.Descendants(S + "row").First().Descendants(S + "t").Select(t => t.Value).ToArray());
            Assert.AreEqual("A1:E3", (string)sheet.Root.Element(S + "dimension").Attribute("ref"));
            Assert.AreEqual("frozen", (string)sheet.Descendants(S + "pane").Single().Attribute("state"));
            Assert.AreEqual("A2", (string)sheet.Descendants(S + "pane").Single().Attribute("topLeftCell"));
            var table = Part(zip, "xl/tables/table1.xml");
            Assert.AreEqual("A1:E3", (string)table.Root.Attribute("ref"));
            Assert.AreEqual("A1:E3", (string)table.Root.Element(S + "autoFilter").Attribute("ref"));
            Assert.AreEqual(5, table.Descendants(S + "tableColumn").Count());
            Assert.AreEqual("5", (string)table.Descendants(S + "tableColumns").Single().Attribute("count"));
            CollectionAssert.AreEqual(sheet.Descendants(S + "row").First().Descendants(S + "t").Select(t => t.Value).ToArray(),
                table.Descendants(S + "tableColumn").Select(c => (string)c.Attribute("name")).ToArray());
            Assert.IsFalse(sheet.Descendants(S + "col").Any(c => (string)c.Attribute("hidden") == "1"));
            var expectedCellRefs = Enumerable.Range(1, 3).SelectMany(row => Enumerable.Range(0, 5).Select(col => $"{(char)('A' + col)}{row}"));
            CollectionAssert.AreEqual(expectedCellRefs.ToArray(), sheet.Descendants(S + "row").SelectMany(r => r.Elements(S + "c"))
                .Select(c => (string)c.Attribute("r")).ToArray());
            var styles = Part(zip, "xl/styles.xml").Root;
            var fills = styles.Element(S + "fills").Elements(S + "fill").ToArray();
            string FillColor(int id) => (string)fills[id].Descendants(S + "fgColor").Single().Attribute("rgb");
            var xfs = styles.Element(S + "cellXfs").Elements(S + "xf").ToArray();
            CollectionAssert.AreEqual(new[] { "FFBDD7EE", "FFBDD7EE", "FFF8CBAD", "FFF8CBAD", "FFFFFFFF" },
                Enumerable.Range(0, 5).Select(i => (string)Cell(sheet, ((char)('A' + i)) + "1").Attribute("s"))
                    .Select(id => FillColor((int)xfs[int.Parse(id)].Attribute("fillId"))).ToArray());
            Assert.IsTrue(Enumerable.Range(0, 5).All(i =>
            {
                int fontId = (int)xfs[int.Parse((string)Cell(sheet, ((char)('A' + i)) + "1").Attribute("s"))].Attribute("fontId");
                var font = styles.Element(S + "fonts").Elements(S + "font").ElementAt(fontId);
                return font.Element(S + "b") != null && (string)font.Element(S + "color").Attribute("rgb") == "FF000000";
            }));
            foreach (int row in new[] { 2, 3 })
            {
                Assert.AreEqual("FFDCEAF7", FillColor((int)xfs[int.Parse((string)Cell(sheet, "A" + row).Attribute("s"))].Attribute("fillId")));
                Assert.AreEqual("FFDCEAF7", FillColor((int)xfs[int.Parse((string)Cell(sheet, "B" + row).Attribute("s"))].Attribute("fillId")));
                Assert.AreEqual("FFFCE4CC", FillColor((int)xfs[int.Parse((string)Cell(sheet, "C" + row).Attribute("s"))].Attribute("fillId")));
                Assert.AreEqual("FFFCE4CC", FillColor((int)xfs[int.Parse((string)Cell(sheet, "D" + row).Attribute("s"))].Attribute("fillId")));
                Assert.AreEqual("FFFFFFFF", FillColor((int)xfs[int.Parse((string)Cell(sheet, "E" + row).Attribute("s"))].Attribute("fillId")));
            }
            var tableStyles = styles.Descendants(S + "tableStyles").Single();
            var styleInfo = table.Descendants(S + "tableStyleInfo").Single();
            var noStyle = tableStyles.Elements(S + "tableStyle").Single();
            Assert.AreEqual("BimGoNoStyle", (string)tableStyles.Attribute("defaultTableStyle"));
            Assert.AreEqual("BimGoNoStyle", (string)styleInfo.Attribute("name"));
            Assert.AreEqual((string)tableStyles.Attribute("defaultTableStyle"), (string)noStyle.Attribute("name"));
            Assert.AreEqual("0", (string)table.Descendants(S + "tableStyleInfo").Single().Attribute("showRowStripes"));
            Assert.AreEqual("0", (string)styleInfo.Attribute("showColumnStripes"));
            Assert.AreEqual("0", (string)noStyle.Attribute("count"));
            Assert.AreEqual(0, noStyle.Elements().Count());
            Assert.AreEqual("1", (string)xfs[1].Attribute("applyFill"));
            Assert.AreEqual("FFFFFFFF", FillColor((int)xfs[1].Attribute("fillId")));
            var metadata = Part(zip, "xl/worksheets/sheet1.xml");
            Assert.AreEqual("Model & <title>", Text(metadata, "B1"));
            Assert.AreEqual("Selection", Text(metadata, "B2"));
            Assert.AreEqual("2026-11-20T01:02:03.0000000Z", Text(metadata, "B3"));
            Assert.AreEqual("2", Text(metadata, "B4"));
            Assert.AreEqual("m", Text(metadata, "B5"));
        }

        [TestMethod]
        public void DoneIsUncheckedBooleanWithExactFeatureBagMappingNotJustBooleanOrGlyph()
        {
            ClashExcelWriter.Write(Destination, Snapshot(Row(), Row("2")));
            using var zip = ZipFile.OpenRead(Destination);
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            foreach (string address in new[] { "E2", "E3" })
            {
                var c = Cell(sheet, address);
                Assert.AreEqual("b", (string)c.Attribute("t"));
                Assert.AreEqual("1", (string)c.Attribute("s"));
                Assert.AreEqual("0", c.Element(S + "v").Value);
            }
            XNamespace bag = "http://schemas.microsoft.com/office/spreadsheetml/2022/featurepropertybag";
            var xf = Part(zip, "xl/styles.xml").Root.Element(S + "cellXfs").Elements(S + "xf").ElementAt(1);
            Assert.AreEqual("{C7286773-470A-42A8-94C5-96B5CB345126}", (string)xf.Descendants(S + "ext").Single().Attribute("uri"));
            Assert.AreEqual("0", (string)xf.Descendants(bag + "xfComplement").Single().Attribute("i"));
            var expected = XElement.Parse($"""
                <FeaturePropertyBags xmlns="{bag}"><bag type="Checkbox"/><bag type="XFControls"><bagId k="CellControl">0</bagId></bag><bag type="XFComplement"><bagId k="XFControls">1</bagId></bag><bag type="XFComplements" extRef="XFComplementsMapperExtRef"><a k="MappedFeaturePropertyBags"><bagId>2</bagId></a></bag></FeaturePropertyBags>
                """);
            Assert.IsTrue(XNode.DeepEquals(expected, Part(zip, "xl/featurePropertyBag/featurePropertyBag.xml").Root));
            Assert.IsTrue(Part(zip, "xl/_rels/workbook.xml.rels").Root.Elements().Any(e =>
                (string)e.Attribute("Type") == "http://schemas.microsoft.com/office/2022/11/relationships/FeaturePropertyBag" &&
                (string)e.Attribute("Target") == "featurePropertyBag/featurePropertyBag.xml"));
            Assert.IsTrue(Part(zip, "[Content_Types].xml").Root.Elements().Any(e =>
                (string)e.Attribute("PartName") == "/xl/featurePropertyBag/featurePropertyBag.xml" &&
                (string)e.Attribute("ContentType") == "application/vnd.ms-excel.featurepropertybag+xml"));
        }

        [TestMethod]
        public void TextIsLiteralAndControlsEscapesUnicodeAndWhitespaceRoundTrip()
        {
            string[] samples = { "=SUM(1,2)", "+1", "-2", "@name", "https://example.invalid", "  Tiếng Việt <&> \" 😀\t\r\n ",
                "\0\u0001\u000b\u001f\ufffe\uffff\ud800", "_x0000_ _xABcd_ _x005F_x0041_ _x0041_ _xzzzz_" };
            ClashExcelWriter.Write(Destination, Snapshot(samples.Select((s, i) => Row(i.ToString(CultureInfo.InvariantCulture)) with { ModelA = s }).ToArray()));
            using var zip = ZipFile.OpenRead(Destination);
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            for (int i = 0; i < samples.Length; i++)
            {
                var cell = Cell(sheet, "B" + (i + 2));
                Assert.AreEqual("inlineStr", (string)cell.Attribute("t"));
                var text = cell.Descendants(S + "t").Single();
                Assert.AreEqual("preserve", (string)text.Attribute(XNamespace.Xml + "space"));
                // OOXML decoding is one pass: protected literal _xNNNN_ must not be decoded twice.
                string decoded = Regex.Replace(text.Value, "_x([0-9A-Fa-f]{4})_", m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());
                Assert.AreEqual(samples[i], decoded);
            }
        }

        [TestMethod]
        public void EveryExportedColumnIsLiteralAndUnicodeControlTextRoundTrips()
        {
            string[] samples = { "=SUM(1,2)", "+1", "-2", "@name", "  Tiếng Việt <&> 😀\t\r\n\0\u0001 _x0041_" };
            var rows = samples.Select((s, i) => Row(i.ToString(CultureInfo.InvariantCulture)) with
            {
                ClashId = "OMITTED_CLASH_ID_SENTINEL",
                CategoryA = s,
                ElementAId = 0,
                CategoryB = s,
                ElementBId = 0,
                ModelA = s,
                ModelB = s
            }).ToArray();
            ClashExcelWriter.Write(Destination, Snapshot(rows));
            using var zip = ZipFile.OpenRead(Destination);
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            for (int i = 0; i < samples.Length; i++)
            {
                foreach (string address in new[] { "A", "B", "C", "D" }.Select(c => c + (i + 2)))
                {
                    var cell = Cell(sheet, address);
                    Assert.AreEqual("inlineStr", (string)cell.Attribute("t"), address);
                    string encoded = cell.Descendants(S + "t").Single().Value;
                    string decoded = Regex.Replace(encoded, "_x([0-9A-Fa-f]{4})_", m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());
                    Assert.AreEqual(samples[i], decoded, address);
                }
            }
            Assert.IsFalse(zip.Entries.SelectMany(e => { using var stream = e.Open(); return XDocument.Load(stream).Descendants(); })
                .Any(e => e.Name.LocalName is "f" or "hyperlink"));
            Assert.IsFalse(Part(zip, "xl/worksheets/_rels/sheet2.xml.rels").Descendants().Attributes("TargetMode").Any());
            Assert.IsFalse(zip.Entries.Any(e => { using var stream = e.Open(); return new StreamReader(stream).ReadToEnd().Contains("OMITTED_CLASH_ID_SENTINEL", StringComparison.Ordinal); }));
        }

        [TestMethod]
        public void ExportedIdsRemainInvariantTextUnderCommaDecimalCulture()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
                ClashExcelWriter.Write(Destination, Snapshot(Row() with { CategoryB = "Link category", ElementBId = long.MaxValue }));
                using var zip = ZipFile.OpenRead(Destination);
                var sheet = Part(zip, "xl/worksheets/sheet2.xml");
                Assert.AreEqual("Ducts [9223372036854775807]", Text(sheet, "A2"));
                Assert.AreEqual("Link category [9223372036854775807]", Text(sheet, "C2"));
                Assert.AreEqual("inlineStr", (string)Cell(sheet, "A2").Attribute("t"));
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [TestMethod]
        public void CategoryAndIdUseAllMissingValueRulesForBothSides()
        {
            var rows = new[]
            {
                Row("both") with { CategoryA = "Walls", ElementAId = 123456, CategoryB = "Pipes", ElementBId = 789012 },
                Row("category") with { CategoryA = "Walls", ElementAId = 0, CategoryB = "Pipes", ElementBId = 0 },
                Row("id") with { CategoryA = null, ElementAId = 123456, CategoryB = null, ElementBId = 789012 },
                Row("neither") with { CategoryA = null, ElementAId = 0, CategoryB = null, ElementBId = 0 },
                Row("empty") with { CategoryA = "", ElementAId = 0, CategoryB = "", ElementBId = 0 },
                Row("empty-id") with { CategoryA = "", ElementAId = 123456, CategoryB = "", ElementBId = 789012 }
            };
            ClashExcelWriter.Write(Destination, Snapshot(rows));
            using var zip = ZipFile.OpenRead(Destination);
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            CollectionAssert.AreEqual(new[] { "Walls [123456]", "Walls", "[123456]", "", "", "[123456]" },
                 Enumerable.Range(2, rows.Length).Select(i => Text(sheet, "A" + i)).ToArray());
            CollectionAssert.AreEqual(new[] { "Pipes [789012]", "Pipes", "[789012]", "", "", "[789012]" },
                 Enumerable.Range(2, rows.Length).Select(i => Text(sheet, "C" + i)).ToArray());
        }

        [TestMethod]
        public void OverlongExportedTextFailsButOmittedNotesAndMeasurementsDoNotBlockExport()
        {
            byte[] original = { 1, 3, 5, 7 };
            File.WriteAllBytes(Destination, original);
            Assert.ThrowsExactly<ArgumentException>(() => ClashExcelWriter.Write(Destination, Snapshot(Row() with { ModelA = new string('n', 32_768) })));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Destination));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
            var omitted = Row() with { Notes = "NOT_EXPORTED_NOTES_SENTINEL" + new string('n', 32_768),
                X = double.NaN, Y = double.PositiveInfinity, Z = double.NegativeInfinity, Distance = double.NaN,
                Test = "NOT_EXPORTED_TEST_SENTINEL", Group = "NOT_EXPORTED_GROUP_SENTINEL", FamilyTypeA = "NOT_EXPORTED_FAMILY_SENTINEL",
                LevelA = "NOT_EXPORTED_LEVEL_SENTINEL", Grid = "NOT_EXPORTED_GRID_SENTINEL", Crossing = true };
            ClashExcelWriter.Write(Destination, Snapshot(omitted));
            using var compact = ZipFile.OpenRead(Destination);
            foreach (var entry in compact.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
            {
                using var stream = entry.Open();
                string xml = new StreamReader(stream).ReadToEnd();
                foreach (string sentinel in new[] { "NOT_EXPORTED_NOTES_SENTINEL", "NOT_EXPORTED_TEST_SENTINEL", "NOT_EXPORTED_GROUP_SENTINEL",
                    "NOT_EXPORTED_FAMILY_SENTINEL", "NOT_EXPORTED_LEVEL_SENTINEL", "NOT_EXPORTED_GRID_SENTINEL" })
                    Assert.IsFalse(xml.Contains(sentinel, StringComparison.Ordinal), sentinel);
            }
        }

        [TestMethod]
        public void MaximumLengthTextIsNotTruncatedAndExistingDestinationIsReplaced()
        {
            File.WriteAllText(Destination, "previous report");
            string text = new string('n', 32_765) + "😀";
            ClashExcelWriter.Write(Destination, Snapshot(Row() with { ModelA = text }));
            using var zip = ZipFile.OpenRead(Destination);
            Assert.AreEqual(text, Text(Part(zip, "xl/worksheets/sheet2.xml"), "B2"));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
        }

        [TestMethod]
        public void AssembledCategoryAndIdAtCellLimitSucceedsAndOneOverPreservesDestination()
        {
            byte[] original = { 4, 2, 0 };
            File.WriteAllBytes(Destination, original);
            string maxCategory = new string('c', 32_745);
            ClashExcelWriter.Write(Destination, Snapshot(Row() with { CategoryA = maxCategory, ElementAId = long.MaxValue }));
            using (var zip = ZipFile.OpenRead(Destination))
                Assert.AreEqual(maxCategory + " [9223372036854775807]", Text(Part(zip, "xl/worksheets/sheet2.xml"), "A2"));

            File.WriteAllBytes(Destination, original);
            Assert.ThrowsExactly<ArgumentException>(() => ClashExcelWriter.Write(Destination,
                Snapshot(Row() with { CategoryB = maxCategory + "x", ElementBId = long.MaxValue })));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Destination));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
        }

        [TestMethod]
        public void RowLimitIsRejectedBeforeAccessAndPreservesDestination()
        {
            byte[] original = { 6, 7, 8 };
            File.WriteAllBytes(Destination, original);
            var snapshot = Snapshot() with { Rows = new OversizedRows() };
            Assert.ThrowsExactly<ArgumentException>(() => ClashExcelWriter.Write(Destination, snapshot));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Destination));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
        }

        private sealed class OversizedRows : IReadOnlyList<ClashExcelRow>
        {
            public int Count => 1_048_576;
            public ClashExcelRow this[int index] => throw new AssertFailedException("Rows should be rejected before access.");
            public IEnumerator<ClashExcelRow> GetEnumerator() => throw new AssertFailedException("Rows should be rejected before enumeration.");
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        [TestMethod]
        public void EmptyReportAndPreCancelledWriteDoNotCreateFiles()
        {
            Assert.ThrowsExactly<ArgumentException>(() => ClashExcelWriter.Write(Destination, Snapshot()));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => ClashExcelWriter.Write(Destination, Snapshot(Row()), cancellation.Token));
            Assert.AreEqual(0, Directory.GetFiles(_directory).Length);
        }

        [TestMethod]
        public void CancellationDuringRowGenerationPreservesDestinationAndCleansTemp()
        {
            File.WriteAllText(Destination, "original");
            using var cancellation = new CancellationTokenSource();
            var snapshot = Snapshot() with { Rows = new CancellingRows(cancellation) };
            Assert.ThrowsExactly<OperationCanceledException>(() => ClashExcelWriter.Write(Destination, snapshot, cancellation.Token));
            Assert.AreEqual("original", File.ReadAllText(Destination));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
        }

        private sealed class CancellingRows(CancellationTokenSource cancellation) : IReadOnlyList<ClashExcelRow>
        {
            public int Count => 2;
            public ClashExcelRow this[int index]
            {
                get { cancellation.Cancel(); return Row(); }
            }
            public IEnumerator<ClashExcelRow> GetEnumerator() => Enumerable.Repeat(Row(), Count).GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        [TestMethod]
        public void LockedDestinationSurvivesAndOnlyOurTemporaryFileIsCleaned()
        {
            byte[] original = { 9, 8, 7 };
            File.WriteAllBytes(Destination, original);
            string unrelated = Path.Combine(_directory, "report.xlsx.tmp");
            File.WriteAllText(unrelated, "not ours");
            using (var locked = new FileStream(Destination, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.ThrowsExactly<IOException>(() => ClashExcelWriter.Write(Destination, Snapshot(Row())));
            }
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Destination));
            Assert.AreEqual("not ours", File.ReadAllText(unrelated));
            Assert.AreEqual(2, Directory.GetFiles(_directory).Length);
        }

        [TestMethod]
        public void ReadOnlyDestinationSurvivesUnauthorizedFailureAndTempIsCleaned()
        {
            File.WriteAllText(Destination, "original");
            File.SetAttributes(Destination, FileAttributes.ReadOnly);
            try
            {
                Assert.ThrowsExactly<UnauthorizedAccessException>(() => ClashExcelWriter.Write(Destination, Snapshot(Row())));
                Assert.AreEqual("original", File.ReadAllText(Destination));
                Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
            }
            finally { File.SetAttributes(Destination, FileAttributes.Normal); }
        }

        [TestMethod]
        public void NullOptionalTextIsBlankAndOverlongMetadataIsRejectedWithoutPublication()
        {
            var row = Row() with { CategoryA = null, ElementAId = 0, CategoryB = "Pipes", ElementBId = 0, ModelA = null };
            ClashExcelWriter.Write(Destination, Snapshot(row));
            using (var zip = ZipFile.OpenRead(Destination))
            {
                var sheet = Part(zip, "xl/worksheets/sheet2.xml");
                Assert.AreEqual("", Text(sheet, "A2"));
                Assert.AreEqual("Pipes", Text(sheet, "C2"));
                Assert.AreEqual("", Text(sheet, "B2"));
            }
            byte[] original = File.ReadAllBytes(Destination);
            Assert.ThrowsExactly<ArgumentException>(() => ClashExcelWriter.Write(Destination, Snapshot(row) with { Scope = new string('s', 32_768) }));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Destination));
            Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
        }

        [TestMethod]
        public void MissingDirectoryDoesNotCreateDestinationOrFallbackFiles()
        {
            string path = Path.Combine(_directory, "missing", "report.xlsx");
            Assert.ThrowsExactly<DirectoryNotFoundException>(() => ClashExcelWriter.Write(path, Snapshot(Row())));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_directory).Length);
        }

        [TestMethod]
        public void TenThousandRowsKeepIdsAndDoneInsideTheFullTable()
        {
            var rows = Enumerable.Range(1, 10_000).Select(i => Row("INTERNAL-CL-" + i.ToString("D5", CultureInfo.InvariantCulture)) with
            {
                ModelA = "Host-" + i.ToString("D5", CultureInfo.InvariantCulture),
                ModelB = "Link-" + i.ToString("D5", CultureInfo.InvariantCulture)
            }).ToArray();
            ClashExcelWriter.Write(Destination, Snapshot(rows));
            using var zip = ZipFile.OpenRead(Destination);
            var sheet = Part(zip, "xl/worksheets/sheet2.xml");
            Assert.AreEqual(10_001, sheet.Descendants(S + "row").Count());
            Assert.AreEqual("A1:E10001", (string)sheet.Root.Element(S + "dimension").Attribute("ref"));
            Assert.AreEqual("A1:E10001", (string)Part(zip, "xl/tables/table1.xml").Root.Attribute("ref"));
            Assert.AreEqual("A1:E10001", (string)Part(zip, "xl/tables/table1.xml").Root.Element(S + "autoFilter").Attribute("ref"));
            CollectionAssert.AreEqual(new[] { "32", "36", "32", "36", "10" },
                sheet.Descendants(S + "col").Select(c => (string)c.Attribute("width")).ToArray());
            var expectedCellRefs = Enumerable.Range(1, 10_001).SelectMany(row => Enumerable.Range(0, 5).Select(col => $"{(char)('A' + col)}{row}"));
            CollectionAssert.AreEqual(expectedCellRefs.ToArray(), sheet.Descendants(S + "row").SelectMany(r => r.Elements(S + "c"))
                .Select(c => (string)c.Attribute("r")).ToArray());
            CollectionAssert.AreEqual(rows.Select(r => r.ModelA).ToArray(), sheet.Descendants(S + "row").Skip(1)
                .Select(r => r.Elements(S + "c").ElementAt(1).Descendants(S + "t").Single().Value).ToArray());
            CollectionAssert.AreEqual(rows.Select(r => r.ModelB).ToArray(), sheet.Descendants(S + "row").Skip(1)
                .Select(r => r.Elements(S + "c").ElementAt(3).Descendants(S + "t").Single().Value).ToArray());
            Assert.IsFalse(zip.Entries.Any(e => { using var stream = e.Open(); return new StreamReader(stream).ReadToEnd().Contains("INTERNAL-CL-", StringComparison.Ordinal); }));
            Assert.IsTrue(sheet.Descendants(S + "row").Skip(1).All(r =>
            {
                var done = r.Elements(S + "c").Last();
                return (string)done.Attribute("s") == "1" && (string)done.Attribute("t") == "b" && done.Element(S + "v").Value == "0";
            }));
        }
    }
}
