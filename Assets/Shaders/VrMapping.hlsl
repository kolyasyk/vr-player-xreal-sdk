// Per-pixel ray mapping. The math mirrors Assets/Scripts/Render/RayMath.cs.
#ifndef VR_MAPPING_INCLUDED
#define VR_MAPPING_INCLUDED

float3 VrZoom(float3 d, float3 f, float zoom)
{
    float c = clamp(dot(d, f), -1.0, 1.0);
    float3 side = d - f * c;
    float len = length(side);
    if (len < 1e-5) return d;
    float a = min(acos(c) / zoom, 3.14159265);
    return f * cos(a) + side / len * sin(a);
}

// Returns false when the ray misses the video. 1 = equirect, 2 = fisheye.
bool VrProject(float3 d, int projection, float coverage, out float2 uv)
{
    if (projection == 1) {
        uv = float2(0.5 + atan2(d.x, d.z) / coverage, 0.5 + asin(clamp(d.y, -1.0, 1.0)) / 3.14159265);
        return uv.x >= 0.0 && uv.x <= 1.0;
    }
    float r = acos(clamp(d.z, -1.0, 1.0)) / coverage;
    float len = length(d.xy);
    float2 axis = len > 1e-6 ? d.xy / len : float2(1.0, 0.0);
    uv = 0.5 + r * axis;
    return r <= 0.5;
}

// Clamped so bilinear sampling never bleeds into the other eye's picture.
float2 VrLayout(float2 uv, int layout, int eye)
{
    if (layout == 1) uv.x = eye * 0.5 + clamp(uv.x * 0.5, 0.0003, 0.4997);
    if (layout == 2) uv.y = (1 - eye) * 0.5 + clamp(uv.y * 0.5, 0.0003, 0.4997);
    return uv;
}

// This eye's part of the frame as (min.xy, max.xy), half a texel in from the edges.
float4 VrEyeBounds(int layout, int eye, float2 texel)
{
    float4 b = float4(0, 0, 1, 1);
    if (layout == 1) { b.x = eye * 0.5; b.z = b.x + 0.5; }
    if (layout == 2) { b.y = (1 - eye) * 0.5; b.w = b.y + 0.5; }
    return b + float4(0.5 * texel, -0.5 * texel);
}
#endif
