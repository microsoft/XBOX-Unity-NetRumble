using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using AllocGate.Rules;
using IlScan;
using IlScan.Analysis;
using IlScan.Debugging;
using IlScan.IL;
using IlScan.Interop;
using IlScan.Metadata;

namespace AllocGate.Findings;

/// <summary>One scanned assembly: its image, portable PDB, decoded IL and allocation sites.</summary>
internal sealed record ScannedAssembly(string DllPath, AssemblyModule Module, PortablePdb Pdb, DecodedAssembly Decoded, IReadOnlyList<AllocationSite> Sites);

/// <summary>What the collector found in the reached methods: the findings that the gate judges, and the calls that it only lists.</summary>
internal sealed record CollectedFindings(IReadOnlyList<Finding> Findings, IReadOnlyList<SetLastErrorCall> SetLastErrorCalls, IReadOnlyList<SdkCall> SdkCalls);

/// <summary>
/// Collects the findings of the methods that hot paths reach: the allocation sites of scanned methods (from the scan
/// of each scanned assembly), the allocation sites of class-library methods, and the P/Invoke calls of both. It also
/// turns each extern entry point into a finding. It lists the calls from scanned methods into the C# code of an SDK
/// assembly as SDK calls, which the gate does not judge.
/// </summary>
internal sealed class FindingCollector
{
    private static readonly HashSet<ILOpCode> CallOpCodes = [ILOpCode.Call, ILOpCode.Callvirt, ILOpCode.Newobj, ILOpCode.Ldftn, ILOpCode.Ldvirtftn];

    private readonly ScanSession _session;
    private readonly MethodBodies _bodies;
    private readonly ExceptionPaths _exceptionPaths;
    private readonly CallRules _rules;

    public FindingCollector(ScanSession session, MethodBodies bodies, ExceptionPaths exceptionPaths, CallRules rules)
    {
        _session = session;
        _bodies = bodies;
        _exceptionPaths = exceptionPaths;
        _rules = rules;
    }

    /// <param name="externEntryPoints">The entry points marked [HotPath] that have no IL body (<see cref="ExternEntryPoints"/>).</param>
    public CollectedFindings Collect(IReadOnlySet<MethodDefinitionRef> reached, IReadOnlyList<MethodDefinitionRef> externEntryPoints, IReadOnlyList<ScannedAssembly> scanned)
    {
        var findings = new List<Finding>();
        var setLastErrorCalls = new List<SetLastErrorCall>();
        var sdkCalls = new List<SdkCall>();
        foreach (AllocationSite site in scanned.SelectMany(assembly => assembly.Sites).Where(site => reached.Contains(site.Method)))
        {
            findings.Add(FromSite(site, FindingOrigin.Scanned));
        }

        Dictionary<AssemblyModule, PortablePdb> pdbs = scanned.ToDictionary(assembly => assembly.Module, assembly => assembly.Pdb);
        foreach (MethodDefinitionRef method in reached)
        {
            if (_bodies.Find(method) is not DecodedMethod body)
            {
                continue;
            }

            PortablePdb? pdb = pdbs.GetValueOrDefault(method.Module);
            if (pdb is null && _session.Catalog.IsClassLibrary(method.Module))
            {
                findings.AddRange(AllocationScanner.ScanWithoutSource(body, _session.Classifier).Select(site => FromSite(site, FindingOrigin.ClassLibrary)));
            }

            AddCallFindings(body, pdb, new CallLists(findings, setLastErrorCalls, sdkCalls));
        }

        findings.AddRange(externEntryPoints.Select(FromExternEntryPoint));
        return new CollectedFindings(findings, setLastErrorCalls, sdkCalls);
    }

    /// <summary>Every P/Invoke declaration of the scanned assemblies, with the result of the marshaling check.</summary>
    public IReadOnlyList<PInvokeDeclaration> Declarations(IReadOnlyList<ScannedAssembly> scanned)
    {
        var declarations = new List<PInvokeDeclaration>();
        foreach (AssemblyModule module in scanned.Select(assembly => assembly.Module))
        {
            foreach (MethodDefinitionHandle handle in module.Reader.MethodDefinitions)
            {
                var method = new MethodDefinitionRef(module, handle);
                if (MarshalingCheck.IsPInvoke(method))
                {
                    MarshalingResult result = _rules.CheckPInvoke(method);
                    declarations.Add(new PInvokeDeclaration(module.AssemblyName, _session.Names.Full(method), IsPublicApi(method), result.Problems, result.SetLastError));
                }
            }
        }

        return declarations;
    }

    private Finding FromSite(AllocationSite site, FindingOrigin origin)
    {
        DecodedMethod body = _bodies.Find(site.Method) ?? throw new ScanException($"{_session.Names.Full(site.Method)} has a site but no IL body.");
        int index = IndexOf(body, site.ILOffset);
        return new Finding(origin, site.Method, _session.Names.Full(site.Method), site.ILOffset, site.OpCode, site.Category, site.Operand, site.Note,
            site.OnceReason, site.Location, _exceptionPaths.IsOnExceptionPath(body, index), TransientBoxes.IsTransient(body, index), []);
    }

    /// <summary>
    /// A method marked [HotPath] without an IL body. The gate cannot check what it runs. The note also gives the
    /// marshaling problems of a P/Invoke declaration, so that the declaration is reported once.
    /// </summary>
    private Finding FromExternEntryPoint(MethodDefinitionRef method)
    {
        string name = _session.Names.Full(method);
        IReadOnlyList<string> marshaling = MarshalingCheck.IsPInvoke(method) ? _rules.CheckPInvoke(method).Problems : [];
        string note = $"{ExternEntryPoints.Kind(method)}: a hot-path entry point needs an IL body. Mark the managed method that calls it with [HotPath] instead."
            + (marshaling.Count > 0 ? $" The declaration also needs marshaling: {string.Join("; ", marshaling)}." : string.Empty);
        return new Finding(FindingOrigin.Scanned, method, name, 0, string.Empty, FindingCategories.ExternEntryPoint, name, note, OnceReason.None,
            null, false, false, []);
    }

