using System;
using System.Collections.Generic;
using System.Linq;
using IlScan.Debugging;
using IlScan.IL;

namespace IlScan.Analysis;

/// <summary>Runs the classifier over decoded methods and attaches source lines (relative to a source root).</summary>
public static class AllocationScanner
{
    /// <summary>Every site of every method of <paramref name="assembly"/>, with lines from its portable PDB.</summary>
    public static IReadOnlyList<AllocationSite> Scan(DecodedAssembly assembly, AllocationClassifier classifier, PortablePdb pdb, string sourceRoot)
    {
        var sites = new List<AllocationSite>();
        foreach (DecodedMethod method in assembly.Methods)
        {
            AddSites(sites, method, classifier, offset => Locate(pdb, method, offset, sourceRoot));
        }

        return sites;
    }

    /// <summary>
    /// Every type comparison that the classifier could not make at a <c>constrained.</c> callvirt of
    /// <paramref name="assembly"/>, with lines from its portable PDB. Such a call has no site in <see cref="Scan"/>.
    /// </summary>
    public static IReadOnlyList<UnresolvedComparisonSite> ScanUnresolved(DecodedAssembly assembly, AllocationClassifier classifier, PortablePdb pdb, string sourceRoot)
    {
        var comparisons = new List<UnresolvedComparisonSite>();
        foreach (DecodedMethod method in assembly.Methods)
        {
            for (int index = 0; index < method.Instructions.Length; index++)
            {
                if (classifier.UnresolvedImplicitBox(method, index) is UnresolvedBox box)
                {
                    int offset = method.Instructions[index].Offset;
                    SourceLocation? location = Locate(pdb, method, offset, sourceRoot);
                    comparisons.AddRange(box.Comparisons.Select(comparison => new UnresolvedComparisonSite(method.Method, offset, box.Target, comparison, location)));
                }
            }
        }

        return comparisons;
    }

    /// <summary>The sites of one method whose assembly has no PDB, such as a class-library method.</summary>
    public static IReadOnlyList<AllocationSite> ScanWithoutSource(DecodedMethod method, AllocationClassifier classifier)
    {
        var sites = new List<AllocationSite>();
        AddSites(sites, method, classifier, _ => null);
        return sites;
    }

    private static SourceLocation? Locate(PortablePdb pdb, DecodedMethod method, int offset, string sourceRoot) =>
        pdb.Locate(method.Handle, offset)?.RelativeTo(sourceRoot);

    private static void AddSites(List<AllocationSite> sites, DecodedMethod method, AllocationClassifier classifier, Func<int, SourceLocation?> locate)
    {
        for (int index = 0; index < method.Instructions.Length; index++)
        {
            ILInstruction instruction = method.Instructions[index];
            foreach (AllocationFinding finding in classifier.Classify(method, index))
            {
                sites.Add(new AllocationSite(
                    method.Method,
                    instruction.Offset,
                    instruction.OpCode.Name ?? string.Empty,
                    finding.Category,
                    finding.Operand,
                    finding.Note,
                    finding.OnceReason,
                    locate(instruction.Offset)));
            }
        }
    }
}
