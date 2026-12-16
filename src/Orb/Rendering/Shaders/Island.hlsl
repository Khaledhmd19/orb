cbuffer Params : register(b0)
{
    float4 Rect;
    float4 Shape;
    float4 Rect2;
    float4 Shape2;
    float4 Fill;
    float4 Fill2;
    float4 Grad;
    float4 Border;
    float4 BorderParams;
    float4 Shadow;
    float4 ShadowParams;
    float4 Glass;
    float4 Glass2;
    float4 Tint;
    float4 Glow;
    float4 GlowParams;
    float4 Backdrop;
    float4 Viewport;
};

Texture2D BackdropTex : register(t0);
SamplerState LinearClamp : register(s0);

struct VSOut
{
    float4 pos : SV_Position;
    float2 uv : TEXCOORD0;
};

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.uv = uv;
    o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}

float sdSquircle(float2 p, float2 b, float r, float n)
{
    r = min(r, min(b.x, b.y));
    float2 q = abs(p) - b + r;
    float2 qp = max(q, 0.0);
    float k = n <= 2.01 ? length(qp) : pow(pow(qp.x, n) + pow(qp.y, n), 1.0 / n);
    return k + min(max(q.x, q.y), 0.0) - r;
}

float smin(float a, float b, float k)
{
    if (k <= 0.0) return min(a, b);
    float h = saturate(0.5 + 0.5 * (b - a) / k);
    return lerp(b, a, h) - k * h * (1.0 - h);
}

float sceneSdf(float2 p)
{
    float d = sdSquircle(p - Rect.xy, Rect.zw, Shape.x, Shape.y);
    if (Shape2.z > 0.5)
    {
        float d2 = sdSquircle(p - Rect2.xy, Rect2.zw, Shape2.x, 2.0);
        d = smin(d, d2, Shape2.y);
    }
    return d;
}

float3 hsv2rgb(float3 c)
{
    float3 p = abs(frac(c.xxx + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
    return c.z * lerp(float3(1, 1, 1), saturate(p - 1.0), c.y);
}

float3 sampleBlur(float2 px, float lod)
{
    float2 inv = Backdrop.zw;
    float spread = exp2(lod) * 1.15;
    static const float2 taps[12] =
    {
        float2(-0.326, -0.406), float2(-0.840, -0.074), float2(-0.696, 0.457),
        float2(-0.203, 0.621), float2(0.962, -0.195), float2(0.473, -0.480),
        float2(0.519, 0.767), float2(0.185, -0.893), float2(0.507, 0.064),
        float2(0.896, 0.412), float2(-0.322, -0.933), float2(-0.792, -0.598)
    };
    float3 acc = BackdropTex.SampleLevel(LinearClamp, (px + Backdrop.xy) * inv, lod).rgb * 2.0;
    [unroll]
    for (int i = 0; i < 12; i++)
    {
        acc += BackdropTex.SampleLevel(LinearClamp, (px + Backdrop.xy + taps[i] * spread) * inv, lod).rgb;
    }
    return acc / 14.0;
}

float4 PSMain(VSOut input) : SV_Target
{
    float2 p = input.pos.xy;
    float d = sceneSdf(p);
    float e = 0.75;
    float2 grad = float2(sceneSdf(p + float2(e, 0)) - sceneSdf(p - float2(e, 0)),
                         sceneSdf(p + float2(0, e)) - sceneSdf(p - float2(0, e)));
    float2 n = length(grad) > 1e-4 ? normalize(grad) : float2(0, -1);

    float coverage = saturate(0.5 - d);
    float opacity = Grad.w;

    float4 outside = 0;
    if (Shadow.a > 0.0)
    {
        float ds = sceneSdf(p - float2(0, ShadowParams.y));
        float sigma = max(ShadowParams.x, 0.5);
        float s = ds <= 0 ? 1.0 : exp(-(ds * ds) / (2.0 * sigma * sigma * 0.36));
        outside = Shadow * s;
    }

    if (GlowParams.x > 0.5)
    {
        float g = exp(-max(d, 0.0) / max(GlowParams.y * 0.5, 0.5)) * GlowParams.z;
        float3 gc = Glow.rgb;
        if (GlowParams.x > 1.5)
        {
            float2 rel = (p - Rect.xy) / max(Rect.zw, 1.0);
            float ang = atan2(rel.y, rel.x) / 6.2831853;
            gc = hsv2rgb(float3(frac(ang + Shape.w * 0.06), 0.75, 1.0));
        }
        float4 glow = float4(gc * g, g);
        glow = min(glow, 1.0);
        outside = glow + outside * (1.0 - glow.a);
    }

    float4 body;
    float edgeT = saturate(1.0 + d / max(Glass.w, 1.0));
    if (Glass.x > 0.5)
    {
        float bend = pow(edgeT, 2.2) * Glass.z * Glass.w * 1.1;
        float lod = Glass.y + edgeT * 0.8;
        float ca = Glass2.z * 0.18;
        float2 offs = n * bend;
        float3 col;
        if (ca > 0.001)
        {
            col.r = sampleBlur(p + offs * (1.0 + ca), lod).r;
            col.g = sampleBlur(p + offs, lod).g;
            col.b = sampleBlur(p + offs * (1.0 - ca), lod).b;
        }
        else
        {
            col = sampleBlur(p + offs, lod);
        }
        float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
        col = lerp(lum.xxx, col, Glass2.x) * Glass2.y;
        col = col * (1.0 - Tint.a) + Tint.rgb;
        float2 light = normalize(float2(-0.55, -0.85));
        float spec = pow(saturate(dot(n, light)), 3.0) * pow(edgeT, 5.0);
        float spec2 = pow(saturate(dot(n, -light)), 4.0) * pow(edgeT, 7.0) * 0.4;
        col += (spec + spec2) * Glass2.w;
        col += pow(edgeT, 12.0) * 0.06 * Glass2.w;
        body = float4(saturate(col), 1.0);
    }
    else
    {
        float2 rel = (p - Rect.xy) / max(Rect.zw, 1.0);
        float t = saturate(dot(rel, Grad.xy) * 0.5 + 0.5);
        if (Grad.z > 0.5)
        {
            t = saturate(t + sin(Shape.w * 0.6 + rel.x * 2.0) * 0.15);
        }
        body = lerp(Fill, Fill2, t);
    }

    if (BorderParams.x > 0.0 && Border.a > 0.0)
    {
        float inner = saturate(0.5 - (d + BorderParams.x));
        float band = saturate(coverage - inner);
        float top = saturate(-n.y);
        float side = abs(n.x);
        float shade = lerp(1.0, saturate(0.18 + 1.25 * top + 0.25 * side), BorderParams.y);
        float4 bc = Border * (band * shade);
        body = bc + body * (1.0 - bc.a);
    }

    float4 result = body * coverage + outside * (1.0 - coverage);
    return result * opacity;
}
