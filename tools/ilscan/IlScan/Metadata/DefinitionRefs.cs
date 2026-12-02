using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>A type definition located in a specific loaded module.</summary>
public readonly record struct TypeDefinitionRef(AssemblyModule Module, TypeDefinitionHandle Handle)
{
    public TypeDefinition Definition => Module.Reader.GetTypeDefinition(Handle);
}

/// <summary>A method definition located in a specific loaded module.</summary>
public readonly record struct MethodDefinitionRef(AssemblyModule Module, MethodDefinitionHandle Handle)
{
    public MethodDefinition Definition => Module.Reader.GetMethodDefinition(Handle);

    public TypeDefinitionRef DeclaringType => new(Module, Definition.GetDeclaringType());
}

/// <summary>A field definition located in a specific loaded module.</summary>
public readonly record struct FieldDefinitionRef(AssemblyModule Module, FieldDefinitionHandle Handle)
{
    public FieldDefinition Definition => Module.Reader.GetFieldDefinition(Handle);

    public TypeDefinitionRef DeclaringType => new(Module, Definition.GetDeclaringType());
}
