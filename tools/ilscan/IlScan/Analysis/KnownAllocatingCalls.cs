using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>Result of matching a call against the known-allocating library method table.</summary>
public sealed record KnownCallMatch(string Category, string Note);

/// <summary>
/// Data table of library (BCL / UnityEngine) methods whose call allocates managed memory inside the callee.
/// Add a row to extend it; the first matching row wins.
/// </summary>
public sealed class KnownAllocatingCalls
{
    private const string AnyType = "*";
    private const string SystemString = "System.String";
    private const string SystemType = "System.Type";

    private readonly IReadOnlyList<CallRule> _rules = BuildRules();

    public KnownCallMatch? Match(MethodTarget target, ILOpCode callOpCode)
    {
        foreach (CallRule rule in _rules)
        {
            if (rule.Matches(target, callOpCode))
            {
                return new KnownCallMatch(rule.Category, rule.Note);
            }
        }

        return null;
    }

    private static IReadOnlyList<CallRule> BuildRules() =>
    [
        Rule("System.Runtime.InteropServices.GCHandle", Names("Alloc"), AllocationCategory.GcHandle,
            "creates a GC handle (roots or pins an object); not a managed heap allocation"),
        Rule("System.Collections.Generic.IEnumerable`1", Names("GetEnumerator"), AllocationCategory.InterfaceEnumerator,
            "enumerator obtained through the interface: a struct enumerator is boxed or a class enumerator is allocated", ViaCallvirt),
        Rule("System.Collections.IEnumerable", Names("GetEnumerator"), AllocationCategory.InterfaceEnumerator,
            "enumerator obtained through the interface: a struct enumerator is boxed or a class enumerator is allocated", ViaCallvirt),
        Rule(SystemString, Names("Concat", "Format", "Join", "Substring", "Replace", "ToLower", "ToUpper", "ToLowerInvariant",
            "ToUpperInvariant", "Split", "PadLeft", "PadRight", "Insert", "Remove", "Copy", "ToCharArray"),
            AllocationCategory.CallAllocates, "returns a new string or array"),
        Rule(SystemString, name => name.StartsWith("Trim", StringComparison.Ordinal), AllocationCategory.CallAllocates,
            "returns a new string when characters are removed"),
        Rule("System.Enum", Names("ToString", "GetName", "GetNames", "GetValues", "Parse", "ToObject", "Format"),
            AllocationCategory.CallAllocates, "enum name/value helpers return new strings, arrays or boxed values"),
        Rule(AnyType, Names("ToString"), AllocationCategory.CallAllocates, "returns a new string",
            (target, _) => target.DeclaringTypeName != SystemString),
        Rule("System.Linq.Enumerable", Names("Count", "LongCount", "ElementAt", "ElementAtOrDefault", "First", "FirstOrDefault", "Last",
            "LastOrDefault", "Single", "SingleOrDefault", "Any", "All", "Contains", "Sum", "Min", "Max", "Average", "Aggregate", "SequenceEqual"),
            AllocationCategory.CallAllocates,
            "scalar LINQ operator: enumerates through IEnumerable<T> (allocates an enumerator) unless the class library has a fast path for the source type, such as ICollection<T>.Count or IList<T> indexing"),
        Rule("System.Linq.Enumerable", AnyName, AllocationCategory.CallAllocates, "LINQ operator: returns a new iterator or collection"),
        Rule("System.Runtime.InteropServices.Marshal", Names("PtrToStructure"), AllocationCategory.CallAllocates,
            "overload taking System.Type returns object: the struct is boxed", (target, _) => HasParameterOfType(target, SystemType)),
        Rule("System.Runtime.InteropServices.Marshal", Names("PtrToStringAnsi", "PtrToStringUni", "PtrToStringUTF8", "PtrToStringAuto", "PtrToStringBSTR"),
            AllocationCategory.CallAllocates, "returns a new string"),
        Rule("System.Runtime.InteropServices.Marshal", Names("GetDelegateForFunctionPointer"), AllocationCategory.CallAllocates,
            "returns a new delegate"),
        Rule(EncodingTypes, Names("GetString"), AllocationCategory.CallAllocates, "returns a new string"),
        Rule(EncodingTypes, Names("GetBytes", "GetChars"), AllocationCategory.CallAllocates, "array-returning overload: returns a new array",
            (target, _) => target.Signature.ReturnType is SZArrayShape),
        Rule("System.Reflection.MethodBase", Names("Invoke"), AllocationCategory.CallAllocates,
            "reflection invoke: argument array, boxed return value and runtime bookkeeping"),
        Rule("System.Reflection.ConstructorInfo", Names("Invoke"), AllocationCategory.CallAllocates,
            "reflection invoke: allocates the constructed object (or re-runs the constructor) plus runtime bookkeeping"),
        Rule("System.Activator", Names("CreateInstance"), AllocationCategory.CallAllocates, "reflection: allocates the new instance"),
        Rule(SystemType, Names("GetConstructor", "GetMethod", "GetField", "GetProperty", "GetConstructors", "GetMethods", "GetFields",
            "GetProperties", "GetInterfaces", "GetCustomAttributes"), AllocationCategory.CallAllocates, "reflection lookup"),
        Rule("System.Delegate", Names("Combine", "Remove", "RemoveAll", "CreateDelegate", "DynamicInvoke"), AllocationCategory.CallAllocates,
            "returns a new delegate or invocation list"),
        Rule("System.Collections.Generic.List`1", Names("ToArray", "GetRange", "ConvertAll", "FindAll"), AllocationCategory.CallAllocates,
            "returns a new array or list"),
        Rule("System.Array", Names("Resize", "Clone", "CreateInstance"), AllocationCategory.CallAllocates, "allocates a new array"),
        Rule("System.Convert", Names("ChangeType"), AllocationCategory.CallAllocates, "returns object: value-type results are boxed"),
        Rule("UnityEngine.Debug", Names("Log", "LogWarning", "LogError", "LogFormat", "LogWarningFormat", "LogErrorFormat", "LogException",
            "LogAssertion", "LogAssertionFormat"), AllocationCategory.CallAllocates, "Unity allocates the log message and the stack trace"),
        Rule("System.Diagnostics.Debug", Names("WriteLine", "Write", "Print", "WriteIf", "WriteLineIf"), AllocationCategory.CallAllocates,
            "[Conditional(\"DEBUG\")]: compiled only when DEBUG is defined"),
        Rule("System.Diagnostics.Trace", Names("WriteLine", "Write", "WriteIf", "WriteLineIf", "TraceError", "TraceWarning", "TraceInformation"),
            AllocationCategory.CallAllocates, "[Conditional(\"TRACE\")]: compiled only when TRACE is defined"),
        Rule("System.Threading.Tasks.Task", Names("Run", "FromResult", "Delay", "WhenAll", "WhenAny", "ContinueWith", "FromException", "FromCanceled"),
            AllocationCategory.CallAllocates, "creates a Task"),
        Rule("System.Threading.Tasks.Task`1", Names("ContinueWith"), AllocationCategory.CallAllocates, "creates a Task"),
        Rule("System.Threading.Tasks.TaskFactory", Names("StartNew"), AllocationCategory.CallAllocates, "creates a Task"),
        Rule(TaskBuilderTypes, Names("get_Task"), AllocationCategory.CallAllocates,
            "async method: creates the Task returned to the caller (a cached completed Task can be reused for some results)"),
        Rule(AsyncBuilderTypes, Names("AwaitUnsafeOnCompleted", "AwaitOnCompleted"), AllocationCategory.CallAllocates,
            "async method: the first await that does not complete synchronously boxes the state machine and allocates its continuation"),
    ];

