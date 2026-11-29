using System.Numerics;
using BimGo.Native;

// The class belongs to the Rendering namespace
namespace BimGo.Rendering
{
    /// <summary>
    /// The half-resolution geometry pre-pass and the ambient occlusion fed by it. The pre-pass writes view-space
    /// normal + view depth (RGBA32F); <see cref="Compute"/> runs the AO pass and a two-pass depth-aware blur, leaving
    /// (AO, depth) bound on <see cref="AO_UNIT"/>; the scene and ground shaders upsample it and darken their ambient
    /// (sky) term only. The pre-pass is separate from the (possibly multisampled) scene target, so MSAA and AO never
    /// interact; glass is not in the pre-pass (it neither occludes nor is occluded).
    ///
    /// GL resources are created on first use; until then (and when AO is off) a 1×1 placeholder keeps the
    /// shaders' AO sampler valid. Never throws: failures set <see cref="LastError"/> and the caller switches off.
    /// </summary>
    internal sealed unsafe class ScreenEffects : IDisposable
    {
        #region Constants

        /// <summary>Texture unit the scene and ground shaders read the AO from (0 = UI atlas).</summary>
        public const int AO_UNIT = 3;

        /// <summary>World-space sampling radius (m): corners, skirting, furniture against walls.</summary>
        public const float RADIUS = 0.6f;

        /// <summary>Strength (each tap adds 0..1). 3.5 takes a 90° inside corner to about 0.6 (tuned on a test room).</summary>
        public const float INTENSITY = 3.5f;

        /// <summary>View depth (m) beyond which AO fades out (it starts fading at 60%).</summary>
        public const float MAX_DEPTH = 120f;

        #endregion

        #region Fields

        private ShaderProgram _aoProgram, _blurProgram;
        private int _aoGeometry, _aoTan, _aoProjScale, _aoRadius, _aoIntensity, _aoMaxDepth;
        private int _blurInput, _blurDir;

        private uint _geometryFbo, _geometryTexture, _geometryDepth;
        private uint _fboA, _textureA, _fboB, _textureB;
        private uint _placeholder, _emptyVao;
        private bool _aoComputed;

        #endregion

        #region State

        /// <summary>True once the targets are allocated and complete.</summary>
        public bool Ready { get; private set; }

        /// <summary>The last failure (allocation, incomplete framebuffer), or null.</summary>
        public string LastError { get; private set; }

        /// <summary>Half-resolution width in pixels.</summary>
        public int Width { get; private set; }

        /// <summary>Half-resolution height in pixels.</summary>
        public int Height { get; private set; }

        /// <summary>Full-resolution size the targets were made for (the scene target's).</summary>
        public int FullWidth { get; private set; }

        /// <summary>Full-resolution height the targets were made for.</summary>
        public int FullHeight { get; private set; }

        #endregion

        #region Setup

        /// <summary>
        /// Compiles the programs and creates the 1×1 placeholder (GL context current).
        /// </summary>
        public void Initialise()
        {
            _aoProgram = ShaderProgram.Create("ambient occlusion", Shaders.FULLSCREEN_VS, Shaders.AO_FS);
            _aoGeometry = _aoProgram.Uniform("uGeometry");
            _aoTan = _aoProgram.Uniform("uTan");
            _aoProjScale = _aoProgram.Uniform("uProjScale");
            _aoRadius = _aoProgram.Uniform("uRadius");
            _aoIntensity = _aoProgram.Uniform("uIntensity");
            _aoMaxDepth = _aoProgram.Uniform("uMaxDepth");

            _blurProgram = ShaderProgram.Create("ambient occlusion blur", Shaders.FULLSCREEN_VS, Shaders.AO_BLUR_FS);
            _blurInput = _blurProgram.Uniform("uAoInput");
            _blurDir = _blurProgram.Uniform("uDir");

            // The AO programs read the AO unit (never unit 0: the UI atlas lives there)
            _aoProgram.Use();
            Gl.Uniform1(_aoGeometry, AO_UNIT);
            _blurProgram.Use();
            Gl.Uniform1(_blurInput, AO_UNIT);
            Gl.UseProgram(0);

            // Placeholder: AO = 1 (the shaders don't read it while AO is off, but the sampler must be complete)
            _placeholder = Gl.GenTexture();
            Gl.BindTexture(Gl.TEXTURE_2D, _placeholder);
            uint white = 0xFFFFFFFFu;
            Gl.TexImage2D(Gl.TEXTURE_2D, 0, Gl.RGBA8, 1, 1, Gl.RGBA, Gl.UNSIGNED_BYTE, &white);
            SetFilter(Gl.NEAREST);
            Gl.BindTexture(Gl.TEXTURE_2D, 0);

            _emptyVao = Gl.GenVertexArray();
            Bind();
        }

