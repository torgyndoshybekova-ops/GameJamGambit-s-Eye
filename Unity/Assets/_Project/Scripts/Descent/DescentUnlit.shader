// Opaque, unlit, vertex-coloured surface for the descent shaft. No real-time lights or shadows:
// shape comes from a fixed fake light, depth from a global fog that thickens chapter by chapter.
// Vertex alpha marks self-lit parts (runes, flames, the Eye) that glow through the fog.
Shader "Gambit/Descent Unlit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("Glow strength", Float) = 1
        _VertexWeight ("Use vertex colour (0 = solid tint)", Float) = 1
        _PaintStrength ("Painted stone detail", Range(0, 1.5)) = 0
        _PaintScale ("Painted detail scale", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Descent"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Glow;
                half _VertexWeight;
                half _PaintStrength;
                half _PaintScale;
            CBUFFER_END

            TEXTURE2D(_GambitPaintTex);       // hand-painted stone, mean 0.5 (Art/Scripts/gen_gambit_paint.py)
            SAMPLER(sampler_GambitPaintTex);

            half4 _DescentFogColor;   // rgb fog, a unused
            float4 _DescentFogRange;  // x near, y far, z height fog strength, w eye pulse 0..1
            half4 _DescentEyeColor;   // pulsing red-violet light from the bottom of the shaft
            half4 _DescentKeyColor;   // cool torch light from above

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                half4 vertex = lerp(half4(1, 1, 1, 1), input.color, _VertexWeight);
                half3 albedo = vertex.rgb * _Color.rgb;
                // Painted stone in object space (the shaft layers move while falling), never on self-lit parts.
                if (_PaintStrength > 0.001h)
                {
                    float3 p = input.positionOS * _PaintScale;
                    half3 w = pow(abs(normalize(input.normalOS)), 4.0h);
                    w /= max(w.x + w.y + w.z, 1e-3h);
                    half3 paint = SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, p.zy).rgb * w.x
                                + SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, p.xz + 0.37).rgb * w.y
                                + SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, p.xy + 0.71).rgb * w.z;
                    albedo *= lerp(half3(1, 1, 1), paint * 2.0h, _PaintStrength * (1.0h - saturate(vertex.a * 2.0h)));
                }
                // Outside the descent (Ride, expedition) the globals are unset: plain light, no fog.
                bool descent = _DescentFogRange.y > 0.001;
                half3 keyColor = descent ? _DescentKeyColor.rgb : half3(1, 1, 1);
                // Key light from above-front, eye light from below: the deeper the chapter, the redder the underside.
                half key = saturate(dot(n, normalize(float3(-0.35, 0.8, -0.45)))) * 0.75 + 0.25;
                half under = saturate(-n.y * 0.7 + 0.3) * (0.35 + 0.65 * _DescentFogRange.w);
                half3 lit = albedo * (key * keyColor + under * _DescentEyeColor.rgb * 0.9);
                half glow = vertex.a * _Glow;
                lit = lerp(lit, albedo * (1.6 + 0.8 * _DescentFogRange.w), saturate(glow));

                float distance = length(input.positionWS - _WorldSpaceCameraPos);
                half fog = saturate((distance - _DescentFogRange.x) / max(0.01, _DescentFogRange.y - _DescentFogRange.x));
                // Deeper (lower) geometry sinks into the fog faster: the shaft has no visible bottom.
                fog = saturate(fog + saturate(-input.positionWS.y * 0.02) * _DescentFogRange.z);
                fog *= 1.0 - saturate(glow) * 0.65;
                fog = descent ? fog : 0;
                return half4(lerp(lit, _DescentFogColor.rgb, fog), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
