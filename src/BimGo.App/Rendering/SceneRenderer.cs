using System.Numerics;
using System.Runtime.InteropServices;
using BimGo.Native;
using BimGo.Physics;
using BimGo.Scene;

// The class belongs to the Rendering namespace
namespace BimGo.Rendering
{
    /// <summary>
    /// Per-pass parameters for the scene shader.
    /// </summary>
    internal struct SceneDrawParams
    {
        /// <summary>View-projection matrix.</summary>
        public Matrix4x4 ViewProjection;

        /// <summary>Frustum planes for chunk culling.</summary>
        public Vector4[] Planes;

        /// <summary>Round Y-D1: the main view: skip the chunks the occlusion queries hid (see <see cref="SceneRenderer.BeginOcclusionFrame"/>).</summary>
        public bool Occlusion;

        /// <summary>Eye position (fog, lighting).</summary>
        public Vector3 Eye;

        /// <summary>Greyscale colours.</summary>
        public bool Whitecard;

        /// <summary>Top-down plan shading (minimap).</summary>
        public bool Plan;

        /// <summary>Visible Z range (minimap cut); use a huge range otherwise.</summary>
        public Vector2 ClipZ;

        /// <summary>Fog density (0 = none).</summary>
        public float FogDensity;

        /// <summary>Realistic colours: render colours and textures (when the snapshot has materials).</summary>
        public bool Realistic;

        /// <summary>How Revit's tint is drawn (Realistic mode only).</summary>
        public TintMode Tint;

        /// <summary>Apply the section cut (<see cref="SceneRenderer.SetSection"/>): the player's view and highlights only.</summary>
        public bool Section;
    }

    /// <summary>
    /// Owns the static scene buffers and draws batches, ground and highlights with one fixed directional light plus
    /// ambient (no shadows).
    /// Ambient occlusion (when on) uses a half-resolution geometry pre-pass drawn here and processed by
    /// <see cref="ScreenEffects"/>.
    /// </summary>
    internal sealed unsafe partial class SceneRenderer : IDisposable
    {
        #region Fields

        /// <summary>Background (clear) and fog colour.</summary>
        public static readonly Vector3 FOG_COLOUR = new(0.80f, 0.85f, 0.89f);

        private static readonly Vector3 LIGHT_DIR = Vector3.Normalize(new Vector3(0.35f, 0.22f, 0.91f));

        private ShaderProgram _sceneProgram, _groundProgram, _occlusionProgram;
        private ShaderProgram _geometryProgram, _groundGeometryProgram;
        private SceneUniforms _sceneUniforms;
        private AoUniforms _sceneAo, _groundAo;
        private GeometryUniforms _geometryUniforms, _groundGeometryUniforms;
        private int _groundGeometryCenter, _groundGeometryHalf;
        private int _groundViewProj, _groundCenter, _groundHalf, _groundEye, _groundFog, _occlusionViewProj, _occlusionModel;

        // Ambient occlusion
        private readonly ScreenEffects _effects = new();
        private bool _aoActive;
        private Vector3 _aoForward = Vector3.UnitX;

        // Realistic mode: per-vertex material index (attribute 4) and surface coordinates (attribute 5), the material
        // table and texture arrays; only when the snapshot was extracted with materials
        private uint _materialVbo, _uvVbo;
        private readonly MaterialTextures _materials = new();

        /// <summary>True if the snapshot has materials and they loaded (the Realistic mode can be shown).</summary>
        public bool HasMaterials => _materialVbo != 0 && _materials.Ready;

        /// <summary>Why some or all textures couldn't be shown (once, after <see cref="Initialise"/>), or null.</summary>
        public string MaterialWarning { get; private set; }

        /// <summary>The material textures (counts and memory for the HUD and log).</summary>
        public MaterialTextures Materials => _materials;

        private uint _vao, _vbo, _ibo, _emptyVao;

        private SceneData _scene;

        private SceneBatches _batches;
        private int[] _drawCounts = Array.Empty<int>();
        private nint[] _drawOffsets = Array.Empty<nint>();

        // Hidden elements: their index ranges are overwritten with degenerate triangles (scratch reused)
        private uint[] _degenerate = Array.Empty<uint>();


