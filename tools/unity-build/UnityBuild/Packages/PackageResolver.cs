using System;
using System.Collections.Generic;
using System.Linq;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Packages;

/// <summary>Creates candidates. The resolver calls it; it does all file and registry access.</summary>
internal interface ICandidateSource
{
    PackageCandidate Direct(string name, string spec);

    /// <summary>A candidate for an indirect request. <paramref name="effectiveVersion"/> already includes the Editor minimum version.</summary>
    PackageCandidate Transitive(string name, string effectiveVersion);

    bool IsBuiltIn(string name);

    bool TryGetMinimumVersion(string name, out SemVersion minimum);
}

/// <summary>
/// Picks one version of every package, the way the Unity Package Manager of 6000.3 does (UPM server,
/// lib/private/dependencies/index.js and sat-solver.mts):
/// 1. Direct dependencies use the version or path in the project manifest. Embedded packages replace manifest entries.
/// 2. Indirect requests below the Editor's minimum version use the minimum version. Built-in packages always use the Editor's version.
/// 3. An indirect request lower than a direct request is ignored.
/// 4. Each package gets the highest version that a selected package requests. A direct version rises when a selected package needs more.
/// 5. Non-registry direct dependencies (embedded, local, built-in and Git) and pinned packages replace every other version of their name. They satisfy every request for that name without a registry lookup.
/// 6. Only the project manifest can declare a Git dependency (Unity Manual, "Git dependencies").
/// Unity's SAT solver can also prefer a solution with fewer packages; this resolver does not search for one (see the README).
/// </summary>
internal sealed class PackageResolver
{
    private const int MaxSelectionRounds = 100;

    private readonly ICandidateSource _source;
    private readonly Dictionary<string, PackageCandidate> _transitive = new(StringComparer.Ordinal);
    // Direct non-registry dependencies and pinned direct registry dependencies replace every other candidate with their name.
    private readonly HashSet<string> _overridingIds = new(StringComparer.Ordinal);
    private readonly List<string> _notes = new();

    public PackageResolver(ICandidateSource source)
    {
        _source = source;
    }

    public PackageResolution Resolve(IReadOnlyList<KeyValuePair<string, string>> projectDependencies, IReadOnlySet<string> pinnedPackages)
    {
        var directs = new Dictionary<string, PackageCandidate>(StringComparer.Ordinal);
        var projectSpecs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> dependency in projectDependencies)
        {
            PackageCandidate candidate = _source.Direct(dependency.Key, dependency.Value);
            if (candidate.Source != PackageSourceKind.Registry || pinnedPackages.Contains(dependency.Key))
            {
                _overridingIds.Add(candidate.Id);
            }
            directs[dependency.Key] = candidate;
            projectSpecs[dependency.Key] = dependency.Value;
            NoteDirectBelowMinimum(candidate);
        }

