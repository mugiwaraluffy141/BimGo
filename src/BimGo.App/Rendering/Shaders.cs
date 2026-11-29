// The class belongs to the Rendering namespace
namespace BimGo.Rendering
{
    /// <summary>
    /// GLSL sources (330 core, runs on GL 3.3 and 4.x core contexts).
    /// Matrices are uploaded straight from System.Numerics, so "M * v" in GLSL matches "v * M" in C#.
    /// </summary>
    internal static class Shaders
    {
        #region Section cut (section box round)

        /// <summary>
        /// The section cut, shared by the scene and geometry pre-pass fragment shaders (after their #version line):
        /// up to 7 planes (n, d) in scene-local coordinates; a point with n·p > d is cut away. uClipCount 0 = no cut
        /// (the default for passes that ignore it: the minimap).
        /// </summary>
        public const string CLIP_GLSL = @"
uniform int uClipCount;
uniform vec4 uClipPlanes[8];
bool sectionCut(vec3 p)
{
    for (int i = 0; i < uClipCount; i++)
    {
        if (dot(uClipPlanes[i].xyz, p) > uClipPlanes[i].w) return true;
    }
    return false;
}
";

        /// <summary>
        /// Section caps, stencil pass (vertex shader: <see cref="SCENE_VS"/>): the scene cut by one plane only, written
        /// to the stencil (INVERT) with no colour; pixels left odd look into a solid the plane cuts.
        /// With uCapColour.a > 0 (element-colour caps, drawn on back faces) it writes the surface's own colour, darkened.
        /// </summary>
        public const string CAP_STENCIL_FS = @"#version 330 core
in vec3 vWorld;
in vec4 vColor;
flat in vec4 vProfile;
uniform int uProfilePass;
uniform int uCapColourPass;
uniform vec4 uCapPlane;
uniform float uCapShade;
out vec4 oColor;
void main()
{
    if (dot(uCapPlane.xyz, vWorld) > uCapPlane.w) discard;
    // Colour round A fix: a colour profile's ghosted (and hidden) elements aren't solid, so they get no cap
    int code = uProfilePass > 0 ? int(vProfile.a * 255.0 + 0.5) : 0;
    if (code == 1 || code == 2 || (code >= 128 && code < 255)) discard;
    // Polish round P-C: the colour pass paints the caps of profile-coloured elements in their colour (others: flat cap)
    if (uCapColourPass > 0)
    {
        if (code != 255) discard;
        oColor = vec4(vProfile.rgb * uCapShade, 1.0);
        return;
    }
    oColor = vec4(vColor.rgb * uCapShade, 1.0);
}";

        /// <summary>Section caps, cap polygon: a face of the box or the free plane, positions in scene-local metres.</summary>
        public const string CAP_VS = @"#version 330 core
layout(location = 0) in vec3 aPos;
uniform mat4 uViewProj;
out vec3 vWorld;
void main()
{
    vWorld = aPos;
    gl_Position = uViewProj * vec4(aPos, 1.0);
}";

        /// <summary>
        /// Section caps, cap polygon fragment shader: cut by every other plane of the cut (uSkip is its own), flat
        /// colour.
        /// </summary>
        public const string CAP_FS = "#version 330 core\n" + @"
uniform int uClipCount;
uniform vec4 uClipPlanes[7];
uniform int uSkip;
uniform vec4 uColor;
in vec3 vWorld;
out vec4 oColor;
void main()
{
    for (int i = 0; i < uClipCount; i++)
    {
        if (i != uSkip && dot(uClipPlanes[i].xyz, vWorld) > uClipPlanes[i].w + 0.0005) discard;
    }
    oColor = uColor;
}";

        #endregion

        #region Scene (static batches; uModel is identity)

