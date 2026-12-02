using System.Collections.Generic;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>
/// Decoded IL bodies for any method: scanned assemblies come fully decoded; other methods, such as class-library
/// methods, are decoded on first use.
/// </summary>
public sealed class MethodBodies
{
    private readonly Dictionary<AssemblyModule, DecodedAssembly> _decodedAssemblies = new();
    private readonly Dictionary<MethodDefinitionRef, DecodedMethod?> _onDemand = new();

    public MethodBodies(IEnumerable<DecodedAssembly> decodedAssemblies)
    {
        foreach (DecodedAssembly assembly in decodedAssemblies)
        {
            _decodedAssemblies[assembly.Module] = assembly;
        }
    }

    /// <summary>The decoded body; null when the method has none (abstract, extern or runtime-implemented).</summary>
    public DecodedMethod? Find(MethodDefinitionRef method)
    {
        if (_decodedAssemblies.TryGetValue(method.Module, out DecodedAssembly? assembly))
        {
            return assembly.Find(method.Handle);
        }

        if (!_onDemand.TryGetValue(method, out DecodedMethod? decoded))
        {
            decoded = DecodedMethod.Decode(method);
            _onDemand[method] = decoded;
        }

        return decoded;
    }
}
