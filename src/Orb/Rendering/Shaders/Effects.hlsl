cbuffer Params : register(b0)
{
    float4 View;
    float4 Island;
    float4 Anim;
    float4 Extra;
    float4 Colors[4];
};

Texture2D SourceTex : register(t0);
SamplerState LinearClamp : register(s0);

#define Screen View.xy
#define Scale View.z
#define Time View.w
#define T Anim.x
#define Intensity Anim.y
#define Size Anim.z
#define Radius Anim.w
#define Depth Extra.x
#define Seed Extra.y
#define HasSource Extra.z
#define Duration Extra.w

struct VSOut
{
    float4 pos : SV_Position;
    float2 uv : TEXCOORD0;
};

struct SparkOut
{
    float4 pos : SV_Position;
    float2 uv : TEXCOORD0;
    float4 color : COLOR0;
    float cross : TEXCOORD1;
};

struct Edge
{
    float4 dist;
    float round;
    float d;
    float s;
};

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.uv = uv;
    o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}

float Hash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float2 Gradient(float2 i)
{
    float3 q = frac(float3(i.xyx) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.xx + q.yz) * q.zy) * 2.4 - 1.2;
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float2 w = p - floor(p);
    float a = lerp(dot(Gradient(i), w), dot(Gradient(i + float2(1, 0)), w - float2(1, 0)), f.x);
    float b = lerp(dot(Gradient(i + float2(0, 1)), w - float2(0, 1)), dot(Gradient(i + float2(1, 1)), w - float2(1, 1)), f.x);
    return saturate(0.5 + lerp(a, b, f.y) * 0.85);
}

float Fbm(float2 p)
{
    float v = Noise(p) * 0.55;
    v += Noise(p * 2.03 + 17.1) * 0.29;
    v += Noise(p * 4.11 + 41.7) * 0.16;
    return v;
}

float3 Palette(float x)
{
    x = frac(x) * 4.0;
    uint i = (uint)x & 3;
    return lerp(Colors[i].rgb, Colors[(i + 1) & 3].rgb, smoothstep(0.0, 1.0, frac(x)));
}

float EaseOut(float t, float power)
{
    return 1.0 - pow(saturate(1.0 - t), power);
}

float4 Emit(float3 light, float2 pixel)
{
    float3 c = 1.0 - exp(-max(light, 0.0) * 1.5);
    c = saturate(c + (Hash(pixel + frac(Time) * 61.0) - 0.5) / 255.0 * step(0.002, max(c.r, max(c.g, c.b))));
    return float4(c, max(c.r, max(c.g, c.b)));
}

float2 FromIsland(float2 p)
{
    float2 v = p - Island.xy;
    float run = max(Island.z - Island.w, 0.0);
    v.x -= clamp(v.x, -run, run);
    return v;
}

Edge EdgeField(float2 p, float blend)
{
    float4 dist = float4(p.y, p.x, Screen.x - p.x, Screen.y - p.y);
    float nearest = min(min(dist.x, dist.y), min(dist.z, dist.w));
    float4 weight = exp(-(dist - nearest) / blend);
    float sum = dot(weight, 1.0);
    float ix = Island.x;
    float4 path = float4(
        abs(p.x - ix),
        ix + p.y,
        Screen.x - ix + p.y,
        min(ix + Screen.y + p.x, Screen.x - ix + Screen.y + Screen.x - p.x));
    Edge e;
    e.dist = dist;
    e.d = nearest;
    e.s = dot(weight, path) / sum;
    float2 q = abs(p - Screen * 0.5) - (Screen * 0.5 - Radius);
    bool corner = Radius > 0.5 && q.x > 0.0 && q.y > 0.0;
    e.round = corner ? max(Radius - length(q), 0.0) : 100000.0;
    e.d = min(e.d, e.round);
    return e;
}

float Rim(Edge e, float width)
{
    float4 gap = 1.0 - exp(-e.dist / width);
    return 1.0 - gap.x * gap.y * gap.z * gap.w * (1.0 - exp(-e.round / width));
}

