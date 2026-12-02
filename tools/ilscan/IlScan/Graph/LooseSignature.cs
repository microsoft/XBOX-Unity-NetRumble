using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>
/// Parameter list used to match overrides and implementations. A parameter that mentions a generic
/// parameter matches any type at that position, because the override may use a concrete type argument.
/// </summary>
public sealed class LooseSignature
{
    private readonly IReadOnlyList<(string Name, bool IsOpen)> _parameters;

    private LooseSignature(IReadOnlyList<(string Name, bool IsOpen)> parameters) => _parameters = parameters;

    public static LooseSignature Of(MethodDefinitionRef method)
    {
        ImmutableArray<TypeShape> parameters = method.Definition.DecodeSignature(method.Module.Shapes, ShapeGenericContext.Positional).ParameterTypes;
        return new LooseSignature(parameters.Select(parameter => (TypeNameFormatter.Format(parameter, NameStyle.Full), ContainsGenericParameter(parameter))).ToList());
    }

    public bool IsCompatibleWith(LooseSignature other)
    {
        if (_parameters.Count != other._parameters.Count)
        {
            return false;
        }

        for (int i = 0; i < _parameters.Count; i++)
        {
            (string name, bool isOpen) = _parameters[i];
            (string otherName, bool otherIsOpen) = other._parameters[i];
            if (!isOpen && !otherIsOpen && name != otherName)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ContainsGenericParameter(TypeShape shape) => shape switch
    {
        GenericParameterShape => true,
        GenericInstanceShape generic => generic.Arguments.Any(ContainsGenericParameter),
        SZArrayShape array => ContainsGenericParameter(array.Element),
        MultiDimArrayShape array => ContainsGenericParameter(array.Element),
        PointerShape pointer => ContainsGenericParameter(pointer.Element),
        ByRefShape byRef => ContainsGenericParameter(byRef.Element),
        _ => false,
    };
}
