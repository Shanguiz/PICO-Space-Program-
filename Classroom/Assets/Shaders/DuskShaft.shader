// 阳光光柱（丁达尔效应）用的加法混合面片。
// uv.y = 0 在窗口一端，uv.y = 1 在光柱末端。
Shader "ClassroomVR/Dusk Shaft"
{
    Properties
    {
        [HDR] _Tint ("颜色 Color", Color) = (1.0, 0.72, 0.42, 1)
        _Intensity ("强度", Float) = 0.35
        _EdgeSoftness ("边缘柔化", Range(0.02, 1)) = 0.55
        _EndFade ("末端衰减", Range(0.05, 1)) = 0.75
        _NoiseStrength ("噪声扰动", Range(0, 1)) = 0.35
        _NoiseScale ("噪声缩放", Float) = 3.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha One
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "DuskShaft"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _EdgeSoftness;
                float _EndFade;
                float _NoiseStrength;
                float _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash11(float n)
            {
                return frac(sin(n * 127.1) * 43758.5453);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash11(i.x + i.y * 57.0);
                float b = Hash11(i.x + 1.0 + i.y * 57.0);
                float c = Hash11(i.x + (i.y + 1.0) * 57.0);
                float d = Hash11(i.x + 1.0 + (i.y + 1.0) * 57.0);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;

                // soft left/right edges
                float edge = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, abs(uv.x * 2.0 - 1.0));

                // fade out toward the far end of the shaft
                float fade = saturate(1.0 - smoothstep(_EndFade * 0.35, _EndFade, uv.y));

                // fade in right at the window, so the quad never shows a hard edge there
                fade *= smoothstep(0.0, 0.12, uv.y);

                // slow dust breakup
                float n = ValueNoise(float2(uv.x * _NoiseScale, uv.y * _NoiseScale * 0.35 + _Time.y * 0.05));
                n = lerp(1.0, n, _NoiseStrength);

                float alpha = edge * fade * n;
                return float4(_Tint.rgb * _Intensity, _Tint.a * alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