        /// <summary>
        /// Scene vertex shader. aMaterial (4, the Realistic-mode material index; 65535 = none) and aUv (5, surface coordinates in metres)
        /// are only enabled for snapshots with materials; the fragment shader only reads them when uRealistic = 1.
        /// Colour round A: aElement (6, the element's index as a float: exact up to 16.7 million) is only enabled once a
        /// colour profile was shown; with uProfilePass above 0 the element's profile code is fetched here, once per
        /// vertex, from uProfileTex (one RGBA8 texel per element, PROFILE_WIDTH texels a row): rgb = colour, a = code
        /// (0 normal, 1 ghost, 2 hidden, 255 coloured).
        /// </summary>
        public const string SCENE_VS = @"#version 330 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec4 aColor;
layout(location = 4) in float aMaterial;
layout(location = 5) in vec2 aUv;
layout(location = 6) in float aElement;
uniform mat4 uViewProj;
uniform mat4 uModel;
uniform int uProfilePass;
uniform sampler2D uProfileTex;
out vec3 vWorld;
invariant gl_Position; // Round Y-D2: the depth pre-pass and the scene pass must land on the same depths (EQUAL test)
out vec3 vNormal;
out vec4 vColor;
flat out int vMaterial;
out vec2 vUv;
flat out vec4 vProfile;
void main()
{
    vec4 world = uModel * vec4(aPos, 1.0);
    vWorld = world.xyz;
    vNormal = mat3(uModel) * aNormal;
    vColor = aColor;
    vMaterial = int(aMaterial + 0.5);
    vUv = aUv;
    vProfile = vec4(0.0);
    if (uProfilePass > 0)
    {
        int e = int(aElement + 0.5);
        vProfile = texelFetch(uProfileTex, ivec2(e % " + PROFILE_WIDTH_TEXT + @", e / " + PROFILE_WIDTH_TEXT + @"), 0);
    }
    gl_Position = uViewProj * world;
}";

        /// <summary>Colour round A: texels per row of the profile texture (keep in step with the GLSL above).</summary>
        public const int PROFILE_WIDTH = 1024;

        private const string PROFILE_WIDTH_TEXT = "1024";

        /// <summary>
        /// Realistic colour mode (inserted after AO_GLSL in the scene fragment shader). The material table holds
        /// five texels per material (MaterialTextures): t0 (colour, fade) t1 (image tint) t2 (scale U,
        /// scale V, offset U, offset V) t3 (cos angle, sin angle, bucket or -1, layer) t4 (appearance tint, flags;
        /// 1 = invert the image, 2 = a proxy whose image tint always multiplies).
        /// Images live in one array per size bucket; the gradients are taken from the
        /// metric coordinates before any branching (textureGrad), so mip selection stays correct inside the
        /// per-material branches. Keep the four buckets in step with MaterialTextures.BUCKETS.
        /// <para>Order per fragment: image → invert → image tint → fade over the colour → appearance tint over the
        /// result, all in linear light as Revit's renderer does (checked on Gavin's tint test model: a 50 % fade and an
        /// inverted image only match Revit's Realistic view when blended linearly). The result goes back to the
        /// display-referred values the rest of the lighting expects. Proxies are coloured before linearising (their
        /// tint is worked out in display values). uTintMode: 0 = Revit tint off, otherwise multiply (Revit's blend,
        /// confirmed on the same model).</para>
        /// </summary>
        public const string MATERIALS_GLSL = @"
uniform int uRealistic;
uniform sampler2D uMaterialTable;
uniform sampler2DArray uTex0;
uniform sampler2DArray uTex1;
uniform sampler2DArray uTex2;
uniform sampler2DArray uTex3;
uniform int uTintMode;

// Revit works in linear light: display values (sRGB, approximated by gamma 2.2) in, linear blending, display out
vec3 toLinear(vec3 c) { return pow(max(c, vec3(0.0)), vec3(2.2)); }
vec3 toDisplay(vec3 c) { return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)); }

// Revit tint (a multiply in linear light), or none when switched off
vec3 applyTint(vec3 c, vec3 tint)
{
    return uTintMode == 0 ? c : c * toLinear(tint);
}

vec3 materialTexture(int bucket, vec3 uvl, vec2 gx, vec2 gy)
{
    if (bucket == 0) return textureGrad(uTex0, uvl, gx, gy).rgb;
    if (bucket == 1) return textureGrad(uTex1, uvl, gx, gy).rgb;
    if (bucket == 2) return textureGrad(uTex2, uvl, gx, gy).rgb;
    return textureGrad(uTex3, uvl, gx, gy).rgb;
}

