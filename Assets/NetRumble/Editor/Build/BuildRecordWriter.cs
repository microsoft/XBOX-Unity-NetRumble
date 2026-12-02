// Writes the build record of a NetRumble player next to the executable that it describes.
#nullable enable

using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>EDITOR ONLY. Writes a <see cref="BuildRecord"/> as JSON next to the executable of its player.</summary>
    /// <remarks>
    /// The file is UTF-8 without a byte order mark, with one line feed at the end, as the build
    /// manifest of a release build. A new record replaces the record of an earlier build in the
    /// same folder.
    /// </remarks>
    internal static class BuildRecordWriter
    {
        /// <summary>Writes <paramref name="record"/> into the folder of <paramref name="executablePath"/>.</summary>
        public static void WriteBeside(string executablePath, BuildRecord record)
        {
            string folder = Path.GetDirectoryName(executablePath)
                ?? throw new ArgumentException("The path of the executable names no folder.", nameof(executablePath));

            WriteInto(folder, record);
        }

        /// <summary>
        /// Writes <paramref name="record"/> into <paramref name="folder"/>. The console builds write it into the folder
        /// that holds the folder Loose, which a devkit and a package take, so the record never reaches a devkit.
        /// </summary>
        public static void WriteInto(string folder, BuildRecord record)
            => File.WriteAllText(
                Path.Combine(folder, BuildRecord.FileName),
                JsonUtility.ToJson(record, prettyPrint: true) + "\n",
                new UTF8Encoding(false));
    }
}