        /// <summary>Chunks drawn last frame (stats).</summary>
        public int ChunksDrawn { get; private set; }

        /// <summary>
        /// Clash view (Round C-B): when above 0, scene passes draw as faint grey glass of this opacity (colour-override
        /// draws, the clash pair, are never ghosted). 0 = normal.
        /// </summary>
        public float GhostAlpha { get; set; }

        /// <summary>Half-size of the ground plane quad (m).</summary>
        private const float GROUND_HALF = 2500f;

        #endregion

        /// <summary>
        /// Uniform locations of the ambient occlusion block shared by the scene and ground shaders.
        /// </summary>
        private struct AoUniforms
        {
            public int On, Forward, Scale;

            public static AoUniforms From(ShaderProgram p)
            {
                // The sampler reads a fixed texture unit (set once)
                p.Use();
                Gl.Uniform1(p.Uniform("uAoMap"), ScreenEffects.AO_UNIT);
                return new AoUniforms
                {
                    On = p.Uniform("uAoOn"),
                    Forward = p.Uniform("uAoForward"),
                    Scale = p.Uniform("uAoScale")
                };
            }
        }

        /// <summary>
        /// Uniform locations of a geometry pre-pass program.
        /// </summary>
        private struct GeometryUniforms
        {
            public int ViewProj, Model, Eye, Right, Up, Forward, ClipCount, ClipPlanes, ProfilePass;

            public static GeometryUniforms From(ShaderProgram p) => new()
            {
                ProfilePass = p.Uniform("uProfilePass"),
                ClipCount = p.Uniform("uClipCount"),
                ClipPlanes = p.Uniform("uClipPlanes"),
                ViewProj = p.Uniform("uViewProj"),
                Model = p.Uniform("uModel"),
                Eye = p.Uniform("uEye"),
                Right = p.Uniform("uRight"),
                Up = p.Uniform("uUp"),
                Forward = p.Uniform("uForward")
            };
        }

        /// <summary>
        /// Uniform locations of a scene-shaded program.
        /// </summary>
        private struct SceneUniforms
        {
            public int ViewProj, Model, Eye, LightDir, FogColor, FogDensity, Whitecard, Plan, ClipZ, Override, Ghost;
            public int Realistic, TintMode;
            public int ClipCount, ClipPlanes;
            public int ProfilePass, ProfileDetail;

            public static SceneUniforms From(ShaderProgram p)
            {
                // The material samplers read fixed texture units (set once, even without materials: every sampler
                // of the program needs a unit of its own type)
                p.Use();
                Gl.Uniform1(p.Uniform("uMaterialTable"), MaterialTextures.TABLE_UNIT);
                for (int b = 0; b < MaterialTextures.BUCKETS.Length; b++)
                {
                    Gl.Uniform1(p.Uniform($"uTex{b}"), MaterialTextures.BUCKET_UNIT + b);
                }
                Gl.Uniform1(p.Uniform("uProfileTex"), PROFILE_UNIT); // colour round A
                return Locations(p);
            }

            private static SceneUniforms Locations(ShaderProgram p) => new()
            {
                ViewProj = p.Uniform("uViewProj"),
                Model = p.Uniform("uModel"),
                Eye = p.Uniform("uEye"),
                LightDir = p.Uniform("uLightDir"),
                FogColor = p.Uniform("uFogColor"),
                FogDensity = p.Uniform("uFogDensity"),
                Whitecard = p.Uniform("uWhitecard"),
                Plan = p.Uniform("uPlan"),
                ClipZ = p.Uniform("uClipZ"),
                Override = p.Uniform("uOverride"),
                Ghost = p.Uniform("uGhost"),
                Realistic = p.Uniform("uRealistic"),
                TintMode = p.Uniform("uTintMode"),
                ClipCount = p.Uniform("uClipCount"),
                ClipPlanes = p.Uniform("uClipPlanes"),
                ProfilePass = p.Uniform("uProfilePass"),
                ProfileDetail = p.Uniform("uProfileDetail")
            };
        }

        #region Setup

