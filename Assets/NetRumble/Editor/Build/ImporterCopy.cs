// Compares the GDK importer's copy of the game configuration in the .meta file with the game configuration itself.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using NetRumble.Adapters.Xbox;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The copy of the values of the game configuration that the importer of Unity's
    /// GDK tools keeps in the .meta file of the asset, compared with the game configuration.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each import copies the values of the file into the fields of the importer, but Unity
    /// saves those fields in the .meta file only when something marks the importer as changed. So
    /// a script that edits the file can leave the copy stale. The Inspector of the asset edits
    /// the copy, and its Apply writes each field into the file, an empty field too, so a stale
    /// copy can undo a value of the file. The importer in memory can already hold the new values
    /// while the .meta file does not, so the check reads the .meta file on disk: the next Editor
    /// session loads the copy from there.
    /// </para>
    /// <para>
    /// Unity writes the fields as YAML lines under ScriptedImporter, two spaces in, and the
    /// sandboxes as list items under their field. The check reads those lines only. An empty field
    /// and a missing value of the file count as the same.
    /// </para>
    /// </remarks>
    internal sealed class ImporterCopy
    {
        private const string SandboxesField = "sandboxes";

        // A field of the importer: two spaces, the name, a colon,
        // and a value after one space, or no value before a list.
        private static readonly Regex FieldLine =
            new Regex(@"^  (?<name>[A-Za-z_][A-Za-z0-9_]*):(?: (?<value>.*))?$", RegexOptions.CultureInvariant);

        // An item of the list of the field above it: two spaces, a dash, one space and the item.
        private static readonly Regex ItemLine = new Regex(@"^  - (?<item>.*)$", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _lists =
            new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private readonly HashSet<string> _unreadable = new HashSet<string>(StringComparer.Ordinal);
        private readonly string _metaName;

        private ImporterCopy(string metaName) => _metaName = metaName;

        /// <summary>Reads the importer's fields from the text of a .meta file.</summary>
        /// <param name="metaText">The text of the .meta file.</param>
        /// <param name="metaName">The name of the .meta file, for the messages.</param>
        /// <param name="copy">The copy, or null when the file has no fields of a scripted importer.</param>
        public static bool TryRead(string metaText, string metaName, [NotNullWhen(true)] out ImporterCopy? copy)
        {
            var read = new ImporterCopy(metaName);
            bool inImporter = false;
            string? listField = null;

            foreach (string rawLine in metaText.Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');

                if (!inImporter)
                {
                    inImporter = line == "ScriptedImporter:";
                    continue;
                }

                // A line at the left edge starts the next part of the file.
                if (line.Length > 0 && line[0] != ' ')
                {
                    break;
                }

                Match item = ItemLine.Match(line);

                if (item.Success && listField != null)
                {
                    read.AddItem(listField, item.Groups["item"].Value);
                    continue;
                }

                Match field = FieldLine.Match(line);

                // Lines deeper than two spaces belong to fields that the check does not read.
                listField = field.Success ? read.AddField(field) : listField;
            }

            copy = inImporter ? read : null;
            return copy != null;
        }

        /// <summary>Adds a problem for each value of the copy that differs from <paramref name="file"/>.</summary>
        public void CompareWith(GameConfigFile file, ICollection<string> problems)
        {
            CompareValue("titleId", file.TitleId, problems);
            CompareValue("sCID", file.Scid, problems);
            CompareValue("mSAAppId", file.MsaAppId, problems);
            CompareValue("identityName", file.IdentityName, problems);
            CompareValue("identityPublisher", file.IdentityPublisher, problems);
            CompareValue("identityVersion", file.IdentityVersion, problems);
            CompareValue("storeId", file.StoreId, problems);
            CompareValue("contentIdOverride", file.ContentIdOverride, problems);
            CompareValue("eKBIDOverride", file.EkbIdOverride, problems);
            CompareSandboxes(file.SandboxIds, problems);
        }

        /// <summary>
        /// The text of a YAML value: a plain value, or a value in single quotes. A value in double
        /// quotes reads as itself when it has no escape. Null for an escape, which the check does
        /// not read.
        /// </summary>
        private static string? Unquote(string raw)
        {
            string text = raw.TrimEnd();

            if (text.Length >= 2 && text[0] == '\'' && text[text.Length - 1] == '\'')
            {
                return text.Substring(1, text.Length - 2).Replace("''", "'");
            }

            if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
            {
                string inner = text.Substring(1, text.Length - 2);
                return inner.IndexOf('\\') < 0 ? inner : null;
            }

            return text;
        }

        /// <summary>Keeps the value of one field. Returns the field when a list can follow it, else null.</summary>
        private string? AddField(Match field)
        {
            string name = field.Groups["name"].Value;

            // A field with nothing after its colon is an empty value, or the start of a list.
            if (!field.Groups["value"].Success)
            {
                _values[name] = string.Empty;
                _lists[name] = new List<string>();
                return name;
            }

            string? value = Unquote(field.Groups["value"].Value);

            if (value == "[]")
            {
                _lists[name] = new List<string>();
            }
            else if (value is null)
            {
                _unreadable.Add(name);
            }
            else
            {
                _values[name] = value;
            }

            return null;
        }

        private void AddItem(string listField, string rawItem)
        {
            string? item = Unquote(rawItem);

            if (item is null)
            {
                _unreadable.Add(listField);
                return;
            }

            _lists[listField].Add(item);
        }

        private void CompareValue(string field, string? fileValue, ICollection<string> problems)
        {
            if (_unreadable.Contains(field))
            {
                problems.Add($"{field} in {_metaName}: the build check cannot read the escape in the importer's copy.");
                return;
            }

            if (!_values.TryGetValue(field, out string? copyValue))
            {
                problems.Add($"{_metaName} has no {field}, so the importer kept no copy of it.");
                return;
            }

            string original = fileValue ?? string.Empty;

            if (string.Equals(copyValue, original, StringComparison.Ordinal))
            {
                return;
            }

            if (copyValue.Length == 0)
            {
                problems.Add(
                    $"{field} in {_metaName}: the importer's copy is empty, and the game configuration has a value.");
            }
            else if (original.Length == 0)
            {
                problems.Add(
                    $"{field} in {_metaName}: the importer's copy has a value, and the game configuration has none.");
            }
            else
            {
                problems.Add($"{field} in {_metaName}: the importer's copy differs from the game configuration.");
            }
        }

        private void CompareSandboxes(string? sandboxIds, ICollection<string> problems)
        {
            if (_unreadable.Contains(SandboxesField))
            {
                problems.Add(
                    $"{SandboxesField} in {_metaName}: the build check cannot read the escape in the importer's copy.");
                return;
            }

            if (!_lists.TryGetValue(SandboxesField, out List<string>? copyList))
            {
                problems.Add($"{_metaName} has no {SandboxesField}, so the importer kept no copy of them.");
                return;
            }

            // The importer splits the value at each comma and keeps the parts as they are, so the comparison does too.
            string[] fileList = sandboxIds is null ? Array.Empty<string>() : sandboxIds.Split(',');

            if (!copyList.SequenceEqual(fileList, StringComparer.Ordinal))
            {
                problems.Add(
                    $"{SandboxesField} in {_metaName}: the importer's copy differs from the game configuration.");
            }
        }
    }
}
