using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityBuild.Planning;

namespace UnityBuild.Compilation;

/// <summary>
/// Compiles a profile plan level by level. Assemblies in one level do not reference each other, so they compile in parallel.
/// An assembly whose dependency did not compile is not built.
/// </summary>
internal static class BuildScheduler
{
    public static IReadOnlyList<CompileResult> Run(ProfilePlan plan, UnityCompiler compiler, int maxParallelCompiles)
    {
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (PlannedAssembly assembly in plan.Planned)
        {
            levels[assembly.Name] = assembly.AssemblyReferences.Count == 0 ? 0 : assembly.AssemblyReferences.Max(r => levels[r.Name]) + 1;
        }

        var results = new ConcurrentDictionary<string, CompileResult>(StringComparer.Ordinal);
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxParallelCompiles };
        foreach (IGrouping<int, PlannedAssembly> level in plan.Planned.GroupBy(a => levels[a.Name]).OrderBy(g => g.Key))
        {
            Parallel.ForEach(level, options, assembly =>
            {
                List<string> failed = assembly.AssemblyReferences
                    .Where(reference => results[reference.Name].Outcome != AssemblyOutcome.Compiled)
                    .Select(reference => reference.Name)
                    .ToList();
                results[assembly.Name] = failed.Count > 0
                    ? compiler.NotBuilt(assembly, $"Not built because these references did not compile: {string.Join(", ", failed)}.")
                    : compiler.Compile(assembly);
            });
        }
        return plan.Planned.Select(assembly => results[assembly.Name]).ToList();
    }
}
