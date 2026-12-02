using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using IlScan.IL;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>Decides whether one IL instruction allocates managed memory, and how.</summary>
public sealed class AllocationClassifier
{
    private const string NullableTypeName = "System.Nullable`1";
    private const string ThrowNote = "followed by throw (exception path)";
    private const string GenericBoxNote = "allocates only when the type argument is a value type";
    private const string NullableBoxNote = "Nullable<T>: allocates only when HasValue is true";
    private const string DefaultInterfaceMethodNote = ", a default interface method,";
    private const string OverrideVerb = "override";
    private const string ImplementVerb = "implement";

    /// <summary>
    /// The classes that value types derive from. A value type inherits their virtual methods, and a constraint to one of
    /// them does not make a type parameter a reference type.
    /// </summary>
    private static readonly HashSet<string> ValueTypeBaseClasses = ["System.Object", "System.ValueType", "System.Enum"];

    private readonly TypeKindResolver _types;
    private readonly MemberResolver _members;
    private readonly KnownAllocatingCalls _knownCalls;

    public AllocationClassifier(TypeKindResolver types, MemberResolver members, KnownAllocatingCalls knownCalls)
    {
        _types = types;
        _members = members;
        _knownCalls = knownCalls;
    }

    public IReadOnlyList<AllocationFinding> Classify(DecodedMethod method, int index)
    {
        ILInstruction instruction = method.Instructions[index];
        return instruction.Code switch
        {
            ILOpCode.Newarr => [ClassifyNewArray(method, instruction)],
            ILOpCode.Newobj => ClassifyNewObject(method, index),
            ILOpCode.Box => ClassifyBox(method, instruction),
            ILOpCode.Call or ILOpCode.Callvirt => ClassifyCall(method, index),
            _ => [],
        };
    }

    /// <summary>
    /// The <c>constrained.</c> callvirt at <paramref name="index"/>, with the type comparisons that it could not make, when
    /// a type that decides whether the call boxes does not resolve; otherwise null. <see cref="Classify"/> reports no
    /// finding for such a call, because the answer is unknown. The tools list it as unresolved.
    /// </summary>
    public UnresolvedBox? UnresolvedImplicitBox(DecodedMethod method, int index)
    {
        ILInstruction call = method.Instructions[index];
        if (call.Code != ILOpCode.Callvirt || method.ConstrainedTypeAt(index) is not TypeShape constrained)
        {
            return null;
        }

        MethodTarget target = _members.ResolveMethod(method.Module, call.TokenHandle, method.Generics);
        ImplicitBox box = ImplicitConstrainedBox(method, call, target, constrained);
        return box.Unresolved.IsEmpty ? null : new UnresolvedBox(target, box.Unresolved);
    }

    private AllocationFinding ClassifyNewArray(DecodedMethod method, ILInstruction instruction)
    {
        TypeShape element = method.Module.Shapes.FromTypeHandle(instruction.TokenHandle, method.Generics);
        return new AllocationFinding(AllocationCategory.Array, TypeNameFormatter.Format(element, NameStyle.Full), string.Empty, Once(method, false));
    }

    private IReadOnlyList<AllocationFinding> ClassifyNewObject(DecodedMethod method, int index)
    {
        ILInstruction instruction = method.Instructions[index];
        MethodTarget constructor = _members.ResolveMethod(method.Module, instruction.TokenHandle, method.Generics);
        string note = IsFollowedByThrow(method, index) ? ThrowNote : string.Empty;
        if (constructor.DeclaringType is SZArrayShape or MultiDimArrayShape)
        {
            return [new AllocationFinding(AllocationCategory.Array, TypeNameFormatter.Format(constructor.DeclaringType, NameStyle.Full), note, Once(method, false))];
        }

        TypeDefinitionRef type = _types.DefinitionOf(constructor.DeclaringType)
            ?? throw new ScanException($"newobj target type cannot be resolved: {MethodDisplay.Format(constructor, NameStyle.Full)}");
        if (_types.IsValueType(type))
        {
            return [];
        }

        string operand = MethodDisplay.Format(constructor, NameStyle.Full);
        if (_types.IsDelegate(type))
        {
            bool cached = LambdaCachePattern.IsCachedDelegateCreation(method.Instructions, index, token => FieldName(method, token));
            return [new AllocationFinding(AllocationCategory.Delegate, operand, note, Once(method, cached))];
        }

        string category = TypeKindResolver.IsClosure(type) ? AllocationCategory.Closure : AllocationCategory.Object;
        return [new AllocationFinding(category, operand, note, Once(method, false))];
    }

