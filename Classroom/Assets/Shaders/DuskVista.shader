// 窗洞"远景"面片：把每个像素的世界位置与相机位置连成射线，
// 再求黄昏天空颜色。这样头部位置变化时窗外的天空/太阳会正确视差移动，
// 观感接近真正的开口；后期可替换为真实远景模型。
Shader "ClassroomVR/Dusk Vista"
{
    Properties
    {
        [HDR] _DuskZenith ("天顶 Color", Color) = (0.055, 0.070, 0.150, 1)
        [HDR] _DuskMid ("中天 Color", Color) = (0.300, 0.180, 0.320, 1)
        [HDR] _DuskHorizon ("地平线 Color", Color) = (1.000, 0.420, 0.160, 1)
        [HDR] _DuskSunColor ("太阳 Color", Color) = (1.000, 0.780, 0.460, 1)
        _DuskSunDir ("太阳方向 (指向太阳)", Vector) = (-0.94, 0.145, 0.20, 0)
        _DuskSunSize ("太阳大小", Range(0.0001, 0.02)) = 0.0009
        _DuskSunGlow ("太阳光晕", Float) = 1.5
        _DuskHaze ("地平线暖雾", Float) = 1.0
        _DuskClouds ("云量", Range(0, 1)) = 0.55
        [HDR] _DuskSilhouette ("远景剪影 Color", Color) = (0.020, 0.024, 0.045, 1)
        _DuskSkyline ("远景剪影强度", Range(0, 1)) = 0.8
        _DuskExposure ("曝光", Float) = 1.0
        [HDR] _DuskGlassTint ("玻璃偏色 Color", Color) = (1.0, 0.95, 0.88, 1)
        _DuskGlassWash ("玻璃压暗", Range(0, 1)) = 0.06
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "DuskVista"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "DuskSkyCommon.hlsl"

            float4 _DuskGlassTint;
            float _DuskGlassWash;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs inputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = inputs.positionCS;
                output.positionWS = inputs.positionWS;

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ray = normalize(input.positionWS - _WorldSpaceCameraPos);
                float3 col = DuskSkyColor(ray, _Time.y);

                // A hair of window glass: slight tint + a soft top-to-bottom wash so
                // the pane reads as glass instead of a hole cut in the wall.
                float wash = _DuskGlassWash;
                col *= lerp(1.0, 0.86, wash);
                col *= _DuskGlassTint.rgb;

                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
