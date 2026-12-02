// The SDK has UpdateLeaderboardEntries only under this condition, so the PlayFab adapter uses the same one.
// The SDK states it in PlayFabAPI/APIs/PlayFabServices/Generated/PFLeaderboards.cs, lines 266-288. The GDK 260404
// header PFLeaderboards.h, lines 548-571, declares the native call for GDK, Linux and macOS only.
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || MICROSOFT_GDK_SUPPORT || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX || UNITY_SERVER
#define SDK_HAS_LEADERBOARD_UPDATES
#endif

using System;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    // Every call that the leaderboards make into the PlayFab SDK, and every read of an SDK result.
    // They are the calls of Godot NetRumble at 6db9e8e, through its PlayFab add-on (external/xbox-godot-sample
    // at 442d790, addons/godot_playfab/src/playfab_leaderboards.cpp): UpdateLeaderboardEntries with one entry,
    // the player's entity ID and one score (lines 344-390 and 650-658), GetLeaderboard from position 1 (lines
    // 224-235 and 694-705), and GetLeaderboardAroundEntity with the player's entity key (lines 237-246 and 740-750).
    // These are the SDK's entity leaderboards (PFLeaderboards), not its statistics (PFStatistics): Godot's GlobalScore
    // board is a standalone board (docs/leaderboards.md, lines 3-5). Each call runs inside its own profiler marker,
    // so a measurement shows the SDK's garbage apart from the PlayFab adapter's own. A call that throws gives SdkError
    // with the HRESULT of the exception. A failure that PlayFab reports keeps its HRESULT. The PlayFab adapter cannot
    // tell from each HRESULT whether a retry helps, so these failures say that a retry may help, except two that a
    // retry does not fix: the title blocks the call for game clients, and the leaderboard does not exist. Use it on the
    // main thread only.
    internal sealed class LeaderboardCalls
    {
        // E_UNEXPECTED: the SDK reported success without its data.
        private const int MissingData = unchecked((int)0x8000FFFF);

        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        // E_PF_API_NOT_ENABLED_FOR_GAME_CLIENT_ACCESS in the GDK 260404 header PFErrors.h, line 115. Godot NetRumble
        // shows its own message for it (scripts/services/leaderboard_service.gd, lines 15 and 276-277, at 6db9e8e).
        private const int ClientAccessNotEnabled = unchecked((int)0x89235472);

        // E_PF_LEADERBOARD_NOT_FOUND in PFErrors.h, line 585.
        private const int LeaderboardNotFound = unchecked((int)0x89235725);

        // GetLeaderboard counts positions from 1 (PFLeaderboardsTypes.h, line 400).
        private const uint FirstPosition = 1;

        private static readonly ProfilerMarker ReadResultMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFResult.Result");
        private static readonly ProfilerMarker GetEntityKeyMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.GetEntityKey");
        private static readonly ProfilerMarker ReadTopMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.LeaderboardsGetLeaderboardAsync");
        private static readonly ProfilerMarker ReadAroundMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.LeaderboardsGetLeaderboardAroundEntityAsync");
#if SDK_HAS_LEADERBOARD_UPDATES
        private static readonly ProfilerMarker SubmitMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.LeaderboardsUpdateLeaderboardEntriesAsync");

        // The request reads arrays of exactly one entry and one score,
        // so the same arrays serve each submit. The SDK copies the request into native memory
        // before the call returns (InteropWrapper/PlayFabServices/Generated/PFLeaderboards.cs,
        // lines 749-753), so the arrays are free again at once.
        private readonly PF.PFLeaderboardsLeaderboardEntryUpdate[] _entries =
            new PF.PFLeaderboardsLeaderboardEntryUpdate[1];
        private readonly string[] _scores = new string[1];
#endif

        // The key of the entity: its ID and its type. The SDK makes the strings of the key.
        [HotPath]
        internal static KitResult GetEntityKey(PF.PFEntity entity, out PF.PFEntityKey key)
        {
            key = default;
            int hresult;
            PF.PFEntityKey read;
            GetEntityKeyMarker.Begin();
            try
            {
                PF.PFResult<PF.PFEntityKey> result = entity.GetEntityKey();
                hresult = result.HResult;
                read = hresult < 0 ? default : result.Result;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                GetEntityKeyMarker.End();
            }

            if (hresult < 0)
            {
                return KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: true);
            }

            if (string.IsNullOrEmpty(read.Id))
            {
                return KitResult.Failure(KitErrorCode.SdkError, MissingData, retryMayHelp: true);
            }

            key = read;
            return KitResult.Success;
        }

        // Starts a read of the rows from the first position. count: from 1 to LeaderboardPage.MaxCapacity.
        [HotPath]
        internal static KitResult ReadTop(
            PF.PFEntity entity,
            string leaderboardName,
            int count,
            out Task<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> task)
        {
            task = null;
            var request = new PF.PFLeaderboardsGetEntityLeaderboardRequest
            {
                LeaderboardName = leaderboardName,
                PageSize = (uint)count,
                StartingPosition = FirstPosition,
            };

            ReadTopMarker.Begin();
            try
            {
                task = entity.LeaderboardsGetLeaderboardAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadTopMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // Starts a read of the rows around the player. surroundingCount: the rows to read besides the player's own row.
        [HotPath]
        internal static KitResult ReadAround(
            in LeaderboardPlayer player,
            string leaderboardName,
            int surroundingCount,
            out Task<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> task)
        {
            task = null;
            var request = new PF.PFLeaderboardsGetLeaderboardAroundEntityRequest
            {
                Entity = player.Key,
                LeaderboardName = leaderboardName,
                MaxSurroundingEntries = (uint)surroundingCount,
            };

            ReadAroundMarker.Begin();
            try
            {
                task = player.Entity.LeaderboardsGetLeaderboardAroundEntityAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadAroundMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // Reads the outcome of a finished submit.
        [HotPath]
        internal static KitResult ReadSubmit(PF.PFResult result)
        {
            if (result is null)
            {
                return KitResult.Failure(KitErrorCode.SdkError, MissingData, retryMayHelp: true);
            }

            int hresult;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
            }
            finally
            {
                ReadResultMarker.End();
            }

            return hresult < 0 ? ServiceFailure(hresult) : KitResult.Success;
        }

        // Copies the rows of a finished read into the page. The page keeps each row whose first score is a whole
        // number, in the order of PlayFab's answer, and it counts each other row as skipped. The SDK built the
        // rows in its callback, before this read, and the PlayFab adapter cannot check them here.
        [HotPath]
        internal static KitResult ReadPage(
            PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse> result,
            LeaderboardPage page)
        {
            if (result is null)
            {
                return KitResult.Failure(KitErrorCode.SdkError, MissingData, retryMayHelp: true);
            }

            int hresult;
            PF.PFLeaderboardsGetEntityLeaderboardResponse response;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
                response = hresult < 0 ? default : result.Result;
            }
            finally
            {
                ReadResultMarker.End();
            }

            if (hresult < 0)
            {
                return ServiceFailure(hresult);
            }

            page.SetBoard(response.EntryCount, response.Version);
            PF.PFLeaderboardsEntityLeaderboardEntry[] rows = response.Rankings;
            if (rows is null)
            {
                return KitResult.Success;
            }

            for (int index = 0; index < rows.Length; index++)
            {
                AddRow(page, in rows[index]);
            }

            return KitResult.Success;
        }

        // Starts the submit of one score for the player.
        // Where the SDK has no UpdateLeaderboardEntries, it returns FeatureUnavailable.
        [HotPath]
        internal KitResult SubmitScore(
            in LeaderboardPlayer player,
            string leaderboardName,
            long score,
            out Task<PF.PFResult> task)
        {
            task = null;
#if SDK_HAS_LEADERBOARD_UPDATES
            _scores[0] = ScoreText.CreateString(score);
            _entries[0] = new PF.PFLeaderboardsLeaderboardEntryUpdate { EntityId = player.Key.Id, Metadata =
                player.XboxIdClaim, Scores = _scores };
            var request = new PF.PFLeaderboardsUpdateLeaderboardEntriesRequest { Entries = _entries, LeaderboardName =
                leaderboardName };
            SubmitMarker.Begin();
            try
            {
                task = player.Entity.LeaderboardsUpdateLeaderboardEntriesAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                SubmitMarker.End();
                _scores[0] = null;
                _entries[0] = default;
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
#else
            return KitResult.Failure(KitErrorCode.FeatureUnavailable);
#endif
        }

        [HotPath]
        private static void AddRow(LeaderboardPage page, in PF.PFLeaderboardsEntityLeaderboardEntry row)
        {
            string[] scores = row.Scores;
            if (scores is null || scores.Length == 0 || !ScoreText.TryParse(scores[0], out long score))
            {
                page.Skip();
                return;
            }

            EntityId entityId = default;
            PF.PFEntityKey? entity = row.Entity;
            if (entity.HasValue)
            {
                string id = entity.GetValueOrDefault().Id;
                if (!string.IsNullOrEmpty(id))
                {
                    _ = EntityId.FromText(id, out entityId);
                }
            }

            // Only the decimal text that SubmitScore writes is a claim. Other text, or none, gives the default value.
            _ = XboxUserId.FromText(row.Metadata.AsSpan(), out XboxUserId claimedXboxUserId);
            page.Add(new LeaderboardEntry(row.Rank, score, entityId, claimedXboxUserId), row.DisplayName);
        }

        // A failure that PlayFab reported for a submit or a read.
        private static KitResult ServiceFailure(int hresult)
        {
            switch (hresult)
            {
                case ClientAccessNotEnabled:
                    return KitResult.Failure(KitErrorCode.ClientAccessDenied, hresult, retryMayHelp: false);
                case LeaderboardNotFound:
                    return KitResult.Failure(KitErrorCode.NotFound, hresult, retryMayHelp: false);
                default:
                    return KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: true);
            }
        }

        private static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}
