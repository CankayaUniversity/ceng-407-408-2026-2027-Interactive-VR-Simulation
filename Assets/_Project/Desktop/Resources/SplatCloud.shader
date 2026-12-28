// A 3D Gaussian splat cloud (SplatCloud.cs): one instance per splat, six vertices per instance, drawn back to front
// in the order of _Order with premultiplied blending. Colours arrive as sRGB values.
Shader "WorkplaceStudio/SplatCloud"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Splat"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float> _Centres;      // 3 floats per splat, object space
            StructuredBuffer<float> _Covariances;  // 6 floats per splat: xx xy xz yy yz zz
            StructuredBuffer<uint> _Colours;       // R | G << 8 | B << 16 | A << 24
            StructuredBuffer<uint> _Order;         // splat index per instance, far first
            float4x4 _SplatToWorld;
            float _Linear;
            float4x4 _GlowBox;                     // world to the box of a marked thing, inside from -0.5 to 0.5
            float4 _Glow;                          // its light; alpha 0: none

            static const float Sigma = 2.8284271;      // the quad reaches 2.83 standard deviations
            static const float MaximumExtent = 1500.0; // half size of a quad in pixels, at most
            static const float2 Corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };

            struct Varyings { float4 positionCS : SV_POSITION; float2 offset : TEXCOORD0; float4 colour : TEXCOORD1; };

            Varyings Collapsed() { Varyings o; o.positionCS = float4(2, 2, 2, 1); o.offset = 0; o.colour = 0; return o; }

            Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                uint i = _Order[instanceId];
                float3 centre = float3(_Centres[3 * i], _Centres[3 * i + 1], _Centres[3 * i + 2]);
                uint k = 6 * i;
                float3x3 sigma = float3x3(_Covariances[k], _Covariances[k + 1], _Covariances[k + 2],
                                          _Covariances[k + 1], _Covariances[k + 3], _Covariances[k + 4],
                                          _Covariances[k + 2], _Covariances[k + 4], _Covariances[k + 5]);
                float3 view = mul(UNITY_MATRIX_V, mul(_SplatToWorld, float4(centre, 1))).xyz;
                float depth = -view.z;
                if (depth < _ProjectionParams.y) return Collapsed();
                float4 clip = mul(UNITY_MATRIX_P, float4(view, 1));
                float fx = UNITY_MATRIX_P[0][0], fy = UNITY_MATRIX_P[1][1];
                // Jacobian of the pixel position in the view-space centre; the centre is kept within 1.3 times the view cone.
                float tx = clamp(view.x / depth, -1.3 / abs(fx), 1.3 / abs(fx)) * depth;
                float ty = clamp(view.y / depth, -1.3 / abs(fy), 1.3 / abs(fy)) * depth;
                float2 halfScreen = 0.5 * _ScreenParams.xy;
                float3 j0 = float3(fx / depth, 0, fx * tx / (depth * depth)) * halfScreen.x;
                float3 j1 = float3(0, fy / depth, fy * ty / (depth * depth)) * halfScreen.y;
                float3x3 toView = mul((float3x3)UNITY_MATRIX_V, (float3x3)_SplatToWorld);
                float3 m0 = mul(j0, toView), m1 = mul(j1, toView);
                float a = dot(m0, mul(sigma, m0)), b = dot(m0, mul(sigma, m1)), c = dot(m1, mul(sigma, m1));
                float mid0 = 0.5 * (a + c);
                if (Sigma * sqrt(max(mid0 + sqrt(max(mid0 * mid0 - (a * c - b * b), 0)), 0)) < 0.5) return Collapsed();
                a += 0.3; c += 0.3; // a splat never gets thinner than a pixel
                float mid = 0.5 * (a + c);
                float radius = sqrt(max(0.1, mid * mid - (a * c - b * b)));
                float l1 = mid + radius, l2 = max(mid - radius, 0.1);
                float2 major = float2(b, l1 - a);
                float length1 = length(major);
                major = length1 > 1e-6 ? major / length1 : float2(1, 0);
                float2 minor = float2(major.y, -major.x);
                float e1 = min(Sigma * sqrt(l1), MaximumExtent), e2 = min(Sigma * sqrt(l2), MaximumExtent);
                float2 corner = Corners[vertexId];
                float2 offsetNdc = (corner.x * e1 * major + corner.y * e2 * minor) / halfScreen;
                float2 reach = max(e1, e2) / halfScreen;
                float2 ndc = clip.xy / clip.w;
                if (abs(ndc.x) > 1 + reach.x || abs(ndc.y) > 1 + reach.y) return Collapsed();

                uint packed = _Colours[i];
                float4 rgba = float4(packed & 255, (packed >> 8) & 255, (packed >> 16) & 255, packed >> 24) / 255.0;
                if (_Linear > 0.5) rgba.rgb = rgba.rgb <= 0.04045 ? rgba.rgb / 12.92 : pow((rgba.rgb + 0.055) / 1.055, 2.4);
                if (_Glow.a > 0 && all(abs(mul(_GlowBox, mul(_SplatToWorld, float4(centre, 1))).xyz) < 0.5)) rgba.rgb = lerp(rgba.rgb, _Glow.rgb, _Glow.a);
                Varyings o;
                o.positionCS = float4(clip.xy + offsetNdc * clip.w, clip.z, clip.w);
                o.offset = corner * Sigma;
                o.colour = rgba;
                return o;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float alpha = exp(-0.5 * dot(input.offset, input.offset)) * input.colour.a;
                if (alpha < 1.0 / 255.0) discard;
                return float4(input.colour.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
