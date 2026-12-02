// One lobby property or member property: a key and its text.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Platform.Networking
{
    /// <summary>One lobby property or member property: a key and its text.</summary>
    /// <remarks>
    /// <para>
    /// The key is a token (<see cref="LobbyProperty.IsToken"/>). The text can be any text, also an
    /// empty text. NetRumble's rules encode the text, and they check it when they read it back.
    /// </para>
    /// <para>
    /// A text can hold player keys, or words that another player wrote. Never write it to a log:
    /// <see cref="ToString"/> shows only the key.
    /// </para>
    /// </remarks>
    public readonly struct LobbyEntry
    {
        private readonly string? _key;
        private readonly string? _value;

        /// <exception cref="ArgumentException">The key is not a token.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
        public LobbyEntry(string key, string value)
        {
            if (!LobbyProperty.IsToken(key))
            {
                throw new ArgumentException("A lobby property key must be a token.", nameof(key));
            }

            _key = key;
            _value = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The key.</summary>
        public string Key => _key ?? string.Empty;

        /// <summary>The text. Never write it to a log.</summary>
        public string Value => _value ?? string.Empty;

        // Only the default value has no key.
        internal bool HasKey => _key is not null;

        /// <summary>The entry for a log line: the key only.</summary>
        public override string ToString() => Key;
    }

    /// <summary>Copies and checks the lists of properties that the lobby values keep.</summary>
    /// <remarks>
    /// Each value keeps its own array. So a caller that changes its list later changes nothing in
    /// the value, and a reader gets no array that it could change.
    /// </remarks>
    internal static class LobbyLists
    {
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        /// <exception cref="ArgumentException">An entry has no key, or a key appears twice.</exception>
        public static LobbyEntry[] CopyEntries(IReadOnlyList<LobbyEntry> entries, string parameterName)
        {
            if (entries is null)
            {
                throw new ArgumentNullException(parameterName);
            }

            if (entries.Count == 0)
            {
                return Array.Empty<LobbyEntry>();
            }

            var copy = new LobbyEntry[entries.Count];
            for (var index = 0; index < copy.Length; index++)
            {
                var entry = entries[index];
                if (!entry.HasKey)
                {
                    throw new ArgumentException("Each lobby property needs a key.", parameterName);
                }

                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(copy[earlier].Key, entry.Key, StringComparison.Ordinal))
                    {
                        throw new ArgumentException("Each lobby property key appears once.", parameterName);
                    }
                }

                copy[index] = entry;
            }

            return copy;
        }

        /// <exception cref="ArgumentNullException"><paramref name="properties"/> is null.</exception>
        /// <exception cref="ArgumentException">A property has no key, or a key appears twice.</exception>
        public static LobbyProperty[] CopySearchProperties(
            IReadOnlyList<LobbyProperty> properties,
            string parameterName)
        {
            if (properties is null)
            {
                throw new ArgumentNullException(parameterName);
            }

            if (properties.Count == 0)
            {
                return Array.Empty<LobbyProperty>();
            }

            var copy = new LobbyProperty[properties.Count];
            for (var index = 0; index < copy.Length; index++)
            {
                var property = properties[index];
                if (!LobbyProperty.IsToken(property.Key))
                {
                    throw new ArgumentException("Each search property needs a key.", parameterName);
                }

                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(copy[earlier].Key, property.Key, StringComparison.Ordinal))
                    {
                        throw new ArgumentException("Each search property key appears once.", parameterName);
                    }
                }

                copy[index] = property;
            }

            return copy;
        }

        // A loop over an array allocates nothing, so the rules can read a lobby at each step.
        public static bool TryFind(LobbyEntry[]? entries, string key, [MaybeNullWhen(false)] out string value)
        {
            if (entries is not null)
            {
                foreach (var entry in entries)
                {
                    if (string.Equals(entry.Key, key, StringComparison.Ordinal))
                    {
                        value = entry.Value;
                        return true;
                    }
                }
            }

            value = null;
            return false;
        }

        public static bool TryFind(LobbyProperty[] properties, string key, [MaybeNullWhen(false)] out string value)
        {
            foreach (var property in properties)
            {
                if (string.Equals(property.Key, key, StringComparison.Ordinal))
                {
                    value = property.Value;
                    return true;
                }
            }

            value = null;
            return false;
        }
    }
}