        /// <summary>
        /// Creates programs and uploads the static scene.
        /// </summary>
        /// <param name="scene">The snapshot.</param>
        /// <param name="batches">The re-ordered batches.</param>
        public void Initialise(SceneData scene, SceneBatches batches)
        {
            _batches = batches;
            _scene = scene;

            _sceneProgram = ShaderProgram.Create("scene", Shaders.SCENE_VS, Shaders.SCENE_FS);
            _groundProgram = ShaderProgram.Create("ground", Shaders.GROUND_VS, Shaders.GROUND_FS);
            _occlusionProgram = ShaderProgram.Create("occlusion", Shaders.OCCLUSION_VS, Shaders.OCCLUSION_FS);
            _geometryProgram = ShaderProgram.Create("ao geometry", Shaders.SCENE_VS, Shaders.GEOMETRY_FS);
            _groundGeometryProgram = ShaderProgram.Create("ao ground geometry", Shaders.GROUND_VS, Shaders.GEOMETRY_GROUND_FS);

            _sceneUniforms = SceneUniforms.From(_sceneProgram);
            _sceneAo = AoUniforms.From(_sceneProgram);
            _groundAo = AoUniforms.From(_groundProgram);
            _geometryUniforms = GeometryUniforms.From(_geometryProgram);
            _geometryProgram.Use();
            Gl.Uniform1(_geometryProgram.Uniform("uProfileTex"), PROFILE_UNIT); // colour round A (its own unit, as every sampler)
            _groundGeometryUniforms = GeometryUniforms.From(_groundGeometryProgram);
            _groundGeometryCenter = _groundGeometryProgram.Uniform("uCenter");
            _groundGeometryHalf = _groundGeometryProgram.Uniform("uHalf");
            _occlusionViewProj = _occlusionProgram.Uniform("uViewProj");
            _occlusionModel = _occlusionProgram.Uniform("uModel");
            Gl.UseProgram(0);
            _groundViewProj = _groundProgram.Uniform("uViewProj");
            _groundCenter = _groundProgram.Uniform("uCenter");
            _groundHalf = _groundProgram.Uniform("uHalf");
            _groundEye = _groundProgram.Uniform("uEye");
            _groundFog = _groundProgram.Uniform("uFogColor");

            // Static geometry
            _vao = Gl.GenVertexArray();
            Gl.BindVertexArray(_vao);

            _vbo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ARRAY_BUFFER, _vbo);
            fixed (SceneVertex* v = scene.Vertices)
            {
                Gl.BufferData(Gl.ARRAY_BUFFER, (nint)scene.Vertices.Length * SceneVertex.SIZE, v, Gl.STATIC_DRAW);
            }

            _ibo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ELEMENT_ARRAY_BUFFER, _ibo);
            fixed (uint* i = batches.Indices)
            {
                Gl.BufferData(Gl.ELEMENT_ARRAY_BUFFER, (nint)batches.Indices.Length * sizeof(uint), i, Gl.STATIC_DRAW);
            }

            SetVertexLayout();
            Gl.BindVertexArray(0);

            UploadMaterials(scene);

            int maxChunks = 1;
            foreach (RenderBatch batch in batches.Batches)
            {
                maxChunks = Math.Max(maxChunks, batch.ChunkCount);
            }
            _drawCounts = new int[maxChunks];
            _drawOffsets = new nint[maxChunks];

