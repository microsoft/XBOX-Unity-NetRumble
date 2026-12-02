// The development check of the fonts: can they draw every character of the string table?
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NetRumble.Platform.Networking;
using NetRumble.Screens;
using NetRumble.Text;
using Debug = UnityEngine.Debug;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// DEVELOPMENT CHECK. Checks that the fonts can draw every character of the string table,
    /// and logs each character that no font has.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It checks each English entry of the table without its placeholders, and the characters
    /// that a value in a text can hold: the digits and the signs of numbers, versions and
    /// build IDs. Player names and chat come from players, not from the game, so it does not
    /// check them.
    /// </para>
    /// <para>
    /// It asks the font asset that the screens use, with its fallbacks, so it finds a glyph
    /// that a built game would miss. It also adds the glyphs to the atlases now, so a screen
    /// does not add them later.
    /// </para>
    /// <para>
    /// It gives its counts to the caller, and the start-up writes them in its outcome line. The
    /// log lines of the check name only the characters of the game's own texts.
    /// </para>
    /// </remarks>
    internal static class FontCheck
    {
        private const string LogPrefix = GameFonts.LogPrefix;

        /// <summary>
        /// Checks every text of the table, logs each character that no font has,
        /// and gives the counts to <paramref name="report"/>.
        /// </summary>
        public static void Run(GameFonts fonts, Action<FontCheckResult> report)
        {
            if (fonts is null)
            {
                throw new ArgumentNullException(nameof(fonts));
            }

            if (report is null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            // Each character that no font has, with the first text that needs it.
            var missing = new SortedDictionary<uint, string>();
            var textCount = 0;
            var uncheckedCount = 0;

            foreach (TextId id in Enum.GetValues(typeof(TextId)))
            {
                uncheckedCount += Check(fonts, WithoutPlaceholders(EnglishText.For(id)), "the text " + id, missing);
                textCount++;
            }

            uncheckedCount += Check(fonts, ValueCharacters(), "the values in texts", missing);

            if (missing.Count > 0)
            {
                Debug.LogWarning(
                    $"{LogPrefix}{fonts} has no glyph for {missing.Count} characters of the string table.");
            }

            foreach (var character in missing)
            {
                Debug.LogWarning(
                    $"{LogPrefix}no font has U+{character.Key:X4} ({char.ConvertFromUtf32((int)character.Key)}), used by {character.Value}.");
            }

            report(new FontCheckResult(textCount, missing.Count, uncheckedCount));
        }

        /// <summary>Checks one text. Returns 1 when TextMeshPro could not check it, else 0.</summary>
        private static int Check(GameFonts fonts, string text, string user, SortedDictionary<uint, string> missing)
        {
            if (fonts.TryAddCharacters(text, out var notFound))
            {
                return 0;
            }

            if (notFound.Length == 0)
            {
                Debug.LogWarning(
                    $"{LogPrefix}TextMeshPro could not check {user}, because the font asset has no character table.");
                return 1;
            }

            foreach (var character in notFound)
            {
                if (!missing.ContainsKey(character))
                {
                    missing.Add(character, user);
                }
            }

            return 0;
        }

        /// <summary>The entry without its placeholders. The values that fill them are checked apart.</summary>
        private static string WithoutPlaceholders(string entry)
        {
            var words = new StringBuilder(entry.Length);
            var inPlaceholder = false;

            // A brace always opens a placeholder in the table, so the text has no other brace.
            foreach (var character in entry)
            {
                if (character == '{')
                {
                    inPlaceholder = true;
                }
                else if (character == '}')
                {
                    inPlaceholder = false;
                }
                else if (!inPlaceholder)
                {
                    words.Append(character);
                }
            }

            return words.ToString();
        }

        /// <summary>
        /// The characters that a value in a text can hold. A version, a build ID or a sandbox
        /// name is a lobby token, so the token characters cover them and the digits of a number.
        /// A negative number also takes the minus sign of the culture.
        /// </summary>
        private static string ValueCharacters()
        {
            var characters = new StringBuilder();

            for (var character = ' '; character <= '~'; character++)
            {
                if (LobbyProperty.IsToken(character.ToString()))
                {
                    characters.Append(character);
                }
            }

            return characters.Append(CultureInfo.CurrentCulture.NumberFormat.NegativeSign).ToString();
        }
    }
}