float3 BloomLight(float2 p, float power)
{
    float2 v = FromIsland(p);
    float sd = max(length(v * float2(0.66, 1.0)) - Island.w, 0.0);
    [branch]
    if (sd > 620.0 * Size) return 0.0;
    float env = smoothstep(0.0, 0.16, T) * pow(saturate(1.0 - T), 1.5);
    float n = Fbm(p * 0.0052 / Size + float2(Seed, -Time * 0.42));
    float reach = Size * (34.0 + 58.0 * EaseOut(T * 1.6, 3.0)) * (0.5 + 1.0 * n);
    float angle = atan2(v.x * 0.66, max(v.y, 0.0) + 70.0);
    float ray = Noise(float2(angle * 8.0 + Seed, Time * 0.5)) * 0.6 + Noise(float2(angle * 21.0 - Seed, Time * 0.8)) * 0.4;
    float body = exp(-sd / reach) * lerp(1.0, 0.55 + ray * 0.9, smoothstep(8.0, 150.0, sd));
    float wash = exp(-sd / (reach * 2.1)) * 0.22;
    float rim = exp(-sd / (5.0 * Size));
    float t = saturate(T / 0.55);
    float wave = (sd - EaseOut(t, 2.2) * 330.0 * Size) / (58.0 * Size);
    float pulse = exp(-wave * wave) * pow(1.0 - t, 1.6) * 0.38;
    float3 color = Palette(n * 0.35 - 0.12 + sd * 0.0013 / Size);
    float3 light = color * (body * 2.1 + wash) * env;
    light += lerp(color, 1.0, 0.55) * rim * env * 1.3;
    light += Palette(sd * 0.0016 + 0.2) * pulse * (0.6 + 0.8 * n);
    return light * Intensity * power * (1.0 - smoothstep(420.0, 620.0, sd / Size));
}

float4 PSBloom(VSOut input) : SV_Target
{
    return Emit(BloomLight(input.pos.xy / Scale, 1.0), input.pos.xy);
}

float4 PSHalo(VSOut input) : SV_Target
{
    float2 p = input.pos.xy / Scale;
    Edge e = EdgeField(p, 46.0);
    [branch]
    if (e.d > 210.0 * Size) return 0.0;
    float soft = 420.0;
    float grow = smoothstep(0.0, 0.46, T);
    float head = grow * (Screen.x + Screen.y + soft);
    float reveal = smoothstep(0.0, soft, head - e.s);
    float leave = 1.0 - smoothstep(0.6, 1.0, T);
    float flow = Fbm(p * 0.0021 + float2(Time * 0.16, -Time * 0.21) + Seed);
    float swell = Noise(p * 0.0058 + float2(-Time * 0.5, Time * 0.36) + Seed * 2.0);
    float breathe = 0.88 + 0.12 * sin(Time * 2.6);
    float width = Size * breathe * lerp(0.35, 1.0, leave) * (7.0 + 30.0 * flow * flow + 22.0 * swell * swell);
    float mid = Rim(e, width) * (1.0 - smoothstep(110.0, 210.0, e.d / Size));
    float wide = Rim(e, width * 2.8 + 10.0) * (1.0 - smoothstep(110.0, 210.0, e.d / Size));
    float core = Rim(e, 1.7 * sqrt(Size));
    float3 color = Palette(flow * 1.0 + swell * 0.2 - Time * 0.10);
    float3 light = color * (mid * 1.35 + wide * 0.2);
    light += lerp(color, 1.0, 0.62) * core * (0.5 + 0.9 * swell);
    float x = (e.s - head + soft * 0.55) / 210.0;
    light += lerp(color, 1.0, 0.35) * exp(-x * x) * (mid + core) * (1.0 - smoothstep(0.36, 0.46, T)) * 0.9;
    return Emit(light * reveal * leave * Intensity, input.pos.xy);
}

float4 PSAurora(VSOut input) : SV_Target
{
    float2 p = input.pos.xy / Scale;
    float unit = Screen.y * Size;
    [branch]
    if (p.y > unit * 0.56) return 0.0;
    float3 light = 0.0;
    float spread = EaseOut(T / 0.42, 2.4) * (max(Island.x, Screen.x - Island.x) + 420.0);
    float side = abs(p.x - Island.x);
    float veil = 1.0 - smoothstep(spread - 420.0, spread, side);
    float drop = EaseOut(T / 0.5, 2.6);
    float leave = 1.0 - smoothstep(0.58, 1.0, T);
    [unroll]
    for (int i = 0; i < 3; i++)
    {
        float k = (float)i;
        float x = p.x * (0.0011 + 0.00045 * k) + k * 7.3 + Seed;
        float bend = Fbm(float2(x * 1.5 + Time * 0.07 * (k + 1.0), Time * 0.13 + k * 3.1));
        float curl = Noise(float2(x * 5.0 - Time * 0.22, k + Time * 0.2));
        float hem = unit * (0.02 + 0.055 * k + 0.36 * bend + 0.035 * curl) * drop;
        float v = hem - p.y;
        float tall = unit * (0.07 + 0.11 * Noise(float2(x * 3.0, Time * 0.2 + k)));
        float body = v > 0.0 ? exp(-v / tall) * smoothstep(-0.2, 1.0, v / 16.0 + 0.4) : exp(v / (9.0 + 7.0 * curl)) * 0.5;
        float lane = p.x + bend * 260.0 + v * 0.10;
        float ray = 0.34 + 0.75 * Noise(float2(lane * 0.016, Time * 0.5 + k * 9.0)) * (0.45 + 0.85 * Noise(float2(lane * 0.062, Time * 0.9 + k * 5.0)));
        float gate = smoothstep(0.22, 0.62, Fbm(float2(x * 1.9 - Time * 0.09, k * 11.0 + 4.0)));
        float3 low = Palette(0.06 + k * 0.22 + bend * 0.35);
        float3 high = Palette(0.36 + k * 0.22 + bend * 0.35);
        float lift = saturate(v / (tall * 1.7));
        light += lerp(low, high, lift) * body * ray * gate * (1.35 - 0.28 * k);
        light += lerp(low, 1.0, 0.45) * exp(-abs(v) / 5.0) * ray * gate * 0.22;
    }
    return Emit(light * veil * leave * Intensity * 1.25, input.pos.xy);
}