            _emptyVao = Gl.GenVertexArray();
            InitialiseSection();
            _effects.Initialise();
        }

        /// <summary>
        /// Realistic mode: the per-vertex material index (ushort → float, attribute 4) and surface coordinates (float2,
        /// attribute 5) on the scene VAO, then the material table and texture arrays. Skipped when the snapshot has none.
        /// </summary>
        private void UploadMaterials(SceneData scene)
        {
            MaterialData materials = scene.Materials;
            if (materials == null || materials.IsEmpty || materials.VertexMaterial.Length != scene.Vertices.Length) { return; }

            _materialVbo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ARRAY_BUFFER, _materialVbo);
            fixed (ushort* data = materials.VertexMaterial)
            {
                Gl.BufferData(Gl.ARRAY_BUFFER, (nint)materials.VertexMaterial.Length * sizeof(ushort), data, Gl.STATIC_DRAW);
            }
            Vector2[] uv = materials.VertexUv.Length == scene.Vertices.Length ? materials.VertexUv : new Vector2[scene.Vertices.Length];
            _uvVbo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ARRAY_BUFFER, _uvVbo);
            fixed (Vector2* data = uv)
            {
                Gl.BufferData(Gl.ARRAY_BUFFER, (nint)uv.Length * sizeof(Vector2), data, Gl.STATIC_DRAW);
            }

            Gl.BindVertexArray(_vao);
            Gl.BindBuffer(Gl.ARRAY_BUFFER, _materialVbo);
            Gl.EnableVertexAttribArray(4);
            Gl.VertexAttribPointer(4, 1, Gl.UNSIGNED_SHORT, false, sizeof(ushort), 0);
            Gl.BindBuffer(Gl.ARRAY_BUFFER, _uvVbo);
            Gl.EnableVertexAttribArray(5);
            Gl.VertexAttribPointer(5, 2, Gl.FLOAT, false, sizeof(Vector2), 0);
            Gl.BindVertexArray(0);
            Gl.BindBuffer(Gl.ARRAY_BUFFER, 0);

            MaterialWarning = _materials.Initialise(materials, ProxyPack.Shared, AutoProxy);
        }

        /// <summary>
        /// Proxy suggestions for missing images in snapshots made before proxies existed (the "Proxy textures for
        /// missing images" setting). Set before <see cref="Initialise"/>.
        /// </summary>
        public bool AutoProxy { get; set; } = true;

        /// <summary>Proxies take the material's colour (see <see cref="MaterialTextures.ProxyMaterialColour"/>).</summary>
        public bool ProxyMaterialColour
        {
            get => _materials.ProxyMaterialColour;
            set => _materials.ProxyMaterialColour = value;
        }

        /// <summary>
        /// Rebuilds the material table and texture arrays from a changed material set (the Textures panel). The
        /// per-vertex streams are unchanged: surface coordinates don't depend on the material. GL thread.
        /// </summary>
        /// <returns>Null, or a short reason the textures couldn't all be shown.</returns>
        public string ReloadMaterials(MaterialData materials)
        {
            if (_materialVbo == 0 || materials == null || materials.IsEmpty) { return null; }
            MaterialWarning = _materials.Initialise(materials, ProxyPack.Shared, AutoProxy);
            return MaterialWarning;
        }

        /// <summary>
        /// Vertex attributes of <see cref="SceneVertex"/> for the bound VAO / VBO.
        /// </summary>
        private static void SetVertexLayout()
        {
            Gl.EnableVertexAttribArray(0);
            Gl.VertexAttribPointer(0, 3, Gl.FLOAT, false, SceneVertex.SIZE, 0);
            Gl.EnableVertexAttribArray(1);
            Gl.VertexAttribPointer(1, 3, Gl.FLOAT, false, SceneVertex.SIZE, 12);
            Gl.EnableVertexAttribArray(2);
            Gl.VertexAttribPointer(2, 4, Gl.UNSIGNED_BYTE, true, SceneVertex.SIZE, 24);
        }

        #endregion

        #region Element visibility and dynamic geometry

        /// <summary>
        /// Hides or restores an element in the static batches. Hiding overwrites its index ranges with
        /// degenerate triangles (zero raster cost) so the batch / chunk draw lists never change.
        /// </summary>
        /// <param name="element">Element index.</param>
        /// <param name="hidden">True to hide, false to restore.</param>
        public void SetElementHidden(int element, bool hidden)
        {
            ElementRange range = _batches.Ranges[element];
            // The element buffer binding is VAO state (core profile): bind the VAO, never unbind the buffer from it
            Gl.BindVertexArray(_vao);
            Upload(range.OpaqueStart, range.OpaqueCount);
            Upload(range.TransparentStart, range.TransparentCount);
            Gl.BindVertexArray(0);

            void Upload(int start, int count)
            {
                if (count <= 0) { return; }
                if (hidden)
                {
                    if (_degenerate.Length < count) { _degenerate = new uint[Math.Max(count, _degenerate.Length * 2)]; }
                    Array.Fill(_degenerate, _batches.Indices[start], 0, count);
                    fixed (uint* data = _degenerate)
                    {
                        Gl.BufferSubData(Gl.ELEMENT_ARRAY_BUFFER, (nint)start * sizeof(uint), (nint)count * sizeof(uint), data);
                    }
                }
                else
                {
                    fixed (uint* data = &_batches.Indices[start])
                    {
                        Gl.BufferSubData(Gl.ELEMENT_ARRAY_BUFFER, (nint)start * sizeof(uint), (nint)count * sizeof(uint), data);
                    }
                }
            }
        }

        #endregion

        #region Ambient occlusion

        /// <summary>
        /// Renders this frame's screen effects (call before binding the scene
        /// target): the opaque batches and ground into the half-resolution pre-pass with
        /// the player camera's culling, then the AO passes. With AO off the targets are freed.
        /// </summary>
        /// <param name="camera">The player camera (updated).</param>
        /// <param name="width">Scene target width in pixels.</param>
        /// <param name="height">Scene target height in pixels.</param>
        /// <param name="groupVisible">Per visibility group (category × model, <see cref="SceneBatches.GroupOf"/>).</param>
        /// <param name="groundZ">Ground plane elevation.</param>
        /// <param name="ao">Ambient occlusion wanted.</param>
        /// <returns>Null, or a reason the effects could not be shown (the caller switches them off).</returns>
        public string UpdateScreenEffects(FpsCamera camera, int width, int height, bool[] groupVisible, float groundZ,
            bool ao)
        {
            _aoActive = false;
            if (!ao)
            {
                _effects.Release();
                return null;
            }
            if (!_effects.Ensure(width, height))
            {
                _effects.Bind();
                return _effects.LastError;
            }

            Vector3 eye = camera.Position, forward = camera.Forward, right = camera.Right;
            Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));

            _effects.BeginGeometry();

            _geometryProgram.Use();
            ApplyGeometry(_geometryUniforms, camera.ViewProjection, eye, right, up, forward);
            ApplyClip(_geometryUniforms.ClipCount, _geometryUniforms.ClipPlanes, true);
            Gl.Uniform1(_geometryUniforms.ProfilePass, BindProfile(true) ? 1 : 0); // colour round A: ghosts don't occlude
            DrawBatches(camera.Planes, groupVisible, transparent: false, countStats: false, skip: OcclusionMask); // Y-D1: the main view's culling

            _groundGeometryProgram.Use();
            ApplyGeometry(_groundGeometryUniforms, camera.ViewProjection, eye, right, up, forward);
            Gl.Uniform3(_groundGeometryCenter, eye.X, eye.Y, groundZ);
            Gl.Uniform1(_groundGeometryHalf, GROUND_HALF);
            Gl.BindVertexArray(_emptyVao);
            Gl.DrawArrays(Gl.TRIANGLES, 0, 6);
            Gl.BindVertexArray(0);

            _effects.Compute(camera, ao);
            _aoForward = forward;
            _aoActive = ao;
            return null;

            static void ApplyGeometry(in GeometryUniforms u, in Matrix4x4 viewProjection, Vector3 eye, Vector3 right, Vector3 up, Vector3 forward)
            {
                Gl.UniformMatrix4(u.ViewProj, viewProjection);
                Gl.UniformMatrix4(u.Model, Matrix4x4.Identity);
                Gl.Uniform3(u.Eye, eye.X, eye.Y, eye.Z);
                Gl.Uniform3(u.Right, right.X, right.Y, right.Z);
                Gl.Uniform3(u.Up, up.X, up.Y, up.Z);
                Gl.Uniform3(u.Forward, forward.X, forward.Y, forward.Z);
            }
        }

        /// <summary>
        /// Switches AO off for this frame and frees its targets (after a failure).
        /// </summary>
        public void DisableScreenEffects()
        {
            _aoActive = false;
            _effects.Release();
        }

        /// <summary>
        /// Draws the next passes without AO, keeping its targets as they are (clash pictures, Round C-B2: an
        /// off-screen picture of another size would otherwise remake them twice a frame). The next
        /// <see cref="UpdateScreenEffects"/> turns them back on.
        /// </summary>
        public void SkipScreenEffects()
        {
            _aoActive = false;
        }

        /// <summary>
        /// Sets the AO block of the scene or ground program for one draw.
        /// </summary>
        /// <param name="u">The program's locations.</param>
        /// <param name="on">False for passes that never get AO (plan minimap, glass).</param>
        private void ApplyAo(in AoUniforms u, bool on)
        {
            on &= _aoActive;
            Gl.Uniform1(u.On, on ? 1 : 0);
            if (!on) { return; }
            Vector3 forward = _aoForward;
            Vector2 scale = _effects.Scale;
            Gl.Uniform3(u.Forward, forward.X, forward.Y, forward.Z);
            Gl.Uniform2(u.Scale, scale.X, scale.Y);
        }

        #endregion

        #region Drawing

        /// <summary>
        /// Draws the infinite-looking ground plane.
        /// </summary>
        public void DrawGround(FpsCamera camera, float groundZ) => DrawGround(camera.ViewProjection, camera.Position, groundZ);

        /// <summary>
        /// Draws the ground plane for any view.
        /// </summary>
        private void DrawGround(in Matrix4x4 viewProjection, Vector3 eye, float groundZ)
        {
            _groundProgram.Use();
            Gl.UniformMatrix4(_groundViewProj, viewProjection);
            Gl.Uniform3(_groundCenter, eye.X, eye.Y, groundZ);
            Gl.Uniform1(_groundHalf, GROUND_HALF);
            Gl.Uniform3(_groundEye, eye.X, eye.Y, eye.Z);
            Gl.Uniform3(_groundFog, FOG_COLOUR.X, FOG_COLOUR.Y, FOG_COLOUR.Z);
            ApplyAo(_groundAo, on: true);
            Gl.BindVertexArray(_emptyVao);
            Gl.DrawArrays(Gl.TRIANGLES, 0, 6);
        }

        /// <summary>
        /// Draws all visible batches of one pass with frustum-culled chunks (one multi-draw per batch).
        /// </summary>
        /// <param name="p">Draw parameters.</param>
        /// <param name="groupVisible">Per visibility group (category × model, <see cref="SceneBatches.GroupOf"/>).</param>
        /// <param name="transparent">Which pass.</param>
        public void DrawStatic(in SceneDrawParams p, bool[] groupVisible, bool transparent)
        {
            if (!transparent && !p.Plan) { ResetDrawStats(); } // Y-D1: the minimap (plan) doesn't count

            _sceneProgram.Use();
            ApplyUniforms(_sceneUniforms, p, Vector4.Zero, ao: !transparent);
            DrawBatches(p.Planes, groupVisible, transparent, countStats: !p.Plan, skip: p.Occlusion ? OcclusionMask : null);
        }

        /// <summary>
        /// Multi-draws the visible chunks of every batch of one pass with the current program.
        /// </summary>
        /// <param name="skip">Round Y-D1: per chunk, leave it out (the main view's occlusion culling), or null.</param>
        private void DrawBatches(Vector4[] planes, bool[] groupVisible, bool transparent, bool countStats, bool[] skip = null)
        {
            Gl.BindVertexArray(_vao);

            RenderBatch[] batches = _batches.Batches;
            RenderChunk[] chunks = _batches.Chunks;

            fixed (int* counts = _drawCounts)
            fixed (nint* offsets = _drawOffsets)
            {
                for (int b = 0; b < batches.Length; b++)
                {
                    RenderBatch batch = batches[b];
                    if (batch.Transparent != transparent || !groupVisible[batch.Group]) { continue; }

                    int drawCount = 0;
                    int end = batch.ChunkStart + batch.ChunkCount;
                    for (int c = batch.ChunkStart; c < end; c++)
                    {
                        if (!FpsCamera.IsVisible(planes, chunks[c].Bounds)) { continue; }
                        if (countStats)
                        {
                            ChunksInView++;
                            TrianglesInView += chunks[c].IndexCount / 3; // Y-D1 r2: Auto decides on it
                        }
                        if (skip != null && skip[c])
                        {
                            if (countStats) { ChunksOccluded++; }
                            continue;
                        }
                        counts[drawCount] = chunks[c].IndexCount;
                        offsets[drawCount] = (nint)chunks[c].IndexStart * sizeof(uint);
                        if (countStats) { TrianglesDrawn += chunks[c].IndexCount / 3; }
                        drawCount++;
                    }

                    if (drawCount > 0)
                    {
                        Gl.MultiDrawElements(Gl.TRIANGLES, counts, Gl.UNSIGNED_INT, (void**)offsets, drawCount);
                        if (countStats)
                        {
                            ChunksDrawn += drawCount;
                            DrawCalls++;
                        }
                    }
                }
            }
            Gl.BindVertexArray(0);
        }

        /// <summary>
        /// Draws an element again with a colour override (scan highlight).
        /// </summary>
        public void DrawElementHighlight(in SceneDrawParams p, int elementIndex, Vector4 colour)
        {
            ElementRange range = _batches.Ranges[elementIndex];
            _sceneProgram.Use();
            ApplyUniforms(_sceneUniforms, p, colour, ao: true);
            Gl.BindVertexArray(_vao);
            if (range.OpaqueCount > 0) { Gl.DrawElements(Gl.TRIANGLES, range.OpaqueCount, Gl.UNSIGNED_INT, (nint)range.OpaqueStart * sizeof(uint)); }
            if (range.TransparentCount > 0) { Gl.DrawElements(Gl.TRIANGLES, range.TransparentCount, Gl.UNSIGNED_INT, (nint)range.TransparentStart * sizeof(uint)); }
            Gl.BindVertexArray(0);
        }

        private void ApplyUniforms(in SceneUniforms u, in SceneDrawParams p, Vector4 overrideColour, bool ao)
        {
            Gl.UniformMatrix4(u.ViewProj, p.ViewProjection);
            Gl.UniformMatrix4(u.Model, Matrix4x4.Identity);
            Gl.Uniform3(u.Eye, p.Eye.X, p.Eye.Y, p.Eye.Z);
            Gl.Uniform3(u.LightDir, LIGHT_DIR.X, LIGHT_DIR.Y, LIGHT_DIR.Z);
            Gl.Uniform3(u.FogColor, FOG_COLOUR.X, FOG_COLOUR.Y, FOG_COLOUR.Z);
            // AO: on for opaque surfaces and highlights, off for glass (it isn't in the pre-pass)
            ApplyAo(_sceneAo, ao && !p.Plan);
            Gl.Uniform1(u.FogDensity, p.FogDensity);
            Gl.Uniform1(u.Whitecard, p.Whitecard ? 1 : 0);
            Gl.Uniform1(u.Plan, p.Plan ? 1 : 0);
            Gl.Uniform2(u.ClipZ, p.ClipZ.X, p.ClipZ.Y);
            ApplyClip(u.ClipCount, u.ClipPlanes, p.Section);
            Gl.Uniform4(u.Override, overrideColour.X, overrideColour.Y, overrideColour.Z, overrideColour.W);

            // Colour round A: the profile (not on highlights, nor under the clash view's ghost / wireframe); its ghost
            // pass draws the ghosted elements as the clash view's grey glass
            int profilePass = overrideColour.W <= 0f && BindProfile(GhostAlpha <= 0f) ? (_profileGhostPass ? 2 : 1) : 0;
            Gl.Uniform1(u.ProfilePass, profilePass);
            if (profilePass > 0) { Gl.Uniform1(u.ProfileDetail, _profileDetail); }
            Gl.Uniform1(u.Ghost, overrideColour.W > 0f ? 0f : profilePass == 2 ? PROFILE_GHOST_ALPHA : GhostAlpha);

            bool realistic = p.Realistic && !p.Whitecard && HasMaterials;
            Gl.Uniform1(u.Realistic, realistic ? 1 : 0);
            if (!realistic) { return; }
            _materials.Bind();
            Gl.Uniform1(u.TintMode, (int)p.Tint);
        }

        #endregion

        /// <summary>
        /// Releases GL resources.
        /// </summary>
        public void Dispose()
        {
            _sceneProgram?.Dispose();
            _groundProgram?.Dispose();
            _occlusionProgram?.Dispose();
            _geometryProgram?.Dispose();
            _groundGeometryProgram?.Dispose();
            DisposeSection();
            DisposeProfile();
            DisposeOcclusion(); // Round Y-D1
            DisposePrepass(); // Round Y-D2
            Timers.Dispose();
            _effects.Dispose();
            _materials.Dispose();
            Gl.DeleteBuffer(_materialVbo);
            Gl.DeleteBuffer(_uvVbo);
            Gl.DeleteBuffer(_vbo);
            Gl.DeleteBuffer(_ibo);
            Gl.DeleteVertexArray(_vao);
            Gl.DeleteVertexArray(_emptyVao);
        }
    }
}