        /// <summary>
        /// Allocates the targets for a full-resolution size if they aren't already.
        /// </summary>
        /// <param name="fullWidth">Scene target width in pixels.</param>
        /// <param name="fullHeight">Scene target height in pixels.</param>
        /// <returns>False if the GPU refused (the effects should be switched off; see <see cref="LastError"/>).</returns>
        public bool Ensure(int fullWidth, int fullHeight)
        {
            fullWidth = Math.Max(fullWidth, 1);
            fullHeight = Math.Max(fullHeight, 1);
            if (Ready && fullWidth == FullWidth && fullHeight == FullHeight) { return true; }

            LastError = null;
            if (!Allocate(fullWidth, fullHeight))
            {
                FreeTargets();
                Ready = false;
                return false;
            }
            Ready = true;
            _aoComputed = false;
            Utilities.Log_Utils.Write($"Screen effects: {Width} × {Height} px pre-pass (of {fullWidth} × {fullHeight}).");
            return true;
        }

        /// <summary>
        /// Frees the targets (AO switched off), keeping the programs and the placeholder.
        /// </summary>
        public void Release()
        {
            if (!Ready) { return; }
            FreeTargets();
            Ready = false;
            _aoComputed = false;
            Bind();
        }

        /// <summary>
        /// (Re)creates the geometry target and the two AO ping-pong targets.
        /// </summary>
        private bool Allocate(int fullWidth, int fullHeight)
        {
            while (Gl.GetError() != Gl.NO_ERROR) { /* clear stale errors */ }
            FreeTargets();

            FullWidth = fullWidth;
            FullHeight = fullHeight;
            Width = (fullWidth + 1) / 2;
            Height = (fullHeight + 1) / 2;

            // Geometry: view normal + view depth (32-bit: depth must stay precise far from the eye)
            _geometryTexture = CreateTexture(Width, Height, Gl.RGBA32F, Gl.RGBA, Gl.FLOAT, Gl.NEAREST);
            _geometryDepth = Gl.GenRenderbuffer();
            Gl.BindRenderbuffer(Gl.RENDERBUFFER, _geometryDepth);
            Gl.RenderbufferStorageMultisample(Gl.RENDERBUFFER, 0, Gl.DEPTH_COMPONENT24, Width, Height);
            Gl.BindRenderbuffer(Gl.RENDERBUFFER, 0);
            _geometryFbo = Gl.GenFramebuffer();
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, _geometryFbo);
            Gl.FramebufferTexture2D(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.TEXTURE_2D, _geometryTexture, 0);
            Gl.FramebufferRenderbuffer(Gl.FRAMEBUFFER, Gl.DEPTH_ATTACHMENT, Gl.RENDERBUFFER, _geometryDepth);
            bool complete = Gl.CheckFramebufferStatus(Gl.FRAMEBUFFER) == Gl.FRAMEBUFFER_COMPLETE;

