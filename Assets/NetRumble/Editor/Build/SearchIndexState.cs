// Whether Unity Search's project indexes are ready, so that a player build does not end while the Editor still indexes.
#nullable enable

using System.Collections.Generic;
using UnityEditor.Search;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. Reads whether Unity Search's indexes of the project are ready.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When the Editor opens a project, Unity Search starts to index it from the Editor's update
    /// loop: the log says "Starting Initial Indexing for Assets". In a project with no earlier index,
    /// such as a new worktree, Unity's asset import workers make the index entries of every file of
    /// Assets and Packages. A player build that ends while a worker still imports fails: Unity stops
    /// the worker by force and counts each stop as an error of the build.
    /// </para>
    /// <para>
    /// Unity documents SearchService.IsIndexReady as the check that an index is ready to be used.
    /// An index is ready when it is loaded and built, and no update of it runs.
    /// </para>
    /// </remarks>
    internal static class SearchIndexState
    {
        /// <summary>
        /// The names of the indexes that are not ready yet, in Unity's order.
        /// The list is empty when every index is ready.
        /// </summary>
        public static IReadOnlyList<string> NotReady()
        {
            var names = new List<string>();

            foreach (ISearchDatabase database in SearchService.EnumerateDatabases())
            {
                if (!SearchService.IsIndexReady(database.name))
                {
                    names.Add(database.name);
                }
            }

            return names;
        }
    }
}
