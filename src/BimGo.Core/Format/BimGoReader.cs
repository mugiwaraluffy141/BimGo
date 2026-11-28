using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using BimGo.Scene;

// The class belongs to the Format namespace
namespace BimGo.Format
{
    /// <summary>
    /// Reads .bimgo files into a <see cref="BimGoDocument"/>. Loads this format version and older ones; refuses newer
    /// ones with a clear message. Validates index ranges so a damaged file can't crash the engine. Never throws.
    /// </summary>
    public static class BimGoReader
    {
        /// <summary>
        /// Reads only the manifest (fast: for recent lists and checks before loading).
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="error">A short reason on failure.</param>
        /// <returns>The manifest, or null.</returns>
        public static ManifestDto ReadManifest(string path, out string error)
        {
            error = null;
            try
            {
                using ZipArchive zip = ZipFile.OpenRead(path);
                return ReadJson<ManifestDto>(zip, BimGoFormat.ENTRY_MANIFEST, required: true);
            }
            catch (Exception ex)
            {
                error = Describe(ex);
                return null;
            }
        }

        /// <summary>
        /// Round Z-B: reads only a file's comments (manifest checked; no geometry), e.g. for Revit's COMMENT MARKERS.
        /// </summary>
        /// <returns>The comments (cleaned), or null with a reason.</returns>
        public static CommentDocument ReadComments(string path, out string error)
        {
            error = null;
            try
            {
                using ZipArchive zip = ZipFile.OpenRead(path);
                ManifestDto manifest = ReadJson<ManifestDto>(zip, BimGoFormat.ENTRY_MANIFEST, required: true);
                if (!string.Equals(manifest.Format, BimGoFormat.FORMAT_NAME, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("This is not a BimGo model.");
                }
                CommentDocument comments = ReadJson<CommentDocument>(zip, BimGoFormat.ENTRY_COMMENTS, required: false) ?? new CommentDocument();
                comments.Comments ??= new List<CommentRecord>();
                comments.Comments.RemoveAll(c => c == null || string.IsNullOrWhiteSpace(c.Text));
                foreach (CommentRecord comment in comments.Comments) { comment.Clean(); }
                return comments;
            }
            catch (Exception ex)
            {
                error = Describe(ex);
                return null;
            }
        }

        /// <summary>
        /// Reads only a file's thumbnail.jpg (review tools round; cheap: one entry), or null when it has none.
        /// </summary>
        public static byte[] ReadThumbnail(string path)
        {
            try
            {
                using ZipArchive zip = ZipFile.OpenRead(path);
                return ReadThumbnail(zip);
            }
            catch (Exception ex)
            {
                Utilities.Log_Utils.Write($"Thumbnail of {path} unreadable: {ex.Message}");
                return null;
            }
        }

        private static byte[] ReadThumbnail(ZipArchive zip)
        {
            ZipArchiveEntry entry = zip.GetEntry(BimGoFormat.ENTRY_THUMBNAIL);
            if (entry == null || entry.Length <= 0 || entry.Length > BimGoFormat.MAX_THUMBNAIL_BYTES) { return null; }
            return ReadBytes(zip, BimGoFormat.ENTRY_THUMBNAIL);
        }

        /// <summary>
        /// Reads a whole file.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="settings">
        /// The viewer's settings (display options, step height...). Files only carry extraction options, so the
        /// in-game settings always come from the person opening the file.
        /// </param>
        /// <param name="error">A short reason on failure.</param>
        /// <param name="progress">
        /// Optional progress / cancellation (the caller starts the stage with <see cref="Utilities.OperationProgress.Begin"/>).
        /// A cancelled read returns null with "Cancelled.".
        /// </param>
        /// <returns>The document, or null.</returns>
        public static BimGoDocument Read(string path, LaunchSettings settings, out string error, Utilities.OperationProgress progress = null)
        {
            error = null;
            try
            {
                if (!File.Exists(path)) { throw new FileNotFoundException("The file does not exist."); }

                using ZipArchive zip = ZipFile.OpenRead(path);
                ManifestDto manifest = ReadJson<ManifestDto>(zip, BimGoFormat.ENTRY_MANIFEST, required: true);
                if (!string.Equals(manifest.Format, BimGoFormat.FORMAT_NAME, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("This is not a BimGo model.");
                }
                if (manifest.FormatVersion > BimGoFormat.FORMAT_VERSION)
                {
                    throw new InvalidDataException($"This file was made by a newer BimGo (format {manifest.FormatVersion}; this version reads up to {BimGoFormat.FORMAT_VERSION}). Please update BimGo.");
                }

                ModelDto model = ReadJson<ModelDto>(zip, BimGoFormat.ENTRY_MODEL, required: true);
                ElementsDto elements = ReadElements(zip, out bool[] legacyTemplates);
                bool hasLegacyTemplates = legacyTemplates.Any(x => x);
                ParametersDto parameters = ReadJson<ParametersDto>(zip, BimGoFormat.ENTRY_PARAMETERS, required: false);
                CommentDocument comments = ReadJson<CommentDocument>(zip, BimGoFormat.ENTRY_COMMENTS, required: false) ?? new CommentDocument();
                BookmarkDocument bookmarks = (ReadJson<BookmarkDocument>(zip, BimGoFormat.ENTRY_BOOKMARKS, required: false) ?? new BookmarkDocument()).Clean();
                SunSettings sun = ReadJson<SunSettings>(zip, BimGoFormat.ENTRY_SUN, required: false)?.Clean();
                VisibilitySettings visibility = ReadJson<VisibilitySettings>(zip, BimGoFormat.ENTRY_VISIBILITY, required: false)?.Clean();
                LightingDto lighting = ReadJson<LightingDto>(zip, BimGoFormat.ENTRY_LIGHTING, required: false);
                ReadIesTexts(zip, lighting); // Round X-D1
                LightProfileDocument lightProfiles = ReadOptionalJson<LightProfileDocument>(zip, BimGoFormat.ENTRY_LIGHT_PROFILES)?.Clean(); // Round X-D1
                MaterialsDto materials = ReadOptionalJson<MaterialsDto>(zip, BimGoFormat.ENTRY_MATERIALS);
                GridsDto grids = ReadOptionalJson<GridsDto>(zip, BimGoFormat.ENTRY_GRIDS); // grids round A
                RoomDataDto roomData = ReadOptionalJson<RoomDataDto>(zip, BimGoFormat.ENTRY_ROOMS); // Round Z-A
                MeasurementDocument measurements = ReadOptionalJson<MeasurementDocument>(zip, BimGoFormat.ENTRY_MEASUREMENTS)?.Clean(); // Round Y-A
                progress?.Step(0.1);
                progress?.ThrowIfCancelled();
                ReadGeometry(zip, out SceneVertex[] vertices, out uint[] indices, progress);
                progress?.ThrowIfCancelled();

                int oldVertexCount = vertices.Length;
                int[] vertexMap = null;
                if (hasLegacyTemplates)
                {
                    SanitizeLegacyTemplates(elements, legacyTemplates, parameters, lighting, model, ref vertices, ref indices,
                        out vertexMap);
                }

                MaterialData materialData = ReadMaterials(zip, materials, oldVertexCount, vertices.Length,
                    hasLegacyTemplates ? vertexMap : null);
                if (hasLegacyTemplates) { RemapEmissive(lighting, vertexMap); }
                SceneData scene = BuildScene(path, manifest, model, elements, parameters, vertices, indices, settings ?? new LaunchSettings(), lighting, materialData, grids, roomData);
                comments.Comments ??= new List<CommentRecord>();
                comments.Comments.RemoveAll(c => c == null || string.IsNullOrWhiteSpace(c.Text));
                foreach (CommentRecord comment in comments.Comments)
                {
                    // BCF pictures (optional entries; a missing one leaves the comment without)
                    if (!CommentSnapshots.IsValidName(comment.Snapshot)) { comment.Snapshot = null; comment.SnapshotOriginal = null; continue; }
                    comment.SnapshotData = ReadBytes(zip, comment.Snapshot);
                    if (comment.SnapshotData == null) { comment.Snapshot = null; comment.SnapshotOriginal = null; continue; }

                    // The picture before markup (review tools round; optional)
                    if (!CommentSnapshots.IsValidName(comment.SnapshotOriginal)) { comment.SnapshotOriginal = null; continue; }
                    comment.SnapshotOriginalData = ReadBytes(zip, comment.SnapshotOriginal);
                    if (comment.SnapshotOriginalData == null) { comment.SnapshotOriginal = null; }
                }

                Utilities.Log_Utils.Write($"Read {path}: {scene.Elements.Length} elements, {scene.TriangleCount} triangles, " +
                    $"{comments.Comments.Count} comments, {bookmarks.Bookmarks.Count} bookmarks (format {manifest.FormatVersion}).");

                return new BimGoDocument
                {
                    Scene = scene,
                    Comments = comments,
                    Bookmarks = bookmarks,
                    LightProfiles = lightProfiles,
                    Measurements = measurements,
                    Sun = sun,
                    Visibility = visibility,
                    CreatedUtc = manifest.CreatedUtc,
                    Kind = manifest.Kind,
                    Path = path,
                    ReadFormatVersion = manifest.FormatVersion,
                    Thumbnail = ReadThumbnail(zip),
                    Clashes = ReadBytes(zip, BimGoFormat.ENTRY_CLASHES)
                };
            }
            catch (Exception ex)
            {
                error = Describe(ex);
                Utilities.Log_Utils.Write($"Could not read {path}: {ex}");
                return null;
            }
        }

        #region Scene

        /// <summary>Reads element records and detects only the retired dedicated-library marker in legacy JSON.</summary>
        private static ElementsDto ReadElements(ZipArchive zip, out bool[] legacyTemplates)
        {
            ZipArchiveEntry entry = zip.GetEntry(BimGoFormat.ENTRY_ELEMENTS)
                ?? throw new InvalidDataException($"The file is incomplete ({BimGoFormat.ENTRY_ELEMENTS} is missing).");
            using Stream stream = entry.Open();
            using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            ElementsDto dto = document.RootElement.Deserialize<ElementsDto>(BimGoFormat.JSON_INDENTED)
                ?? throw new InvalidDataException($"The file is damaged ({BimGoFormat.ENTRY_ELEMENTS} is empty).");
            dto.Elements ??= new List<ElementDto>();
            legacyTemplates = new bool[dto.Elements?.Count ?? 0];
            JsonElement elements = default;
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("elements", StringComparison.OrdinalIgnoreCase)) { elements = property.Value; break; }
            }
            if (elements.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in elements.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.Object && IsLegacyTemplate(element))
                    {
                        if (index < legacyTemplates.Length) { legacyTemplates[index] = true; }
                    }
                    index++;
                }
            }
            return dto;
        }

        private static bool IsLegacyTemplate(JsonElement element)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if ((property.Name.Equals("library", StringComparison.OrdinalIgnoreCase)
                    || property.Name.Equals("isLibraryTemplate", StringComparison.OrdinalIgnoreCase))
                    && property.Value.ValueKind == JsonValueKind.True) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Removes old dedicated library-template records and compacts geometry and aligned payloads. The marker is
        /// intentionally transient: no legacy library model is loaded or written.
        /// </summary>
        private static void SanitizeLegacyTemplates(ElementsDto elements, bool[] legacyTemplates, ParametersDto parameters, LightingDto lighting,
            ModelDto model, ref SceneVertex[] vertices, ref uint[] indices, out int[] vertexMap)
        {
            List<ElementDto> source = elements.Elements;
            SceneVertex[] sourceVertices = vertices;
            uint[] sourceIndices = indices;
            int[] localElementMap = Enumerable.Repeat(-1, source.Count).ToArray();
            var kept = new List<ElementDto>(source.Count);
            var compactIndices = new List<uint>(sourceIndices.Length);
            var oldToNewVertex = Enumerable.Repeat(-1, sourceVertices.Length).ToArray();
            var compactVertices = new List<SceneVertex>(sourceVertices.Length);
            int[][] oldRows = parameters?.Rows;
            var newRows = oldRows == null ? null : new List<int[]>();

            for (int i = 0; i < source.Count; i++)
            {
                ElementDto dto = source[i] ?? new ElementDto();
                if (i < legacyTemplates.Length && legacyTemplates[i]) { continue; }
                localElementMap[i] = kept.Count;
                kept.Add(dto);
                if (newRows != null) { newRows.Add(i < oldRows.Length ? oldRows[i] : null); }
                RemapRange(dto, true);
                RemapRange(dto, false);
            }

            void RemapRange(ElementDto dto, bool opaque)
            {
                int[] range = opaque ? dto.Opaque : dto.Transparent;
                if (range == null || range.Length < 2) { return; }
                (int start, int count) = ValidRange(range, sourceIndices.Length);
                int newStart = compactIndices.Count;
                for (int n = start; n < start + count; n++)
                {
                    uint oldIndex = sourceIndices[n];
                    if (oldIndex >= (uint)sourceVertices.Length)
                    {
                        throw new InvalidDataException($"The file is damaged (a triangle index points past the end of the vertex list: {oldIndex} of {sourceVertices.Length}).");
                    }
                    if (oldToNewVertex[oldIndex] < 0)
                    {
                        oldToNewVertex[oldIndex] = compactVertices.Count;
                        compactVertices.Add(sourceVertices[oldIndex]);
                    }
                    compactIndices.Add((uint)oldToNewVertex[oldIndex]);
                }
                if (opaque) { dto.Opaque = count > 0 ? new[] { newStart, count } : null; }
                else { dto.Transparent = count > 0 ? new[] { newStart, count } : null; }
            }

            if (newRows != null) { parameters.Rows = newRows.ToArray(); }
            if (lighting?.Lights != null)
            {
                lighting.Lights = lighting.Lights.Where(light => light != null && light.Element >= 0 && light.Element < localElementMap.Length
                        && localElementMap[light.Element] >= 0)
                    .Select(light => { light.Element = localElementMap[light.Element]; return light; }).ToList();
            }
            elements.Elements = kept;
            vertexMap = oldToNewVertex;
            vertices = compactVertices.ToArray();
            indices = compactIndices.ToArray();

            if (model != null)
            {
                var bounds = Aabb.Empty;
                foreach (ElementDto dto in kept) { bounds.Include(dto.BoundsMin); bounds.Include(dto.BoundsMax); }
                if (bounds.IsValid) { model.BoundsMin = bounds.Min; model.BoundsMax = bounds.Max; }
            }
        }

        private static void RemapEmissive(LightingDto lighting, int[] vertexMap)
        {
            if (lighting?.Emissive == null) { return; }
            var colours = new uint[vertexMap.Length];
            foreach (long[] run in lighting.Emissive)
            {
                if (run == null || run.Length < 3 || run[0] < 0 || run[1] <= 0) { continue; }
                long end = Math.Min(vertexMap.Length, run[0] + run[1]);
                for (long old = run[0]; old < end; old++)
                {
                    int mapped = vertexMap[old];
                    if (mapped >= 0) { colours[mapped] = (uint)run[2]; }
                }
            }
            var compact = new List<long[]>();
            for (int i = 0; i < colours.Length;)
            {
                if (colours[i] == 0) { i++; continue; }
                int start = i++;
                while (i < colours.Length && colours[i] == colours[start]) { i++; }
                compact.Add(new long[] { start, i - start, colours[start] });
            }
            lighting.Emissive = compact;
        }

        private static SceneData BuildScene(string path, ManifestDto manifest, ModelDto model, ElementsDto elementsDto, ParametersDto parametersDto,
            SceneVertex[] vertices, uint[] indices, LaunchSettings settings, LightingDto lightingDto, MaterialData materials,
            GridsDto gridsDto = null, RoomDataDto roomDataDto = null)
        {
            IReadOnlyList<CategoryDef> catalog = CategoryCatalog.All;
            int genericIndex = CategoryCatalog.Find(CategoryCatalog.KEY_GENERIC)?.Index ?? 0;

            // Map the file's categories onto this build's catalog (by key)
            List<CategoryDto> fileCategories = model.Categories ?? new List<CategoryDto>();
            int[] categoryMap = new int[fileCategories.Count];
            bool[] loaded = new bool[catalog.Count];
            int[] counts = new int[catalog.Count];
            for (int i = 0; i < fileCategories.Count; i++)
            {
                CategoryDef def = CategoryCatalog.Find(fileCategories[i]?.Key);
                if (def == null && fileCategories[i] != null)
                {
                    Utilities.Log_Utils.Write($"Unknown category '{fileCategories[i].Key}' in file; shown as generic models.");
                }
                categoryMap[i] = def?.Index ?? genericIndex;
                if (fileCategories[i]?.Loaded == true) { loaded[categoryMap[i]] = true; }
            }

            // Links: renumbered 1..n in file order (element / room link numbers outside that range read as host)
            LinkInfo[] links = (model.Links ?? new List<LinkInfo>()).Where(l => l != null).ToArray();
            for (int i = 0; i < links.Length; i++) { links[i].Index = i + 1; }

            // Elements (index ranges validated against the geometry)
            List<ElementDto> list = elementsDto.Elements ?? new List<ElementDto>();
            var records = new ElementRecord[list.Count];
            for (int e = 0; e < list.Count; e++)
            {
                ElementDto dto = list[e] ?? new ElementDto();
                int category = (uint)dto.Category < (uint)categoryMap.Length ? categoryMap[dto.Category] : genericIndex;
                (int opaqueStart, int opaqueCount) = ValidRange(dto.Opaque, indices.Length);
                (int transparentStart, int transparentCount) = ValidRange(dto.Transparent, indices.Length);

                records[e] = new ElementRecord
                {
                    ElementId = dto.Id,
                    UniqueId = dto.UniqueId ?? string.Empty,
                    IfcGuid = IfcGuid.IsValid(dto.IfcGuid) ? dto.IfcGuid : string.Empty,
                    HostId = dto.HostId,
                    Name = dto.Name ?? "(unnamed)",
                    CategoryName = dto.CategoryName ?? catalog[category].Label,
                    FamilyType = dto.FamilyType ?? "—",
                    LevelName = dto.Level ?? "—",
                    CategoryIndex = category,
                    OpaqueStart = opaqueStart,
                    OpaqueCount = opaqueCount,
                    TransparentStart = transparentStart,
                    TransparentCount = transparentCount,
                    Bounds = new Aabb(dto.BoundsMin, dto.BoundsMax),
                    IsProxy = dto.Proxy,
                    Phase = BimGoFormat.ParsePhaseRole(dto.Phase),
                    Link = ValidLink(dto.Link, links.Length)
                };
                counts[category]++;
                loaded[category] = true;
            }

            // Indices must point at real vertices
            uint vertexCount = (uint)vertices.Length;
            for (int i = 0; i < indices.Length; i++)
            {
                if (indices[i] >= vertexCount) { throw new InvalidDataException("The geometry is damaged (index out of range)."); }
            }

            // Levels, rooms, spawn
            LevelInfo[] levels = (model.Levels ?? new List<LevelDto>())
                .Where(l => l != null)
                .Select(l => new LevelInfo(l.Name ?? "Level", l.Elevation, l.Storey != false))
                .OrderBy(l => l.Elevation)
                .ToArray();

            var rooms = new List<RoomInfo>();
            List<RoomDto> roomDtos = model.Rooms ?? new List<RoomDto>();
            var roomPools = new RoomDataFiles.Pools(roomDataDto); // Round Z-A: rooms.json (rows aligned with model.json's rooms)
            for (int r = 0; r < roomDtos.Count; r++)
            {
                RoomDto room = roomDtos[r];
                if (room?.Loops == null) { continue; }
                var loops = new List<Vector2[]>();
                var min = new Vector2(float.MaxValue);
                var max = new Vector2(float.MinValue);
                foreach (float[] flat in room.Loops)
                {
                    if (flat == null || flat.Length < 6) { continue; }
                    var loop = new Vector2[flat.Length / 2];
                    for (int i = 0; i < loop.Length; i++)
                    {
                        loop[i] = new Vector2(flat[i * 2], flat[i * 2 + 1]);
                        min = Vector2.Min(min, loop[i]);
                        max = Vector2.Max(max, loop[i]);
                    }
                    loops.Add(loop);
                }
                if (loops.Count == 0) { continue; }
                rooms.Add(new RoomInfo
                {
                    Number = room.Number ?? "—",
                    Name = room.Name ?? "Room",
                    Loops = loops.ToArray(),
                    Min = min,
                    Max = max,
                    BottomZ = room.BottomZ,
                    TopZ = room.TopZ,
                    Link = ValidLink(room.Link, links.Length),
                    UniqueId = string.IsNullOrWhiteSpace(room.UniqueId) ? null : room.UniqueId,
                    ElementId = room.Id ?? -1,
                    LevelName = string.IsNullOrWhiteSpace(room.Level) ? null : room.Level,
                    Area = room.Area is float area && BimGo.NumericCompat.IsFinite(area) && area > 0f ? area : float.NaN,
                    Parameters = roomPools.Row(r)
                });
            }

            SpawnInfo spawn = model.Spawn == null ? null : new SpawnInfo
            {
                Eye = model.Spawn.Eye,
                Yaw = model.Spawn.Yaw,
                Pitch = model.Spawn.Pitch,
                Source = model.Spawn.Source ?? "saved view"
            };

            Aabb bounds = new(model.BoundsMin, model.BoundsMax);
            if (!bounds.IsValid)
            {
                bounds = Aabb.Empty;
                foreach (ElementRecord record in records) { bounds.Include(record.Bounds); }
                if (!bounds.IsValid) { bounds = new Aabb(new Vector3(-10, -10, 0), new Vector3(10, 10, 3)); }
            }

            ExtractionDto extraction = manifest.Extraction ?? new ExtractionDto();
            return new SceneData
            {
                Vertices = vertices,
                Indices = indices,
                Elements = records,
                Levels = levels,
                Grids = GridFiles.FromDto(gridsDto, links.Length),
                Rooms = rooms.ToArray(),
                Links = links,
                PhaseId = model.PhaseId,
                PhaseName = model.PhaseName,
                ExistingPhaseId = model.ExistingPhaseId,
                ExistingPhaseName = model.ExistingPhaseName,
                PhaseNote = model.PhaseNote,
                Spawn = spawn,
                Bounds = bounds,
                OriginOffset = model.OriginOffset,
                ModelTitle = string.IsNullOrWhiteSpace(manifest.Title) ? System.IO.Path.GetFileNameWithoutExtension(path) : manifest.Title,
                CommentsPath = manifest.Kind == FileKinds.SNAPSHOT ? manifest.CommentsSidecar : null,
                Provenance = manifest.Provenance ?? new ModelProvenance(),
                Site = model.Site ?? new SiteInfo(),
                Parameters = BuildParameters(parametersDto, records.Length),
                Lighting = BuildLighting(lightingDto, vertices.Length, records.Length),
                Materials = materials ?? MaterialData.Empty,
                CategoryLoaded = loaded,
                CategoryElementCounts = counts,
                Settings = settings,
                SourceView = extraction.ActiveView,
                ProxyCount = extraction.ProxyCount,
                SkippedCount = extraction.SkippedCount,
                ExtractionTime = TimeSpan.FromSeconds(Math.Max(0, extraction.ExtractionSeconds))
            };
        }

        /// <summary>
        /// A link number from the file, or 0 (host) when absent or out of range.
        /// </summary>
        private static int ValidLink(int? link, int linkCount) => link is int n && n > 0 && n <= linkCount ? n : 0;

        /// <summary>
        /// A [start, count] pair clamped to the index buffer (and to whole triangles); empty if invalid.
        /// </summary>
        private static (int Start, int Count) ValidRange(int[] range, int indexCount)
        {
            if (range == null || range.Length < 2) { return (0, 0); }
            int start = range[0], count = range[1];
            if (start < 0 || count <= 0 || start > indexCount || (long)start + count > indexCount) { return (0, 0); }
            return (start, count - count % 3);
        }

        /// <summary>
        /// The optional lighting entry, validated: runs inside the vertex array, in order and not overlapping; lights on
        /// real elements with finite values. Anything damaged is dropped (lighting is decoration, never worth a failed load).
        /// </summary>
        private static LightingData BuildLighting(LightingDto dto, int vertexCount, int elementCount)
        {
            if (dto == null) { return LightingData.Empty; }

            var runs = new List<EmissiveRun>();
            long next = 0;
            foreach (long[] run in dto.Emissive ?? new List<long[]>())
            {
                if (run == null || run.Length < 3) { continue; }
                long start = run[0], count = run[1];
                if (start < next || count <= 0 || start + count > vertexCount || run[2] < 0 || run[2] > uint.MaxValue) { continue; }
                runs.Add(new EmissiveRun((int)start, (int)count, (uint)run[2]));
                next = start + count;
            }

            // Round X-D1: the photometric files (by hash, with their names)
            var files = new Dictionary<string, LightIesFile>(StringComparer.Ordinal);
            foreach (LightIesDto ies in dto.Ies ?? new List<LightIesDto>())
            {
                if (ies == null || dto.IesTexts == null || !dto.IesTexts.TryGetValue(ies.Hash ?? string.Empty, out string text) || files.ContainsKey(ies.Hash)) { continue; }
                files[ies.Hash] = new LightIesFile(ies.Hash, string.IsNullOrWhiteSpace(ies.Name) ? ies.Hash + ".ies" : ies.Name, text);
            }

            var lights = new List<LightSource>();
            foreach (LightDto light in dto.Lights ?? new List<LightDto>())
            {
                if (light == null || light.Element < 0 || light.Element >= elementCount) { continue; }
                Vector3 p = light.Position;
                if (!BimGo.NumericCompat.IsFinite(p.X) || !BimGo.NumericCompat.IsFinite(p.Y) || !BimGo.NumericCompat.IsFinite(p.Z)) { continue; }
                lights.Add(new LightSource
                {
                    Element = light.Element,
                    Position = p,
                    Lumens = BimGo.NumericCompat.IsFinite(light.Lumens) ? BimGo.NumericCompat.Clamp(light.Lumens, 10f, 100000f) : 1000f,
                    Kelvin = BimGo.NumericCompat.IsFinite(light.Kelvin) ? BimGo.NumericCompat.Clamp(light.Kelvin, 1000f, 15000f) : 3500f,
                    Downward = BimGo.NumericCompat.IsFinite(light.Downward) ? BimGo.NumericCompat.Clamp(light.Downward, 0f, 1f) : 0.7f,
                    Estimated = light.Estimated,
                    Ies = files.ContainsKey(light.Ies ?? string.Empty) ? light.Ies : null, // Round X-D1
                    Aim = UnitOr(light.Aim, -Vector3.UnitZ),
                    Across = UnitOr(light.Across, Vector3.UnitX),
                    Distribution = LightProfiles.IsGeneratedKey(light.Distribution) ? light.Distribution : null // Round Y-C1
                });
            }

            return runs.Count == 0 && lights.Count == 0
                ? LightingData.Empty
                : new LightingData { Emissive = runs.ToArray(), Lights = lights.ToArray(), IesFiles = files.Values.ToArray() };

            static Vector3 UnitOr(Vector3? v, Vector3 fallback)
            {
                if (v == null) { return fallback; }
                Vector3 value = v.Value;
                float length = value.Length();
                return BimGo.NumericCompat.IsFinite(length) && length > 1e-4f ? value / length : fallback;
            }
        }

        /// <summary>
        /// Round X-D1: the photometric files lighting.json names (<c>ies/&lt;hash&gt;.ies</c>), into <see cref="LightingDto.IesTexts"/>;
        /// missing, oversized or misnamed ones are left out (their fixtures fall back to the lobe).
        /// </summary>
        private static void ReadIesTexts(ZipArchive zip, LightingDto dto)
        {
            if (dto?.Ies == null) { return; }
            dto.IesTexts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (LightIesDto ies in dto.Ies)
            {
                if (ies == null || !LightProfiles.IsSafeHash(ies.Hash) || dto.IesTexts.ContainsKey(ies.Hash)) { continue; }
                byte[] bytes = ReadBytes(zip, BimGoFormat.IES_FOLDER + ies.Hash + ".ies");
                if (bytes == null || bytes.Length > LightProfile.MAX_IES_BYTES) { continue; }
                dto.IesTexts[ies.Hash] = System.Text.Encoding.UTF8.GetString(bytes);
            }
        }

        /// <summary>
        /// The optional material table, per-vertex streams and images, validated: the streams must match the vertex
        /// count (else everything is dropped), indices past the table read as no material, and a texture whose image
        /// entry is missing reads as missing. Never throws: materials are decoration, never worth a failed load.
        /// </summary>
        private static MaterialData ReadMaterials(ZipArchive zip, MaterialsDto dto, int sourceVertexCount, int vertexCount, int[] vertexMap)
        {
            if (dto?.Materials == null || dto.Materials.Count == 0) { return MaterialData.Empty; }
            try
            {
                SceneMaterial[] table = dto.Materials
                    .Take(MaterialData.MAX_MATERIALS)
                    .Select(m => (m ?? new SceneMaterial()).Clean())
                    .ToArray();

                ZipArchiveEntry entry = zip.GetEntry(BimGoFormat.ENTRY_MATERIAL_STREAMS);
                if (entry == null) { return MaterialData.Empty; }
                ushort[] indices;
                Vector2[] uvs = Array.Empty<Vector2>();
                using (Stream stream = entry.Open())
                using (var header = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    if (header.ReadUInt32() != BimGoFormat.MATERIAL_MAGIC) { throw new InvalidDataException("bad material.bin header"); }
                    if (header.ReadInt32() > BimGoFormat.MATERIAL_VERSION) { throw new InvalidDataException("material.bin from a newer BimGo"); }
                    int count = header.ReadInt32();
                    int flags = header.ReadInt32();
                    if (count != sourceVertexCount) { throw new InvalidDataException($"material.bin has {count} vertices, the geometry {sourceVertexCount}"); }

                    ushort[] sourceIndices = new ushort[count];
                    stream.ReadExactly(MemoryMarshal.AsBytes(sourceIndices.AsSpan()));
                    indices = vertexMap == null ? sourceIndices : new ushort[vertexCount];
                    if (vertexMap != null)
                    {
                        for (int i = 0; i < vertexMap.Length; i++) { if (vertexMap[i] >= 0) { indices[vertexMap[i]] = sourceIndices[i]; } }
                    }
                    if ((flags & 1) != 0)
                    {
                        Vector2[] sourceUvs = new Vector2[count];
                        stream.ReadExactly(MemoryMarshal.AsBytes(sourceUvs.AsSpan()));
                        uvs = vertexMap == null ? sourceUvs : new Vector2[vertexCount];
                        if (vertexMap != null)
                        {
                            for (int i = 0; i < vertexMap.Length; i++) { if (vertexMap[i] >= 0) { uvs[vertexMap[i]] = sourceUvs[i]; } }
                        }
                        for (int i = 0; i < uvs.Length; i++)
                        {
                            if (!BimGo.NumericCompat.IsFinite(uvs[i].X) || !BimGo.NumericCompat.IsFinite(uvs[i].Y)) { uvs[i] = Vector2.Zero; }
                        }
                    }
                }
                for (int i = 0; i < indices.Length; i++)
                {
                    if (indices[i] >= table.Length) { indices[i] = MaterialData.NONE; }
                }

                // Images: only referenced entries under textures/, each read once
                var textures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                foreach (SceneMaterial material in table)
                {
                    if (material.Texture == null) { continue; }
                    if (!textures.ContainsKey(material.Texture))
                    {
                        byte[] bytes = material.Texture.StartsWith(BimGoFormat.TEXTURE_FOLDER, StringComparison.Ordinal)
                            ? ReadBytes(zip, material.Texture)
                            : null;
                        if (bytes != null) { textures[material.Texture] = bytes; }
                    }
                    if (!textures.ContainsKey(material.Texture))
                    {
                        material.Texture = null;
                        if (material.TextureState == TextureState.Embedded) { material.TextureState = TextureState.Missing; }
                    }
                }

                return new MaterialData
                {
                    Materials = table,
                    VertexMaterial = indices,
                    VertexUv = uvs,
                    Textures = textures,
                    TextureMaxSize = MaterialData.NearestTextureSize(dto.TextureMaxSize)
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Utilities.Log_Utils.Write($"Materials ignored (damaged): {ex.Message}");
                return MaterialData.Empty;
            }
        }

        /// <summary>An entry's bytes (capped at 64 MB), or null if absent or unreadable.</summary>
        private static byte[] ReadBytes(ZipArchive zip, string name)
        {
            try
            {
                ZipArchiveEntry entry = zip.GetEntry(name);
                if (entry == null || entry.Length <= 0 || entry.Length > 64L * 1024 * 1024) { return null; }
                byte[] bytes = new byte[entry.Length];
                using Stream stream = entry.Open();
                stream.ReadExactly(bytes);
                return bytes;
            }
            catch (Exception ex)
            {
                Utilities.Log_Utils.Write($"Texture {name} unreadable: {ex.Message}");
                return null;
            }
        }

        private static ParameterTable BuildParameters(ParametersDto dto, int elementCount)
        {
            if (dto?.Names == null || dto.Names.Length == 0) { return ParameterTable.Empty; }
            int[][] rows = new int[elementCount][];
            if (dto.Rows != null)
            {
                Array.Copy(dto.Rows, rows, Math.Min(dto.Rows.Length, elementCount));
            }
            return new ParameterTable(dto.Names, dto.Values ?? Array.Empty<string>(), rows);
        }

        #endregion

        #region Entries

        private static void ReadGeometry(ZipArchive zip, out SceneVertex[] vertices, out uint[] indices, Utilities.OperationProgress progress)
        {
            ZipArchiveEntry entry = zip.GetEntry(BimGoFormat.ENTRY_GEOMETRY) ?? throw new InvalidDataException("The file has no geometry.");
            using Stream stream = entry.Open();
            using var header = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);

            if (header.ReadUInt32() != BimGoFormat.GEOMETRY_MAGIC) { throw new InvalidDataException("The geometry is damaged (bad header)."); }
            int version = header.ReadInt32();
            if (version > BimGoFormat.GEOMETRY_VERSION) { throw new InvalidDataException("The geometry was written by a newer BimGo."); }
            int vertexSize = header.ReadInt32();
            int vertexCount = header.ReadInt32();
            int indexCount = header.ReadInt32();
            header.ReadInt32(); // reserved

            if (vertexSize != SceneVertex.SIZE) { throw new InvalidDataException($"Unsupported vertex layout ({vertexSize} bytes)."); }
            if (vertexCount < 0 || indexCount < 0 || indexCount % 3 != 0) { throw new InvalidDataException("The geometry is damaged (bad counts)."); }

            vertices = new SceneVertex[vertexCount];
            indices = new uint[indexCount];
            // Geometry is most of the work: it fills the bar from 10 % to 92 %
            long total = (long)vertexCount * SceneVertex.SIZE + (long)indexCount * sizeof(uint);
            long done = 0;
            ReadChunked(stream, MemoryMarshal.AsBytes(vertices.AsSpan()), progress, ref done, total);
            ReadChunked(stream, MemoryMarshal.AsBytes(indices.AsSpan()), progress, ref done, total);
        }

        /// <summary>
        /// Fills a span from a stream (deflate streams return partial reads).
        /// </summary>
        private static void ReadChunked(Stream stream, Span<byte> bytes, Utilities.OperationProgress progress, ref long done, long total)
        {
            const int CHUNK = 1 << 20;
            while (bytes.Length > 0)
            {
                int length = Math.Min(CHUNK, bytes.Length);
                stream.ReadExactly(bytes[..length]);
                bytes = bytes[length..];
                done += length;
                if (progress != null)
                {
                    progress.Step(0.1 + 0.82 * (total <= 0 ? 1.0 : (double)done / total));
                    progress.ThrowIfCancelled();
                }
            }
        }

        /// <summary>
        /// An optional entry that must never fail the load (damaged JSON reads as absent, and is logged).
        /// </summary>
        private static T ReadOptionalJson<T>(ZipArchive zip, string name) where T : class
        {
            try { return ReadJson<T>(zip, name, required: false); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException)
            {
                Utilities.Log_Utils.Write($"{name} ignored (damaged): {ex.Message}");
                return null;
            }
        }

        private static T ReadJson<T>(ZipArchive zip, string name, bool required) where T : class
        {
            ZipArchiveEntry entry = zip.GetEntry(name);
            if (entry == null)
            {
                if (required) { throw new InvalidDataException($"The file is incomplete ({name} is missing)."); }
                return null;
            }

            using Stream stream = entry.Open();
            T value = JsonSerializer.Deserialize<T>(stream, BimGoFormat.JSON_INDENTED);
            if (value == null && required) { throw new InvalidDataException($"The file is damaged ({name} is empty)."); }
            return value;
        }

        /// <summary>
        /// A user-facing reason for a read failure.
        /// </summary>
        private static string Describe(Exception ex) => ex switch
        {
            OperationCanceledException => "Cancelled.",
            InvalidDataException => ex.Message,
            FileNotFoundException => "The file does not exist.",
            DirectoryNotFoundException => "The folder does not exist.",
            UnauthorizedAccessException => "Access to the file was denied.",
            JsonException => "The file is damaged (unreadable data).",
            EndOfStreamException => "The file is damaged (it ends early).",
            IOException io when io.HResult == unchecked((int)0x80070020) => "The file is open in another program.",
            _ => ex.Message
        };

        #endregion
    }
}