    private IReadOnlyList<AllocationFinding> ClassifyBox(DecodedMethod method, ILInstruction instruction)
    {
        TypeShape boxed = method.Module.Shapes.FromTypeHandle(instruction.TokenHandle, method.Generics);
        string operand = TypeNameFormatter.Format(boxed, NameStyle.Full);
        if (boxed is GenericParameterShape parameter)
        {
            return IsReferenceTypeParameter(method, parameter)
                ? []
                : [new AllocationFinding(AllocationCategory.BoxingGeneric, operand, GenericBoxNote, Once(method, false))];
        }

        string note = IsNullable(boxed) ? NullableBoxNote : string.Empty;
        return [new AllocationFinding(AllocationCategory.Boxing, operand, note, Once(method, false))];
    }

    /// <summary>
    /// True when the constraints of the type parameter make every type argument a reference type: the class constraint,
    /// or a base class other than <see cref="ValueTypeBaseClasses"/>. A box of a reference type makes no object
    /// (ECMA-335 III.4.1), and neither does a constrained. call on one (III.2.1).
    /// </summary>
    private bool IsReferenceTypeParameter(DecodedMethod method, GenericParameterShape parameter)
    {
        GenericParameterHandleCollection parameters = parameter.IsMethodParameter
            ? method.Method.Definition.GetGenericParameters()
            : method.Method.DeclaringType.Definition.GetGenericParameters();
        if (parameter.Index >= parameters.Count)
        {
            return false;
        }

        MetadataReader reader = method.Module.Reader;
        GenericParameter definition = reader.GetGenericParameter(parameters[parameter.Index]);
        if ((definition.Attributes & GenericParameterAttributes.ReferenceTypeConstraint) != 0)
        {
            return true;
        }

        foreach (GenericParameterConstraintHandle handle in definition.GetConstraints())
        {
            TypeShape constraint = method.Module.Shapes.FromTypeHandle(reader.GetGenericParameterConstraint(handle).Type, ShapeGenericContext.Positional);
            if (_types.DefinitionOf(constraint) is TypeDefinitionRef type
                && !TypeKindResolver.IsInterface(type)
                && !_types.IsValueType(type)
                && !ValueTypeBaseClasses.Contains(TypeNameFormatter.MetadataName(type)))
            {
                return true;
            }
        }

        return false;
    }

    private IReadOnlyList<AllocationFinding> ClassifyCall(DecodedMethod method, int index)
    {
        ILInstruction call = method.Instructions[index];
        MethodTarget target = _members.ResolveMethod(method.Module, call.TokenHandle, method.Generics);
        TypeShape? constrained = method.ConstrainedTypeAt(index);
        var findings = new List<AllocationFinding>(2);

        AllocationFinding? implicitBox = ImplicitConstrainedBox(method, call, target, constrained).Finding;
        if (implicitBox is not null)
        {
            findings.Add(implicitBox.Value);
        }

        KnownCallMatch? match = _knownCalls.Match(target, call.Code);
        if (match is not null)
        {
            findings.Add(new AllocationFinding(match.Category, CallOperand(target, constrained), match.Note, Once(method, false)));
        }

        return findings;
    }

    /// <summary>
    /// <c>constrained. T callvirt M</c> boxes <c>this</c> when T is a value type without its own method for M
    /// (ECMA-335 III.2.1): M is a virtual method of System.Object that T does not override, or an interface method that T
    /// does not implement itself, so that a default body or a method of System.ValueType runs on a box. For a type
    /// parameter, only a call that a value-type argument can lack its own method for is reported (<see cref="OwnMethodRule"/>).
    /// When a type that decides it does not resolve, the call gets no finding and is unresolved (<see cref="UnresolvedImplicitBox"/>).
    /// </summary>
    private ImplicitBox ImplicitConstrainedBox(DecodedMethod method, ILInstruction call, MethodTarget target, TypeShape? constrained)
    {
        if (constrained is null || call.Code != ILOpCode.Callvirt || OwnMethodRuleFor(target) is not OwnMethodRule rule)
        {
            return ImplicitBox.None;
        }

        string operand = TypeNameFormatter.Format(constrained, NameStyle.Full);
        if (constrained is GenericParameterShape parameter)
        {
            return !rule.TypeArgumentCanLackIt || IsReferenceTypeParameter(method, parameter)
                ? ImplicitBox.None
                : ImplicitBox.Of(new AllocationFinding(AllocationCategory.BoxingGeneric, operand,
                    $"implicit box by constrained. callvirt {rule.Member} when the type argument is a value type that does not {rule.Verb} it", Once(method, false)));
        }

        if (!_types.IsValueType(constrained))
        {
            return ImplicitBox.None;
        }

        MetadataAnswer ownMethod = rule.HasOwnMethod(constrained);
        return ownMethod.Kind switch
        {
            MetadataAnswerKind.No => ImplicitBox.Of(new AllocationFinding(AllocationCategory.Boxing, operand,
                $"implicit box: constrained. callvirt {rule.Member} on a value type that does not {rule.Verb} it", Once(method, false))),
            MetadataAnswerKind.Unresolved => ImplicitBox.UnresolvedBy(ownMethod.Unresolved),
            _ => ImplicitBox.None,
        };
    }

