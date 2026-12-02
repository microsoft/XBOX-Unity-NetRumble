using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;
using UnityBuild.Planning;
using UnityBuild.Profiles;
using UnityBuild.Unity;

namespace UnityBuild.Compilation;

internal enum DiagnosticSeverity
{
    Error,
    Warning,
}

internal sealed record CompilerDiagnostic(DiagnosticSeverity Severity, string Id, string Message, string? File, int Line, int Column)
{
    public override string ToString()
    {
        string location = File is null ? string.Empty : $"{File}({Line},{Column}): ";
        return $"{location}{Id}: {Message}";
    }
}

internal enum AssemblyOutcome
{
    Compiled,
    Failed,
    NotBuilt,
}

/// <summary>The SHA-256 of the DLL and of the portable PDB that a successful compile wrote.</summary>
internal sealed record CompiledOutput(string DllSha256, string PdbSha256);

internal sealed record CompileResult(
    PlannedAssembly Assembly,
    AssemblyOutcome Outcome,
    IReadOnlyList<CompilerDiagnostic> Diagnostics,
    string? Reason,
    string ResponseFile,
    string LogFile,
    CompiledOutput? Output,
    IReadOnlyList<string> References);

/// <summary>
/// Compiles one assembly with the Roslyn build inside the Unity install, run by Unity's own .NET host, with the options that
/// Tools\BuildPipeline\ScriptCompilationBuildProgram.exe 6000.3.25f1 writes into its response files.
/// </summary>
internal sealed class UnityCompiler
{
    private static readonly Regex Located = new(
        @"^(?<file>.+?)\((?<line>\d+),(?<column>\d+)(?:,\d+,\d+)?\):\s+(?<severity>error|warning)\s+(?<id>[A-Za-z]+\d+):\s*(?<message>.*)$",
        RegexOptions.CultureInvariant);

    // Diagnostics without a source location, such as "error CS0006: ..." or "CSC : error CS2001: ...".
    private static readonly Regex Unlocated = new(
        @"^(?:[^:(]+?\s*:\s+)?(?<severity>error|warning)\s+(?<id>[A-Za-z]+\d+):\s*(?<message>.*)$",
        RegexOptions.CultureInvariant);

    // ScriptCompilationBuildProgram sets these for every compile.
    private static readonly IReadOnlyDictionary<string, string?> CompilerEnvironment = new Dictionary<string, string?>
    {
        ["DOTNET_MULTILEVEL_LOOKUP"] = "0",
        ["DOTNET_SYSTEM_GLOBALIZATION_USENLS"] = "1",
    };

    private readonly UnityInstallation _unity;
    private readonly CompilerOptionSet _options;
    private readonly BuildProfile _profile;
    private readonly OutputRoot _binDir;
    private readonly OutputRoot _rspDir;
    private readonly OutputRoot _logDir;

    public UnityCompiler(UnityInstallation unity, CompilerOptionSet options, BuildProfile profile, OutputRoot profileOutDir)
    {
        _unity = unity;
        _options = options;
        _profile = profile;
        _binDir = profileOutDir.Subfolder("bin");
        _rspDir = profileOutDir.Subfolder("rsp");
        _logDir = profileOutDir.Subfolder("log");
        FileWriter.CreateFolder(_binDir);
        FileWriter.CreateFolder(_rspDir);
        FileWriter.CreateFolder(_logDir);
    }

    /// <summary>The folder of the compiled DLLs and their portable PDBs.</summary>
    public string BinFolder => _binDir.FullPath;

    /// <summary>The DLL of an assembly. Its portable PDB goes next to it.</summary>
    public OutputPath OutputPathOf(PlannedAssembly assembly)
    {
        return _binDir.Resolve(assembly.Name + ".dll");
    }

    /// <summary>The XML documentation file goes next to the DLL, with the same name, where IDEs and API reference generators look for it.</summary>
    private OutputPath DocumentationPathOf(PlannedAssembly assembly)
    {
        return _binDir.Resolve(assembly.Name + ".xml");
    }

    public CompileResult NotBuilt(PlannedAssembly assembly, string reason)
    {
        return new CompileResult(assembly, AssemblyOutcome.NotBuilt, Array.Empty<CompilerDiagnostic>(), reason, string.Empty, string.Empty, null, Array.Empty<string>());
    }