// Realistic base colour of a material at a metric surface coordinate
vec3 realisticColour(int id, vec2 uv, vec2 dx, vec2 dy)
{
    vec4 t0 = texelFetch(uMaterialTable, ivec2(0, id), 0);
    vec4 t1 = texelFetch(uMaterialTable, ivec2(1, id), 0);
    vec4 t3 = texelFetch(uMaterialTable, ivec2(3, id), 0);
    vec4 t4 = texelFetch(uMaterialTable, ivec2(4, id), 0);
    vec3 colour = toLinear(t0.rgb);
    if (t3.z >= 0.0)
    {
        vec4 t2 = texelFetch(uMaterialTable, ivec2(2, id), 0);
        mat2 turn = mat2(t3.x, t3.y, -t3.y, t3.x);
        // Image rows run top-down, V runs up the surface: flip V so images stand upright
        vec2 inv = vec2(1.0, -1.0) / t2.xy;
        vec2 st = (turn * (uv - t2.zw)) * inv;
        vec3 image = materialTexture(int(t3.z + 0.5), vec3(st, t3.w), (turn * dx) * inv, (turn * dy) * inv);
        bool proxy = mod(floor(t4.a * 0.5), 2.0) >= 1.0;
        if (proxy)
        {
            image = toLinear(clamp(image * t1.rgb, 0.0, 1.0)); // the material-colour match, always applied
        }
        else
        {
            image = toLinear(image);
            if (mod(t4.a, 2.0) >= 1.0) image = vec3(1.0) - image;
            image = applyTint(image, t1.rgb);
        }
        colour = mix(colour, clamp(image, 0.0, 1.0), t0.a);
    }
    colour = applyTint(colour, t4.rgb);
    return toDisplay(colour);
}
";

        /// <summary>
        /// Ambient occlusion lookup, shared by the scene and ground fragment shaders (inserted after CLIP_GLSL).
        /// uAoMap holds (blurred AO, view depth) at half resolution; the 2×2 half-res texels around the pixel are
        /// weighted by bilinear position and by how close their depth is to this fragment's (a joint bilateral
        /// upsample), so AO never bleeds across silhouettes. uAoOn = 0 (off, plan view, glass) returns 1.
        /// </summary>
        public const string AO_GLSL = @"
uniform int uAoOn;
uniform sampler2D uAoMap;
uniform vec3 uAoForward;
uniform vec2 uAoScale;

float ambientOcclusion(vec3 world, vec3 eye)
{
    if (uAoOn == 0) return 1.0;
    float z = dot(world - eye, uAoForward);
    ivec2 size = textureSize(uAoMap, 0);
    vec2 p = gl_FragCoord.xy * uAoScale - 0.5;
    ivec2 i0 = ivec2(floor(p));
    vec2 f = p - vec2(i0);

    float sum = 0.0, weights = 0.0;
    float nearest = 1.0, nearestDiff = 1e9;
    for (int k = 0; k < 4; k++)
    {
        ivec2 o = ivec2(k & 1, k >> 1);
        vec2 s = texelFetch(uAoMap, clamp(i0 + o, ivec2(0), size - 1), 0).rg;
        float diff = abs(s.y - z);
        if (diff < nearestDiff) { nearestDiff = diff; nearest = s.x; }
        float bilinear = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y);
        float depth = max(0.0, 1.0 - diff / (0.02 * z + 0.03));
        float w = (bilinear + 1e-3) * depth;
        sum += s.x * w;
        weights += w;
    }
    return weights > 1e-4 ? sum / weights : nearest;
}
";

        public const string SCENE_FS = "#version 330 core\n" + CLIP_GLSL + AO_GLSL + MATERIALS_GLSL + @"
