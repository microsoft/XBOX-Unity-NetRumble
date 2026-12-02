#nullable enable

using System;
using NetRumble.Game.Content;
using UnityEditor;
using UnityEngine;

namespace NetRumble.Game.Editor
{
    /// <summary>
    /// EDITOR ONLY. Imports the gameplay textures as sprites with NetRumble's settings, with no
    /// manual step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It acts on each texture under a <c>Resources/NetRumble/Textures</c> folder
    /// (<see cref="GameContent.TextureFolder"/>), the first time the Editor imports it and on
    /// each import after that. The settings go into the texture's <c>.meta</c> file.
    /// </para>
    /// <para>
    /// The settings: one sprite per texture, centred, with a full-rectangle mesh so a barrier
    /// wall can tile; one world unit per pixel, so a sprite is as big as its texture in design
    /// pixels; no mipmaps, no compression and no scaling to a power of two, so the art stays
    /// as MonoGame and Godot draw it; bilinear filtering and clamped edges.
    /// </para>
    /// <para>
    /// Raise <see cref="Version"/> when a setting changes, so the Editor imports the textures
    /// again.
    /// </para>
    /// </remarks>
    internal sealed class GameTextureImporter : AssetPostprocessor
    {
        private const uint Version = 1;

        private static readonly string TextureFolderMarker = "/Resources/" + GameContent.TextureFolder + "/";

        public override uint GetVersion() => Version;

        private void OnPreprocessTexture()
        {
            if (assetPath.IndexOf(TextureFolderMarker, StringComparison.Ordinal) < 0)
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 1.0f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
        }
    }
}
