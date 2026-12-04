// Gambit's Eye: copy of Horse/Ride Surface for the story board only (StoryBoard3D swaps the ribbon's runtime
// materials to it). Adds a hand-painted triplanar stone texture and warm torch pools. Ride keeps its own shader.
Shader "Gambit/Painted Surface"
{
    Properties
    {
        _Color ("Base Color", Color) = (1, 1, 1, 1)
        _ShadeMin ("Ambient Floor", Range(0, 1)) = 0.24
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        [HDR] _RimColor ("Rim Color", Color) = (0, 0, 0, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3.0
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.0
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.35
        _HeroFalloff ("Hero Light Falloff", Range(0, 1)) = 0.0
        _BevelGlint ("Warm Bevel Glint", Range(0, 1)) = 0.0
        _LacquerPattern ("Dream Mimic Lacquer Mode", Range(0, 2)) = 0.0
        _AOStrength ("Baked Vertex AO Strength", Range(0, 1.5)) = 1.0
        _BacklightStrength ("Directional Backlight Rim", Range(0, 3)) = 0.0
        _PaintStrength ("Painted Stone Detail", Range(0, 1.5)) = 0.0
        _PaintScale ("Painted Detail Scale", Float) = 0.45
        _StoneRegrade ("Regrade Toward Stone Tint", Range(0, 1)) = 0.0
        _TorchReceive ("Torch Light Receive", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // Updated once per frame from RibbonView (zero material breaks, SRP Batcher intact)
            float4 _HorseHeroPos;
            float4 _HorseEnvZenith;  // rgb + w (1 = BackgroundTheme env override)
            float4 _HorseEnvHorizon;
            float4 _HorseEnvNadir;
            float4 _HorseHorizonFade;
            float4 _HorseHorizonFogColor;

            // Gambit's Eye story board (StoryBoard3D): painted stone and flickering torch pools.
            TEXTURE2D(_GambitPaintTex);
            SAMPLER(sampler_GambitPaintTex);
            float4 _GambitBoardOrigin;     // xyz: board origin, so the paint sticks to the scrolling tiles
            float4 _GambitStoneTint;       // rgb: stone colour, a: how far stone roles are pulled toward it
            float4 _GambitTorchPos[6];     // xyz: flame, w: radius
            float4 _GambitTorchColor[6];   // rgb: colour x intensity (flicker included)
            float _GambitTorchCount;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _EmissionColor;
                half4 _RimColor;
                half _ShadeMin;
                half _RimPower;
                half _RimStrength;
                half _Metallic;
                half _Smoothness;
                half _HeroFalloff;
                half _BevelGlint;
                half _LacquerPattern;
                half _AOStrength;
                half _BacklightStrength;
                half _PaintStrength;
                half _PaintScale;
                half _StoneRegrade;
                half _TorchReceive;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half3  normalOS   : TEXCOORD4;
                half   ao         : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = half3(normInputs.normalWS);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = half3(normalize(input.normalOS));
                // Blender bakes linear AO into vertex RGB (meshes without vertex color default to 1,1,1)
                half rawAo = saturate(dot(input.color.rgb, half3(0.333h, 0.333h, 0.334h)));
                output.ao = rawAo;
                return output;
            }

            // Lightweight procedural environment reflection gradient tuned for muted painterly gold & carved bone
            half3 SampleDungeonEnv(half3 R, half smoothness, half metallic)
            {
                half up = saturate(R.y * 0.5h + 0.5h);
                half3 nadir   = _HorseEnvNadir.w   > 0.5 ? half3(_HorseEnvNadir.rgb)   : half3(0.03h, 0.08h, 0.11h);
                half3 horizon = _HorseEnvHorizon.w > 0.5 ? half3(_HorseEnvHorizon.rgb) : half3(0.76h, 0.54h, 0.28h);
                half3 zenith  = _HorseEnvZenith.w  > 0.5 ? half3(_HorseEnvZenith.rgb)  : half3(0.18h, 0.36h, 0.44h);

                // Keep polished antique gold warm instead of picking up cool blue zenith cast
                if (_HorseEnvZenith.w > 0.5 && metallic > 0.01h)
                {
                    half warmM = saturate(metallic * 1.15h);
                    zenith  = lerp(zenith,  half3(0.88h, 0.72h, 0.46h), warmM * 0.88h);
                    horizon = lerp(horizon, half3(0.95h, 0.76h, 0.42h), warmM * 0.62h);
                    nadir   = lerp(nadir,   half3(0.24h, 0.14h, 0.06h), warmM * 0.92h);
                }

                half horizonBand = exp(-abs(R.y - 0.08h) * (4.5h + smoothness * 5.0h));
                half3 grad = lerp(nadir, zenith, up);
                return grad + horizon * (horizonBand * (0.40h + smoothness * 0.55h));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 N = normalize(input.normalWS);
                half3 V = normalize(half3(GetWorldSpaceViewDir(input.positionWS)));
                half ndotv = saturate(dot(N, V));

                // Sculpted baked vertex AO (deepens crevices on Knight collar/mane, Mimic lid, and island sockets cleanly)
                half ao = lerp(1.0h, pow(saturate(input.ao), 1.05h), saturate(_AOStrength * 0.78h));

                half3 albedo = _Color.rgb;

                // Stone roles: pull the teal toward a neutral painted stone, then lay the hand-painted texture on top
                // (triplanar in board space, mean 0.5 so 2 * tex keeps the brightness).
                if (_StoneRegrade > 0.001h)
                {
                    half lum = dot(albedo, half3(0.30h, 0.59h, 0.11h));
                    albedo = lerp(albedo, lum * half3(_GambitStoneTint.rgb) * 2.2h, _StoneRegrade * half(_GambitStoneTint.a));
                }
                if (_PaintStrength > 0.001h)
                {
                    float3 pB = (input.positionWS - _GambitBoardOrigin.xyz) * _PaintScale;
                    half3 w = pow(abs(input.normalWS), 4.0h);
                    w /= max(w.x + w.y + w.z, 1e-3h);
                    half3 px = SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, pB.zy).rgb;
                    half3 py = SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, pB.xz + 0.37).rgb;
                    half3 pz = SAMPLE_TEXTURE2D(_GambitPaintTex, sampler_GambitPaintTex, pB.xy + 0.71).rgb;
                    half3 paint = px * w.x + py * w.y + pz * w.z;
                    albedo *= lerp(half3(1.0h, 1.0h, 1.0h), paint * 2.0h, _PaintStrength);
                }
                half metallic = _Metallic;
                half smoothness = _Smoothness;

                // Optional Dream Mimic lacquered black-and-white chess casket pattern
                if (_LacquerPattern > 0.5h)
                {
                    float3 pOS = input.positionOS;
                    half3 aN = abs(input.normalOS);
                    float2 triUV = (aN.y >= aN.x && aN.y >= aN.z) ? pOS.xz
                                 : (aN.z >= aN.x)                 ? pOS.xy
                                                                  : pOS.zy;
                    if (_LacquerPattern < 1.5h)
                    {
                        float2 cell = floor(triUV * 4.0 + 0.001);
                        float checker = fmod(abs(cell.x + cell.y), 2.0);
                        half3 pianoBlack = half3(0.014h, 0.016h, 0.026h);
                        half3 ivoryPorcelain = half3(0.88h, 0.86h, 0.82h);
                        albedo = checker > 0.5 ? ivoryPorcelain : pianoBlack;
                        smoothness = 0.94h;

                        float edgeBorder = step(0.462, abs(pOS.x));
                        if (edgeBorder > 0.5)
                        {
                            albedo = half3(0.88h, 0.65h, 0.24h);
                            metallic = 0.86h;
                            smoothness = 0.84h;
                        }
                    }
                    else
                    {
                        float isFrame = step(0.41, abs(pOS.x));
                        float isGoldLine = step(0.388, abs(pOS.x)) * (1.0 - isFrame);
                        half3 pianoBlack = half3(0.012h, 0.014h, 0.022h);
                        half3 ivoryPorcelain = half3(0.88h, 0.86h, 0.82h);
                        albedo = isFrame > 0.5 ? ivoryPorcelain : pianoBlack;
                        smoothness = 0.92h;
                        if (isGoldLine > 0.5)
                        {
                            albedo = half3(0.88h, 0.65h, 0.24h);
                            metallic = 0.86h;
                            smoothness = 0.84h;
                        }
                    }
                }

                half3 diffuseColor = albedo * (1.0h - metallic * 0.86h);
                half3 f0 = lerp(half3(0.04h, 0.04h, 0.04h), albedo, metallic);
                half specPower = exp2(2.4h + smoothness * 6.4h);
                half specScale = (0.05h + smoothness * smoothness * 0.78h);

                // Near-knight focal brightness & gentle distant darkening
                float2 heroDelta = input.positionWS.xz - _HorseHeroPos.xz;
                float heroDistSq = dot(heroDelta, heroDelta);
                float heroDist = sqrt(heroDistSq);
                half nearLift = half(exp(-heroDistSq * 0.055) * 0.22);
                half farDarken = lerp(1.0h, 0.54h, half(saturate((heroDist - 4.0) / 11.5)));
                half heroFactor = lerp(1.0h, farDarken + nearLift, _HeroFalloff);

                // Single warm angled directional sun + cool cobalt sky fill (strong warm/cool sculptural contrast!)
                Light mainLight = GetMainLight();
                half3 L = half3(mainLight.direction);
                half rawNdotL = dot(N, L);
                half ndotl = saturate(rawNdotL);
                half shadowMask = 1.0h - ndotl;
                half3 lit;
                if (_HorseEnvZenith.w > 0.5)
                {
                    half effectiveFloor = _ShadeMin * 0.78h;
                    half3 fillDir = normalize(half3(-L.x, 0.62h, -L.z * 0.55h));
                    half fillNdotL = saturate(dot(N, fillDir) * 0.68h + 0.32h);
                    half3 coolFill = lerp(half3(0.13h, 0.24h, 0.58h), half3(0.34h, 0.54h, 0.96h), fillNdotL);
                    half3 ambientTerm = diffuseColor * coolFill * (effectiveFloor * (0.38h + 0.62h * shadowMask) * ao);
                    half3 directTerm = diffuseColor * half3(mainLight.color) * (ndotl * 1.24h * lerp(0.54h, 1.0h, ao));
                    lit = ambientTerm + directTerm;
                }
                else
                {
                    half effectiveFloor = _ShadeMin * 0.80h;
                    half3 shadowTint = half3(0.48h, 0.57h, 0.64h);
                    half3 ambientTerm = diffuseColor * shadowTint * (effectiveFloor * ao);
                    half3 directTerm = diffuseColor * half3(mainLight.color) * (ndotl * (1.06h - effectiveFloor * 0.40h) * lerp(0.62h, 1.0h, ao));
                    lit = ambientTerm + directTerm;
                }

                // Torches: up to six nearby flames light the stone in warm, flickering pools (wrap lighting, no shadows).
                if (_GambitTorchCount > 0.5 && _TorchReceive > 0.001h)
                {
                    int torchCount = (int)_GambitTorchCount;
                    [unroll] for (int t = 0; t < 6; t++)
                    {
                        if (t < torchCount)
                        {
                            float3 toLight = _GambitTorchPos[t].xyz - input.positionWS;
                            float d2 = max(dot(toLight, toLight), 1e-4);
                            float radius = _GambitTorchPos[t].w;
                            half fall = half(saturate(1.0 - d2 / (radius * radius)));
                            fall *= fall;
                            half wrapLight = saturate(dot(N, half3(toLight * rsqrt(d2))) * 0.62h + 0.38h);
                            lit += diffuseColor * half3(_GambitTorchColor[t].rgb) * (fall * wrapLight * lerp(0.5h, 1.0h, ao) * _TorchReceive);
                        }
                    }
                }

                // Crisp metallic/glossy direct specular (attenuated inside occluded crevices & shadow side)
                half3 H = normalize(L + V);
                half spec = pow(saturate(dot(N, H)), specPower) * specScale * (0.08h + 0.92h * ndotl) * lerp(0.35h, 1.0h, ao);
                lit += lerp(half3(1.0h, 0.96h, 0.86h), albedo, metallic) * half3(mainLight.color) * spec;

                // Soft studio/sky specular reflection (suppressed on shaded non-metals so cool shadows stay deep)
                half fresnel5 = pow(1.0h - ndotv, 5.0h);
                half3 F = f0 + (max(half3(smoothness, smoothness, smoothness), f0) - f0) * fresnel5;
                half3 R = reflect(-V, N);
                half envShadowAtten = _HorseEnvZenith.w > 0.5 ? lerp(lerp(0.24h, 1.0h, ndotl), 1.0h, metallic) : 1.0h;
                half envStrength = smoothness * smoothness * (0.24h + metallic * 0.76h) * ao * envShadowAtten;
                lit += SampleDungeonEnv(R, smoothness, metallic) * F * envStrength;

                // Warm bevel glint on stone chamfers
                half bevelBand = saturate(N.y * 2.3h) * saturate((1.0h - N.y) * 2.6h) * 2.2h;
                half bevelGlint = bevelBand * pow(1.0h - ndotv * 0.55h, 1.8h) * _BevelGlint * ao;
                lit += half3(0.95h, 0.66h, 0.30h) * (bevelGlint * (0.48h + nearLift * 1.4h));

                lit *= heroFactor;

                // Backlit rim light: crisp warm-gold silhouette separation + luminous cool rim kiss on shadow flank
                if (_BacklightStrength > 0.01h)
                {
                    half upSilhouette = saturate(N.y * 0.48h + 0.62h);
                    half3 backDir = normalize(half3(L.x * 0.68h, 0.56h, L.z + 0.72h));
                    half backBias = saturate(dot(N, backDir) * 0.48h + 0.64h);
                    half warmRim = pow(1.0h - ndotv, 1.95h) * upSilhouette * backBias * lerp(0.62h, 1.0h, ao);
                    half coolRim = pow(1.0h - ndotv, 2.25h) * upSilhouette * shadowMask * lerp(0.55h, 1.0h, ao);
                    lit += _RimColor.rgb * (warmRim * _BacklightStrength);
                    lit += half3(0.48h, 0.72h, 1.0h) * (coolRim * (_BacklightStrength * 0.46h));
                }
                else
                {
                    half rimFresnel = pow(1.0h - ndotv, _RimPower) * lerp(0.45h, 1.0h, ao);
                    lit += _RimColor.rgb * (rimFresnel * _RimStrength * 0.78h);
                }

                // Emission
                lit += _EmissionColor.rgb;

                // Light distant atmospheric haze (adds depth & separates foreground from background)
                if (_HorseHorizonFade.w > 0.5)
                {
                    float rowAhead = input.positionWS.z - _HorseHeroPos.z;
                    half hFog = half(smoothstep(_HorseHorizonFade.x - 1.5, _HorseHorizonFade.y, rowAhead));
                    lit = lerp(lit, half3(_HorseHorizonFogColor.rgb), hFog * 0.82h);
                }
                else
                {
                    lit = MixFog(lit, input.fogFactor);
                }
                return half4(lit, 1.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