    /// <summary>
    /// The call rules: each instruction that calls a P/Invoke declaration, or loads its address with ldftn or ldvirtftn,
    /// is checked for marshaling. Each call from a scanned method into the C# code of an SDK assembly is listed as an
    /// SDK call. A scanned method has a PDB; a class-library method has none.
    /// </summary>
    private void AddCallFindings(DecodedMethod body, PortablePdb? pdb, CallLists lists)
    {
        for (int index = 0; index < body.Instructions.Length; index++)
        {
            ILInstruction instruction = body.Instructions[index];
            if (!CallOpCodes.Contains(instruction.Code)
                || _session.Members.ResolveMethod(body.Module, instruction.TokenHandle, body.Generics).Definition is not MethodDefinitionRef target)
            {
                continue;
            }

            bool exceptionPath = _exceptionPaths.IsOnExceptionPath(body, index);
            if (pdb is null && exceptionPath)
            {
                // The class-library walk does not check exception paths, so it does not check their calls either.
                continue;
            }

            var call = new Call(body, index, pdb is null ? FindingOrigin.ClassLibrary : FindingOrigin.Scanned,
                pdb?.Locate(body.Handle, instruction.Offset)?.RelativeTo(_session.SourceRoot), exceptionPath);
            if (MarshalingCheck.IsPInvoke(target))
            {
                AddPInvokeCall(call, target, lists.Findings, lists.SetLastErrorCalls);
            }
            else if (pdb is not null && _rules.SdkTarget(body, index, target) is MethodDefinitionRef sdkMethod)
            {
                lists.SdkCalls.Add(new SdkCall(body.Method, _session.Names.Full(body.Method), instruction.Offset, instruction.OpCode.Name ?? string.Empty,
                    sdkMethod.Module.AssemblyName, _session.Names.Full(sdkMethod), call.Location, exceptionPath,
                    body.IsStaticConstructor ? OnceReason.StaticConstructor : OnceReason.None));
            }
        }
    }

    private void AddPInvokeCall(Call call, MethodDefinitionRef pinvoke, List<Finding> findings, List<SetLastErrorCall> setLastErrorCalls)
    {
        MarshalingResult result = _rules.CheckPInvoke(pinvoke);
        if (result.SetLastError)
        {
            setLastErrorCalls.Add(new SetLastErrorCall(call.Body.Method, _session.Names.Full(call.Body.Method), call.Instruction.Offset,
                _session.Names.Full(pinvoke), call.Location));
        }

        if (result.NeedsMarshaling)
        {
            findings.Add(FromCall(call, new CallIssue(FindingCategories.Marshaling, pinvoke, string.Empty, result.Problems)));
        }
    }

    private Finding FromCall(Call call, CallIssue issue) =>
        new(call.Origin, call.Body.Method, _session.Names.Full(call.Body.Method), call.Instruction.Offset, call.Instruction.OpCode.Name ?? string.Empty,
            issue.Category, _session.Names.Full(issue.Target), issue.Note, call.Body.IsStaticConstructor ? OnceReason.StaticConstructor : OnceReason.None,
            call.Location, call.ExceptionPath, false, issue.Problems);

    private static int IndexOf(DecodedMethod body, int ilOffset)
    {
        for (int index = 0; index < body.Instructions.Length; index++)
        {
            if (body.Instructions[index].Offset == ilOffset)
            {
                return index;
            }
        }

        throw new ScanException($"No instruction starts at IL offset {ilOffset} in method token 0x{MetadataTokens.GetToken(body.Handle):X8} of {body.Module.AssemblyName}.");
    }

    private static bool IsPublicApi(MethodDefinitionRef method)
    {
        if ((method.Definition.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public)
        {
            return false;
        }

        for (TypeDefinitionRef? type = method.DeclaringType; type is TypeDefinitionRef current; type = DeclaringTypeOf(current))
        {
            TypeAttributes visibility = current.Definition.Attributes & TypeAttributes.VisibilityMask;
            if (visibility is not (TypeAttributes.Public or TypeAttributes.NestedPublic))
            {
                return false;
            }
        }

        return true;
    }

    private static TypeDefinitionRef? DeclaringTypeOf(TypeDefinitionRef type)
    {
        TypeDefinitionHandle declaring = type.Definition.GetDeclaringType();
        return declaring.IsNil ? null : new TypeDefinitionRef(type.Module, declaring);
    }

    /// <summary>One call instruction of a reached method, with what every finding about it needs.</summary>
    private sealed record Call(DecodedMethod Body, int Index, FindingOrigin Origin, SourceLocation? Location, bool ExceptionPath)
    {
        public ILInstruction Instruction => Body.Instructions[Index];
    }

    /// <summary>What a call rule found: the category, the called method, and the note or the marshaling problems.</summary>
    private sealed record CallIssue(string Category, MethodDefinitionRef Target, string Note, IReadOnlyList<string> Problems);

    /// <summary>The lists that the call rules add to: the findings, the SetLastError calls and the SDK calls.</summary>
    private sealed record CallLists(List<Finding> Findings, List<SetLastErrorCall> SetLastErrorCalls, List<SdkCall> SdkCalls);
}
