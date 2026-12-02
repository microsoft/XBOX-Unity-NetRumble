using UnityEngine;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The settings asset of the PlayFab adapter.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It holds the PlayFab title ID, the log level, the pool sizes, the enabled features,
    /// and the diagnostics that allocate, which are off by default.
    /// It never holds a secret key.
    /// </para>
    /// <para>
    /// Give the asset to <see cref="KitRuntime.Create"/>, or to the <see cref="KitRuntimeBehaviour"/> component.
    /// The runtime checks the values once, when the game creates it,
    /// and it keeps the checked copy, a <see cref="KitConfiguration"/>.
    /// </para>
    /// </remarks>
    [CreateAssetMenu(fileName = AssetFileName, menuName = KitPackage.DisplayName + "/Settings")]
    public sealed class KitSettings : ScriptableObject
    {
        /// <summary>
        /// The longest title ID that the PlayFab adapter accepts.
        /// </summary>
        /// <remarks>
        /// The title ID becomes the first label of the host name of the PlayFab API,
        /// and a host name label has at most 63 characters.
        /// </remarks>
        public const int MaxTitleIdLength = 63;

        private const string AssetFileName = "PlayFabAdapterSettings";

        // Every flag of KitFeatures. Add each new flag here too.
        private const KitFeatures KnownFeatures =
            KitFeatures.XboxSignIn
            | KitFeatures.Lobby
            | KitFeatures.Matchmaking
            | KitFeatures.PartyNetwork
            | KitFeatures.PartyChat
            | KitFeatures.PartyAccessibility
            | KitFeatures.Leaderboards
            | KitFeatures.GameSave
            | KitFeatures.PlayerData;

        // Every flag of KitDiagnostics. Add each new flag here too.
        private const KitDiagnostics KnownDiagnostics = KitDiagnostics.ConsoleLog | KitDiagnostics.TaskExceptionDetails;

        private const string TitleIdProblem =
            "The PlayFab adapter settings need a title ID of 1 to KitSettings.MaxTitleIdLength ASCII letters and "
                + "digits.";

        private const string LogLevelProblem = "The log level in the PlayFab adapter settings is not valid.";

        private const string PoolSizeProblem =
            "Each pool size in the PlayFab adapter settings must be from 1 to SlotAllocator.MaxCapacity.";

        [SerializeField]
        private string _titleId = string.Empty;

        [SerializeField]
        private LogLevel _logLevel = LogLevel.Warning;

        [SerializeField]
        private KitFeatures _enabledFeatures = KitFeatures.None;

        [SerializeField]
        private int _operationCapacity = 32;

        [SerializeField]
        private int _listenerCapacity = 8;

        [SerializeField]
        private int _logMessageCapacity = 64;

        [SerializeField]
        private KitDiagnostics _diagnostics = KitDiagnostics.None;

        /// <summary>
        /// Checks the values of the asset and makes a copy of them that does not change.
        /// </summary>
        /// <param name="configuration">The checked values, or null when a value is not valid.</param>
        /// <param name="problem">Fixed text that names the first value
        /// that is not valid, or null when every value is valid.</param>
        /// <returns>True when every value is valid.</returns>
        /// <remarks>
        /// Flags of <see cref="KitFeatures"/> and <see cref="KitDiagnostics"/>
        /// that the PlayFab adapter does not know are dropped.
        /// </remarks>
        public bool TryCreateConfiguration(out KitConfiguration configuration, out string problem)
        {
            configuration = null;
            problem = FindProblem();
            if (problem != null)
            {
                return false;
            }

            configuration = new KitConfiguration(
                _titleId,
                _logLevel,
                _enabledFeatures & KnownFeatures,
                new KitPoolSizes(_operationCapacity, _listenerCapacity, _logMessageCapacity),
                _diagnostics & KnownDiagnostics);
            return true;
        }

        private static bool IsTitleId(string text)
        {
            if (text == null || text.Length == 0 || text.Length > MaxTitleIdLength)
            {
                return false;
            }

            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                bool isAsciiLetterOrDigit = (character >= '0' && character <= '9')
                    || (character >= 'A' && character <= 'Z')
                    || (character >= 'a' && character <= 'z');
                if (!isAsciiLetterOrDigit)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsPoolSize(int size) => size >= 1 && size <= SlotAllocator.MaxCapacity;

        private string FindProblem()
        {
            if (!IsTitleId(_titleId))
            {
                return TitleIdProblem;
            }

            if (_logLevel < LogLevel.Off || _logLevel > LogLevel.Verbose)
            {
                return LogLevelProblem;
            }

            if (!IsPoolSize(_operationCapacity) || !IsPoolSize(_listenerCapacity) || !IsPoolSize(_logMessageCapacity))
            {
                return PoolSizeProblem;
            }

            return null;
        }
    }
}
