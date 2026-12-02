# alloc-gate

This tool is the static allocation gate of NetRumble's build.
It reads the compiled PlayFab adapter assemblies and finds every allocation that a hot path can reach.
It fails when a site has no allowed reason on the [allow list](#allow-list).
It also fails when a hot path calls a native function that needs marshaling.
It lists each hot-path call into the PlayFab SDK's C# code as an SDK call, and it does not fail it ([SDK calls](#sdk-calls)).
It is static: it runs no Unity Editor, no player and no game.

The scanning logic lives in the library [`tools/ilscan`](../ilscan/README.md).

## What the gate checks

1. It finds the hot-path entry points. These are the methods that carry an attribute named `HotPathAttribute`, in any namespace, and the methods that the configuration names.
2. It builds the call graph from those entry points through the scanned assemblies. It follows direct calls, class-hierarchy analysis for virtual calls, delegates, static constructors, and the state machines of async methods and iterators. The compiler names the state machine in an attribute on the method, so the rule covers every async builder, such as Unity's `Awaitable`, and coroutines. See [`tools/ilscan`](../ilscan/README.md#async-methods-and-iterators).
3. It follows calls into the class library that IL2CPP compiles, within a fixed bound. See [The class-library walk](#the-class-library-walk).
4. It lists every allocation site that the entry points reach, with one shortest call chain and the source line.
5. It checks every P/Invoke declaration that the entry points reach: each call to one, and each `ldftn` or `ldvirtftn` of one. See [Marshaling rules](#marshaling-rules).
6. It lists every call from the scanned code into the C# code of an SDK assembly, such as the PlayFab SDK. It does not judge these calls. See [SDK calls](#sdk-calls).
7. It judges each finding against the allow list. A finding that no rule allows fails the gate. A rule that allows no finding is stale, and it fails the gate too.

The attribute is the one source of truth for entry points.
Use the configuration only for hot-path code that cannot carry the attribute.
A method that carries the attribute and is also in the configuration stops the gate with an error.
A virtual or abstract entry point also stands for its overrides and implementations in the scanned assemblies.
So a listener of the PlayFab adapter's pump is on a hot path. It copies what it keeps into a fixed buffer, keeps an `EntityId` rather than a `PlayerKey`, and leaves the strings to the update.
An abstract or interface entry point without an implementation in the scanned assemblies reaches nothing, so the gate checks nothing for it.

An entry point needs an IL body, because the gate checks only the code that it can read.
A method marked `[HotPath]` without one is a P/Invoke declaration, an internal call or a method that the runtime implements.
Such a method is a failing finding of category `extern-entry-point`. No allow-list rule can allow it. Mark the managed method that calls it instead.
A configured entry point without an IL body stops the gate with exit code 2.

## Run

[`tools/build.ps1`](../build.ps1) runs the gate on both player profiles, after the Editorless build, with the inputs below.
Run the gate script yourself only when you want other inputs.

Run the script from any folder, in Windows PowerShell 5.1 or PowerShell 7.
It builds the gate, then runs it.

```powershell
.\tools\alloc-gate\run-gate.ps1 -Config tools\alloc-gate\playfab-adapter.gate.json `
    -BuildResult tools\unity-build\out\run\gdk-player\assemblies.json -BuildProfile gdk-player `
    -OutDir tools\alloc-gate\out\report\gdk-player
```

The gate reads its files in one of two modes:

- With `-BuildResult`, the build result names every assembly and PDB that the gate reads: the scanned DLLs, the references and the class library. The gate checks the SHA-256 of each one before the analysis. Of the build's files, the command line gives only the result, the profile and `profiles.json`. A parameter that names another file to read stops the gate with exit code 2. `build.ps1` uses this mode.
- Without `-BuildResult`, the configuration's `assemblies` names the assemblies to scan, and the command line gives the folders and files to read.

In both modes, `-Config` names the gate configuration, and the configuration names its allow list. They are the gate's policy, under version control, not build output. So the build result does not name them, and the gate does not check their SHA-256.

| Parameter | Mode | Meaning |
|---|---|---|
| `-Config` | Both | The gate configuration file. Required. |
| `-BuildResult` | Build result | The `assemblies.json` of one Editorless build profile. The gate scans the PlayFab adapter assemblies that the build compiled, and the configuration names no assemblies. See [The build result](#the-build-result). |
| `-BuildProfile` | Build result | The profile that the build result must describe, such as `gdk-player`. Required with `-BuildResult`. |
| `-ProfilesFile` | Build result | The `profiles.json` that gives the PlayFab adapter prefix and the profile names. The default is `tools\unity-build\profiles.json`. |
| `-AssemblyDir` | Configuration | The folder with the compiled assemblies and their portable PDBs. The gate finds each assembly to scan there by its name. |
| `-AssemblyList` | Configuration | A text file with one DLL path per line. Use it instead of `-AssemblyDir`. |
| `-ReferenceRsp` | Configuration | Compiler response files. The gate reads their `-r:` and `-reference:` options. |
| `-ReferenceList` | Configuration | Text files with one reference path per line. |
| `-ReferenceDir` | Configuration | Folders. The gate uses every DLL in them as a reference. |
| `-ClassLibraryDir` | Configuration | The IL2CPP class library, such as `MonoBleedingEdge\lib\mono\unityaot-win32` in the Unity install. Required in this mode. |
| `-SourceRoot` | Both | Source paths in the reports are relative to this folder. The default is the repository root. |
| `-OutDir` | Both | The report folder. The default is `tools\alloc-gate\out\report`. |

The gate loads the class library in place of the reference assemblies that have the same names, such as `netstandard`.
So a call resolves to the method body that IL2CPP compiles, not to a reference stub.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | The gate passes: no finding fails, no rule is stale, and the build made every PlayFab adapter assembly that the profile needs. |
| 1 | The gate fails. The reports list the failing findings, the stale rules, and the PlayFab adapter assemblies that failed to build or were blocked. |
| 2 | The gate could not run: bad input, a missing file such as the build result, a build result that does not match the files that it names, or a build failure. |

### The build result

The Editorless build writes `assemblies.json` into each profile folder.
It names the tool, the format version, the profile, the PlayFab adapter prefix and the profile's `bin` folder.
For each assembly, it gives the name, whether it is a PlayFab adapter assembly, the status and the reason.
For each compiled assembly, it also gives the SHA-256 of the DLL and of the PDB. The build computes them after the compile.
For each compiled PlayFab adapter assembly, it lists the references of its compile, each with its full path and SHA-256: the DLLs of this profile, such as `PlayFabAssembly.dll`, the package plug-ins, and the files of the Unity install.
For a player profile, it names the class library that `profiles.json` gives the profile, with the full path and SHA-256 of every DLL in it.
Each build attempt first deletes the `assemblies.json` of every profile. So after a failed or partial attempt, only the results that this attempt wrote remain.

With `-BuildResult`, the gate reads assemblies and PDBs only at the paths that the result names, and it proves that they are the files of the build before the analysis.
The prefix comes from one place: `playFabAdapterAssemblies.namePrefix` in [`tools/unity-build/profiles.json`](../unity-build/profiles.json).
The gate reads it there, and it never takes the prefix or the PlayFab adapter flags from the result alone.
The gate stops with exit code 2 and the message "Rebuild with tools/build.ps1." when one of these checks fails:

- The result exists. A result that the latest build attempt did not write is gone.
- Identity: the result comes from `tools/unity-build` in format version 2. It describes the profile `-BuildProfile`, and its prefix is the prefix of `profiles.json`.
- Flags: the result marks an assembly as a PlayFab adapter assembly exactly when its name starts with the prefix.
- Paths: each path in the result is a full path on a local drive. Each class-library file is in the class-library folder.
- Inventory: the gate lists the PlayFab adapter DLLs in the result's `bin` folder itself, by the prefix. They must be exactly the assemblies that the result marks `compiled`. A PlayFab adapter DLL that the result does not list, or marks with another status, is a mismatch. A compiled assembly without its DLL is a mismatch too. The gate also lists the DLLs of the class-library folder. They must be exactly the class-library files of the result, so a file left out of the result cannot let a reference assembly stand in for it.
- Bytes: each compiled PlayFab adapter DLL and PDB, each reference of their compiles, and each class-library file has the SHA-256 that the result records. A file that changed after the build, or a recorded hash that someone changed, is a mismatch. The gate hashes each distinct file once.
- References: every assembly that a scanned assembly references loads from a file that the result names, a reference or the class library. So a result that leaves a reference out cannot change what the analysis sees.

An SDK assembly of the configuration must be one of those references. Otherwise the gate stops with exit code 2.
The gate reads no response file in this mode. The references come only from the result.

The gate and the build use the same rule for NetRumble's PlayFab adapter assemblies: the name starts with the prefix, compared ordinally.
This rule is a contract between the two tools. Change it in both, or in neither.
The gate reads files at the paths that the result names. It never writes there.

After the checks, the gate treats the PlayFab adapter assemblies like this:

| Status in the build result | What the gate does |
|---|---|
| `compiled` | It scans the assembly. |
| `skipped` | The profile leaves the assembly out on purpose, for example for an unmet define constraint or another platform. The reports list it as not built, with the build's reason. It does not fail the gate. |
| `failed`, `not built` or `blocked` | The reports list it as not built, with the build's reason, and it fails the gate with exit code 1. |

Two limits remain:

- A pass certifies the binaries that the result names, not the latest sources. A build attempt that stops before the build tool claims its output folder, for example on a bad command line or when the tool itself does not build, leaves the older results in place. That attempt exits with a code other than 0, and `build.ps1` then skips the gate. A later gate run by hand passes on the older binaries.
- The gate checks the SHA-256 of each file, then reads the file again to scan it. So the output must not change while the gate binds and scans it. `build.ps1` runs the build and the gate one after the other. Builds that run at the same time as the gate would need the gate to hash and scan one captured byte image of each file.

Without `-BuildResult`, the configuration's `assemblies` names the assemblies to scan.

## Configuration

The configuration is a JSON file. An unknown field is an error, so a misspelled field cannot change the meaning of the file.

| Field | Meaning |
|---|---|
| `description` | Optional text. The reports show it. |
| `assemblies` | The names of the assemblies to scan, without `.dll`. Each one needs a portable PDB next to it. Leave it out when the gate gets a build result (`-BuildResult`); give it otherwise. |
| `allowList` | The allow-list file, relative to the configuration file. |
| `sdkAssemblies` | Optional. The assemblies of the official SDK. The gate does not scan them. It lists each hot-path call into their C# code as an SDK call and does not judge it. Each one must be a reference of the scanned assemblies, outside the class library and not scanned. |
| `entryPoints` | Optional. Each entry point has an `id`, a `label` and `methods`. The id `HotPath` is reserved for the attribute's group. |
| `reflectionEdges` | Optional. Each edge names a generic method (`type`, `method`) and the index of a type argument (`typeArgumentIndex`), with a `reason`. A call to that method then reaches every instance constructor of that type argument. The PlayFab adapter uses no reflection, so its configuration has none. |

A method selector names a type and a method. The type is its metadata name: nested types use `/`, and generic types end in a backtick and their arity.
The method is a name, or `*` for every method of the type.
It can also set these fields. `isStatic` selects only static (`true`) or only instance (`false`) methods. `visibility` (`public`) selects only public methods. `exclude` lists method names to leave out. `requiresDefine` skips the selector when the build does not define that symbol.
A selector that matches no method stops the gate.

The PlayFab adapter's configuration is [`playfab-adapter.gate.json`](playfab-adapter.gate.json), with the allow list [`playfab-adapter.allow.json`](playfab-adapter.allow.json).
It names no assemblies: `build.ps1` gives the gate the build result and the name of each player profile, so the gate scans the PlayFab adapter assemblies that the build compiled.
For example, a project without Netcode for GameObjects skips Transport.Netcode, because its define constraint is not met. The gate then lists it as not built.
The configuration names the SDK's assembly, `PlayFabAssembly`, as an SDK assembly.
It names no extra entry points: the PlayFab adapter marks its hot paths with `[HotPath]` in the code.
The report gives the number of roots and of the methods that the scan reached.

## Allow list

The allow list is a JSON file with a `rules` array. It is the list of allowed allocations, each with one of the cases below.
It can also allow a call that the call rules fail.
The gate tries the rules in order. The first rule that matches a finding allows it.
A rule matches a finding when every match field that the rule has matches.

| Field | Matches |
|---|---|
| `method` | The method that holds the site, as the report writes it, for example `Ns.Type<T>::Name<U>`. Without a parameter list, it matches every overload. With one, it matches that overload only. |
| `category` | The finding's category: an allocation category of [`tools/ilscan`](../ilscan/README.md), or `marshaling`. A rule cannot name `extern-entry-point`, and no rule allows such a finding. An SDK call is not a finding, so no rule names it. |
| `operand` | The operand as the report writes it, for example the constructor, the array element type or the boxed type. |
| `file` | The source file, relative to the source root, with forward slashes. |
| `line` | The source line. It needs `file`. |
| `once` | `true` for a site that runs at most once: in a static constructor, or Roslyn's cached delegate for a lambda. |
| `via` | A method name, in the same form as `method`. It matches when every hot-path chain to the site passes through that method. |

Each rule also has a `case` and a `reason`. The reason explains the case in words.

| Case | Meaning |
|---|---|
| `warm-up` | The site runs only during warm-up. |
| `pool-growth` | The site runs only when the game asks a pool to grow. |
| `creates-object` | The API's name says that it creates a managed object, for example `CopyToString`. |
| `pin` | Not garbage: a GC handle that pins an object. It needs `category` `gchandle`. |

A rule for a call uses the same cases. For example, `warm-up` says that the call runs only during warm-up.
A hot-path call into the SDK's C# code needs no rule. The gate lists it as an SDK call and does not judge it ([SDK calls](#sdk-calls)).
A rule that names the old category `managed-call` stops the gate with exit code 2.

A rule needs at least one match field, so that no rule can allow everything by accident.
The `via` check is strict on purpose. A site that one chain reaches through the named method, and another chain reaches without it, does not match.
The gate's rules can also allow calls, with the category `marshaling`.

## The class-library walk

The gate follows the class-library methods that hot paths call.
The walk is bounded, so it stays useful.

The walk follows a call into the class library when the IL names exactly one method:

- `call`, and `newobj` of a value type
- `callvirt` of a method that cannot be overridden, or of a method on a sealed type
- `callvirt` with a `constrained.` prefix of a known type

From a reached class-library method, the walk follows calls by the same rules.

The walk does not follow these calls:

- A virtual or interface call that the IL does not pin to one method. The report lists it as `Virtual`.
- A call to a method without IL, such as a runtime internal call. The report lists it as `NoIlBody`.
- A delegate's `Invoke`. The report lists it as `DelegateInvoke`.
- A call into an assembly that is neither scanned nor part of the class library, such as UnityEngine or the PlayFab SDK. The report lists it as `OutsideClassLibrary`, unless the report lists it as an SDK call.
- A call to a method that no assembly in the catalog defines. The report lists it as `Unresolved`.
- A call that is itself an allocation site, such as `newobj` of a class or `String.Concat`. The site is reported already, and its internal allocations belong to it.
- A call on an exception path, and a call to a method that never returns normally, such as a throw helper.
- A delegate that class-library code creates, and the static constructor of a class-library type.
- The state machine of a class-library async method or iterator. The gate follows the state machines of scanned methods only.

The report also lists a `constrained.` call of a reached method as `Unresolved` when the gate cannot decide whether the call boxes.
This happens when no assembly in the catalog defines a type that decides it ([Implicit boxes](../ilscan/README.md#implicit-boxes)).
Such a call gets no finding, because it possibly does not box.

The gate lists two kinds of class-library sites and does not judge them:

- Sites on an exception path. These are in `catch`, `filter` and `fault` handlers, and in blocks where every path ends in `throw` or in a call that never returns.
- A `box` that the next instruction only tests for null (`brtrue`, `brfalse`) or unboxes again (`unbox.any`, `unbox`). The boxed object never escapes, so a compiler can drop the box. IL2CPP can still keep it, so the gate lists it.

The gate judges every finding in the scanned assemblies, including exception paths.

Limits of the walk:

- The walk scans each class-library method once, not once per generic type argument. A `boxing-generic` site allocates only when the type argument is a value type. The report cannot say which type arguments reach it.
- A callback from class-library code into the PlayFab adapter code through a virtual call is not followed. Examples are `Equals`, `GetHashCode` and `IComparer<T>.Compare`. Mark such PlayFab adapter methods with `[HotPath]`, so the gate scans them.
- Calls that the walk does not follow can hide allocations. Review the "Calls that the walk did not follow" section of the report.
- UnityEngine methods are not walked. A UnityEngine call that returns a new string or array is not seen, unless the known-allocating table of the library names it.

## Marshaling rules

The gate checks every P/Invoke declaration that a hot path reaches, in the scanned assemblies and in the class library.
It checks each instruction that calls the declaration, and each `ldftn` or `ldvirtftn` that loads its address for a delegate or a function pointer.
A declaration needs no marshaling when its parameters and its return type are all blittable:

- integer and floating-point numbers, `IntPtr` and `UIntPtr`
- pointers and function pointers
- enums
- structs with sequential or explicit layout whose fields are all blittable
- `ref`, `out` and `in` parameters of blittable types

These need marshaling, and a hot-path call to them fails the gate:

- `string`, `StringBuilder`, `object` and every other class
- arrays and delegates
- `bool`
- `char`, unless the declaration or the struct uses `CharSet.Unicode`
- `decimal`, generic types, and structs with auto layout
- any `[MarshalAs]` on a parameter, on the return value or on a struct field
- `PreserveSig = false`, because a failed HRESULT then becomes an exception
- variable arguments (`__arglist`)

`SetLastError = true` does not fail the gate. The call stores the native error code after it returns. That costs a little native time and allocates no managed memory. The report lists these calls.

The report also lists every P/Invoke declaration of the scanned assemblies, and which ones need marshaling.
On the SDK's assembly, the check finds 860 public declarations, and 8 of them need marshaling. Each of the 8 takes a callback delegate.

## SDK calls

the PlayFab adapter builds on the PlayFab SDK's public C# API, including the SDK's lower-level Party layer.
So its hot paths call the SDK's C# code, and that code can make garbage of its own.
The gate does not scan the SDK. It lists each hot-path call into the SDK's C# code as an **SDK call**, and it does not fail the call.
A measurement in an IL2CPP development player covers the SDK's garbage.
The configuration names the SDK's assemblies in `sdkAssemblies`. The PlayFab adapter's configuration names `PlayFabAssembly`.

The gate checks each `call`, `callvirt`, `newobj`, `ldftn` and `ldvirtftn` instruction in the scanned methods that a hot path reaches.
It lists the instruction as an SDK call when the method that it runs is in an SDK assembly and runs the SDK's C# code.

- When the IL fixes the method, the gate lists that method. A `constrained.` call on a PlayFab adapter struct runs the PlayFab adapter code, so it is not an SDK call.
- When virtual dispatch picks the method at run time, the gate lists the method that the IL names. So a virtual or interface call through an SDK type is an SDK call, even when the SDK method is abstract.
- A P/Invoke declaration is not an SDK call. The marshaling rules check it.
- The members of a delegate type that the runtime implements, such as `Invoke`, are not SDK calls. The runtime runs them, not the SDK's C# code.
- Every other method of an SDK assembly makes an SDK call, even one without IL, such as an abstract method or a runtime internal call.
- A call on an exception path is listed too, and the report marks it.

For each SDK call, the report gives the caller, the source line, the instruction, the SDK method, the entry points that reach it with one shortest chain, and whether it runs only once, in a static constructor.
An SDK call never fails the gate, and no allow-list rule names one.
A `newobj` of an SDK class is also an allocation site in the scanned code, so the allow list still judges that site.
The report does not list an SDK call again among the calls that the walk did not follow.

The gate stops with an error when an SDK assembly's name is not a reference of the scanned assemblies. So a misspelled name cannot turn the list off.
The PlayFab adapter's configuration does not name UnityEngine. The walk lists a call into UnityEngine as `OutsideClassLibrary`.

Limits of the list:

- It does not list field reads and writes. Reading a static field of an SDK type can run that type's static constructor.
- A virtual call to a class-library method, such as `Equals`, can run an SDK override. The list does not see that. The walk lists the call as `Virtual`.
- A call to `Invoke` of an SDK delegate type runs the method that the delegate holds. The list leaves it out. The walk lists the call as `OutsideClassLibrary`.
- The SDK calls the PlayFab adapter back, for example through the events of its lobby and matchmaking API, or when an asynchronous call completes. The gate scans such a handler only when it carries `[HotPath]`, so mark each handler on a hot path.

## Reports

The gate writes two reports to the output folder:

- `alloc-gate-report.md` for people. It shows the result, the inputs with the build result, the PlayFab adapter assemblies that were not built and the SDK assemblies, the entry points and every finding. It also lists the stale rules, the SDK calls, the calls that the walk did not follow, and the P/Invoke declarations.
- `alloc-gate-report.json` with the same facts, for tools. It has no timestamps, so the same inputs give the same file.

## Unity analyzers

The build also runs Microsoft.Unity.Analyzers, for Unity API misuse.
By default, `Get-UnityAnalyzers.ps1` reads the package from nuget.org only. On a network that blocks nuget.org, set the environment variable `NETRUMBLE_NUGET_FEEDS` to the service index address of a NuGet feed that the network allows, before `tools/build.ps1` runs. A semicolon separates two feeds. The script tries nuget.org first, then each feed of the variable, in order. It tries the next feed when a feed does not answer in 30 seconds or does not give the package. Its `-FeedIndex` names other NuGet feeds, which it tries in order. Then the script uses only those feeds and ignores the variable. The script checks the SHA-256 of the package, so it stops when a feed gives other bytes.

| Fact | Value |
|---|---|
| Package | `Microsoft.Unity.Analyzers` 1.28.0 |
| Package SHA-256 | `8B5FCFC94090A5D925A84C78B0091962A8ACCD682EF978C4753CFFBC01CEFB21` |
| Analyzer DLL SHA-256 | `3722B8CF9343594C457867BDF09890443465900239A0ED9FBFCD4754F26652EE` |
| Signatures | Author: Microsoft Corporation. Repository: NuGet.org. `dotnet nuget verify --all` passes. |
| Fit with Unity's Roslyn 4.3.1 | The DLL references Microsoft.CodeAnalysis 3.11, which is older than Unity's 4.3, so Unity's compiler can load it. The Editorless build runs it with Unity's own compiler. |
| License | MIT |

[`analyzers/Get-UnityAnalyzers.ps1`](analyzers/Get-UnityAnalyzers.ps1) downloads the pinned package to `tools\alloc-gate\out\analyzers`, checks its SHA-256, and prints the path of the DLL.
The analyzers report their diagnostics as information by default.
[`analyzers/unity-analyzers.globalconfig`](analyzers/unity-analyzers.globalconfig) raises them to warnings.

`build.ps1` passes both files to the Editorless build. The build adds two lines to the compiler response file of each PlayFab adapter assembly:

```text
-a:"<the path that Get-UnityAnalyzers.ps1 prints>"
-analyzerconfig:"<repository>\tools\alloc-gate\analyzers\unity-analyzers.globalconfig"
```

It adds them only to the PlayFab adapter assemblies, not to third-party assemblies.
So the Editorless build fails on an analyzer warning, as it does on any PlayFab adapter warning.

## Files

| File | What it holds |
|---|---|
| `AllocGate/` | The gate: options, inputs, analysis, allow-list rules, findings and reports |
| `run-gate.ps1` | Builds the gate and runs it |
| `playfab-adapter.gate.json`, `playfab-adapter.allow.json` | The PlayFab adapter's configuration and allow list |
| `analyzers/` | The Microsoft.Unity.Analyzers download script and its global analyzer configuration |

All build output, reports and downloads go to `tools\alloc-gate\out`. Git ignores that folder.

## What the gate does not prove

- It does not prove that a site runs, or how often. A call chain shows that a path exists in the IL.
- It does not measure allocations. A measurement in an IL2CPP development player does that. That measurement has not been done.
- It does not scan the C++ that IL2CPP writes, the IL2CPP runtime, the marshaling code that IL2CPP adds, or native code.
- It does not see allocations behind the calls that the walk does not follow, or inside UnityEngine.
- It does not scan the SDK's C# code, and it does not measure the SDK's garbage. It lists the hot-path calls into that code, and a measurement in an IL2CPP development player covers its garbage. The list has limits; see [SDK calls](#sdk-calls).
- It is not free of mistakes. It reads a generic method once for all type arguments, so it can report a `box` of a type parameter that is a class, which does nothing. It does not find a site that runs once in the static constructor of the entry point's own type, or of a class-library type.
- The Editorless build is not a Unity build. Unity's IL post-processors and source generators do not run, so their code is not scanned.