float4 PSStreaks(VSOut input) : SV_Target
{
    float2 p = input.pos.xy / Scale;
    Edge e = EdgeField(p, 22.0);
    float total = Screen.x + Screen.y;
    float tail = total * 0.42;
    float run = saturate(T / 0.9);
    run = lerp(run, run * run * (3.0 - 2.0 * run), 0.8);
    float head = run * (total + tail);
    float u = (head - e.s) / tail;
    float blur = 2.0 + e.d * 1.4;
    float on = smoothstep(-blur, blur, head - e.s);
    float fall = saturate(1.0 - max(u, 0.0));
    float body = on * fall * fall;
    float shimmer = 0.75 + 0.5 * Noise(float2(e.s * 0.02, Time * 3.0));
    float width = Size * (1.3 + 5.2 * fall);
    float3 color = Palette(0.02 + max(u, 0.0) * 0.72);
    float3 light = color * body * (Rim(e, width * 4.5) * 0.75 * shimmer + Rim(e, width * 11.0) * 0.22);
    light += lerp(color, 1.0, 0.75 * fall) * body * Rim(e, width) * 1.9;
    float alive = 1.0 - smoothstep(total - 30.0, total, head);
    float2 tip = float2(e.s - head, e.d);
    float spot = length(tip * float2(tip.x > 0.0 ? 1.0 : 0.45, 1.0));
    light += (exp(-spot / (7.0 * Size)) * 2.4 + Colors[0].rgb * exp(-spot / (42.0 * Size)) * 0.8) * alive * smoothstep(0.0, 0.05, T);

    float meet = saturate((head - total) / tail);
    float2 m = p - float2(Screen.x - Island.x, Screen.y);
    float flash = smoothstep(0.0, 0.12, meet) * pow(1.0 - meet, 1.8);
    float span = length(m * float2(0.34, 1.0));
    light += Palette(span * 0.0022) * exp(-span / (Size * (26.0 + 84.0 * meet))) * flash * 1.7;
    light += exp(-abs(m.x) / (Size * (60.0 + 420.0 * meet))) * exp(-abs(m.y) / (2.2 * Size)) * flash * 1.5;

    float start = exp(-length(FromIsland(p)) / (34.0 * Size)) * smoothstep(0.0, 0.04, T) * (1.0 - smoothstep(0.04, 0.26, T));
    light += Colors[0].rgb * start;
    return Emit(light * Intensity, input.pos.xy);
}

float4 PSLiquid(VSOut input) : SV_Target
{
    float2 p = input.pos.xy / Scale;
    float2 v = FromIsland(p);
    float len = length(v);
    float2 dir = v / max(len, 0.001);
    float sd = len - Island.w;
    float band = Size * 92.0;
    float reach = Size * 880.0;
    float front = EaseOut(T, 2.1) * (reach + band);
    float fade = pow(saturate(1.0 - T), 1.25) * saturate(T * 12.0);
    float wobble = (Noise(dir * 2.3 + Seed + Time * 0.5) - 0.5) * band * 0.5;
    float a = (sd - front + wobble) / band;
    float b = (sd - front * 0.72 + wobble) / (band * 0.72);
    float first = exp(-a * a * 2.2);
    float second = exp(-b * b * 2.2) * 0.42;
    float slope = a * first * 2.0 + b * second * 2.0;
    float shift = slope * fade * Depth * 46.0;

    float3 light = 0.0;
    float facing = dot(dir, normalize(float2(-0.35, 0.94)));
    float crest = exp(-pow((a - 0.42) / 0.16, 2.0)) + 0.4 * exp(-pow((b - 0.42) / 0.16, 2.0));
    float3 color = Palette(dir.x * 0.3 + sd * 0.0007 + 0.1);
    light += lerp(color, 1.0, 0.45) * crest * (0.45 + 0.55 * saturate(facing)) * 0.34;
    light += color * (first + second) * 0.13;
    light *= fade * Intensity;

    if (HasSource < 0.5) return Emit(light * 2.4, input.pos.xy);

    float cover = saturate((first + second) * fade * Depth * 46.0 - 0.15);
    float2 unit = Scale / (Screen * Scale);
    float3 scene;
    scene.r = SourceTex.SampleLevel(LinearClamp, (p - dir * shift * 0.90) * unit, 0).r;
    scene.g = SourceTex.SampleLevel(LinearClamp, (p - dir * shift) * unit, 0).g;
    scene.b = SourceTex.SampleLevel(LinearClamp, (p - dir * shift * 1.12) * unit, 0).b;
    scene *= 1.0 - saturate(-slope) * fade * 0.20;
    float3 glow = 1.0 - exp(-light * 1.5);
    scene = scene + glow * (1.0 - scene);
    return float4(scene * cover, cover);
}

