Shader "VrPlayer/Video"
{
    Properties { _MainTex ("Video", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "VrMapping.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            int _Projection, _Layout;
            float _Coverage, _Zoom;
            float3 _HeadForward;
            float4 _MainTex_TexelSize;   // 1/width, 1/height, width, height
            int _VideoFilter;            // 0 = bilinear, 1 = bicubic smooth, 2 = bicubic sharp

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 dir : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.dir = v.positionOS.xyz;
                return o;
            }

            // One bilinear tap, kept inside this eye's part of the frame.
            float3 Tap(float2 uv, float4 bounds)
            {
                return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv, bounds.xy, bounds.zw), 0).rgb;
            }

            // Cubic B-spline in four bilinear taps: hides the source pixel grid, slightly soft.
            float3 BicubicSmooth(float2 uv, float4 b)
            {
                float2 p = uv * _MainTex_TexelSize.zw - 0.5;
                float2 i = floor(p), f = p - i, f2 = f * f, f3 = f2 * f;
                float2 w0 = (1 - f) * (1 - f) * (1 - f) / 6;
                float2 w1 = (3 * f3 - 6 * f2 + 4) / 6;
                float2 w3 = f3 / 6;
                float2 g0 = w0 + w1, g1 = 1 - g0;
                float2 t0 = (i - 0.5 + w1 / g0) * _MainTex_TexelSize.xy;
                float2 t1 = (i + 1.5 + w3 / g1) * _MainTex_TexelSize.xy;
                return g0.y * (g0.x * Tap(t0, b) + g1.x * Tap(float2(t1.x, t0.y), b))
                     + g1.y * (g0.x * Tap(float2(t0.x, t1.y), b) + g1.x * Tap(t1, b));
            }

            // Catmull-Rom in nine bilinear taps: keeps edges crisp with less stair-stepping.
            float3 BicubicSharp(float2 uv, float4 b)
            {
                float2 p = uv * _MainTex_TexelSize.zw;
                float2 c = floor(p - 0.5) + 0.5, f = p - c;
                float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
                float2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
                float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
                float2 w3 = f * f * (-0.5 + 0.5 * f);
                float2 w12 = w1 + w2;
                float2 t0 = (c - 1) * _MainTex_TexelSize.xy;
                float2 t1 = (c + w2 / w12) * _MainTex_TexelSize.xy;
                float2 t3 = (c + 2) * _MainTex_TexelSize.xy;
                float3 sum =
                    (Tap(t0, b) * w0.x + Tap(float2(t1.x, t0.y), b) * w12.x + Tap(float2(t3.x, t0.y), b) * w3.x) * w0.y +
                    (Tap(float2(t0.x, t1.y), b) * w0.x + Tap(t1, b) * w12.x + Tap(float2(t3.x, t1.y), b) * w3.x) * w12.y +
                    (Tap(float2(t0.x, t3.y), b) * w0.x + Tap(float2(t1.x, t3.y), b) * w12.x + Tap(t3, b) * w3.x) * w3.y;
                return saturate(sum);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv;
                if (_Projection != 0)
                {
                    float3 d = VrZoom(normalize(i.dir), _HeadForward, _Zoom);
                    if (!VrProject(d, _Projection, _Coverage, uv)) return half4(0, 0, 0, 1);
                }
                uv = VrLayout(uv, _Layout, unity_StereoEyeIndex);
                float4 bounds = VrEyeBounds(_Layout, unity_StereoEyeIndex, _MainTex_TexelSize.xy);
                // Explicit mip 0 in Tap: the longitude seam would otherwise pick a tiny mip.
                if (_VideoFilter == 1) return half4(BicubicSmooth(uv, bounds), 1);
                if (_VideoFilter == 2) return half4(BicubicSharp(uv, bounds), 1);
                return half4(Tap(uv, bounds), 1);
            }
            ENDHLSL
        }
    }
}
