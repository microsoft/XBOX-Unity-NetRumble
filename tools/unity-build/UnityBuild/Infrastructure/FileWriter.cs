using System.IO;
using System.Text;

namespace UnityBuild.Infrastructure;

/// <summary>
/// Writes the build's files. Every write takes an <see cref="OutputPath"/> or an <see cref="OutputRoot"/>, so it stays
/// inside the output folder or the cache. Renames and deletes go through <see cref="RetryingFileSystem"/>.
/// </summary>
internal static class FileWriter
{
    private const string PartialSuffix = ".partial";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes UTF-8 text without a BOM. A reader never sees a half-written file: the text goes to a sibling file first.</summary>
    public static void WriteTextAtomic(OutputPath path, string text, RetryingFileSystem fileSystem)
    {
        OutputPath partial = path.WithSuffix(PartialSuffix);
        WriteText(partial, text);
        fileSystem.ReplaceFile(partial, path);
    }

    public static void WriteText(OutputPath path, string text)
    {
        Directory.CreateDirectory(path.Folder);
        File.WriteAllText(path.FullPath, text, Utf8NoBom);
    }

    /// <summary>Copies a stream into a new file, such as a download or a tarball entry.</summary>
    public static void WriteStream(OutputPath path, Stream content)
    {
        Directory.CreateDirectory(path.Folder);
        using FileStream target = File.Create(path.FullPath);
        content.CopyTo(target);
    }

    public static void CreateFolder(OutputRoot folder)
    {
        Directory.CreateDirectory(folder.FullPath);
    }
}
