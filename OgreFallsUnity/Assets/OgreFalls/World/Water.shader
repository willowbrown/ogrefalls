// Sea and lake water for URP: rolling Gerstner waves, colour by depth (clear in the shallows, deep blue offshore),
// sky reflection by Fresnel, sun glints, and foam where it meets the shore. Needs the camera depth texture (on in the
// pipeline asset).
Shader "OgreFalls/Water"
{
    Properties
    {
        _ShallowColor ("Shallow colour", Color) = (0.18, 0.55, 0.55, 0.25)
        _DeepColor ("Deep colour", Color) = (0.03, 0.17, 0.27, 0.92)
        _DepthFade ("Depth to deep colour", Float) = 2.2
        _FoamColor ("Foam colour", Color) = (0.92, 0.95, 0.97, 1)
        _FoamWidth ("Shore foam width", Float) = 0.22
        _WaveA ("Wave A (dir xy, steepness, length)", Vector) = (1, 0.4, 0.12, 7)
        _WaveB ("Wave B", Vector) = (-0.3, 1, 0.1, 4.3)
        _WaveC ("Wave C", Vector) = (0.6, -0.8, 0.08, 2.1)
        _WaveScale ("Wave height", Float) = 1
        _CalmRect ("Waves calm outside (xmin, zmin, xmax, zmax)", Vector) = (-1000, -1000, 1000, 1000)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.94
        _SkyHorizon ("Sky at the horizon", Color) = (0.68, 0.76, 0.84, 1)
        _SkyZenith ("Sky overhead", Color) = (0.25, 0.45, 0.75, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor, _SkyHorizon, _SkyZenith;
                float _DepthFade, _FoamWidth, _WaveScale, _Smoothness;
                float4 _WaveA, _WaveB, _WaveC, _CalmRect;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            // One Gerstner wave: moves the point and adds to the tangent and binormal.
            float3 Gerstner(float4 wave, float3 p, inout float3 tangent, inout float3 binormal)
            {
                float steep = wave.z, len = wave.w;
                float k = 2 * PI / len;
                float c = sqrt(9.8 / k);
                float2 d = normalize(wave.xy);
                float f = k * (dot(d, p.xz) - c * _Time.y * 0.6);
                float2 outside = max(max(_CalmRect.xy - p.xz, p.xz - _CalmRect.zw), 0);
                float calm = 1 - saturate(max(outside.x, outside.y) / 8.0);
                steep *= calm;
                float a = steep / k * _WaveScale;
                tangent += float3(-d.x * d.x * steep * sin(f), d.x * steep * cos(f), -d.x * d.y * steep * sin(f)) * _WaveScale;
                binormal += float3(-d.x * d.y * steep * sin(f), d.y * steep * cos(f), -d.y * d.y * steep * sin(f)) * _WaveScale;
                return float3(d.x * a * cos(f), a * sin(f), d.y * a * cos(f));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 tangent = float3(1, 0, 0), binormal = float3(0, 0, 1);
                float3 q = p;
                q += Gerstner(_WaveA, p, tangent, binormal);
                q += Gerstner(_WaveB, p, tangent, binormal);
                q += Gerstner(_WaveC, p, tangent, binormal);
                o.positionWS = q;
                o.normalWS = normalize(cross(binormal, tangent));
                o.positionCS = TransformWorldToHClip(q);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Small ripples on top of the big waves, in the fragment (cheap value noise).
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Ripples(float2 p)
            {
                float t = _Time.y;
                return VNoise(p * 3.1 + float2(t * 0.35, t * 0.21)) * 0.5 + VNoise(p * 6.7 - float2(t * 0.27, t * 0.4)) * 0.3
                     + VNoise(p * 13.0 + float2(-t * 0.5, t * 0.6)) * 0.2;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float surfaceDepth = i.screenPos.w;
                float thickness = max(sceneDepth - surfaceDepth, 0);

                // Bend the normal with the ripples.
                float e = 0.05;
                float r0 = Ripples(i.positionWS.xz), rx = Ripples(i.positionWS.xz + float2(e, 0)), rz = Ripples(i.positionWS.xz + float2(0, e));
                float fade = saturate(surfaceDepth / 40.0);   // ripples blur out with distance
                float3 n = normalize(i.normalWS + float3(r0 - rx, 0, r0 - rz) * lerp(0.7, 0.15, fade));

                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float depthT = saturate(thickness / _DepthFade);
                half4 water = lerp(_ShallowColor, _DeepColor, depthT);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = saturate(dot(n, sun.direction));
                half3 col = water.rgb * (0.35 + 0.65 * ndl * sun.color * sun.shadowAttenuation) + water.rgb * SampleSH(n) * 0.6;

                // Sky reflection, stronger at grazing angles.
                float fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(n, viewDir)), 5);
                float3 refl = reflect(-viewDir, n);
                half3 sky = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, saturate(refl.y * 1.6));   // set to match the sky by WorldBuilder
                col = lerp(col, sky, saturate(fresnel));

                // Sun glints.
                float3 h = normalize(sun.direction + viewDir);
                float spec = pow(saturate(dot(n, h)), 300 * _Smoothness) * 2.5;
                col += spec * sun.color * sun.shadowAttenuation;

                // Foam at the shore and on wave crests.
                float foamNoise = Ripples(i.positionWS.xz * 1.7);
                float shore = 1 - saturate(thickness / _FoamWidth);
                float crest = saturate((i.positionWS.y - 0.16 * _WaveScale) * 5);
                float foam = saturate(shore * 1.4 - foamNoise * 0.6) + saturate(crest * foamNoise - 0.35);
                col = lerp(col, _FoamColor.rgb * (0.6 + 0.4 * ndl), saturate(foam));

                float alpha = saturate(lerp(water.a, 1, max(fresnel, foam)));
                alpha *= saturate(thickness / 0.04);   // soft edge where it meets the sand
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