in vec3 vWorld;
in vec3 vNormal;
in vec4 vColor;
flat in int vMaterial;
in vec2 vUv;
uniform vec3 uEye;
uniform vec3 uLightDir;
uniform vec3 uFogColor;
uniform float uFogDensity;
uniform int uWhitecard;
uniform int uPlan;
uniform vec2 uClipZ;
uniform vec4 uOverride;
uniform float uGhost;
flat in vec4 vProfile;
uniform int uProfilePass;
uniform float uProfileDetail;
out vec4 oColor;
void main()
{
    // Texture gradients first: derivatives are only defined outside the per-material branches
    vec2 uvDx = dFdx(vUv);
    vec2 uvDy = dFdy(vUv);
    if (vWorld.z < uClipZ.x || vWorld.z > uClipZ.y) discard;
    if (sectionCut(vWorld)) discard;

    // Colour round A: the profile code. Pass 1 (the normal passes) leaves ghosted and (round B) see-through coloured
    // elements to pass 2 (the blended pass, which draws nothing else); the plan minimap draws them in place instead.
    // Hidden ones never draw.
    int profileCode = uProfilePass > 0 ? int(vProfile.a * 255.0 + 0.5) : 0;
    bool profileGhost = profileCode == 1;
    bool profileBlend = profileGhost || (profileCode >= 128 && profileCode < 255);
    if (profileCode == 2) discard;
    if (uProfilePass == 2 && !profileBlend) discard;
    if (uProfilePass == 1 && profileBlend && uPlan == 0) discard;

    vec4 base = vColor;
    if (uRealistic == 1 && uWhitecard == 0 && vMaterial >= 0 && vMaterial < 65535)
    {
        base.rgb = realisticColour(vMaterial, vUv, uvDx, uvDy);
    }
    if (uWhitecard == 1)
    {
        float l = dot(base.rgb, vec3(0.299, 0.587, 0.114));
        base.rgb = base.a < 0.98 ? vec3(0.76, 0.82, 0.87) : vec3(0.80 + 0.12 * l);
    }

    // Colour round A: the profile's colour over any colour mode, keeping uProfileDetail of the surface's own shade
    // (texture, material) and all of the lighting; glass stays see-through
    if (profileCode >= 128)
    {
        float l = dot(base.rgb, vec3(0.299, 0.587, 0.114));
        vec3 detailed = vProfile.rgb * clamp(l * 1.8, 0.25, 1.6);
        base.rgb = mix(vProfile.rgb, detailed, uProfileDetail);
    }
    else if (profileGhost && uPlan == 1) base.rgb = vec3(0.86, 0.87, 0.89);

    vec3 n = normalize(vNormal);

    if (uPlan == 1)
    {
        // Top-down plan: looking into a cut solid shows its inside (back faces) = poche
        if (!gl_FrontFacing) { oColor = vec4(0.90, 0.91, 0.93, 1.0); return; }
        float up = clamp(n.z, 0.0, 1.0);
        oColor = vec4(base.rgb * (0.30 + 0.22 * up), 1.0);
        return;
    }

    if (!gl_FrontFacing) n = -n;
    float dist = length(vWorld - uEye);

    float ao = ambientOcclusion(vWorld, uEye);
    float diffuse = max(dot(n, uLightDir), 0.0);
    float hemi = 0.5 + 0.5 * n.z;
    vec3 lit = base.rgb * ((0.40 + 0.20 * hemi) * ao + 0.45 * diffuse);

    float alpha = base.a;
    float fog = clamp(1.0 - exp(-dist * uFogDensity), 0.0, 0.65);
    lit = mix(lit, uFogColor, fog);

    vec4 result = vec4(lit, alpha);
    if (uOverride.a > 0.0)
    {
        result.rgb = mix(result.rgb, uOverride.rgb, uOverride.a);
        result.a = max(result.a, 0.85);
    }
    // Clash view (Round C-B): everything but the pair as faint grey glass, keeping its shading (the profile's blended
    // pass: only its ghosts; its see-through colours keep their colour at the row's opacity)
    if (uGhost > 0.0 && (uProfilePass != 2 || profileGhost))
    {
        float grey = dot(result.rgb, vec3(0.299, 0.587, 0.114));
        result = vec4(mix(vec3(grey), vec3(0.62), 0.6), uGhost);
    }
    else if (uProfilePass == 2) result.a = min(result.a, float(profileCode - 128) / 126.0);
    oColor = result;
}";

        #endregion

        #region Occlusion boxes

        /// <summary>Occlusion queries: a chunk's box through the view-projection (positions only).</summary>
        public const string OCCLUSION_VS = @"#version 330 core
layout(location = 0) in vec3 aPos;
uniform mat4 uViewProj;
uniform mat4 uModel;
void main()
{
    gl_Position = uViewProj * (uModel * vec4(aPos, 1.0));
}";

        /// <summary>Occlusion queries: depth test only (colour writes are masked off).</summary>
        public const string OCCLUSION_FS = @"#version 330 core
