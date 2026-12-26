// The light, sparks and arrows over the table. Everything is one mesh, and each square of it says which shape to draw:
// see EffectShape in EffectMesh.cs, which has the same numbers. No pictures are needed.
Shader "ManaFN/Table Effects"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest Always
        // Color that was multiplied before. With an alpha of 0 it is only added, which looks like light.
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Input
            {
                float4 place : POSITION;
                float4 color : COLOR;
                float4 shape : TEXCOORD0; // The place in the square from -1 to 1, the number of the shape, and a number for it.
            };

            struct Point
            {
                float4 place : SV_POSITION;
                float4 color : COLOR;
                float4 shape : TEXCOORD0;
            };

            Point vert(Input input)
            {
                Point result;
                result.place = UnityObjectToClipPos(input.place);
                result.color = input.color;
                result.shape = input.shape;
                return result;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float noise(float2 p)
            {
                float2 cell = floor(p);
                float2 part = frac(p);
                part = part * part * (3 - 2 * part);
                return lerp(lerp(hash(cell), hash(cell + float2(1, 0)), part.x), lerp(hash(cell + float2(0, 1)), hash(cell + float2(1, 1)), part.x), part.y);
            }

            float thinLine(float distance, float width) { return exp(-distance * distance / (width * width)); }

            float squareLine(float2 p, float size, float width) { return thinLine(max(abs(p.x), abs(p.y)) - size, width); }

            float4 frag(Point input) : SV_Target
            {
                float2 p = input.shape.xy;
                float shape = round(input.shape.z);
                float number = input.shape.w;
                // From 100 on the shape covers what is under it, and does not shine.
                bool isSolid = shape >= 100;
                if (isSolid) shape -= 100;
                float far = length(p);
                float edge = saturate((1 - far) * 8);
                float light = 0;
                float3 color = input.color.rgb;

                if (shape < 0.5) // Glow
                {
                    float near = saturate(1 - far);
                    light = near * near * (0.55 + 0.9 * near * near);
                }
                else if (shape < 1.5) // Spark, with its head at the right
                {
                    float across = saturate(1 - abs(p.y));
                    float along = saturate((p.x + 1) / 2);
                    light = across * across * along * along * smoothstep(1, 0.8, p.x);
                    color = lerp(color, float3(1, 1, 1) * max(color.r, max(color.g, color.b)), across * along * 0.6);
                }
                else if (shape < 2.5) // Ring
                {
                    light = (thinLine(far - 0.86, number) + 0.22 * smoothstep(0.35, 0.86, far) * step(far, 0.86)) * edge;
                }
                else if (shape < 3.5) // Light around a card, which is as large as a part of 1 / 1.7 of the square
                {
                    float2 card = float2(0.63, 0.88) / 0.88 / 1.7;
                    float2 q = abs(p * float2(0.63 / 0.88, 1)) - card + 0.05;
                    float outside = length(max(q, 0)) + min(max(q.x, q.y), 0) - 0.05;
                    float rim = saturate(min(1 - abs(p.x), 1 - abs(p.y)) * 4);
                    light = (outside > 0 ? exp(-outside * 11) : exp(outside * 14) * 0.8 + 0.12) * rim;
                }
                else if (shape < 4.5) // A circle of signs
                {
                    float angle = atan2(p.y, p.x) / 6.2831853;
                    float2 turned = float2(p.x + p.y, p.x - p.y) * 0.70710678;
                    float ticks = step(0.62, frac(angle * 36)) * step(0.3, hash(floor(angle * 36).xx)) * step(0.79, far) * step(far, 0.87);
                    float inner = step(0.55, frac(angle * 12)) * step(0.39, far) * step(far, 0.43);
                    light = thinLine(far - 0.92, 0.012) + thinLine(far - 0.75, 0.010) + 0.9 * ticks + 0.7 * inner + 0.8 * thinLine(far - 0.46, 0.008);
                    light += 0.8 * (squareLine(p, 0.53, 0.010) + squareLine(turned, 0.53, 0.010)) * step(far, 0.76);
                    light += 0.10 * smoothstep(0.2, 0.92, far) * step(far, 0.92);
                    light *= edge;
                }
                else if (shape < 5.5) // Smoke
                {
                    float cloud = noise(p * 2.2 + number * 17) * 0.65 + noise(p * 5 + number * 31) * 0.35;
                    light = saturate(1 - far) * smoothstep(0.18, 0.85, cloud + 0.45 * (1 - far));
                }
                else if (shape < 6.5) // Rays
                {
                    float angle = atan2(p.y, p.x);
                    float ray = noise(float2(cos(angle), sin(angle)) * 5 + number * 23);
                    float near = saturate(1 - far);
                    light = near * (near * 0.6 + pow(ray, 4) * 2.4) * smoothstep(0, 0.12, far);
                }
                else if (shape < 7.5) // A splinter
                {
                    float2 q = float2(p.x + p.y * number, p.y);
                    float inside = 1 - max(abs(q.x) * 1.5 + q.y * 0.6, -q.y);
                    light = smoothstep(0.35, 0.42, inside) * (0.55 + 0.45 * smoothstep(0.7, 0.4, inside));
                }
                else if (shape < 9.5) // Rings that spread
                {
                    float time = frac(_Time.y * 0.7);
                    light = thinLine(far - 0.25 - 0.65 * time, 0.05) * (1 - time) * edge;
                }
                else if (shape < 10.5) // The body of an arrow: x is the way along it, and points of light run over it
                {
                    float run = frac(p.x * 0.55 + abs(p.y) * 0.12 - _Time.y * 0.85);
                    float shine = smoothstep(0.35, 0.9, run) * smoothstep(1, 0.93, run) * number;
                    light = 1;
                    color = color * (1 + 0.9 * shine) + shine * 0.16;
                }
                else if (shape > 16.5) // The socket where an arrow begins
                {
                    float soft = fwidth(p.x) * 1.2;
                    light = 1 - smoothstep(0.95 - soft, 0.95, far);
                    float ring = smoothstep(0.42, 0.42 + soft, far) * (1 - smoothstep(0.76, 0.76 + soft, far));
                    float core = saturate(1 - far / 0.42);
                    color = ring * color * (0.75 + 0.35 * p.y) + core * lerp(color, float3(1, 1, 1), 0.6) * (0.85 + 0.15 * sin(_Time.y * 4)) + float3(0.02, 0.02, 0.04);
                }
                else if (shape > 15.5) // A shield, upright
                {
                    float wide = p.y > 0.15 ? 0.74 + 0.05 * p.y : 0.75 * sqrt(saturate(1 - pow((0.15 - p.y) / 1.08, 2)));
                    float inside = min(wide - abs(p.x), 0.78 - 0.16 * abs(p.x) - p.y);
                    float soft = fwidth(p.x) * 1.2;
                    light = smoothstep(0, soft, inside);
                    float rim = 1 - smoothstep(0.15, 0.15 + soft, inside);
                    float dark = 1 - smoothstep(0.06, 0.06 + soft, inside);
                    float3 plate = color * (p.x < 0 ? 0.80 : 0.50) * (0.85 + 0.25 * p.y);
                    float glint = exp(-pow((p.x + p.y * 0.6 + 1.6 - frac(_Time.y * 0.35) * 5) * 4, 2));
                    color = lerp(plate + glint * 0.35, lerp(color, float3(1, 1, 1), 0.55), rim);
                    color = lerp(color, float3(0.02, 0.02, 0.04), dark);
                }
                else // A soft band
                {
                    float across = saturate(1 - abs(p.y));
                    light = across * across * number;
                }

                light = saturate(light) * input.color.a;
                return float4(color * light, isSolid ? light : 0);
            }
            ENDCG
        }
    }
}
