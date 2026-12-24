Shader "ThirdLoser/MarsRealSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.46, 0.24, 0.14, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.74, 0.43, 0.25, 1)
        _HorizonColor ("Horizon Dust Color", Color) = (0.86, 0.58, 0.38, 1)
        _GroundColor ("Ground Color", Color) = (0.28, 0.13, 0.08, 1)
        _SunColor ("Sun Color", Color) = (1.0, 0.88, 0.72, 1)
        _SunDir ("Sun Direction", Vector) = (0.5, 0.35, -0.7, 0)
        _SunSize ("Sun Size", Range(0.005, 0.08)) = 0.018
        _HazePower ("Horizon Haze", Range(1.0, 8.0)) = 3.2
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                float4 _SunDir;
                float _SunSize;
                float _HazePower;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dirWS);
                float h = dir.y;

                // Degradê do céu (horizonte empoeirado -> meio âmbar -> zênite mais escuro)
                half3 sky = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, saturate(pow(max(h, 0.0), 0.55) * 1.4));
                sky = lerp(sky, _ZenithColor.rgb, saturate(pow(max(h, 0.0), 1.35)));

                // Faixa densa de poeira colada no horizonte
                float horizonGlow = pow(1.0 - saturate(abs(h)), _HazePower);
                sky = lerp(sky, _HorizonColor.rgb * 1.06, horizonGlow * 0.45);

                // Abaixo do horizonte
                if (h < 0.0)
                {
                    sky = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-h * 4.0));
                }

                // Sol marciano pequeno com halo atmosférico poeirento
                float3 sunDir = normalize(_SunDir.xyz);
                float sunDot = max(dot(dir, sunDir), 0.0);
                float sunDisc = smoothstep(1.0 - _SunSize * 0.08, 1.0 - _SunSize * 0.02, sunDot);
                float sunHalo = pow(sunDot, 22.0) * 0.35 + pow(sunDot, 140.0) * 0.45;
                sky += _SunColor.rgb * (sunDisc * 2.0 + sunHalo) * saturate(h * 6.0 + 0.5);

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