        HashSet<string> visited = Explore(directs, projectSpecs);
        Dictionary<string, PackageCandidate> selected = Select(directs, visited);
        Validate(selected);
        return new PackageResolution(Describe(selected, directs, projectSpecs), _notes);
    }

    private bool Overrides(PackageCandidate candidate)
    {
        return _overridingIds.Contains(candidate.Id);
    }

    /// <summary>
    /// The candidate that satisfies one dependency request, in one place for exploring, selecting and reporting. The
    /// project's own candidate satisfies it when that candidate overrides, as an embedded, local or pinned package does.
    /// It needs no registry lookup. Every other request is an indirect request (<see cref="TransitiveFor"/>).
    /// </summary>
    private PackageCandidate? CandidateFor(PackageCandidate requester, KeyValuePair<string, string> dependency, IReadOnlyDictionary<string, PackageCandidate> directs)
    {
        return directs.TryGetValue(dependency.Key, out PackageCandidate? direct) && Overrides(direct)
            ? direct
            : TransitiveFor(requester, dependency);
    }

    private HashSet<string> Explore(IReadOnlyDictionary<string, PackageCandidate> directs, Dictionary<string, string> projectSpecs)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<PackageCandidate>();
        foreach (PackageCandidate direct in directs.Values)
        {
            visited.Add(direct.Id);
            pending.Push(direct);
        }
        while (pending.Count > 0)
        {
            PackageCandidate current = pending.Pop();
            foreach (KeyValuePair<string, string> dependency in current.Dependencies)
            {
                PackageCandidate? candidate = CandidateFor(current, dependency, directs);
                if (candidate is null || visited.Contains(candidate.Id) || !CanBeVisited(candidate, projectSpecs))
                {
                    continue;
                }
                visited.Add(candidate.Id);
                pending.Push(candidate);
            }
        }
        return visited;
    }

    // UPM's canBeVisited: when the project names a package, only the project's own candidate and higher versions take part.
    private static bool CanBeVisited(PackageCandidate candidate, Dictionary<string, string> projectSpecs)
    {
        if (!projectSpecs.TryGetValue(candidate.Name, out string? projectSpec))
        {
            return true;
        }
        if (candidate.Id == $"{candidate.Name}@{projectSpec}")
        {
            return true;
        }
        return SemVersion.TryParse(projectSpec, allowPartial: false, out SemVersion projectVersion)
            && candidate.SemVer is { } version
            && version >= projectVersion;
    }

    private Dictionary<string, PackageCandidate> Select(Dictionary<string, PackageCandidate> directs, HashSet<string> visited)
    {
        var selected = new Dictionary<string, PackageCandidate>(directs, StringComparer.Ordinal);
        for (int round = 0; round < MaxSelectionRounds; round++)
        {
            var required = new Dictionary<string, PackageCandidate>(StringComparer.Ordinal);
            foreach (PackageCandidate package in selected.Values)
            {
                foreach (KeyValuePair<string, string> dependency in package.Dependencies)
                {
                    PackageCandidate? candidate = CandidateFor(package, dependency, directs);
                    if (candidate is null || Overrides(candidate) || !visited.Contains(candidate.Id))
                    {
                        // An overriding candidate is the project's own and stays selected. Not visited means lower than
                        // the project's own request, which already satisfies it.
                        continue;
                    }
                    if (!required.TryGetValue(dependency.Key, out PackageCandidate? best) || Compare(candidate, best) > 0)
                    {
                        required[dependency.Key] = candidate;
                    }
                }
            }

            var next = new Dictionary<string, PackageCandidate>(StringComparer.Ordinal);
            foreach (PackageCandidate direct in directs.Values)
            {
                bool raise = !Overrides(direct) && required.TryGetValue(direct.Name, out PackageCandidate? needed) && Compare(needed, direct) > 0;
                next[direct.Name] = raise ? required[direct.Name] : direct;
            }
            foreach (KeyValuePair<string, PackageCandidate> pair in required)
            {
                next.TryAdd(pair.Key, pair.Value);
            }
            if (SameSelection(next, selected))
            {
                return next;
            }
            selected = next;
        }
        throw new BuildConfigurationException($"Package resolution did not settle after {MaxSelectionRounds} rounds.");
    }

    private void Validate(Dictionary<string, PackageCandidate> selected)
    {
        foreach (PackageCandidate package in selected.Values)
        {
            foreach (KeyValuePair<string, string> dependency in package.Dependencies)
            {
                if (DependencySpec.IsGit(dependency.Value))
                {
                    throw new BuildConfigurationException($"{package.Id} declares the Git dependency {dependency.Key} {UrlRedaction.ForMessage(dependency.Value)} in its package manifest. Unity supports Git dependencies only in the project manifest, Packages/manifest.json.");
                }
                if (dependency.Key == package.Name || !SemVersion.TryParse(dependency.Value, allowPartial: false, out SemVersion requested))
                {
                    continue;
                }
                if (!selected.TryGetValue(dependency.Key, out PackageCandidate? chosen))
                {
                    throw new BuildConfigurationException($"{package.Id} needs {dependency.Key} {dependency.Value}, and no version of it was selected.");
                }
                if (Overrides(chosen) || chosen.Source == PackageSourceKind.BuiltIn)
                {
                    continue;
                }
                if (chosen.SemVer is not { } version || version < requested)
                {
                    throw new BuildConfigurationException($"{package.Id} needs {dependency.Key} {dependency.Value} or later, but {chosen.Id} was selected.");
                }
            }
        }
    }

    private PackageCandidate? TransitiveFor(PackageCandidate requester, KeyValuePair<string, string> dependency)
    {
        if (dependency.Key == requester.Name)
        {
            return null;
        }
        if (!SemVersion.TryParse(dependency.Value, allowPartial: false, out SemVersion requested))
        {
            AddNote($"{requester.Id}: skipped the dependency {dependency.Key} {UrlRedaction.ForMessage(dependency.Value)} because it is not a version, as Unity does.");
            return null;
        }
        string effective = dependency.Value;
        if (!_source.IsBuiltIn(dependency.Key) && _source.TryGetMinimumVersion(dependency.Key, out SemVersion minimum) && requested < minimum)
        {
            effective = minimum.Text;
            AddNote($"{requester.Id} requests {dependency.Key} {dependency.Value}. The Editor's minimum version {effective} replaces it.");
        }
        string key = $"{dependency.Key}@{effective}";
        if (!_transitive.TryGetValue(key, out PackageCandidate? candidate))
        {
            candidate = _source.Transitive(dependency.Key, effective);
            _transitive[key] = candidate;
        }
        return candidate;
    }

    private void NoteDirectBelowMinimum(PackageCandidate direct)
    {
        if (direct.Source == PackageSourceKind.Registry
            && direct.SemVer is { } version
            && _source.TryGetMinimumVersion(direct.Name, out SemVersion minimum)
            && version < minimum)
        {
            AddNote($"The project requests {direct.Name} {direct.Version}, below the Editor's minimum version {minimum.Text}. Unity raises it when it upgrades the project. This build keeps the project's version.");
        }
    }

    private void AddNote(string note)
    {
        if (!_notes.Contains(note))
        {
            _notes.Add(note);
        }
    }

    private static int Compare(PackageCandidate left, PackageCandidate right)
    {
        if (left.SemVer is { } a && right.SemVer is { } b)
        {
            return a.CompareTo(b);
        }
        return string.CompareOrdinal(left.Version, right.Version);
    }

    private static bool SameSelection(Dictionary<string, PackageCandidate> left, Dictionary<string, PackageCandidate> right)
    {
        return left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out PackageCandidate? other) && other.Id == pair.Value.Id);
    }

    private List<SelectedPackage> Describe(Dictionary<string, PackageCandidate> selected, Dictionary<string, PackageCandidate> directs, Dictionary<string, string> projectSpecs)
    {
        var result = new List<SelectedPackage>();
        foreach (PackageCandidate package in selected.Values.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var requests = new List<PackageRequest>();
            if (projectSpecs.TryGetValue(package.Name, out string? spec))
            {
                PackageCandidate direct = directs[package.Name];
                // A value can hold user information, so the report shows a Git URL's display form and redacts the rest.
                requests.Add(new PackageRequest("project manifest", direct.Git?.Spec ?? UrlRedaction.Redact(spec), direct.Version));
            }
            foreach (PackageCandidate requester in selected.Values.OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                foreach (KeyValuePair<string, string> dependency in requester.Dependencies)
                {
                    if (dependency.Key == package.Name && requester.Name != package.Name)
                    {
                        PackageCandidate? candidate = CandidateFor(requester, dependency, directs);
                        string requested = UrlRedaction.Redact(dependency.Value);
                        requests.Add(new PackageRequest(requester.Id, requested, candidate?.Version ?? requested));
                    }
                }
            }
            result.Add(new SelectedPackage(package, directs.ContainsKey(package.Name), requests));
        }
        return result;
    }
}
