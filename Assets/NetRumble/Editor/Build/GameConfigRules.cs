// The rules for NetRumble's game configuration before a player build: every value set, no placeholders, user model IDs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.Xbox;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The rules for the values of the game configuration: each value that XBOX
    /// sign-in and XBOX services need is there, none is a placeholder, and the user model has the
    /// identifiers that it needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity's GDK tools check the form of each value before a build, but they let an empty
    /// value through, and they accept their own placeholders with only a warning. A player with
    /// an empty value or a placeholder cannot sign in, so these rules stop the build.
    /// </para>
    /// <para>
    /// The values: the Name, Publisher and Version of Identity, StoreId, TitleId and MSAAppId,
    /// which must match the product of the title for sign-in; the extended attribute Scid, which
    /// XBOX services and the saves need; and the extended attribute SandboxIds, which the title
    /// check of the game compares with the sandbox of the device.
    /// </para>
    /// <para>
    /// The user model: the configuration states it in AdvancedUserModel. With false, the
    /// simplified user model, the configuration also needs configVersion 1, a TitleId and an
    /// MSAAppId. No source says which model a configuration without AdvancedUserModel gets, so
    /// that configuration fails.
    /// </para>
    /// </remarks>
    internal static class GameConfigRules
    {
        // The placeholders that Unity's GDK tools write into a new configuration, and accept with only a warning.
        private const uint PlaceholderTitleId = 0xFFFFFFFF;
        private const string PlaceholderScid = "00000000-0000-0000-0000-0000FFFFFFFF";
        private const string PlaceholderMsaAppId = "PleaseChangeMe";

        /// <summary>Adds a problem for each rule that the values of <paramref name="file"/> break.</summary>
        public static void Check(GameConfigFile file, ICollection<string> problems)
        {
            RequireValue(file.IdentityName, "Identity has no Name.", problems);
            RequireValue(file.IdentityPublisher, "Identity has no Publisher.", problems);
            RequireValue(file.IdentityVersion, "Identity has no Version.", problems);
            RequireValue(file.StoreId, "The game configuration has no StoreId.", problems);
            CheckTitleId(file.TitleId, problems);
            CheckIdentifier(new Identifier("MSAAppId", file.MsaAppId, PlaceholderMsaAppId), problems);
            CheckIdentifier(new Identifier("The extended attribute Scid", file.Scid, PlaceholderScid), problems);
            CheckSandboxes(file.SandboxIds, problems);
            CheckUserModel(file, problems);
        }

        private static void RequireValue(string? value, string problem, ICollection<string> problems)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add(problem);
            }
        }

        private static void CheckTitleId(string? titleId, ICollection<string> problems)
        {
            if (!GameConfigFile.TryParseTitleId(titleId, out uint number))
            {
                problems.Add("TitleId is missing, or it is not 8 hexadecimal digits.");
            }
            else if (number == PlaceholderTitleId)
            {
                problems.Add("TitleId is FFFFFFFF, a placeholder of Unity's GDK tools.");
            }
        }

        private static void CheckIdentifier(Identifier identifier, ICollection<string> problems)
        {
            string value = identifier.Value?.Trim() ?? string.Empty;

            if (value.Length == 0)
            {
                problems.Add($"{identifier.Name} is missing.");
            }
            else if (string.Equals(value, identifier.Placeholder, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{identifier.Name} is {identifier.Placeholder}, a placeholder of Unity's GDK tools.");
            }
        }

        private static void CheckSandboxes(string? sandboxIds, ICollection<string> problems)
        {
            if (GameConfigFile.Sandboxes(sandboxIds).Length == 0)
            {
                problems.Add("The extended attribute SandboxIds names no sandbox.");
            }
        }

        private static void CheckUserModel(GameConfigFile file, ICollection<string> problems)
        {
            switch (file.AdvancedUserModel?.Trim())
            {
                case "true":
                case "1":
                    // The advanced user model needs no more than the identifiers above.
                    break;

                case "false":
                case "0":
                    if (file.ConfigVersion?.Trim() != "1")
                    {
                        problems.Add("The simplified user model (AdvancedUserModel false) needs configVersion 1.");
                    }

                    break;

                case null:
                    problems.Add("AdvancedUserModel is missing, so the game configuration states no user model.");
                    break;

                default:
                    problems.Add("AdvancedUserModel is neither true nor false.");
                    break;
            }
        }

        /// <summary>An identifier of the configuration, with its name for a message and its placeholder.</summary>
        private readonly struct Identifier
        {
            public Identifier(string name, string? value, string placeholder)
            {
                Name = name;
                Value = value;
                Placeholder = placeholder;
            }

            public string Name { get; }

            public string? Value { get; }

            public string Placeholder { get; }
        }
    }
}