    private OwnMethodRule? OwnMethodRuleFor(MethodTarget target)
    {
        string member = target.DeclaringTypeName + "::" + target.Name;
        if (ValueTypeBaseClasses.Contains(target.DeclaringTypeName))
        {
            return new OwnMethodRule(member, OverrideVerb, TypeArgumentCanLackIt: true, valueType => DeclaresOwnMethod(valueType, target, IsOverride));
        }

        if (target.Definition is MethodDefinitionRef definition && IsInterfaceInstanceMethod(definition))
        {
            bool hasBody = (definition.Definition.Attributes & MethodAttributes.Abstract) == 0;
            return new OwnMethodRule(hasBody ? member + DefaultInterfaceMethodNote : member, ImplementVerb, TypeArgumentCanLackIt: hasBody,
                valueType => DeclaresOwnMethod(valueType, target, IsImplicitImplementation));
        }

        return null;
    }

    private static bool IsInterfaceInstanceMethod(MethodDefinitionRef method) =>
        TypeKindResolver.IsInterface(method.DeclaringType) && (method.Definition.Attributes & MethodAttributes.Static) == 0;

    /// <summary>A public virtual method can implement an interface method by its name and signature (ECMA-335 II.12.2).</summary>
    private static bool IsImplicitImplementation(MethodAttributes attributes) =>
        (attributes & MethodAttributes.Virtual) != 0 && (attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public;

    /// <summary>
    /// A virtual method without newslot reuses the slot of the inherited method with the same name and signature: it
    /// overrides that method (ECMA-335 II.10.3). A newslot method, such as an implementation of IEquatable{T}.Equals,
    /// does not.
    /// </summary>
    private static bool IsOverride(MethodAttributes attributes) =>
        (attributes & MethodAttributes.Virtual) != 0 && (attributes & MethodAttributes.VtableLayoutMask) == MethodAttributes.ReuseSlot;

    /// <summary>
    /// Whether the value type declares its own method for the call: an explicit implementation (a MethodImpl row for the
    /// called method, on the same instantiation of its declaring type), or a method that <paramref name="accepts"/> with
    /// the same name and the same signature: return type, parameter types and generic arity, after the type arguments of
    /// both types are substituted. A name and a parameter count are not enough, and types compare by identity
    /// (<see cref="TypeKindResolver.IsSameType"/>), not by name. One match decides; without one, a candidate whose types
    /// do not resolve leaves the answer unresolved. Each comparison puts the value type's side first and the call's second.
    /// </summary>
    private MetadataAnswer DeclaresOwnMethod(TypeShape valueType, MethodTarget target, Func<MethodAttributes, bool> accepts)
    {
        if (_types.DefinitionOf(valueType) is not TypeDefinitionRef type)
        {
            return MetadataAnswer.No;
        }

        ShapeGenericContext context = ShapeGenericContext.WithArguments(TypeArguments(valueType), ImmutableArray<TypeShape>.Empty);
        return MetadataAnswer.Any(ExplicitImplementations(type, target, context).Concat(SameNamedMethods(type, target, context, accepts)));
    }

    /// <summary>For each MethodImpl row of the type for the called method: whether it is on the same instantiation of the method's declaring type.</summary>
    private IEnumerable<MetadataAnswer> ExplicitImplementations(TypeDefinitionRef type, MethodTarget target, ShapeGenericContext context)
    {
        if (target.Definition is not MethodDefinitionRef definition)
        {
            yield break;
        }

        MetadataReader reader = type.Module.Reader;
        foreach (MethodImplementationHandle handle in type.Definition.GetMethodImplementations())
        {
            MethodTarget declaration = _members.ResolveMethod(type.Module, reader.GetMethodImplementation(handle).MethodDeclaration, context);
            if (declaration.Definition == definition)
            {
                yield return _types.IsSameType(declaration.DeclaringType, target.DeclaringType);
            }
        }
    }

    /// <summary>For each method of the type with the called method's name that <paramref name="accepts"/>: whether it has the wanted signature.</summary>
    private IEnumerable<MetadataAnswer> SameNamedMethods(TypeDefinitionRef type, MethodTarget target, ShapeGenericContext context, Func<MethodAttributes, bool> accepts)
    {
        MethodSignature<TypeShape> wanted = WantedSignature(target);
        MetadataReader reader = type.Module.Reader;
        foreach (MethodDefinitionHandle handle in type.Definition.GetMethods())
        {
            MethodDefinition candidate = reader.GetMethodDefinition(handle);
            if (reader.StringComparer.Equals(candidate.Name, target.Name) && accepts(candidate.Attributes))
            {
                yield return IsSameSignature(candidate.DecodeSignature(type.Module.Shapes, context), wanted);
            }
        }
    }

    /// <summary>The same instance or static kind and generic arity, then the same return type and parameter types.</summary>
    private MetadataAnswer IsSameSignature(MethodSignature<TypeShape> left, MethodSignature<TypeShape> right) =>
        left.Header.IsInstance == right.Header.IsInstance && left.GenericParameterCount == right.GenericParameterCount
            ? _types.AreSameTypes(left.ParameterTypes.Insert(0, left.ReturnType), right.ParameterTypes.Insert(0, right.ReturnType))
            : MetadataAnswer.No;

    /// <summary>
    /// The called method's signature as an own method must have it: the type arguments of its declaring type substituted,
    /// and its own type parameters by position.
    /// </summary>
    private static MethodSignature<TypeShape> WantedSignature(MethodTarget target) =>
        target.Definition is MethodDefinitionRef definition
            ? definition.Definition.DecodeSignature(definition.Module.Shapes,
                ShapeGenericContext.WithArguments(TypeArguments(target.DeclaringType), ImmutableArray<TypeShape>.Empty))
            : target.Signature;

    private static ImmutableArray<TypeShape> TypeArguments(TypeShape shape) =>
        shape is GenericInstanceShape generic ? generic.Arguments : ImmutableArray<TypeShape>.Empty;

    private static string CallOperand(MethodTarget target, TypeShape? constrained)
    {
        string operand = MethodDisplay.Format(target, NameStyle.Full);
        return constrained is null ? operand : operand + " [constrained " + TypeNameFormatter.Format(constrained, NameStyle.Full) + "]";
    }

    private static bool IsNullable(TypeShape shape) =>
        shape is GenericInstanceShape generic && TypeNameFormatter.MetadataName(generic.Definition) == NullableTypeName;

    private static bool IsFollowedByThrow(DecodedMethod method, int index) =>
        index + 1 < method.Instructions.Length && method.Instructions[index + 1].Code == ILOpCode.Throw;

    private static string Once(DecodedMethod method, bool lambdaCached) =>
        lambdaCached ? OnceReason.LambdaCache
        : method.IsStaticConstructor ? OnceReason.StaticConstructor
        : OnceReason.None;

    private string FieldName(DecodedMethod method, int token) =>
        _members.ResolveField(method.Module, MetadataTokens.EntityHandle(token), method.Generics).Name;

    /// <summary>
    /// The method that a value type needs of its own so that a constrained call to <c>Member</c> takes no box, as the
    /// note words it: <c>Verb</c> is "override" or "implement", and <c>HasOwnMethod</c> tells whether a value type has it,
    /// or that a type that decides it does not resolve.
    /// <c>TypeArgumentCanLackIt</c> is true for a virtual method of System.Object and for a default interface method. For
    /// an abstract interface method, a type argument has its own implementation, unless a derived interface gives it a
    /// default body, which the scanner cannot see behind a type parameter.
    /// </summary>
    private sealed record OwnMethodRule(string Member, string Verb, bool TypeArgumentCanLackIt, Func<TypeShape, MetadataAnswer> HasOwnMethod);

    /// <summary>
    /// What the implicit-box rule finds at one call: a finding, nothing, or no answer because a type does not resolve. Then
    /// <c>Unresolved</c> names the type comparisons that it could not make.
    /// </summary>
    private readonly record struct ImplicitBox(AllocationFinding? Finding, ImmutableArray<UnresolvedComparison> Unresolved)
    {
        public static readonly ImplicitBox None = new(null, ImmutableArray<UnresolvedComparison>.Empty);

        public static ImplicitBox Of(AllocationFinding finding) => new(finding, ImmutableArray<UnresolvedComparison>.Empty);

        public static ImplicitBox UnresolvedBy(ImmutableArray<UnresolvedComparison> comparisons) => new(null, comparisons);
    }
}