out vec4 oColor;
void main()
{
    oColor = vec4(1.0);
}";

        #endregion

        #region Ground

        public const string FULLSCREEN_VS = @"#version 330 core
out vec2 vNdc;
void main()
{
    vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2) * 2.0 - 1.0;
    vNdc = p;
    gl_Position = vec4(p, 0.0, 1.0);
}";

        public const string GROUND_VS = @"#version 330 core
uniform mat4 uViewProj;
uniform vec3 uCenter;
uniform float uHalf;
out vec3 vWorld;
const vec2 CORNERS[6] = vec2[6](vec2(-1.0, -1.0), vec2(1.0, -1.0), vec2(1.0, 1.0), vec2(-1.0, -1.0), vec2(1.0, 1.0), vec2(-1.0, 1.0));
void main()
{
    vec3 w = vec3(uCenter.xy + CORNERS[gl_VertexID] * uHalf, uCenter.z);
    vWorld = w;
    gl_Position = uViewProj * vec4(w, 1.0);
}";

        public const string GROUND_FS = "#version 330 core\n" + AO_GLSL + @"
in vec3 vWorld;
uniform vec3 uEye;
uniform vec3 uFogColor;
out vec4 oColor;
float gridLine(vec2 p, float spacing)
{
    vec2 q = p / spacing;
    vec2 g = abs(fract(q - 0.5) - 0.5) / max(fwidth(q), vec2(1e-4));
    return 1.0 - min(min(g.x, g.y), 1.0);
}
void main()
{
    float d = length(vWorld.xy - uEye.xy);
    float minor = gridLine(vWorld.xy, 1.0) * (1.0 - smoothstep(25.0, 90.0, d));
    float major = gridLine(vWorld.xy, 10.0) * (1.0 - smoothstep(150.0, 600.0, d));
    vec3 albedo = vec3(0.57, 0.59, 0.61) * (1.0 - 0.10 * minor - 0.20 * major);

    float ao = ambientOcclusion(vWorld, uEye);
    vec3 c = albedo * mix(1.0, ao, 0.6);
    c = mix(c, uFogColor, clamp(d / 1200.0, 0.0, 1.0));
    oColor = vec4(c, 1.0);
}";

        #endregion

        #region Ambient occlusion

        /// <summary>
        /// Geometry pre-pass outputs. 0: the view-space normal (right, up, forward), turned to face the eye, and the
        /// view depth (metres along the camera's forward axis); cleared to 0 = nothing there (sky).
        /// </summary>
        private const string GEOMETRY_GLSL = "#version 330 core\n" + CLIP_GLSL + @"
uniform vec3 uEye;
uniform vec3 uRight;
uniform vec3 uUp;
uniform vec3 uForward;
layout(location = 0) out vec4 oGeometry;
void writeGeometry(vec3 world, vec3 n)
{
    vec3 d = world - uEye;
    n = normalize(n);
    if (dot(n, d) > 0.0) n = -n;
    oGeometry = vec4(dot(n, uRight), dot(n, uUp), dot(n, uForward), dot(d, uForward));
}
";

        /// <summary>
        /// Geometry pre-pass for scene batches (vertex shader: <see cref="SCENE_VS"/>). Colour round A: ghosted and hidden
        /// profile elements are left out (they don't occlude what is behind them).
        /// </summary>
        public const string GEOMETRY_FS = GEOMETRY_GLSL + @"
in vec3 vWorld;
in vec3 vNormal;
flat in vec4 vProfile;
uniform int uProfilePass;
void main()
{
    if (sectionCut(vWorld)) discard;
    if (uProfilePass > 0)
    {
        int code = int(vProfile.a * 255.0 + 0.5);
        if (code == 1 || code == 2 || (code >= 128 && code < 255)) discard;
    }
    writeGeometry(vWorld, vNormal);
}";

        /// <summary>
        /// Round Y-D2: the main view's depth pre-pass (vertex shader: <see cref="SCENE_VS"/>, so depths match the scene
        /// pass exactly). Drops exactly what the scene pass's opaque draw drops: section cuts, hidden profile elements and
        /// (pass 1) ghosted / see-through coloured ones; colour writes are masked off.
        /// </summary>
        public const string DEPTH_PREPASS_FS = "#version 330 core\n" + CLIP_GLSL + @"
