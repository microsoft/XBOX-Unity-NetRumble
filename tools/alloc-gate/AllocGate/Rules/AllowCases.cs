using System.Collections.Generic;
using System.Linq;
using IlScan.Analysis;

namespace AllocGate.Rules;

/// <summary>The reasons that an allow-list rule can give. Three are allowed garbage; "pin" is not garbage.</summary>
internal static class AllowCases
{
    public const string WarmUp = "warm-up";
    public const string PoolGrowth = "pool-growth";
    public const string CreatesObject = "creates-object";
    public const string Pin = "pin";

    /// <summary>Each case with the words that the reports show for it.</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [WarmUp] = "warm-up",
        [PoolGrowth] = "pool growth that the game asked for",
        [CreatesObject] = "the name says that it creates an object",
        [Pin] = "not garbage: a GC handle that pins an object",
    };
}

/// <summary>The categories of findings that are calls, next to the allocation categories of the shared library.</summary>
internal static class FindingCategories
{
    /// <summary>A hot-path call to a P/Invoke declaration that needs marshaling.</summary>
    public const string Marshaling = "marshaling";

    /// <summary>
    /// A method marked [HotPath] that has no IL body, such as a P/Invoke declaration. The gate cannot check what it runs,
    /// so no allow-list rule can allow it. Mark the managed method that calls it instead.
    /// </summary>
    public const string ExternEntryPoint = "extern-entry-point";

    /// <summary>
    /// The categories that an allow-list rule can name. A finding of any other category always fails. A call into the
    /// C# code of an SDK assembly is not a finding, so no rule names it: the gate lists it as an SDK call.
    /// </summary>
    public static readonly IReadOnlyList<string> Allowable = [.. AllocationCategory.All, Marshaling];

    public static bool CanBeAllowed(string category) => Allowable.Contains(category);
}
