// The seven-layer reveal of a generated scene (Sahne Atölyesi's "forge", ported from the web viewer).
// Global: _ForgeCut (world height the scene is built up to), _ForgeLight (flat clay light -> real light),
// _ForgeEmit, _ForgeEdge (the glowing seam colour), _ForgeClay (the clay colour).
// Per material: _Clay (1 = clay, 0 = flat colour), _Mat (texture dissolves in), _Appear (detail objects dissolve in).
Shader "WorkplaceStudio/ForgeReveal"
{
    Properties
    {
        _BaseMap ("Base map", 2D) = "white" {}
        _BaseColor ("Base colour", Color) = (1, 1, 1, 1)
        _FlatColor ("Flat colour", Color) = (0.7, 0.7, 0.7, 1)
        _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _Clay ("Clay", Range(0, 1)) = 1
        _Mat ("Material", Range(0, 1)) = 0
        _Appear ("Appear", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float4 _BaseColor; float4 _FlatColor; float4 _EmissionColor;
                float _Clay; float _Mat; float _Appear;
            CBUFFER_END
            float _ForgeCut; float _ForgeLight; float _ForgeEmit; float4 _ForgeEdge; float4 _ForgeClay;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };

            float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float ValueNoise(float3 x)
            {
                float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            float Fbm(float3 p) { return 0.58 * ValueNoise(p) + 0.3 * ValueNoise(p * 2.03) + 0.12 * ValueNoise(p * 4.1); }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 p = input.positionWS;
                // I · Form: the scene rises from the floor behind a ragged, glowing seam.
                float cut = _ForgeCut + (Fbm(p * 4.0) - 0.5) * 0.16;
                clip(cut - p.y);
                float cutEdge = 1.0 - smoothstep(0.0, 0.05, cut - p.y);
                // V · Detail: small objects dissolve in.
                float a = Fbm(p * 11.0 + 3.1);
                if (_Appear < 0.999) clip(_Appear * 1.1 - 0.05 - a);
                float appearEdge = _Appear < 0.999 ? saturate(1.0 - (_Appear * 1.1 - 0.05 - a) * 18.0) : 0.0;
                // II · Colour and III · Material: clay -> flat colour -> the real texture, in noisy patches.
                float m = Fbm(p * 2.6 + 7.0);
                float threshold = _Mat * 1.12 - 0.06;
                float mask = smoothstep(m - 0.03, m + 0.03, threshold);
                float3 textured = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                float3 flatColour = lerp(_FlatColor.rgb, _ForgeClay.rgb, _Clay);
                float3 albedo = lerp(flatColour, textured, mask);
                float matEdge = (_Mat > 0.001 && _Mat < 0.999) ? saturate(1.0 - abs(m - threshold) * 34.0) : 0.0;
                // IV · Light: from even clay-studio light to the scene's sun and sky.
                float3 n = normalize(front ? input.normalWS : -input.normalWS);
                Light sun = GetMainLight();
                float3 lit = albedo * (SampleSH(n) + sun.color * saturate(dot(n, sun.direction)));
                float3 studio = albedo * lerp(0.8, 1.3, saturate(n.y * 0.5 + 0.5));
                float3 colour = lerp(studio, lit, _ForgeLight);
                // VI · Atmosphere: lamps and screens start to glow.
                colour += _EmissionColor.rgb * _ForgeEmit;
                colour += _ForgeEdge.rgb * (cutEdge * 2.6 + matEdge * 0.7 + appearEdge * 2.2);
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
