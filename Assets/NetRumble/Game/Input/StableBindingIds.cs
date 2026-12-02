// Gives each binding of the game's input actions a stable ID, so that saved overrides find their bindings again.
#nullable enable

using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine.InputSystem;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// Gives each binding of an asset an ID that comes from the binding itself, the same in every run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Input System gives a binding that code makes a new random ID. A saved override names its
    /// binding by that ID, so with random IDs no override would find its binding after a restart.
    /// The ID here comes from the map, the action, the part of a composite,
    /// the device group and the default path, so it stays the same as long as the binding does.
    /// </para>
    /// <para>
    /// When a later version changes the default of a binding, the binding gets a new ID, and an override saved for the
    /// old binding no longer applies: that control goes back to its new default.
    /// </para>
    /// </remarks>
    internal static class StableBindingIds
    {
        /// <summary>Gives every binding of <paramref name="asset"/> its stable ID.</summary>
        public static void Assign(InputActionAsset asset)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            using var hash = SHA256.Create();

            foreach (var map in asset.actionMaps)
            {
                for (var index = 0; index < map.bindings.Count; index++)
                {
                    var binding = map.bindings[index];
                    binding.id = IdOf(hash, map.name, binding);
                    map.ChangeBinding(index).To(binding);
                }
            }
        }

        /// <summary>
        /// A name-based ID: the first 16 bytes of the SHA-256 of the binding's description, marked as such an ID.
        /// </summary>
        private static Guid IdOf(HashAlgorithm hash, string map, InputBinding binding)
        {
            var description = string.Join("/", map, binding.action, binding.name, binding.groups, binding.path);
            var digest = hash.ComputeHash(Encoding.UTF8.GetBytes(description));
            var bytes = new byte[16];
            Array.Copy(digest, bytes, bytes.Length);

            // The version and the variant of a name-based ID, so no random ID can have the same value.
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return new Guid(bytes);
        }
    }
}