    private static readonly string[] EncodingTypes =
    [
        "System.Text.Encoding", "System.Text.UTF8Encoding", "System.Text.ASCIIEncoding", "System.Text.UnicodeEncoding", "System.Text.UTF32Encoding",
    ];

    private static readonly string[] TaskBuilderTypes =
    [
        "System.Runtime.CompilerServices.AsyncTaskMethodBuilder", "System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1",
    ];

    private static readonly string[] AsyncBuilderTypes =
    [
        "System.Runtime.CompilerServices.AsyncTaskMethodBuilder", "System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1",
        "System.Runtime.CompilerServices.AsyncVoidMethodBuilder",
    ];

    private static bool AnyName(string name) => true;

    private static bool Always(MethodTarget target, ILOpCode callOpCode) => true;

    private static bool ViaCallvirt(MethodTarget target, ILOpCode callOpCode) => callOpCode == ILOpCode.Callvirt;

    private static Func<string, bool> Names(params string[] names)
    {
        var set = new HashSet<string>(names, StringComparer.Ordinal);
        return set.Contains;
    }

    private static bool HasParameterOfType(MethodTarget target, string metadataName) =>
        target.Signature.ParameterTypes.Any(parameter => parameter is NamedShape named && TypeNameFormatter.MetadataName(named) == metadataName);

    private static CallRule Rule(string declaringType, Func<string, bool> names, string category, string note,
        Func<MethodTarget, ILOpCode, bool>? applies = null) =>
        Rule([declaringType], names, category, note, applies);

    private static CallRule Rule(string[] declaringTypes, Func<string, bool> names, string category, string note,
        Func<MethodTarget, ILOpCode, bool>? applies = null) =>
        new(new HashSet<string>(declaringTypes, StringComparer.Ordinal), names, category, note, applies ?? Always);

    private sealed record CallRule(
        IReadOnlySet<string> DeclaringTypes,
        Func<string, bool> NameMatches,
        string Category,
        string Note,
        Func<MethodTarget, ILOpCode, bool> Applies)
    {
        public bool Matches(MethodTarget target, ILOpCode callOpCode) =>
            (DeclaringTypes.Contains(AnyType) || DeclaringTypes.Contains(target.DeclaringTypeName))
            && NameMatches(target.Name)
            && Applies(target, callOpCode);
    }
}
