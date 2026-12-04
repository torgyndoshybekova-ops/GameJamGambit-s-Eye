#ifndef GAMBITS_EYE_FIRE_INCLUDED
#define GAMBITS_EYE_FIRE_INCLUDED

float EyeHash(float2 p)
{
    p = frac(p * float2(.1031, .11369));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

float EyeNoise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(EyeHash(cell), EyeHash(cell + float2(1, 0)), f.x),
                lerp(EyeHash(cell + float2(0, 1)), EyeHash(cell + 1.0), f.x), f.y);
}

float EyeFbm(float2 p)
{
    float sum = 0.0;
    float amplitude = .51;
    [unroll] for (int i = 0; i < 4; i++)
    {
        sum += amplitude * EyeNoise(p);
        p = mul(float2x2(1.64, 1.13, -1.13, 1.64), p) + 9.37;
        amplitude *= .49;
    }
    return sum;
}

float2 EyeVein(float2 p, float angle, float reach, float seed)
{
    float2 axis = float2(cos(angle), sin(angle));
    float along = dot(p, axis);
    float across = dot(p, float2(-axis.y, axis.x));
    float jitter = (EyeNoise(float2(along * 15.0, seed)) - .5) * .095
                 + (EyeNoise(float2(along * 44.0, seed + 2.0)) - .5) * .031;
    float extent = smoothstep(.02, .14, along) * (1.0 - smoothstep(reach * .81, reach, along));
    float a = abs(across - jitter);
    float branchDist = abs(across - jitter - max(along - .25, 0.0) * .46);
    float branch = smoothstep(.27, .33, along) * (1.0 - smoothstep(reach * .6, reach * .85, along));
    return float2((1.0 - smoothstep(.009, .026, a)) * extent
                + (1.0 - smoothstep(.004, .013, branchDist)) * branch * .72,
                  (1.0 - smoothstep(.016, .057, a)) * extent);
}

// EyePose holds confidence, pupil x/y and signed reaction. EyeState holds clock, fractures, mode and opacity.
void GambitEyeFire_float(float2 UV, float4 EyePose, float4 EyeState, float4 Tint, out float3 RGB, out float Alpha)
{
    RGB = 0.0;
    Alpha = 0.0;
    const float3 coal = float3(.09, .004, .002);
    const float3 ember = float3(.57, .019, .003);
    const float3 lava = float3(1.0, .144, .010); // #FF6A1A in linear space
    const float3 gold = float3(1.0, .59, .15);
    const float3 whiteHeat = float3(1.0, .91, .66);
    float time = EyeState.x;
    float2 p = UV * 2.0 - 1.0;

    // The same graph shades the two Particle Systems and the fractured lens.
    if (EyeState.z >= 1.0 && EyeState.z < 3.0)
    {
        float s = saturate(UV.y);
        float lean = (s - .2) * (s - .2) * .66;
        float x = (p.x - lean) / lerp(.62, .10, s);
        float n = EyeNoise(float2(x * 2.6, s * 12.0 - time * 8.0));
        float flame = (1.0 - smoothstep(.17, .98, abs(x) + (n - .45) * .43))
                      * smoothstep(0.0, .18, s) * (1.0 - smoothstep(.64, 1.0, s));
        float spark = (1.0 - smoothstep(.09, .95, length(p * float2(1.4, .87))));
        bool sparks = EyeState.z >= 2.0;
        RGB = sparks ? lerp(lava, whiteHeat, spark) * 3.5 : lerp(ember, gold, flame * flame) * 2.25;
        Alpha = (sparks ? spark : flame * .62) * Tint.a * EyeState.w;
        return;
    }

    float reaction = EyePose.w;
    float agitation = .68 + max(0.0, reaction) * .34;
    float2 q = p * float2(1.00, 1.15);
    float r = length(q);
    float2 ray = q / max(r, .002);
    float shear = .13 * sin(time * 1.8 + r * 5.0);
    float2 flow = float2(ray.x + shear * ray.y, ray.y - shear * ray.x);
    // Moving radially inward in the sample space makes ridges travel outward on the lens.
    float spokes = EyeFbm(flow * (12.0 + r * 5.0) + float2(r * 2.2 - time * 1.18 * agitation, time * .17));
    float wisps = EyeFbm(flow * 5.9 + (r * 4.2 - time * 2.18 * agitation) * float2(.9, -.61));
    float warp = EyeFbm(q * 8.4 + flow * (r * 1.7 - time * .88));
    float radius = r + .22 * (wisps - .45) + .095 * (warp - .44);
    radius -= max(0.0, reaction) * .07;
    float stream = saturate(spokes * .76 + wisps * .42 - .05);
    float fringe = 1.0 - smoothstep(.66 + .13 * stream, .89 + .115 * stream, radius);
    fringe *= 1.0 - smoothstep(.89, 1.0, max(abs(p.x), abs(p.y)));
    float heat = saturate(1.04 - radius * .95 + .68 * (stream - .47));
    float3 fire = lerp(coal, ember, smoothstep(.10, .42, heat));
    fire = lerp(fire, lava, smoothstep(.34, .66, heat));
    fire = lerp(fire, gold, smoothstep(.59, .83, heat));
    fire = lerp(fire, whiteHeat, smoothstep(.80, 1.05, heat));
    float rays = smoothstep(.43, .72, stream);
    float intensity = (.56 + 1.57 * rays + .88 * smoothstep(.64, .96, heat));
    intensity *= max(.12, 1.0 + reaction * 1.28);
    float3 iris = fire * intensity;

    float2 pupil = q - EyePose.yz;
    float width = lerp(.175, .047, saturate(EyePose.x));
    float taper = .76 + .24 * (1.0 - saturate(abs(pupil.y) * 2.5));
    float slit = length(pupil / float2(width * taper, .48 - .15 * max(0.0, reaction)));
    // A dark vertical mask with a thin heated edge. Broken pieces retain the texture they were cut from.
    iris += gold * max(0.0, 1.0 - abs(slit - 1.08) * 11.0) * .71;
    iris = lerp(float3(.0025, .0009, .00065), iris, smoothstep(.95, 1.03, slit));

    float2 cracks = 0.0;
    if (EyeState.y >= 1.0) cracks += EyeVein(q + float2(.04, -.01), 2.46, .84, 2.37);
    else if (reaction < 0.0) cracks += EyeVein(q + float2(.04, -.01), 2.46, .84, 2.37) * saturate(-reaction * 1.55);
    if (EyeState.y >= 2.0) cracks += EyeVein(q + float2(.04, -.01), .48, .93, 4.91);
    if (EyeState.y >= 3.0) cracks += EyeVein(q + float2(.04, -.01), -1.06, .91, 6.02);
    if (EyeState.y >= 4.0) cracks += EyeVein(q + float2(.04, -.01), -2.63, .86, 7.54);
    iris += saturate(cracks.y) * gold * .72;
    iris = lerp(iris, coal * .35, saturate(cracks.x) * .94);
    RGB = iris;
    Alpha = fringe * EyeState.w;
}
#endif
