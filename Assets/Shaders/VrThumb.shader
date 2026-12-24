// Left-eye, de-warped view of one frame (90 degree horizontal FOV, 16:9). Used with Graphics.Blit.
Shader "Hidden/VrPlayer/Thumb"
{
    Properties { _MainTex ("Frame", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "VrMapping.hlsl"
            sampler2D _MainTex;
            int _Projection, _Layout;
            float _Coverage, _Yaw, _Pitch;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                if (_Projection != 0)
                {
                    float3 d = normalize(float3((i.uv.x - 0.5) * 2.0, (i.uv.y - 0.5) * 1.125, 1.0));
                    d = float3(d.x, d.y * cos(_Pitch) + d.z * sin(_Pitch), d.z * cos(_Pitch) - d.y * sin(_Pitch));
                    d = float3(d.x * cos(_Yaw) + d.z * sin(_Yaw), d.y, d.z * cos(_Yaw) - d.x * sin(_Yaw));
                    if (!VrProject(d, _Projection, _Coverage, uv)) return fixed4(0, 0, 0, 1);
                }
                return fixed4(tex2D(_MainTex, VrLayout(uv, _Layout, 0)).rgb, 1);
            }
            ENDCG
        }
    }
}
