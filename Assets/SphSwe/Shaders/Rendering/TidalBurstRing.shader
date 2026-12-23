Shader "Custom/TidalBurstRing"
{
    Properties
    {
        [MainColor] _RingColor("Ring Color", Color) = (0.0, 1.5, 3.0, 1.0)
        _ExpansionProgress("Expansion Progress", Range(0, 1)) = 0.0
        _RingHalfWidth("Ring Half Width", Range(0.001, 0.5)) = 0.08
        _EdgeSoftness("Edge Softness", Range(0.001, 0.25)) = 0.04
        _Intensity("Intensity", Range(0.0, 10.0)) = 0.2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "TidalBurstRing"
            
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            ColorMask RGB
            
            HLSLPROGRAM

            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TidalBurstRingMaterialProperties.hlsl"
            
            struct VertexInput
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct FragmentInput
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            
            FragmentInput Vertex(VertexInput input)
            {
                FragmentInput output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }
            
            float4 Fragment(FragmentInput input) : SV_Target
            {
                float2 uvFromQuadCenter = input.uv * 2.0 - 1.0;
                float pixelDistanceFromQuadCenter = length(uvFromQuadCenter);
                float pixelDistanceFromRingCenterline = abs(pixelDistanceFromQuadCenter - _ExpansionProgress);
                
                float ringFadeEndDistance = _RingHalfWidth + _EdgeSoftness;
                half ringMask = 1.0h - smoothstep(_RingHalfWidth, ringFadeEndDistance, pixelDistanceFromRingCenterline);
                half expansionFade = saturate(1.0h - _ExpansionProgress);
                
                half alpha = ringMask * expansionFade * _RingColor.a;
                half3 color = _RingColor.rgb * _Intensity;

                return half4(color, alpha);
            }
            
            ENDHLSL
        }
    }
}
