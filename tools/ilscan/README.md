# ilscan

This is the IL scanning library of the static allocation gate ([`tools/alloc-gate`](../alloc-gate/README.md)).

It is a .NET 8 class library with no NuGet packages.
It reads assemblies and portable PDBs with `System.Reflection.Metadata`, which is part of .NET.

## Parts

| Folder | What it does |
|---|---|
| `IL` | Decodes IL method bodies: every opcode, operand size and switch table. Formats operands for listings. |
| `Metadata` | Loads assemblies and resolves types and members across them, including type forwarders. Answers questions such as "is this a value type?" from the defining assembly's metadata. It indexes a class library from a folder, or from an exact list of its files, such as the list that the gate takes from a build result. |
| `Debugging` | Reads source lines and compiler facts from portable PDBs. |
| `Analysis` | Classifies allocating instructions, holds the table of library methods that are known to allocate, and finds Roslyn's static lambda cache. It also finds exception paths and boxes that are only tested or unboxed. |
| `Graph` | Builds the call graph, with class-hierarchy analysis for virtual calls. It computes reachability and one shortest call chain per method. It also holds the class-library walk and the `[HotPath]` attribute finder. |
| `Interop` | Decides whether a P/Invoke declaration needs marshaling. |
| `Config` | Reads the JSON input files, list files and compiler response files. Hashes files for reports. |
| `Text` | Writes Markdown tables, normalized Markdown files and CSV files. |

## How the gate uses it

- The gate scans the assemblies of NetRumble's PlayFab adapter. It builds the call graph only from their hot-path entry points. It also follows calls into the class library that IL2CPP compiles. The gate's README describes that walk and its limits.

## Async methods and iterators

The compiler moves the body of an async method or an iterator into the `MoveNext` method of a state machine type.
It names that type in an attribute on the method: `[AsyncStateMachine]`, `[AsyncIteratorStateMachine]` or `[IteratorStateMachine]`.
The call graph reads that attribute and adds an edge from the method to `MoveNext`.
So the rule holds for every async builder: `Task`, `ValueTask`, Unity's `Awaitable` and custom builders.
It also holds for iterators, such as Unity coroutines. Unity's engine calls their `MoveNext` from native code.
Call chains mark these edges `[async-state-machine]` and `[iterator-state-machine]`.
If the attribute names a type that is not in the method's own assembly, the scan stops with an error. So no body is skipped silently.

## Implicit boxes

A `constrained.` prefix lets a `callvirt` run on a value without a `box` instruction (ECMA-335 III.2.1).
The runtime still boxes the value when its type has no method of its own for the call.
The classifier reports such a call as a box in two cases:

- The method is a virtual method of `System.Object`, such as `GetHashCode` or `ToString`, and the value type does not override it.
- The method is an interface method, and the value type does not implement it itself. The runtime then runs a default body on a box: the method's own body, or a body that a derived interface gives it.

A value type implements an interface method when it declares an explicit implementation of that method on the same interface type.
It also implements the method with a public virtual method that has the same name and the same signature: return type, parameter types and generic arity, after the type arguments are substituted.
A method with the same name and the same number of parameters is not enough.
A value type overrides a virtual method of `System.Object` when it declares a virtual method with the same name and the same signature that reuses the inherited slot, without `newslot`.
So `Equals(T)` of `IEquatable<T>`, which is a new slot, does not override `Equals(object)`.
These checks compare types by identity, not by name: the assembly that defines the type, its namespace and name, its type arguments, its array, pointer and byref shapes, and the kind, position and name of a generic parameter.
So two types with the same name from different assemblies, which C# can name with `extern alias`, are different types.
Such types are common: compilers embed attribute types, such as `NullableAttribute`, in many assemblies.
The scanner keeps no signature for a function pointer type, so any two function pointer types count as the same type.

A comparison loads the assembly that defines a type only when it must:

1. Two references to a type in the same metadata row are the same type.
2. Two types with different names are different types, and so are two different type definitions. A type reference and a type forwarder keep the name.
3. Two type references with the same name are the same type when they go through the same assembly identity: name, version, culture, and public key or token.
4. Other pairs need the defining assemblies, because a type forwarder can lead two different assemblies to one type.

When step 4 cannot load an assembly, the answer is unresolved, and the scan goes on.
The classifier then reports no finding for the call, because the call possibly does not box.
The gate lists the call as `Unresolved` among the calls that the walk did not follow ([`tools/alloc-gate`](../alloc-gate/README.md#the-class-library-walk)).

Two limits remain:

- The `Metadata` part finds the method that a member reference names by the method's name and its signature as text, and that text leaves out the assembly of each type.
  So when two overloads differ only in types with the same name from different assemblies, a member reference can resolve to the wrong overload.
  Then the call graph follows the wrong method, and the implicit-box rule can take the wrong method for the call.
- A `constrained.` call on a value type that explicitly implements an interface from an assembly that the catalog cannot load stops the scan.
  The implicit-box rule looks up each explicit implementation of the value type through member resolution (`MemberResolver`), and that lookup must resolve the interface.
  The failure is loud, not silent: the scan stops with a message that names the type and asks for the assembly that defines it.

When the `constrained.` type is a generic parameter, the category is `boxing-generic`. Such a call allocates only when the type argument is a value type without its own method.
For an interface method, the classifier reports this only when the method has a default body. A type argument that relies on a default body from a derived interface is not seen.

## Type parameters that are reference types

A `box` of a type parameter allocates only when the type argument is a value type, so the classifier reports it as `boxing-generic`.
Some constraints make every type argument a reference type. Then the classifier reports nothing, because a `box` of a reference type makes no object (ECMA-335 III.4.1).
Two kinds of constraint do this: the `class` constraint, and a base class other than `System.Object`, `System.ValueType` and `System.Enum`, such as `System.Delegate`.
The same rule applies to the implicit box of a `constrained.` call.

## Build

```powershell
dotnet build tools\ilscan\IlScan\IlScan.csproj -c Release
```

The build output goes to `tools\ilscan\out`. Git ignores that folder.
The gate builds the library through a project reference, so you rarely build it alone.
