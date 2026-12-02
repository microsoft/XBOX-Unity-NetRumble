using IlScan.Analysis;
using IlScan.Graph;
using IlScan.Metadata;

namespace AllocGate;

/// <summary>The loaded assemblies and the resolvers that every analysis step of one gate run shares.</summary>
internal sealed record ScanSession(
    AssemblyCatalog Catalog,
    TypeKindResolver Types,
    MemberResolver Members,
    MethodNames Names,
    AllocationClassifier Classifier,
    string SourceRoot)
{
    public static ScanSession Create(AssemblyCatalog catalog, string sourceRoot)
    {
        var types = new TypeKindResolver(catalog);
        var members = new MemberResolver(types);
        return new ScanSession(catalog, types, members, new MethodNames(members), new AllocationClassifier(types, members, new KnownAllocatingCalls()), sourceRoot);
    }
}
