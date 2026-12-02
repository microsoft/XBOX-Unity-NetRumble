// The shader of NetRumble's solid bodies: the ship bases, the asteroids, the mines and the power-ups. It shades each
// sprite as a half sphere under one fixed sun, then it adds the passing lights of the match.
// Ported from Godot NetRumble space_object.gdshader.
// Its inputs are those of Unity's default sprite shader (UnitySprites.cginc), so the texture, the colour and the flip
// of a sprite renderer reach it unchanged. Its output is premultiplied, as the default sprite shader's output is.
Shader "NetRumble/LitBody"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _Flip ("Flip", Vector) = (1, 1, 1, 1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0

        // The code sets each value below from a set of lighting values. These defaults shade nothing, so a material
        // that has no set draws its sprite as the default sprite shader does.
        _LightDirection ("Light Direction", Vector) = (0, 0, 0, 0)
        _LightElevation ("Light Elevation", Range(0, 1)) = 1
        _Ambient ("Ambient", Range(0, 1)) = 1
        _ShadowTint ("Shadow Tint", Color) = (1, 1, 1, 1)
        _Sphericity ("Sphericity", Range(0, 1)) = 0
        _SpecularStrength ("Specular Strength", Range(0, 2)) = 0
        _SpecularPower ("Specular Power", Range(1, 64)) = 1
        _RimStrength ("Rim Strength", Range(0, 2)) = 0
        _RimPower ("Rim Power", Range(1, 8)) = 1
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _DynamicLightStrength ("Dynamic Light Strength", Range(0, 4)) = 0
        _DynamicLightAmbient ("Dynamic Light Ambient", Range(0, 1)) = 0
        _DynamicLightHeight ("Dynamic Light Height", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex LitBodyVertex
            #pragma fragment LitBodyFragment
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"

            // The most passing lights that light a body at once. The match fills the global list.
            #define NETRUMBLE_MAX_LIGHTS 32

            // The stops of Godot's light texture: full light at the centre, 0.45 of it at 0.35 of the radius, and none
            // at the radius.
            #define LIGHT_MIDDLE_STOP 0.35
            #define LIGHT_MIDDLE_ALPHA 0.45

            // Godot's floors, which keep a direction and a normal from a length of 0.
            #define SMALLEST_ELEVATION 0.001
            #define SMALLEST_DEPTH 0.001
            #define SMALLEST_LIGHT_HEIGHT 1.0
            #define SMALLEST_RADIUS 0.001

            float4 _LightDirection;
            float _LightElevation;
            float _Ambient;
            float4 _ShadowTint;
            float _Sphericity;
            float _SpecularStrength;
            float _SpecularPower;
            float _RimStrength;
            float _RimPower;
            float4 _RimColor;
            float _DynamicLightStrength;
            float _DynamicLightAmbient;
            float _DynamicLightHeight;

            // The passing lights, global for every lit body. In _NetRumbleLights, xy is the position in Unity's world and z
            // is the reach. In _NetRumbleLightColors, rgb is the colour of the light times its brightness.
            float4 _NetRumbleLights[NETRUMBLE_MAX_LIGHTS];
            float4 _NetRumbleLightColors[NETRUMBLE_MAX_LIGHTS];
            float _NetRumbleLightCount;

            // What a passing light needs to know about a pixel of a body.
            struct LitSurface
            {
                float2 worldPosition;
                float3 normal;
                float3 shaded;
                float alpha;
            };

            struct LitBodyVaryings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float2 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // As Unity's SpriteVert, and it also hands on the position in the world.
            LitBodyVaryings LitBodyVertex(appdata_t input)
            {
                LitBodyVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float4 position = UnityFlipSprite(input.vertex.xyz, _Flip);
                output.vertex = UnityObjectToClipPos(position);
                output.worldPosition = mul(unity_ObjectToWorld, position).xy;
                output.texcoord = input.texcoord;
                output.color = input.color * _Color * _RendererColor;
                return output;
            }

            // The world directions of the sprite's own x and y axes, which Godot reads from the model matrix. Inside
            // one sprite, the UV is an affine function of the world position, so the screen-space derivatives of the
            // two give that function exactly. The gradient of u in the world points along the sprite's x axis, and the
            // gradient of v along its y axis. A batch of sprites keeps each vertex's UV, so this also holds when Unity
            // batches the sprite and its matrix is lost.
            void SpriteAxes(float2 uv, float2 worldPosition, out float2 axisX, out float2 axisY)
            {
                float2 uvAcross = ddx(uv);
                float2 uvDown = ddy(uv);
                float2 worldAcross = ddx(worldPosition);
                float2 worldDown = ddy(worldPosition);

                // The UV derivatives times the inverse of the world derivatives. A flipped screen axis flips both, so
                // it cancels out.
                float determinant = worldAcross.x * worldDown.y - worldDown.x * worldAcross.y;
                float2 gradientU = float2(
                    uvAcross.x * worldDown.y - uvDown.x * worldAcross.y,
                    uvDown.x * worldAcross.x - uvAcross.x * worldDown.x) / determinant;
                float2 gradientV = float2(
                    uvAcross.y * worldDown.y - uvDown.y * worldAcross.y,
                    uvDown.y * worldAcross.x - uvAcross.y * worldDown.x) / determinant;

                axisX = normalize(gradientU);
                axisY = normalize(gradientV);
            }

            // Godot's fake half-sphere normal: the distance from the centre of the UV gives x and y, and z comes from
            // the unit sphere. It is in Unity's world axes, with z toward the viewer.
            float3 BodyNormal(float2 uv, float2 axisX, float2 axisY)
            {
                float2 offset = clamp((uv - 0.5) * 2.0, -1.0, 1.0);
                float radiusSquared = min(dot(offset, offset), 1.0);
                float depth = sqrt(1.0 - radiusSquared);
                float3 localNormal = normalize(float3(offset * _Sphericity, max(depth, SMALLEST_DEPTH)));
                return float3(localNormal.x * axisX + localNormal.y * axisY, localNormal.z);
            }

            // How much of a light reaches a point at this share of the light's radius, from Godot's light texture.
            float LightFalloff(float radiusShare)
            {
                float inner = lerp(1.0, LIGHT_MIDDLE_ALPHA, saturate(radiusShare / LIGHT_MIDDLE_STOP));
                float outer = lerp(LIGHT_MIDDLE_ALPHA, 0.0, saturate((radiusShare - LIGHT_MIDDLE_STOP) / (1.0 - LIGHT_MIDDLE_STOP)));
                return radiusShare < LIGHT_MIDDLE_STOP ? inner : outer;
            }

            // One passing light, as Godot's light(): it falls on the shaded colour from a point above the play plane,
            // with a floor under its own lambert term. Godot adds the light's colour times its alpha, and that alpha
            // is the falloff times the body's alpha.
            float3 PassingLight(int index, LitSurface surface)
            {
                float4 light = _NetRumbleLights[index];
                float2 toLightOnPlane = light.xy - surface.worldPosition;
                float radiusShare = length(toLightOnPlane) / max(light.z, SMALLEST_RADIUS);
                float3 toLight = normalize(float3(toLightOnPlane, max(_DynamicLightHeight, SMALLEST_LIGHT_HEIGHT)));
                float lambert = saturate(dot(surface.normal, toLight));
                float exposure = _DynamicLightAmbient + (1.0 - _DynamicLightAmbient) * lambert;
                float3 color = _NetRumbleLightColors[index].rgb;
                return color * surface.shaded * exposure * _DynamicLightStrength * LightFalloff(radiusShare) * surface.alpha;
            }

            fixed4 LitBodyFragment(LitBodyVaryings input) : SV_Target
            {
                // Godot's COLOR: the texture times the colour of the sprite renderer.
                float4 base = SampleSpriteTexture(input.texcoord) * input.color;

                float2 axisX;
                float2 axisY;
                SpriteAxes(input.texcoord, input.worldPosition, axisX, axisY);
                float3 normal = BodyNormal(input.texcoord, axisX, axisY);

                // The light direction is the way that the sun's light travels.
                float3 toSun = normalize(float3(-_LightDirection.xy, max(_LightElevation, SMALLEST_ELEVATION)));
                float lambert = saturate(dot(normal, toSun));

                // A half-vector highlight, for a camera that looks straight down the z axis.
                float3 halfVector = normalize(toSun + float3(0.0, 0.0, 1.0));
                float specular = pow(saturate(dot(normal, halfVector)), _SpecularPower) * _SpecularStrength;

                // The rim lights the lit side only. On the shadow side, it would outline the body.
                float rim = pow(saturate(1.0 - normal.z), _RimPower) * lambert * _RimStrength;

                float exposure = _Ambient + (1.0 - _Ambient) * lambert;
                float3 shaded = lerp(base.rgb * _ShadowTint.rgb, base.rgb, lambert) * exposure;
                shaded += (specular + rim) * _RimColor.rgb * base.a;

                LitSurface surface;
                surface.worldPosition = input.worldPosition;
                surface.normal = normal;
                surface.shaded = shaded;
                surface.alpha = base.a;

                float3 lit = shaded;
                int lightCount = (int)min(_NetRumbleLightCount, NETRUMBLE_MAX_LIGHTS);

                for (int i = 0; i < lightCount; i++)
                {
                    lit += PassingLight(i, surface);
                }

                return fixed4(lit * base.a, base.a);
            }
            ENDCG
        }
    }
}
