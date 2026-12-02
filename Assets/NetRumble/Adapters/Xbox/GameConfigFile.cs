// Reads MicrosoftGame.config with NetRumble's rules for that file, for the game and for its build check.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// A game configuration file, read with NetRumble's rules for that file, and the values in it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rules: the reader refuses a DTD, never fetches another file, and stops at a fixed
    /// number of characters. The root element is Game. The reader finds elements and attributes
    /// by their names without a namespace, so a file with a default namespace reads the same.
    /// </para>
    /// <para>
    /// The game reads its title ID, its SCID and its sandboxes through <see cref="GameConfig"/>,
    /// and the build check reads every value that it checks here too. So both use the same rules,
    /// and each name of the file is written once. The release build reads the images of the shell
    /// visuals and the executable of PC invites here too. A value is null when the file does not
    /// have it.
    /// </para>
    /// </remarks>
    internal sealed class GameConfigFile
    {
        // A game configuration has a few thousand characters. The reader stops at this many, so a far longer file
        // fails in the same way as a file that is not well-formed XML.
        private const long MaxCharacters = 1_048_576;

        // The attributes of ShellVisuals that name an image file.
        private static readonly string[] ShellVisualsImageAttributes =
        {
            "StoreLogo", "Square150x150Logo", "Square44x44Logo", "Square480x480Logo", "SplashScreenImage",
        };

        private readonly XmlElement _game;

        private GameConfigFile(XmlElement game) => _game = game;

        /// <summary>The configVersion attribute of Game.</summary>
        public string? ConfigVersion => AttributeOf(_game, "configVersion");

        /// <summary>The Name attribute of Identity.</summary>
        public string? IdentityName => AttributeOf(Child(_game, "Identity"), "Name");

        /// <summary>The Publisher attribute of Identity.</summary>
        public string? IdentityPublisher => AttributeOf(Child(_game, "Identity"), "Publisher");

        /// <summary>The Version attribute of Identity.</summary>
        public string? IdentityVersion => AttributeOf(Child(_game, "Identity"), "Version");

        /// <summary>The StoreId element.</summary>
        public string? StoreId => Child(_game, "StoreId")?.InnerText;

        /// <summary>The MSAAppId element.</summary>
        public string? MsaAppId => Child(_game, "MSAAppId")?.InnerText;

        /// <summary>The TitleId element, as the file writes it.</summary>
        public string? TitleId => Child(_game, "TitleId")?.InnerText;

        /// <summary>The extended attribute Scid.</summary>
        public string? Scid => ExtendedAttribute("Scid");

        /// <summary>The extended attribute SandboxIds, a list with commas between the sandboxes.</summary>
        public string? SandboxIds => ExtendedAttribute("SandboxIds");

        /// <summary>The AdvancedUserModel element: false for the simplified user model.</summary>
        public string? AdvancedUserModel => Child(_game, "AdvancedUserModel")?.InnerText;

        /// <summary>The ContentIdOverride element in DevelopmentOnly.</summary>
        public string? ContentIdOverride => Child(Child(_game, "DevelopmentOnly"), "ContentIdOverride")?.InnerText;

        /// <summary>The EKBIDOverride element in DevelopmentOnly.</summary>
        public string? EkbIdOverride => Child(Child(_game, "DevelopmentOnly"), "EKBIDOverride")?.InnerText;

        /// <summary>
        /// The Executable attribute of MultiplayerProtocol in DesktopRegistration: the file that a PC invite starts.
        /// </summary>
        public string? MultiplayerProtocolExecutable
            => AttributeOf(Child(Child(_game, "DesktopRegistration"), "MultiplayerProtocol"), "Executable");

        /// <summary>
        /// The image files that ShellVisuals names, each with the name of its attribute, such as
        /// StoreLogo. An image attribute that the file does not have is left out.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, string>> ShellVisualsImages()
        {
            XmlElement? visuals = Child(_game, "ShellVisuals");
            var images = new List<KeyValuePair<string, string>>();

            foreach (string attribute in ShellVisualsImageAttributes)
            {
                string? image = AttributeOf(visuals, attribute);

                if (image != null)
                {
                    images.Add(new KeyValuePair<string, string>(attribute, image));
                }
            }

            return images;
        }

        /// <summary>Reads the game configuration in the file at <paramref name="path"/>.</summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="file">The file, or null when it cannot be read.</param>
        /// <param name="problem">Null, or why the file cannot be read, for the log.</param>
        /// <returns>True when the file is XML within the size limit, with Game at its root.</returns>
        public static bool TryLoad(
            string path,
            [NotNullWhen(true)] out GameConfigFile? file,
            [NotNullWhen(false)] out string? problem)
            => TryLoad(path, out file, out problem, out _);

        /// <summary>
        /// Reads the game configuration in the file at <paramref name="path"/>, and says whether the
        /// file or its folder is missing, so that the game can look for the file in its next place.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="file">The file, or null when it cannot be read.</param>
        /// <param name="problem">Null, or why the file cannot be read, for the log.</param>
        /// <param name="missing">True when the read failed because the file or its folder is missing.</param>
        /// <returns>True when the file is XML within the size limit, with Game at its root.</returns>
        public static bool TryLoad(
            string path,
            [NotNullWhen(true)] out GameConfigFile? file,
            [NotNullWhen(false)] out string? problem,
            out bool missing)
        {
            file = null;
            missing = false;

            // The log names the file only, because a full path can hold the name of the user's own folder.
            string name = Path.GetFileName(path);
            XmlDocument document;

            try
            {
                document = Load(path);
            }
            catch (FileNotFoundException)
            {
                problem = $"The game configuration {name} is missing.";
                missing = true;
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                problem = $"The folder of the game configuration {name} is missing.";
                missing = true;
                return false;
            }
            catch (IOException failure)
            {
                // For example, another program holds the file.
                problem = $"The game configuration {name} could not be read: {failure.GetType().Name}.";
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                problem = $"The game configuration {name} could not be read: no permission to read it.";
                return false;
            }
            catch (XmlException failure)
            {
                problem = UnreadableXml(name, failure);
                return false;
            }

            XmlElement? game = document.DocumentElement;

            if (game is null || game.LocalName != "Game")
            {
                problem = "The game configuration has no Game element at its root.";
                return false;
            }

            file = new GameConfigFile(game);
            problem = null;
            return true;
        }

        /// <summary>The title ID as a number. The GDK tools write it as exactly 8 hexadecimal digits.</summary>
        public static bool TryParseTitleId(string? text, out uint titleId)
        {
            titleId = 0;
            string digits = text?.Trim() ?? string.Empty;

            return digits.Length == 8
                && uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out titleId);
        }

        /// <summary>
        /// The sandboxes in a value of SandboxIds: the items between its commas, without the spaces
        /// around them, and without empty items.
        /// </summary>
        public static string[] Sandboxes(string? sandboxIds)
        {
            var items = new List<string>();

            foreach (string item in (sandboxIds ?? string.Empty).Split(','))
            {
                string trimmed = item.Trim();

                if (trimmed.Length > 0)
                {
                    items.Add(trimmed);
                }
            }

            return items.ToArray();
        }

        private static string UnreadableXml(string name, XmlException failure)
        {
            // The parser's message can quote a part of the file, so only development builds and the Editor log it.
            return UnityEngine.Debug.isDebugBuild
                ? $"The game configuration {name} is not well-formed XML, or it has more than {MaxCharacters} characters: {failure.Message}"
                : $"The game configuration {name} is not well-formed XML, or it has more than {MaxCharacters} characters.";
        }

        private static XmlDocument Load(string path)
        {
            // The file is the game's own, but the reader still refuses a DTD, never fetches another file and stops
            // at a fixed number of characters.
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxCharacters,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
            };

            using var stream = File.OpenRead(path);
            using var reader = XmlReader.Create(stream, settings);
            var document = new XmlDocument { XmlResolver = null };
            document.Load(reader);
            return document;
        }

        /// <summary>The first child element of <paramref name="parent"/> with this name, or null.</summary>
        private static XmlElement? Child(XmlElement? parent, string name)
        {
            for (XmlNode? node = parent?.FirstChild; node != null; node = node.NextSibling)
            {
                if (node is XmlElement element && element.LocalName == name)
                {
                    return element;
                }
            }

            return null;
        }

        private static string? AttributeOf(XmlElement? element, string name)
            => element is not null && element.HasAttribute(name) ? element.GetAttribute(name) : null;

        /// <summary>The value of the extended attribute with this name, or null when there is none.</summary>
        private string? ExtendedAttribute(string name)
        {
            XmlElement? list = Child(_game, "ExtendedAttributeList");

            for (XmlNode? node = list?.FirstChild; node != null; node = node.NextSibling)
            {
                if (node is XmlElement element
                    && element.LocalName == "ExtendedAttribute"
                    && element.GetAttribute("Name") == name)
                {
                    return AttributeOf(element, "Value");
                }
            }

            return null;
        }
    }
}
