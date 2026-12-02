using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>Formats methods as "Namespace.Type::Name&lt;T&gt;(ParamTypes)" (full) or "Type::Name(ParamTypes)" (short).</summary>
public static class MethodDisplay
{
    public static string Format(MethodTarget target, NameStyle style)
    {
        string declaringType = TypeNameFormatter.Format(target.DeclaringType, style);
        string parameters = string.Join(",", target.Signature.ParameterTypes.Select(parameter => TypeNameFormatter.Format(parameter, style)));
        return declaringType + "::" + target.Name + GenericSuffix(target, style) + "(" + parameters + ")";
    }

    private static string GenericSuffix(MethodTarget target, NameStyle style)
    {
        if (!target.MethodTypeArguments.IsDefaultOrEmpty)
        {
            return "<" + string.Join(",", target.MethodTypeArguments.Select(argument => TypeNameFormatter.Format(argument, style))) + ">";
        }

        IReadOnlyList<string> names = DefinitionParameterNames(target.Definition);
        return names.Count == 0 ? string.Empty : "<" + string.Join(",", names) + ">";
    }

    private static IReadOnlyList<string> DefinitionParameterNames(MethodDefinitionRef? method)
    {
        if (method is null)
        {
            return [];
        }

        MetadataReader reader = method.Value.Module.Reader;
        return method.Value.Definition.GetGenericParameters()
            .Select(handle => reader.GetString(reader.GetGenericParameter(handle).Name))
            .ToList();
    }
}
