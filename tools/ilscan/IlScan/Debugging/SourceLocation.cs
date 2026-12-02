using System.IO;

namespace IlScan.Debugging;

/// <summary>How the line of a site was found.</summary>
public enum LineSource
{
    /// <summary>The last non-hidden sequence point at or before the IL offset (the primary rule).</summary>
    SequencePoint,

    /// <summary>No sequence point precedes the offset (for example a closure allocated at method entry): the next one is used.</summary>
    NextSequencePoint,

    /// <summary>A compiler-generated async/iterator kickoff method without sequence points: the first line of its MoveNext body.</summary>
    StateMachineBody,
}

/// <summary>A source document and 1-based start line from a portable PDB sequence point.</summary>
public readonly record struct SourceLocation(string DocumentPath, int Line, LineSource Source)
{
    public bool IsApproximate => Source != LineSource.SequencePoint;

    public string SourceLabel => Source switch
    {
        LineSource.SequencePoint => "sequence-point",
        LineSource.NextSequencePoint => "next-sequence-point",
        _ => "state-machine-body",
    };

    /// <summary>The same location with the document path relative to <paramref name="root"/>.</summary>
    public SourceLocation RelativeTo(string root) => this with { DocumentPath = Path.GetRelativePath(root, DocumentPath) };
}
