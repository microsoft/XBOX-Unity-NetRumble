using System.Collections.Generic;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>Cached full and short display names of methods.</summary>
public sealed class MethodNames
{
    private readonly MemberResolver _members;
    private readonly Dictionary<MethodDefinitionRef, (string Full, string Short)> _names = new();

    public MethodNames(MemberResolver members) => _members = members;

    public string Full(MethodDefinitionRef method) => Get(method).Full;

    public string Short(MethodDefinitionRef method) => Get(method).Short;

    private (string Full, string Short) Get(MethodDefinitionRef method)
    {
        if (!_names.TryGetValue(method, out (string Full, string Short) names))
        {
            MethodTarget target = _members.Describe(method);
            names = (MethodDisplay.Format(target, NameStyle.Full), MethodDisplay.Format(target, NameStyle.Short));
            _names[method] = names;
        }

        return names;
    }
}

/// <summary>Formats a call chain as "A::M() -> B::N() -> [via-delegate] C::O()".</summary>
public static class ChainFormatter
{
    private const string Arrow = " -> ";

    public static string Format(IReadOnlyList<CallStep> steps, MethodNames names)
    {
        var parts = new List<string>(steps.Count);
        foreach (CallStep step in steps)
        {
            string label = step.IsRoot ? string.Empty : EdgeKindLabels.Label(step.ArrivedBy);
            parts.Add(label.Length == 0 ? names.Short(step.Method) : "[" + label + "] " + names.Short(step.Method));
        }

        return string.Join(Arrow, parts);
    }
}