in vec3 vWorld;
flat in vec4 vProfile;
uniform int uProfilePass;
out vec4 oColor;
void main()
{
    if (sectionCut(vWorld)) discard;
    if (uProfilePass > 0)
    {
        int code = int(vProfile.a * 255.0 + 0.5);
        if (code == 1 || code == 2 || (code >= 128 && code < 255)) discard;
    }
    oColor = vec4(1.0);
}";

        /// <summary>Geometry pre-pass for the ground plane (vertex shader: <see cref="GROUND_VS"/>).</summary>
        public const string GEOMETRY_GROUND_FS = GEOMETRY_GLSL + @"
in vec3 vWorld;
void main()
{
    writeGeometry(vWorld, vec3(0.0, 0.0, 1.0));
}";

        /// <summary>
        /// Screen-space ambient obscurance at half resolution (the spiral sampling of McGuire et al.'s SAO with a
        /// bounded per-tap estimator). Taps spiral out from the pixel over a world-space radius; each tap's view
        /// position is rebuilt from its depth and counts by the cosine of its direction above the surface's tangent
        /// plane, fading to nothing at the radius, so each tap adds 0..1 and uIntensity reads directly. A 4×4 ordered
        /// rotation per pixel turns banding into fine noise that the 9-tap blur removes.
        /// Output: (AO, view depth) for the blur and the upsample.
        /// </summary>
        public const string AO_FS = @"#version 330 core
uniform sampler2D uGeometry;
uniform vec2 uTan;
uniform float uProjScale;
uniform float uRadius;
uniform float uIntensity;
uniform float uMaxDepth;
out vec2 oAo;

const int SAMPLES = 12;
const float TURNS = 7.0;
const float TAU = 6.2831853;
const float BAYER[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);

vec3 viewPosition(ivec2 px, float z, vec2 size)
{
    vec2 ndc = (vec2(px) + 0.5) / size * 2.0 - 1.0;
    return vec3(ndc * uTan * z, z);
}

void main()
{
    ivec2 size = textureSize(uGeometry, 0);
    vec2 fsize = vec2(size);
    ivec2 px = ivec2(gl_FragCoord.xy);
    vec4 g = texelFetch(uGeometry, px, 0);
    float z = g.w;
    if (z <= 0.0 || z > uMaxDepth) { oAo = vec2(1.0, z); return; }

    vec3 n = g.xyz;
    vec3 p = viewPosition(px, z, fsize);

    // Screen radius of the world radius here (capped so close-up walls don't thrash the cache)
    float radiusPx = min(uRadius * uProjScale / z, fsize.y * 0.12);
    if (radiusPx < 1.5) { oAo = vec2(1.0, z); return; }
    float radius = radiusPx * z / uProjScale;
    float r2 = radius * radius;

    float phi = (BAYER[(px.x & 3) + 4 * (px.y & 3)] + 0.5) / 16.0 * TAU;
    float bias = 0.01 + 0.002 * z;
    float sum = 0.0;
    for (int i = 0; i < SAMPLES; i++)
    {
        float a = (float(i) + 0.5) / float(SAMPLES);
        float angle = a * TURNS * TAU + phi;
        ivec2 q = px + ivec2(round(vec2(cos(angle), sin(angle)) * a * radiusPx));
        if (q.x < 0 || q.y < 0 || q.x >= size.x || q.y >= size.y) continue;
        float qz = texelFetch(uGeometry, q, 0).w;
        if (qz <= 0.0) continue;
        vec3 v = viewPosition(q, qz, fsize) - p;
        float vv = dot(v, v);
        float falloff = max(1.0 - vv / r2, 0.0);
        sum += max(dot(v, n) - bias, 0.0) / (sqrt(vv) + 0.01) * falloff;
    }

    float ao = clamp(1.0 - uIntensity * sum / float(SAMPLES), 0.0, 1.0);
    ao = mix(ao, 1.0, smoothstep(uMaxDepth * 0.6, uMaxDepth, z));
    oAo = vec2(ao, z);
}";

        /// <summary>
        /// Separable depth-aware Gaussian (9 taps along uDir): smooths the AO noise without crossing depth edges.
        /// </summary>
        public const string AO_BLUR_FS = @"#version 330 core