            // AO ping-pong: (AO, view depth)
            _textureA = CreateTexture(Width, Height, Gl.RG16F, Gl.RG, Gl.HALF_FLOAT, Gl.NEAREST);
            _fboA = CreateColourTarget(_textureA, ref complete);
            _textureB = CreateTexture(Width, Height, Gl.RG16F, Gl.RG, Gl.HALF_FLOAT, Gl.NEAREST);
            _fboB = CreateColourTarget(_textureB, ref complete);

            Gl.BindFramebuffer(Gl.FRAMEBUFFER, 0);

            uint error = Gl.GetError();
            if (error != Gl.NO_ERROR)
            {
                LastError = error == Gl.OUT_OF_MEMORY
                    ? "Not enough graphics memory for ambient occlusion: it has been switched off"
                    : $"Ambient occlusion could not be set up (GL error 0x{error:X}): it has been switched off";
                Utilities.Log_Utils.Write(LastError);
                return false;
            }
            if (!complete)
            {
                LastError = "Ambient occlusion is not supported on this graphics driver: it has been switched off";
                Utilities.Log_Utils.Write(LastError + " (incomplete framebuffer)");
                return false;
            }
            return true;
        }

        /// <summary>
        /// A 2D texture (NEAREST for texelFetch targets).
        /// </summary>
        private static uint CreateTexture(int width, int height, uint internalFormat, uint format, uint type, uint filter)
        {
            uint texture = Gl.GenTexture();
            Gl.BindTexture(Gl.TEXTURE_2D, texture);
            Gl.TexImage2D(Gl.TEXTURE_2D, 0, internalFormat, width, height, format, type, null);
            SetFilter(filter);
            Gl.BindTexture(Gl.TEXTURE_2D, 0);
            return texture;
        }

