Shader "PokretArena/Water"
{
    // Sea and river: small moving waves, the sky's own picture mirrored in them (more at a flat angle), the sun's
    // glitter, a lighter colour near the shore. Opaque and without extra passes, so it stays cheap on the phone.
    Properties
    {
        _Deep ("Deep", Color) = (0.02, 0.2, 0.28, 1)
        _Shallow ("Shallow", Color) = (0.16, 0.5, 0.5, 1)
        _Shore ("Shore z, width", Vector) = (-1000, 1, 0, 0)
        _Flow ("Flow (x, z)", Vector) = (0.05, -0.12, 0, 0)
        _Offset ("Moved by (x, z)", Vector) = (0, 0, 0, 0)
        _Size ("Wave size", Float) = 1
        _Strength ("Wave strength", Float) = 0.12
        [NoScaleOffset] _SkyTex ("Sky", Cube) = "grey" {}
        _SkyTurn ("Sky turn", Float) = 0
        _SkyLight ("Sky light", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURECUBE(_SkyTex); SAMPLER(sampler_SkyTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow;
                float4 _Shore, _Flow, _Offset, _SkyTex_HDR;
                float _Size, _Strength, _SkyTurn, _SkyLight;
            CBUFFER_END

            struct Input { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD2; };

            Data Vert(Input v)
            {
                Data o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.world = TransformObjectToWorld(v.position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            float2 Wave(float2 p, float2 direction, float length, float speed, float height)
            {
                float k = 6.2832 / length;
                return direction * (k * height * cos(dot(p, direction) * k + _Time.y * speed));
            }

            half4 Frag(Data i) : SV_Target
            {
                float3 toEye = GetCameraPositionWS() - i.world;
                float away = length(toEye);
                toEye /= away;
                float2 p = (i.world.xz - _Offset.xy) / _Size + _Flow.xy * _Time.y;
                // Bent coordinates, so the waves do not line up in a grid.
                p += 0.35 * sin(p.yx * 0.7 + _Time.y * 0.25);
                float2 slope = Wave(p, float2(0.28, 0.96), 3.1, 1.3, 0.09) + Wave(p, float2(-0.62, 0.78), 1.7, 1.9, 0.045)
                    + Wave(p, float2(0.81, 0.59), 0.83, 2.7, 0.02) + Wave(p, float2(-0.95, 0.31), 0.41, 3.9, 0.009) + Wave(p, float2(0.12, -0.99), 0.23, 5.1, 0.004);
                // Far waves are smaller than a pixel: flatten them instead of flickering.
                float near = saturate(18.0 / away);
                float3 n = normalize(float3(-slope.x * _Strength * near, 0.12, -slope.y * _Strength * near));

                float3 mirrored = reflect(-toEye, n);
                mirrored.y = abs(mirrored.y) + 0.02;
                float s, c;
                sincos(radians(_SkyTurn), s, c);
                float3 look = float3(c * mirrored.x + s * mirrored.z, mirrored.y, -s * mirrored.x + c * mirrored.z);
                half4 raw = SAMPLE_TEXTURECUBE_LOD(_SkyTex, sampler_SkyTex, look, 2);
                half3 sky = DecodeHDREnvironment(raw, _SkyTex_HDR) * _SkyLight;
                sky = min(sky, 1.6);

                Light sun = GetMainLight();
                half shore = saturate((i.world.z - _Shore.x) / _Shore.y);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, shore) * (0.45 + 0.35 * sun.color * saturate(sun.direction.y));
                half fresnel = 0.03 + 0.97 * pow(1.0 - saturate(dot(n, toEye)), 5.0);
                half3 colour = lerp(body, sky, min(fresnel, 0.8));
                float glitter = pow(saturate(dot(n, normalize(sun.direction + toEye))), 380.0);
                colour += sun.color * min(glitter * 2.0, 1.2) * near;
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