float4 PSSoft(VSOut input) : SV_Target
{
    float4 c = SourceTex.SampleLevel(LinearClamp, input.uv, 0);
    float grain = (Hash(input.pos.xy + frac(Time) * 61.0) - 0.5) / 255.0;
    return saturate(c + grain * step(0.002, c.a));
}

float4 PSStardust(VSOut input) : SV_Target
{
    return Emit(BloomLight(input.pos.xy / Scale, 0.62), input.pos.xy);
}

float4 PSFrame(VSOut input) : SV_Target
{
    Edge e = EdgeField(input.pos.xy / Scale, 0.01);
    float on = (1.0 - smoothstep(0.9, 1.4, e.d)) * smoothstep(0.0, 0.08, T) * (1.0 - smoothstep(0.85, 1.0, T));
    return on;
}

SparkOut VSSpark(uint vertex : SV_VertexID, uint id : SV_InstanceID)
{
    SparkOut o = (SparkOut)0;
    float k = (float)id + 1.0;
    float4 h = float4(Hash(float2(k, Seed)), Hash(float2(k + 211.0, Seed + 3.1)), Hash(float2(k + 431.0, Seed + 7.7)), Hash(float2(k + 877.0, Seed + 13.3)));
    float born = h.x * h.x * 0.30;
    float life = 0.34 + 0.36 * h.y;
    float age = (T - born) / life;
    if (age <= 0.0 || age >= 1.0)
    {
        o.pos = float4(-2, -2, 0, 1);
        return o;
    }
    float seconds = age * life * Duration;
    float angle = (h.z - 0.5) * 2.75;
    float speed = Size * lerp(200.0, 1650.0, pow(h.w, 1.5));
    float drag = 2.7;
    float2 at = float2(Island.x + (h.z - 0.5) * 1.7 * Island.z, Island.y + Island.w * 0.4);
    at += float2(sin(angle), cos(angle) * 0.72) * speed / drag * (1.0 - exp(-drag * seconds));
    at.y += 34.0 * seconds * seconds;
    at.x += sin(seconds * (1.6 + h.x * 2.0) + h.y * 6.28) * 9.0 * seconds;
    float big = pow(Hash(float2(k + 97.0, Seed)), 5.0);
    float radius = (8.0 + 7.0 * h.y + 30.0 * big) * lerp(0.8, 1.25, saturate(Size * 0.5)) * (1.0 - 0.45 * age);
    float2 corner = float2((vertex & 1) ? 1.0 : -1.0, (vertex >> 1) ? 1.0 : -1.0);
    float2 q = (at + corner * radius) / Screen;
    o.pos = float4(q.x * 2.0 - 1.0, 1.0 - q.y * 2.0, 0, 1);
    o.uv = corner;
    float twinkle = 0.62 + 0.38 * sin(seconds * lerp(7.0, 17.0, h.x) + h.w * 6.28);
    float alpha = smoothstep(0.0, 0.08, age) * pow(1.0 - age, 1.2) * twinkle * Intensity;
    o.color = float4(Palette(h.y * 0.8 + h.x * 0.2), alpha);
    o.cross = big;
    return o;
}

float4 PSSpark(SparkOut input) : SV_Target
{
    float2 q = abs(input.uv);
    float r = length(input.uv);
    float edge = saturate(1.0 - r);
    float core = exp(-r * r * 46.0) * 2.6;
    float glow = exp(-r * 5.2) * edge * 0.85;
    float star = (exp(-q.x * 34.0) * exp(-q.y * 4.2) + exp(-q.y * 34.0) * exp(-q.x * 4.2)) * edge * saturate(input.cross * 4.0);
    float3 light = input.color.rgb * glow + lerp(input.color.rgb, 1.0, 0.72) * (core + star * 1.5);
    return Emit(light * input.color.a, input.pos.xy);
}
