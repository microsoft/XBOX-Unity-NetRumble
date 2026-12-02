using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using IlScan.Config;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>Methods chosen by one selector, or the reason the selector does not apply to this build.</summary>
public sealed record SelectorResult(MethodSelector Selector, IReadOnlyList<MethodDefinitionRef> Methods, string SkipReason)
{
    public bool IsSkipped => SkipReason.Length > 0;
}

/// <summary>Resolves <see cref="MethodSelector"/>s against the scanned assemblies. A selector that matches nothing fails the scan.</summary>
public sealed class MethodSelectorResolver
{
    private const string AnyMethod = "*";
    private const string PublicVisibility = "public";
    private const string NameSeparator = ", ";

    private readonly IReadOnlySet<string> _compiledDefines;
    private readonly string _assemblyNames;
    private readonly Dictionary<string, TypeDefinitionRef> _typesByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ambiguousNames = new(StringComparer.Ordinal);

    public MethodSelectorResolver(IReadOnlyList<AssemblyModule> modules, IReadOnlySet<string> compiledDefines)
    {
        _compiledDefines = compiledDefines;
        _assemblyNames = string.Join(NameSeparator, modules.Select(module => module.AssemblyName));
        foreach (AssemblyModule module in modules)
        {
            foreach (TypeDefinitionHandle handle in module.Reader.TypeDefinitions)
            {
                var type = new TypeDefinitionRef(module, handle);
                string name = TypeNameFormatter.MetadataName(type);
                if (_typesByName.TryGetValue(name, out TypeDefinitionRef existing) && existing.Module != module)
                {
                    _ambiguousNames.Add(name);
                }

                _typesByName[name] = type;
            }
        }
    }

    public SelectorResult Resolve(MethodSelector selector)
    {
        if (selector.RequiresDefine is string symbol && !_compiledDefines.Contains(symbol))
        {
            return new SelectorResult(selector, [], $"{symbol} is not defined in the audited build");
        }

        if (_ambiguousNames.Contains(selector.Type))
        {
            throw new ScanException($"Selector type '{selector.Type}' exists in more than one of {_assemblyNames}.");
        }

        if (!_typesByName.TryGetValue(selector.Type, out TypeDefinitionRef type))
        {
            throw new ScanException($"Selector type '{selector.Type}' does not exist in {_assemblyNames}.");
        }

        MetadataReader reader = type.Module.Reader;
        List<MethodDefinitionRef> methods = type.Definition.GetMethods()
            .Where(handle => Matches(selector, reader, reader.GetMethodDefinition(handle)))
            .Select(handle => new MethodDefinitionRef(type.Module, handle))
            .ToList();
        if (methods.Count == 0)
        {
            throw new ScanException($"Selector {selector.Type}::{selector.Method} matches no method in {_assemblyNames}.");
        }

        return new SelectorResult(selector, methods, string.Empty);
    }

    private static bool Matches(MethodSelector selector, MetadataReader reader, MethodDefinition method)
    {
        string name = reader.GetString(method.Name);
        MethodAttributes attributes = method.Attributes;
        return (selector.Method == AnyMethod || selector.Method == name)
            && !(selector.Exclude?.Contains(name) ?? false)
            && (selector.IsStatic is null || selector.IsStatic == ((attributes & MethodAttributes.Static) != 0))
            && VisibilityMatches(selector.Visibility, attributes);
    }

    private static bool VisibilityMatches(string? visibility, MethodAttributes attributes) => visibility switch
    {
        null => true,
        PublicVisibility => (attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public,
        _ => throw new ScanException($"Unsupported selector visibility '{visibility}'. Use \"public\" or omit it."),
    };
}
