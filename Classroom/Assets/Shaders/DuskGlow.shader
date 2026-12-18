// 径向柔光贴片：地面夕阳暖光斑、灯罩光晕等。
Shader "ClassroomVR/Dusk Glow"
{
    Properties
    {
        [HDR] _Tint ("颜色 Color", Color) = (1.0, 0.66, 0.32, 1)
        _Intensity ("强度", Float) = 0.6
        _CoreSize ("核心半径", Range(0.05, 1)) = 0.35
        _Softness ("边缘柔和度", Range(0.02, 2)) = 1.1
        _Aspect ("长宽比补偿", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha One
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "DuskGlow"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _CoreSize;
                float _Softness;
                float _Aspect;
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

                float2 p = input.uv * 2.0 - 1.0;
                p.x *= _Aspect;
                float radius = length(p);

                float core = saturate(1.0 - smoothstep(_CoreSize, 1.0, radius));
                float glow = pow(core, _Softness);

                return float4(_Tint.rgb * _Intensity, _Tint.a * glow);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
