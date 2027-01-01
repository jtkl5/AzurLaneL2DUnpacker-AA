using System;
using System.Runtime.InteropServices;

namespace AzurLaneL2D
{
    internal sealed partial class ModelSurface
    {
        private bool mipmapped;
        private delegate void GenerateLevels(int target);
        private static T Load<T>(string name) where T : class
        {
            var address = wglGetProcAddress(name);
            long value = address.ToInt64();
            if (value >= -1 && value <= 3) return null;
            return Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }

        private static bool BuildLevels(GenerateLevels generate)
        {
            if (generate == null) return false;
            // Downsample premultiplied colour and coverage together. Limit cross-tile
            // bleed on packed atlases when a model is very small.
            glTexParameteri(Texture2D, 0x813D, 4); // MAX_LEVEL
            generate(Texture2D);
            if (glGetError() != 0) return false;
            return true;
        }

        private TextureFilter filter;

        // Compatibility OpenGL still supplies vertex colours and projected clip coordinates.
        private sealed partial class TextureFilter
        {
            private delegate uint CreateShader(int type);
            private delegate void ShaderSource(uint shader, int count, ref IntPtr source, IntPtr length);
            private delegate void HandleAction(uint handle);
            private delegate uint CreateProgram();
            private delegate void AttachShader(uint program, uint shader);
            private delegate void GetStatus(uint id, int property, out int value);
            private delegate int GetLocation(uint program, [MarshalAs(UnmanagedType.LPStr)] string name);
            private delegate void SetInt(int location, int value);

            private readonly HandleAction use = Load<HandleAction>("glUseProgram");
            private readonly SetInt set = Load<SetInt>("glUniform1i");
            private uint program;
            private delegate void SetFloat(int location, float value);
            private readonly SetFloat setFloat = Load<SetFloat>("glUniform1f");
            private int mask, motion, resolution;

            internal bool Initialize()
            {
                return Compile(Fragment, out program);
            }

            private bool Compile(string fragment, out uint id)
            {
                id = 0;
                var create = Load<CreateShader>("glCreateShader");
                var source = Load<ShaderSource>("glShaderSource");
                var compile = Load<HandleAction>("glCompileShader");
                var check = Load<GetStatus>("glGetShaderiv");
                var newProgram = Load<CreateProgram>("glCreateProgram");
                var attach = Load<AttachShader>("glAttachShader");
                var link = Load<HandleAction>("glLinkProgram");
                var linked = Load<GetStatus>("glGetProgramiv");
                var locate = Load<GetLocation>("glGetUniformLocation");
                var deleteShader = Load<HandleAction>("glDeleteShader");
                var deleteProgram = Load<HandleAction>("glDeleteProgram");
                if (setFloat == null || create == null || source == null || compile == null || check == null || newProgram == null ||
                    attach == null || link == null || linked == null || locate == null || use == null ||
                    set == null || deleteShader == null || deleteProgram == null) return false;
                uint shader = create(0x8B30); // GL_FRAGMENT_SHADER
                if (shader == 0) return false;
                IntPtr text = Marshal.StringToHGlobalAnsi(fragment);
                bool ok = false;
                try
                {
                    int status;
                    source(shader, 1, ref text, IntPtr.Zero);
                    compile(shader);
                    check(shader, 0x8B81, out status);
                    if (status == 0) return false;
                    uint program = newProgram();
                    id = program;
                    if (program == 0) return false;
                    attach(program, shader);
                    link(program);
                    linked(program, 0x8B82, out status);
                    if (status == 0) return false;
                    mask = locate(program, "maskMode");
                    motion = locate(program, "motion");
                    resolution = locate(program, "resolution");
                    use(program);
                    set(locate(program, "atlas"), 0);
                    set(locate(program, "maskTex"), 1);
                    set(locate(program, "original"), 2);
                    ok = glGetError() == 0 && (fragment != Fragment || (motion >= 0 && mask >= 0));
                    return ok;
                }
                finally
                {
                    use(0);
                    Marshal.FreeHGlobal(text);
                    deleteShader(shader);
                    if (!ok && id != 0) { deleteProgram(id); id = 0; }
                }
            }

            // Track a few projected vertices per drawable, including camera motion.
            // Keep positions only, never composite pixels from a previous pose.
            private struct History
            {
                internal int Frame, Texture, Length;
                internal float Strength;
            }

            private const int Probes = 8;
            private History[] history;
            private float[] positions;
            private int frame;
            private float totalMotion;
            private int tracked;
            internal float MeanMotion { get { return tracked == 0 ? 0 : totalMotion / tracked; } }

            // Skip a sequence number so the next draw cannot reuse old positions.
            internal void ResetMotion() { frame++; }

            private float pixels, originX, originY, lastStrength, lastResolution;
            private float[] resolutionScales;
            private bool active;

            internal void Begin(int count, float scale, float x, float y, float[] textureScales)
            {
                resolutionScales = textureScales;
                if (history == null || history.Length != count)
                {
                    history = new History[count];
                    positions = new float[count * Probes * 2];
                }
                pixels = scale;
                originX = x;
                originY = y;
                frame++;
                lastStrength = -1;
                lastResolution = 1f;
                totalMotion = 0;
                tracked = 0;
                use(program);
                setFloat(resolution, 1f);
                active = true;
            }

            internal void End()
            {
                active = false;
                use(0);
            }