    public CompileResult Compile(PlannedAssembly assembly)
    {
        OutputPath responseFile = _rspDir.Resolve(assembly.Name + ".rsp");
        OutputPath logFile = _logDir.Resolve(assembly.Name + ".log");
        IReadOnlyList<string> references = ReferencePaths(assembly);
        FileWriter.WriteText(responseFile, ResponseFileText(assembly, references));

        ProcessResult result = ProcessRunner.Run(
            _unity.DotnetHost,
            new[] { "exec", _unity.CscDll, "/nostdlib", "/noconfig", "@" + responseFile.FullPath },
            _binDir.FullPath,
            CompilerEnvironment);
        FileWriter.WriteText(logFile, string.Join("\n", result.OutputLines) + "\n");

        var diagnostics = new List<CompilerDiagnostic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in result.OutputLines)
        {
            CompilerDiagnostic? diagnostic = Parse(line);
            if (diagnostic is not null && seen.Add(diagnostic.ToString()))
            {
                diagnostics.Add(diagnostic);
            }
        }
        bool hasError = diagnostics.Exists(d => d.Severity == DiagnosticSeverity.Error);
        AssemblyOutcome outcome = result.ExitCode == 0 && !hasError ? AssemblyOutcome.Compiled : AssemblyOutcome.Failed;
        string? reason = outcome == AssemblyOutcome.Failed && !hasError ? $"The compiler exited with code {result.ExitCode}. See {logFile}." : null;
        CompiledOutput? output = outcome == AssemblyOutcome.Compiled ? HashOutput(assembly) : null;
        return new CompileResult(assembly, outcome, diagnostics, reason, responseFile.FullPath, logFile.FullPath, output, references);
    }

    /// <summary>The compiler writes the portable PDB next to the DLL, with the same name.</summary>
    private CompiledOutput HashOutput(PlannedAssembly assembly)
    {
        string dll = OutputPathOf(assembly).FullPath;
        return new CompiledOutput(Hashing.Sha256OfFile(dll), Hashing.Sha256OfFile(Path.ChangeExtension(dll, ".pdb")));
    }

    private static CompilerDiagnostic? Parse(string line)
    {
        Match located = Located.Match(line);
        if (located.Success)
        {
            return Create(located, located.Groups["file"].Value,
                int.Parse(located.Groups["line"].Value, CultureInfo.InvariantCulture),
                int.Parse(located.Groups["column"].Value, CultureInfo.InvariantCulture));
        }
        Match unlocated = Unlocated.Match(line);
        return unlocated.Success ? Create(unlocated, null, 0, 0) : null;
    }

    private static CompilerDiagnostic Create(Match match, string? file, int line, int column)
    {
        DiagnosticSeverity severity = match.Groups["severity"].Value == "error" ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning;
        return new CompilerDiagnostic(severity, match.Groups["id"].Value, match.Groups["message"].Value.Trim(), file, line, column);
    }

    private static string Quote(string path)
    {
        return "\"" + path + "\"";
    }

    /// <summary>
    /// The files of the compile's -r: options, in their order: the DLLs of the referenced assemblies of this profile,
    /// then the precompiled, engine and system references. The response file and the build result both take this list.
    /// </summary>
    private IReadOnlyList<string> ReferencePaths(PlannedAssembly assembly)
    {
        var references = new List<string>();
        foreach (PlannedAssembly reference in assembly.AssemblyReferences)
        {
            references.Add(OutputPathOf(reference).FullPath);
        }
        references.AddRange(Concat(assembly.PrecompiledReferences, assembly.EngineReferences, assembly.SystemReferences));
        return references;
    }

    private string ResponseFileText(PlannedAssembly assembly, IReadOnlyList<string> references)
    {
        var lines = new List<string>
        {
            "-target:library",
            "-out:" + Quote(OutputPathOf(assembly).FullPath),
        };
        foreach (Profiles.DefineEntry define in assembly.Defines)
        {
            lines.Add("-define:" + define.Name);
        }
        foreach (string reference in references)
        {
            lines.Add("-r:" + Quote(reference));
        }
        foreach (string source in assembly.Definition.SourceFiles)
        {
            lines.Add(Quote(source));
        }
        foreach (AnalyzerFile analyzer in assembly.Analyzers)
        {
            lines.Add(analyzer.CompilerOption);
        }
        if (assembly.ChecksXmlDocumentation)
        {
            lines.Add("-doc:" + Quote(DocumentationPathOf(assembly).FullPath));
        }
        lines.Add("-langversion:" + _options.LanguageVersion);
        if (assembly.Definition.Data.AllowUnsafeCode)
        {
            lines.Add("/unsafe+");
        }
        lines.Add("/deterministic");
        lines.Add(_profile.Optimize ? "/optimize+" : "/optimize-");
        lines.Add("/debug:portable");
        lines.Add("/nologo");
        lines.Add("/RuntimeMetadataVersion:v4.0.30319");
        foreach (string warning in _options.NoWarn)
        {
            lines.Add("/nowarn:" + warning);
        }
        if (assembly.SuppressWarnings)
        {
            lines.Add("-warn:0");
        }
        lines.Add("/utf8output");
        lines.Add("/preferreduilang:en-US");
        var text = new StringBuilder();
        foreach (string line in lines)
        {
            text.Append(line).Append('\n');
        }
        return text.ToString();
    }

    private static IEnumerable<string> Concat(params IReadOnlyList<string>[] lists)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyList<string> list in lists)
        {
            foreach (string item in list)
            {
                if (seen.Add(item))
                {
                    yield return item;
                }
            }
        }
    }
}
