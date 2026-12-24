Shader "ThirdLoser/BeeVisionHex"
{
    Properties
    {
        _HexScale ("Hex Scale", Float) = 24.0
        _LineWidth ("Line Width", Range(0.01, 0.25)) = 0.055
        _TintColor ("UV Tint", Color) = (0.30, 0.10, 0.90, 1)
        _LineColor ("Hex Line Color", Color) = (0.55, 0.95, 1.0, 1)
        _Intensity ("Intensity", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Overlay+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float _HexScale;
                float _LineWidth;
                half4 _TintColor;
                half4 _LineColor;
                float _Intensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float HexDist(float2 p)
            {
                p = abs(p);
                float c = dot(p, normalize(float2(1.0, 1.7320508)));
                return max(c, p.x);
            }

            float HexGrid(float2 uv, float scale)
            {
                float2 p = uv * scale;
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;

                float2 a = (p - r * floor(p / r)) - h;
                float2 b = ((p - h) - r * floor((p - h) / r)) - h;

                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                return 0.5 - HexDist(gv);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_Intensity <= 0.001) discard;

                float2 uv = IN.uv;
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float2 centered = (uv - 0.5) * float2(aspect, 1.0);

                float d = HexGrid(centered, _HexScale);
                float edge = 1.0 - smoothstep(0.0, _LineWidth, d);

                float distCenter = length(uv - 0.5) * 1.45;
                float vignette = saturate(distCenter * distCenter);
                float pulse = 0.88 + 0.12 * sin(_Time.y * 4.0 - distCenter * 8.0);

                half3 col = lerp(_TintColor.rgb, _LineColor.rgb, edge);
                float alpha = (0.08 + vignette * 0.25 + edge * (0.20 + vignette * 0.50)) * pulse * _Intensity;

                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
