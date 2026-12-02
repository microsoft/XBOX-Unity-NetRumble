using System.Collections.Generic;
using System.Collections.Immutable;

namespace IlScan.Metadata;

public enum MetadataAnswerKind
{
    No,
    Yes,

    /// <summary>The answer needs a type that the catalog cannot resolve.</summary>
    Unresolved,
}

/// <summary>Two types that a comparison could not tell apart, because the catalog cannot resolve one of them.</summary>
public sealed record UnresolvedComparison(TypeShape Left, TypeShape Right);

/// <summary>
/// The answer to a question about types. It stays open when it needs a type that no loaded assembly defines, and then it
/// names the comparisons that it could not make.
/// </summary>
public readonly struct MetadataAnswer
{
    public static readonly MetadataAnswer No = new(MetadataAnswerKind.No, ImmutableArray<UnresolvedComparison>.Empty);
    public static readonly MetadataAnswer Yes = new(MetadataAnswerKind.Yes, ImmutableArray<UnresolvedComparison>.Empty);

    private readonly ImmutableArray<UnresolvedComparison> _unresolved;

    private MetadataAnswer(MetadataAnswerKind kind, ImmutableArray<UnresolvedComparison> unresolved)
    {
        Kind = kind;
        _unresolved = unresolved;
    }

    public MetadataAnswerKind Kind { get; }

    /// <summary>The comparisons that leave the answer open; empty unless the answer is unresolved.</summary>
    public ImmutableArray<UnresolvedComparison> Unresolved => _unresolved.IsDefault ? ImmutableArray<UnresolvedComparison>.Empty : _unresolved;

    public static MetadataAnswer Of(bool value) => value ? Yes : No;

    public static MetadataAnswer UnresolvedBy(UnresolvedComparison comparison) => new(MetadataAnswerKind.Unresolved, [comparison]);

    /// <summary>Yes when every part is yes. A no decides, so the parts after it are not evaluated.</summary>
    public static MetadataAnswer All(IEnumerable<MetadataAnswer> parts) => Combine(parts, decisive: No, otherwise: Yes);

    /// <summary>Yes when some part is yes. A yes decides, so the parts after it are not evaluated.</summary>
    public static MetadataAnswer Any(IEnumerable<MetadataAnswer> parts) => Combine(parts, decisive: Yes, otherwise: No);

    /// <summary>Without a decisive part, an open part leaves the answer open, with the comparisons of every open part.</summary>
    private static MetadataAnswer Combine(IEnumerable<MetadataAnswer> parts, MetadataAnswer decisive, MetadataAnswer otherwise)
    {
        ImmutableArray<UnresolvedComparison>.Builder? unresolved = null;
        foreach (MetadataAnswer part in parts)
        {
            if (part.Kind == decisive.Kind)
            {
                return decisive;
            }

            if (part.Kind == MetadataAnswerKind.Unresolved)
            {
                unresolved ??= ImmutableArray.CreateBuilder<UnresolvedComparison>();
                unresolved.AddRange(part.Unresolved);
            }
        }

        return unresolved is null ? otherwise : new MetadataAnswer(MetadataAnswerKind.Unresolved, unresolved.ToImmutable());
    }
}
