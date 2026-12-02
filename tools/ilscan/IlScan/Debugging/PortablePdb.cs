using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;

namespace IlScan.Debugging;

/// <summary>Reads source lines and compilation facts from a portable PDB.</summary>
public sealed class PortablePdb : IDisposable
{
    private const byte NulTerminator = 0;
    private const byte EmbedInteropTypesFlag = 0x1;
    private const int MvidByteCount = 16;

    private static readonly Guid CompilationOptionsKind = new("B5FEEC05-8CD0-4A83-96DA-466284BB4BD8");
    private static readonly Guid CompilationMetadataReferencesKind = new("7E4D4708-096E-4C5C-AEDA-CB10BA6A740D");

    private readonly MetadataReaderProvider _provider;
    private readonly MetadataReader _reader;
    private readonly Dictionary<MethodDefinitionHandle, ImmutableArray<SequencePoint>> _sequencePoints = new();
    private Dictionary<MethodDefinitionHandle, MethodDefinitionHandle>? _moveNextByKickoff;

    private PortablePdb(MetadataReaderProvider provider)
    {
        _provider = provider;
        _reader = provider.GetMetadataReader();
    }

    public static PortablePdb Open(string pdbPath)
    {
        FileStream stream;
        try
        {
            stream = File.OpenRead(pdbPath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new ScanException($"Portable PDB not found: {pdbPath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot read the portable PDB {pdbPath}: {ex.Message}");
        }

        try
        {
            // PrefetchMetadata reads the PDB metadata and closes the stream before the provider is returned.
            MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(stream, MetadataStreamOptions.PrefetchMetadata);
            try
            {
                return new PortablePdb(provider);
            }
            catch (BadImageFormatException)
            {
                provider.Dispose();
                throw;
            }
        }
        catch (BadImageFormatException ex)
        {
            stream.Dispose();
            throw new ScanException($"{pdbPath} is not a portable PDB: {ex.Message}");
        }
    }

    /// <summary>
    /// The last non-hidden sequence point whose IL offset is at or before <paramref name="ilOffset"/>.
    /// Fallbacks (labeled in <see cref="SourceLocation.Source"/>): the next non-hidden sequence point, then the
    /// first line of the MoveNext body when the method is an async/iterator kickoff method without sequence points.
    /// </summary>
    public SourceLocation? Locate(MethodDefinitionHandle method, int ilOffset)
    {
        SequencePoint? covering = null;
        SequencePoint? next = null;
        foreach (SequencePoint point in SequencePointsOf(method))
        {
            if (point.IsHidden)
            {
                continue;
            }

            if (point.Offset <= ilOffset)
            {
                covering = point;
            }
            else
            {
                next = point;
                break;
            }
        }

        if (covering is SequencePoint found)
        {
            return Location(found, LineSource.SequencePoint);
        }

        if (next is SequencePoint following)
        {
            return Location(following, LineSource.NextSequencePoint);
        }

        return StateMachineBodyStart(method);
    }

    /// <summary>First and last non-hidden source lines of a method, with its document.</summary>
    public (string Document, int FirstLine, int LastLine)? Span(MethodDefinitionHandle method)
    {
        SequencePoint[] visible = SequencePointsOf(method).Where(point => !point.IsHidden).ToArray();
        if (visible.Length == 0)
        {
            return null;
        }

        return (DocumentPath(visible[0].Document), visible.Min(point => point.StartLine), visible.Max(point => point.EndLine));
    }

    public CompilationInfo ReadCompilationInfo()
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var references = new List<MetadataReferenceInfo>();
        foreach (CustomDebugInformationHandle handle in _reader.GetCustomDebugInformation(EntityHandle.ModuleDefinition))
        {
            CustomDebugInformation information = _reader.GetCustomDebugInformation(handle);
            Guid kind = _reader.GetGuid(information.Kind);
            if (kind == CompilationOptionsKind)
            {
                ReadOptions(_reader.GetBlobReader(information.Value), options);
            }
            else if (kind == CompilationMetadataReferencesKind)
            {
                ReadReferences(_reader.GetBlobReader(information.Value), references);
            }
        }

        return new CompilationInfo(options, references);
    }

    public void Dispose() => _provider.Dispose();

    private ImmutableArray<SequencePoint> SequencePointsOf(MethodDefinitionHandle method)
    {
        if (!_sequencePoints.TryGetValue(method, out ImmutableArray<SequencePoint> points))
        {
            MethodDebugInformation information = _reader.GetMethodDebugInformation(method.ToDebugInformationHandle());
            points = information.SequencePointsBlob.IsNil
                ? ImmutableArray<SequencePoint>.Empty
                : information.GetSequencePoints().ToImmutableArray();
            _sequencePoints[method] = points;
        }

        return points;
    }

    private string DocumentPath(DocumentHandle document) => _reader.GetString(_reader.GetDocument(document).Name);

    private SourceLocation Location(SequencePoint point, LineSource source) => new(DocumentPath(point.Document), point.StartLine, source);

    private SourceLocation? StateMachineBodyStart(MethodDefinitionHandle kickoff)
    {
        _moveNextByKickoff ??= BuildMoveNextMap();
        if (!_moveNextByKickoff.TryGetValue(kickoff, out MethodDefinitionHandle moveNext))
        {
            return null;
        }

        foreach (SequencePoint point in SequencePointsOf(moveNext))
        {
            if (!point.IsHidden)
            {
                return Location(point, LineSource.StateMachineBody);
            }
        }

        return null;
    }

    private Dictionary<MethodDefinitionHandle, MethodDefinitionHandle> BuildMoveNextMap()
    {
        var map = new Dictionary<MethodDefinitionHandle, MethodDefinitionHandle>();
        foreach (MethodDebugInformationHandle handle in _reader.MethodDebugInformation)
        {
            MethodDefinitionHandle kickoff = _reader.GetMethodDebugInformation(handle).GetStateMachineKickoffMethod();
            if (!kickoff.IsNil)
            {
                map[kickoff] = handle.ToDefinitionHandle();
            }
        }

        return map;
    }

    private static void ReadOptions(BlobReader blob, Dictionary<string, string> options)
    {
        while (blob.RemainingBytes > 0)
        {
            string key = ReadNulTerminatedUtf8(ref blob);
            options[key] = ReadNulTerminatedUtf8(ref blob);
        }
    }

    private static void ReadReferences(BlobReader blob, List<MetadataReferenceInfo> references)
    {
        while (blob.RemainingBytes > 0)
        {
            string fileName = ReadNulTerminatedUtf8(ref blob);
            string aliases = ReadNulTerminatedUtf8(ref blob);
            byte flags = blob.ReadByte();
            uint timeStamp = blob.ReadUInt32();
            uint imageSize = blob.ReadUInt32();
            var mvid = new Guid(blob.ReadBytes(MvidByteCount));
            references.Add(new MetadataReferenceInfo(fileName, aliases, (flags & EmbedInteropTypesFlag) != 0, timeStamp, imageSize, mvid));
        }
    }

    private static string ReadNulTerminatedUtf8(ref BlobReader blob)
    {
        int length = blob.IndexOf(NulTerminator);
        if (length < 0)
        {
            throw new ScanException("Malformed PDB custom debug information: missing NUL terminator.");
        }

        string value = blob.ReadUTF8(length);
        blob.ReadByte();
        return value;
    }
}
