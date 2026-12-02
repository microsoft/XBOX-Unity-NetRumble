using System;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Text;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>The state machine type whose MoveNext method runs a method's body, and the edge kind that leads to it.</summary>
internal readonly record struct StateMachine(TypeDefinitionRef Type, EdgeKind Kind);

/// <summary>
/// Finds the state machine of an async method or an iterator from the attribute that the compiler puts on the method:
/// [AsyncStateMachine(typeof(T))], [AsyncIteratorStateMachine(typeof(T))] or [IteratorStateMachine(typeof(T))]. The
/// compiler moves the method's body into T.MoveNext. The attribute is the same whatever runs T: a Task or ValueTask
/// builder, Unity's Awaitable builder, a custom builder, or the code that enumerates an iterator, such as Unity's
/// native coroutine scheduler.
/// </summary>
internal static class StateMachines
{
    private const string AttributeNamespace = "System.Runtime.CompilerServices";
    private const ushort AttributeBlobProlog = 0x0001;
    private const char NestedTypeSeparator = '+';
    private const char NamespaceSeparator = '.';
    private const char EscapeCharacter = '\\';
    private const char AssemblyNameSeparator = ',';
    private const char GenericArgumentsStart = '[';

    private static readonly Dictionary<string, EdgeKind> AttributeKinds = new(StringComparer.Ordinal)
    {
        ["AsyncStateMachineAttribute"] = EdgeKind.AsyncStateMachine,
        ["AsyncIteratorStateMachineAttribute"] = EdgeKind.AsyncStateMachine,
        ["IteratorStateMachineAttribute"] = EdgeKind.IteratorStateMachine,
    };

    /// <summary>The state machine that runs the body of <paramref name="method"/>; null when the method is neither async nor an iterator.</summary>
    public static StateMachine? Of(MethodDefinitionRef method)
    {
        MetadataReader reader = method.Module.Reader;
        foreach (CustomAttributeHandle handle in method.Definition.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (AttributedMethods.TryGetTypeName(reader, attribute, out StringHandle ns, out StringHandle name)
                && reader.StringComparer.Equals(ns, AttributeNamespace)
                && AttributeKinds.TryGetValue(reader.GetString(name), out EdgeKind kind))
            {
                return new StateMachine(NamedType(method, reader.GetString(name), TypeArgument(reader, attribute)), kind);
            }
        }

        return null;
    }

    /// <summary>The attribute's one constructor argument, a System.Type, which the blob holds as a serialized type name.</summary>
    private static string? TypeArgument(MetadataReader reader, CustomAttribute attribute)
    {
        BlobReader blob = reader.GetBlobReader(attribute.Value);
        return blob.Length >= sizeof(ushort) && blob.ReadUInt16() == AttributeBlobProlog ? blob.ReadSerializedString() : null;
    }

    /// <summary>
    /// The compiler puts the state machine in the method's own assembly, nested in the method's type, so its name has no
    /// assembly name and no generic arguments. Any other name stops the scan, so that no method body is silently skipped.
    /// </summary>
    private static TypeDefinitionRef NamedType(MethodDefinitionRef method, string attributeName, string? typeName)
    {
        TypeDefinitionRef? type = typeName is null ? null : Resolve(method.Module, typeName);
        return type ?? throw new ScanException(
            $"{TypeNameFormatter.MetadataName(method.DeclaringType)}::{method.Module.Reader.GetString(method.Definition.Name)} in {method.Module.AssemblyName} "
            + $"has [{attributeName}] with the type '{typeName}', which is not a type of that assembly. The scanner cannot find the method's body.");
    }

    /// <summary>Resolves a serialized type name (ECMA-335 II.23.3), such as "Ns.Outer+&lt;Run&gt;d__3", in <paramref name="module"/>.</summary>
    private static TypeDefinitionRef? Resolve(AssemblyModule module, string serializedName)
    {
        IReadOnlyList<string>? names = NestedNames(serializedName);
        if (names is null)
        {
            return null;
        }

        string topLevel = names[0];
        int separator = topLevel.LastIndexOf(NamespaceSeparator);
        string ns = separator < 0 ? string.Empty : topLevel[..separator];
        if (!module.TryGetTopLevelType(ns, topLevel[(separator + 1)..], out TypeDefinitionHandle handle))
        {
            return null;
        }

        TypeDefinitionRef? type = new TypeDefinitionRef(module, handle);
        for (int i = 1; i < names.Count && type is TypeDefinitionRef outer; i++)
        {
            type = AssemblyCatalog.FindNested(outer, names[i]);
        }

        return type;
    }

    /// <summary>The names of the type and its declaring types, outermost first, without escapes. Null for a name with an assembly name or generic arguments.</summary>
    private static IReadOnlyList<string>? NestedNames(string serializedName)
    {
        var names = new List<string>();
        var current = new StringBuilder();
        for (int i = 0; i < serializedName.Length; i++)
        {
            char character = serializedName[i];
            if (character == EscapeCharacter && i + 1 < serializedName.Length)
            {
                current.Append(serializedName[++i]);
            }
            else if (character == NestedTypeSeparator)
            {
                names.Add(current.ToString());
                current.Clear();
            }
            else if (character is AssemblyNameSeparator or GenericArgumentsStart)
            {
                return null;
            }
            else
            {
                current.Append(character);
            }
        }

        names.Add(current.ToString());
        return names;
    }
}