            internal void Track(int index, PreviewModel.Mesh mesh)
            {
                if (!active) return;
                History state = history[index];
                // Masks can draw the same mesh several times in one frame.
                if (state.Frame != frame)
                {
                    var xy = mesh.Points;
                    int n = Math.Min(Probes, xy.Length / 2);
                    int p = index * Probes * 2;
                    float distance = 0;
                    for (int i = 0; i < n; ++i)
                    {
                        int k = (i * (xy.Length / 2) / n) * 2;
                        float x = originX + xy[k] * pixels;
                        float y = originY - xy[k + 1] * pixels;
                        float dx = x - positions[p], dy = y - positions[p + 1];
                        positions[p++] = x;
                        positions[p++] = y;
                        distance += dx * dx + dy * dy;
                    }
                    if (state.Frame != frame - 1 || state.Texture != mesh.TextureIndex ||
                        state.Length != xy.Length || n == 0 || distance > n * 64f * 64f)
                        state.Strength = 0;
                    else
                    {
                        // Saturate at subpixel speeds. Decay gently at reversals.
                        float meanSquare = distance / n;
                        const float halfSpeed = .025f; // screen pixels per frame
                        float target = meanSquare / (meanSquare + halfSpeed * halfSpeed);
                        state.Strength += (target - state.Strength) * (target > state.Strength ? .22f : .075f);
                        if (state.Strength < .002f) state.Strength = 0;
                    }
                    state.Frame = frame;
                    state.Texture = mesh.TextureIndex;
                    state.Length = xy.Length;
                    history[index] = state;
                    totalMotion += state.Strength;
                    tracked++;
                }
                if (lastStrength != state.Strength)
                {
                    lastStrength = state.Strength;
                    setFloat(motion, lastStrength);
                }
                float textureScale = resolutionScales != null && mesh.TextureIndex < resolutionScales.Length
                    ? resolutionScales[mesh.TextureIndex] : 1f;
                if (lastResolution != textureScale)
                {
                    lastResolution = textureScale;
                    setFloat(resolution, textureScale);
                }
            }
            internal void Mask(int mode) { set(mask, mode); }

            private const string Fragment = @"#version 130
uniform sampler2D atlas;
uniform sampler2D maskTex;
uniform int maskMode;
uniform float motion;
uniform float resolution;

// Reconstruct a smooth magnified edge without boosting contrast outside the
// source range. Four cubic weights collapse into three linear samples per axis.
vec4 cubic(vec2 uv, vec2 size) {
    vec2 p = uv * size - 0.5;
    vec2 f = fract(p);
    vec2 a = -0.5 * f * (1.0-f) * (1.0-f);
    vec2 c = 0.5 * f * (1.0 + f * (4.0 - 3.0*f));
    vec2 d = -0.5 * f*f * (1.0-f);
    vec2 bc = 1.0 - a - d;
    vec2 origin = floor(p) + 0.5;
    vec2 lo = (origin - 1.0)/size;
    vec2 mid = (origin + c/bc)/size;
    vec2 hi = (origin + 2.0)/size;
    vec4 value =
        a.y * (a.x*textureLod(atlas,lo,0.0) + bc.x*textureLod(atlas,vec2(mid.x,lo.y),0.0) + d.x*textureLod(atlas,vec2(hi.x,lo.y),0.0)) +
        bc.y * (a.x*textureLod(atlas,vec2(lo.x,mid.y),0.0) + bc.x*textureLod(atlas,mid,0.0) + d.x*textureLod(atlas,vec2(hi.x,mid.y),0.0)) +
        d.y * (a.x*textureLod(atlas,vec2(lo.x,hi.y),0.0) + bc.x*textureLod(atlas,vec2(mid.x,hi.y),0.0) + d.x*textureLod(atlas,hi,0.0));
    value.a = clamp(value.a,0.0,1.0);
    return vec4(clamp(value.rgb,0.0,value.a),value.a);
}
void main() {
    vec2 uv = gl_TexCoord[0].xy;
    vec2 size = vec2(textureSize(atlas,0));
    vec2 dx = dFdx(uv), dy = dFdy(uv);
    float footprint = max(length(dx*size),length(dy*size));
    // Suppress high frequencies as texels travel across sample boundaries.
    // Interpolate the mip bias and reconstruction thresholds without switching
    // kernels abruptly when a zoom or deformation crosses a texel boundary.
    // An AI-rebuilt atlas has twice the texel density. Scale only the
    // cubic/area-filter switch; the LOD below still uses real texels so mip
    // selection and physical resolution stay correct.
    float density = max(1.0, resolution);
    float lo = mix(0.95,0.65,motion) * density;
    float hi = mix(1.55,1.30,motion) * density;
    vec4 col;
    if (footprint < hi) col=cubic(uv,size);
    if (footprint > lo) {
        vec2 a = dx * 0.345 + dy * 0.115;
        vec2 b = dy * 0.345 - dx * 0.115;
        float lod = max(0.0,log2(footprint)-mix(1.22,0.60,motion));
        vec4 avg = (textureLod(atlas,uv+a,lod)+textureLod(atlas,uv-a,lod)+
                    textureLod(atlas,uv+b,lod)+textureLod(atlas,uv-b,lod))*0.25;
        if (footprint >= hi) col=avg;
        else col=mix(col,avg,smoothstep(lo,hi,footprint));
    }
    if (maskMode != 0) {
        vec2 maskUv = gl_FragCoord.xy / vec2(textureSize(maskTex, 0));
        float m = textureLod(maskTex, maskUv, 0.0).a;
        col *= maskMode == 1 ? m : 1.0-m;
    }
    gl_FragColor = col * gl_Color;
}";
        }
    }
}
