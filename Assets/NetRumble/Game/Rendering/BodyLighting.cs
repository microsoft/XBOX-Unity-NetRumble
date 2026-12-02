// The lighting values of the solid bodies: the fixed sun, the shadow, the shape, the highlights and the passing lights.
// Ported from Godot NetRumble ship_lighting.tres and space_object_lighting.tres.
#nullable enable

using System;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Rendering
{
    /// <summary>
    /// One set of values for the lit body shader, <c>NetRumble/LitBody</c>: the fixed sun, the shadow, the shape of the
    /// body, the highlights and the strength of the passing lights.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Godot has two sets, as two materials of one shader: <see cref="Ship"/> for the ship bases, and
    /// <see cref="SpaceObject"/> for the asteroids, the mines and the power-ups.
    /// </para>
    /// <para>
    /// The values are Godot's, in Godot's axes, where y points down. <see cref="ApplyTo"/> turns the direction of the
    /// sun into Unity's axes, as <see cref="CoreSpace"/> turns a position.
    /// </para>
    /// </remarks>
    internal sealed class BodyLighting
    {
        private static readonly int LightDirectionId = Shader.PropertyToID("_LightDirection");
        private static readonly int LightElevationId = Shader.PropertyToID("_LightElevation");
        private static readonly int AmbientId = Shader.PropertyToID("_Ambient");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int SphericityId = Shader.PropertyToID("_Sphericity");
        private static readonly int SpecularStrengthId = Shader.PropertyToID("_SpecularStrength");
        private static readonly int SpecularPowerId = Shader.PropertyToID("_SpecularPower");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int DynamicLightStrengthId = Shader.PropertyToID("_DynamicLightStrength");
        private static readonly int DynamicLightAmbientId = Shader.PropertyToID("_DynamicLightAmbient");
        private static readonly int DynamicLightHeightId = Shader.PropertyToID("_DynamicLightHeight");

        /// <summary>The lighting of the ship bases.</summary>
        public static readonly BodyLighting Ship = new BodyLighting
        {
            LightDirection = new CoreVector2(0.55f, 0.83f),
            LightElevation = 0.45f,
            Ambient = 0.62f,
            ShadowTint = new Color(0.45f, 0.5f, 0.68f, 1.0f),
            Sphericity = 0.5f,
            SpecularStrength = 0.2f,
            SpecularPower = 16.0f,
            RimStrength = 0.25f,
            RimPower = 3.0f,
            RimColor = new Color(1.0f, 0.96f, 0.88f, 1.0f),
            DynamicLightStrength = 1.6f,
            DynamicLightAmbient = 0.35f,
            DynamicLightHeight = 120.0f,
        };

        /// <summary>The lighting of the asteroids, the mines and the power-ups.</summary>
        public static readonly BodyLighting SpaceObject = new BodyLighting
        {
            LightDirection = new CoreVector2(0.55f, 0.83f),
            LightElevation = 0.45f,
            Ambient = 0.28f,
            ShadowTint = new Color(0.36f, 0.42f, 0.62f, 1.0f),
            Sphericity = 1.0f,
            SpecularStrength = 0.35f,
            SpecularPower = 12.0f,
            RimStrength = 0.45f,
            RimPower = 3.0f,
            RimColor = new Color(1.0f, 0.96f, 0.88f, 1.0f),
            DynamicLightStrength = 1.6f,
            DynamicLightAmbient = 0.35f,
            DynamicLightHeight = 120.0f,
        };

        private BodyLighting()
        {
        }

        /// <summary>The direction that the sun's light travels, in Godot's axes.</summary>
        private CoreVector2 LightDirection { get; init; }

        /// <summary>
        /// How much of the sun's light comes straight out of the screen: 0 is edge-on, 1 is no shading.
        /// </summary>
        private float LightElevation { get; init; }

        /// <summary>The brightness of the side away from the sun.</summary>
        private float Ambient { get; init; }

        /// <summary>The colour that the side away from the sun moves toward.</summary>
        private Color ShadowTint { get; init; }

        /// <summary>How round the body looks: 1 is a full half sphere, and a lower value flattens it.</summary>
        private float Sphericity { get; init; }

        private float SpecularStrength { get; init; }

        private float SpecularPower { get; init; }

        /// <summary>The strength of the thin lit edge on the sun's side.</summary>
        private float RimStrength { get; init; }

        private float RimPower { get; init; }

        private Color RimColor { get; init; }

        /// <summary>How strongly a passing light adds to the body.</summary>
        private float DynamicLightStrength { get; init; }

        /// <summary>The floor under a passing light's own shading, so the far side of a body is not cut off.</summary>
        private float DynamicLightAmbient { get; init; }

        /// <summary>How high above the play plane the passing lights are, in world units.</summary>
        private float DynamicLightHeight { get; init; }

        /// <summary>Puts this set into a material of the lit body shader.</summary>
        public void ApplyTo(Material material)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }

            var direction = CoreSpace.ToUnity(LightDirection);
            material.SetVector(LightDirectionId, new Vector4(direction.x, direction.y, 0.0f, 0.0f));
            material.SetFloat(LightElevationId, LightElevation);
            material.SetFloat(AmbientId, Ambient);
            material.SetColor(ShadowTintId, ShadowTint);
            material.SetFloat(SphericityId, Sphericity);
            material.SetFloat(SpecularStrengthId, SpecularStrength);
            material.SetFloat(SpecularPowerId, SpecularPower);
            material.SetFloat(RimStrengthId, RimStrength);
            material.SetFloat(RimPowerId, RimPower);
            material.SetColor(RimColorId, RimColor);
            material.SetFloat(DynamicLightStrengthId, DynamicLightStrength);
            material.SetFloat(DynamicLightAmbientId, DynamicLightAmbient);
            material.SetFloat(DynamicLightHeightId, DynamicLightHeight);
        }
    }
}