        /// <summary>
        /// A framebuffer with one colour texture and no depth.
        /// </summary>
        private static uint CreateColourTarget(uint texture, ref bool complete)
        {
            uint fbo = Gl.GenFramebuffer();
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, fbo);
            Gl.FramebufferTexture2D(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.TEXTURE_2D, texture, 0);
            complete &= Gl.CheckFramebufferStatus(Gl.FRAMEBUFFER) == Gl.FRAMEBUFFER_COMPLETE;
            return fbo;
        }

        private static void SetFilter(uint filter)
        {
            Gl.TexParameter(Gl.TEXTURE_2D, Gl.TEXTURE_MIN_FILTER, (int)filter);
            Gl.TexParameter(Gl.TEXTURE_2D, Gl.TEXTURE_MAG_FILTER, (int)filter);
            Gl.TexParameter(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_S, (int)Gl.CLAMP_TO_EDGE);
            Gl.TexParameter(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_T, (int)Gl.CLAMP_TO_EDGE);
        }

        private void FreeTargets()
        {
            foreach (uint fbo in new[] { _geometryFbo, _fboA, _fboB }) { Gl.DeleteFramebuffer(fbo); }
            foreach (uint texture in new[] { _geometryTexture, _textureA, _textureB }) { Gl.DeleteTexture(texture); }
            Gl.DeleteRenderbuffer(_geometryDepth);
            _geometryFbo = _fboA = _fboB = 0;
            _geometryTexture = _textureA = _textureB = _geometryDepth = 0;
        }

        #endregion

        #region Frame

        /// <summary>
        /// Binds and clears the pre-pass target (0 = nothing there) and sets the depth state for its draws.
        /// </summary>
        public void BeginGeometry()
        {
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, _geometryFbo);
            Gl.Viewport(0, 0, Width, Height);
            Gl.ColorMask(true, true, true, true);
            Gl.DepthMask(true);
            Gl.ClearColor(0f, 0f, 0f, 0f);
            Gl.ClearDepth(1.0);
            Gl.Clear(Gl.COLOR_BUFFER_BIT | Gl.DEPTH_BUFFER_BIT);
            Gl.Enable(Gl.DEPTH_TEST);
            Gl.DepthFunc(Gl.LEQUAL);
            Gl.Disable(Gl.BLEND);
            Gl.Disable(Gl.CULL_FACE);
        }

        /// <summary>
        /// Runs the AO over the pre-pass: AO and its blur (result bound to <see cref="AO_UNIT"/>). Restores the default
        /// framebuffer (the caller binds the scene target next).
        /// </summary>
        /// <param name="camera">The player camera (this frame's FOV and aspect).</param>
        /// <param name="ao">Run ambient occlusion.</param>
        public void Compute(FpsCamera camera, bool ao)
        {
            Gl.Disable(Gl.DEPTH_TEST);
            Gl.DepthMask(false);
            Gl.Disable(Gl.BLEND);
            Gl.BindVertexArray(_emptyVao);

            if (ao)
            {
                Gl.Viewport(0, 0, Width, Height);
                Gl.ActiveTexture(Gl.TEXTURE0 + AO_UNIT);

                // AO: geometry → A
                float tanY = MathF.Tan(camera.FovY * 0.5f);
                Gl.BindFramebuffer(Gl.FRAMEBUFFER, _fboA);
                Gl.BindTexture(Gl.TEXTURE_2D, _geometryTexture);
                _aoProgram.Use();
                Gl.Uniform2(_aoTan, tanY * camera.Aspect, tanY);
                Gl.Uniform1(_aoProjScale, 0.5f * Height / MathF.Max(tanY, 1e-4f));
                Gl.Uniform1(_aoRadius, RADIUS);
                Gl.Uniform1(_aoIntensity, INTENSITY);
                Gl.Uniform1(_aoMaxDepth, MAX_DEPTH);
                Gl.DrawArrays(Gl.TRIANGLES, 0, 3);

                // Blur: A → B (horizontal), B → A (vertical)
                _blurProgram.Use();
                Gl.BindFramebuffer(Gl.FRAMEBUFFER, _fboB);
                Gl.BindTexture(Gl.TEXTURE_2D, _textureA);
                Gl.Uniform2(_blurDir, 1f, 0f);
                Gl.DrawArrays(Gl.TRIANGLES, 0, 3);

                Gl.BindFramebuffer(Gl.FRAMEBUFFER, _fboA);
                Gl.BindTexture(Gl.TEXTURE_2D, _textureB);
                Gl.Uniform2(_blurDir, 0f, 1f);
                Gl.DrawArrays(Gl.TRIANGLES, 0, 3);

                // Result on the AO unit for the scene pass
                Gl.BindTexture(Gl.TEXTURE_2D, _textureA);
            }
            _aoComputed = ao;

            Gl.ActiveTexture(Gl.TEXTURE0);
            Gl.BindVertexArray(0);
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, 0);
            Gl.DepthMask(true);
            Gl.Enable(Gl.DEPTH_TEST);
        }

        /// <summary>
        /// Binds the AO result (or the placeholder when there is none) to <see cref="AO_UNIT"/>; leaves unit 0 active.
        /// </summary>
        public void Bind()
        {
            Gl.ActiveTexture(Gl.TEXTURE0 + AO_UNIT);
            Gl.BindTexture(Gl.TEXTURE_2D, Ready && _aoComputed ? _textureA : _placeholder);
            Gl.ActiveTexture(Gl.TEXTURE0);
        }

        /// <summary>
        /// Full-to-half pixel scale for the AO upsample (exact for odd sizes).
        /// </summary>
        public Vector2 Scale => new((float)Width / Math.Max(FullWidth, 1), (float)Height / Math.Max(FullHeight, 1));

        #endregion

        /// <summary>
        /// Releases GL resources.
        /// </summary>
        public void Dispose()
        {
            FreeTargets();
            Gl.DeleteTexture(_placeholder);
            Gl.DeleteVertexArray(_emptyVao);
            _placeholder = _emptyVao = 0;
            _aoProgram?.Dispose();
            _blurProgram?.Dispose();
            Ready = false;
        }
    }
}