uniform sampler2D uAoInput;
uniform vec2 uDir;
out vec2 oAo;
void main()
{
    ivec2 size = textureSize(uAoInput, 0);
    ivec2 px = ivec2(gl_FragCoord.xy);
    ivec2 dir = ivec2(uDir);
    vec2 centre = texelFetch(uAoInput, px, 0).rg;
    float z = centre.y;
    if (z <= 0.0) { oAo = centre; return; }

    float tolerance = 0.02 * z + 0.03;
    float sum = centre.x, weights = 1.0;
    for (int i = -4; i <= 4; i++)
    {
        if (i == 0) continue;
        vec2 s = texelFetch(uAoInput, clamp(px + dir * i, ivec2(0), size - 1), 0).rg;
        float w = exp(-float(i * i) / 8.0) * max(0.0, 1.0 - abs(s.y - z) / tolerance);
        sum += s.x * w;
        weights += w;
    }
    oAo = vec2(sum / weights, z);
}";

        #endregion

        #region Overlay and UI

        /// <summary>
        /// Grids round A: grid lines and level outlines. Each segment is a quad whose corners share the segment's end
        /// point and direction; the vertex shader pushes them sideways to a constant pixel width (screen-facing, like
        /// Overlay3D.Line). aAlong is metres along the grid (for the dash-dot pattern; negative = solid, the level
        /// outlines).
        /// </summary>
        public const string GRID_VS = @"#version 330 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aDir;
layout(location = 2) in float aAlong;
layout(location = 3) in float aSide;
layout(location = 4) in vec4 aColor;
uniform mat4 uViewProj;
uniform vec3 uEye;
uniform float uHalfWidth;
out vec4 vColor;
out float vAlong;
void main()
{
    vec3 toEye = uEye - aPos;
    vec3 side = cross(aDir, toEye);
    float sideLength = length(side);
    side = sideLength > 1e-6 ? side / sideLength : vec3(0.0);
    float hw = uHalfWidth * max(length(toEye), 0.05);
    vColor = aColor;
    vAlong = aAlong;
    gl_Position = uViewProj * vec4(aPos + side * (aSide * hw), 1.0);
}";

        /// <summary>
        /// Grids round A: a Revit-like dash-dot (2.4 m dash, 0.5 m gap, 0.3 m dot, 0.5 m gap) in world metres; once
        /// the dot would be under ~3 pixels (far away) the line turns solid so it doesn't shimmer. uDashed 0 (grids round
        /// B, the default): solid lines.
        /// </summary>
        public const string GRID_FS = @"#version 330 core
in vec4 vColor;
in float vAlong;
uniform float uAlpha;
uniform int uDashed;
out vec4 oColor;
void main()
{
    if (uDashed == 1 && vAlong >= 0.0 && fwidth(vAlong) < 0.1)
    {
        float t = mod(vAlong, 3.7);
        bool on = t < 2.4 || (t >= 2.9 && t < 3.2);
        if (!on) discard;
    }
    oColor = vec4(vColor.rgb, vColor.a * uAlpha);
}";

        public const string OVERLAY_VS = @"#version 330 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec4 aColor;
uniform mat4 uViewProj;
out vec4 vColor;
void main()
{
    vColor = aColor;
    gl_Position = uViewProj * vec4(aPos, 1.0);
}";

        public const string OVERLAY_FS = @"#version 330 core
in vec4 vColor;
uniform float uAlpha;
out vec4 oColor;
void main()
{
    oColor = vec4(vColor.rgb, vColor.a * uAlpha);
}";

        public const string UI_VS = @"#version 330 core
layout(location = 0) in vec2 aPos;
layout(location = 1) in vec2 aUv;
layout(location = 2) in vec4 aColor;
uniform vec2 uScreen;
out vec2 vUv;
out vec4 vColor;
void main()
{
    vUv = aUv;
    vColor = aColor;
    gl_Position = vec4(aPos.x / uScreen.x * 2.0 - 1.0, 1.0 - aPos.y / uScreen.y * 2.0, 0.0, 1.0);
}";

        public const string UI_FS = @"#version 330 core
in vec2 vUv;
in vec4 vColor;
uniform sampler2D uAtlas;
out vec4 oColor;
void main()
{
    oColor = vColor * texture(uAtlas, vUv);
}";

        #endregion
    }
}
