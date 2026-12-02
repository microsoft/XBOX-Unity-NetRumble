// What the XBOX saves tell the start-up: the end of each folder setup, read and write. Never a path or a save's data.
#nullable enable

using NetRumble.Platform.Storage;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>How one preparation of the save folder ended.</summary>
    public enum SaveFolderOutcome : byte
    {
        /// <summary>The folder is ready, and the saves are bound to the player.</summary>
        Ready = 1,

        /// <summary>The folder did not open. <see cref="SaveFolderEnd.Problem"/> says where.</summary>
        Failed = 2,

        /// <summary>
        /// A release, a sign-out or the end of the game stopped the preparation,
        /// or the XBOX user left while the GDK worked.
        /// </summary>
        Abandoned = 3,
    }

    /// <summary>The step where a preparation of the save folder failed.</summary>
    public enum SaveFolderProblem : byte
    {
        /// <summary>No step failed.</summary>
        None = 0,

        /// <summary>The Gaming Runtime does not run.</summary>
        RuntimeNotRunning = 1,

        /// <summary>The game configuration names no SCID.</summary>
        NoScid = 2,

        /// <summary>The player of the saves is not the XBOX user who is signed in.</summary>
        NotXboxUser = 3,

        /// <summary>The XBOX user has no handle.</summary>
        NoUserHandle = 4,

        /// <summary><c>XUserDuplicateHandle</c> failed.</summary>
        DuplicateHandle = 5,

        /// <summary><c>XGameSaveFilesGetFolderWithUiAsync</c> failed.</summary>
        FolderCall = 6,

        /// <summary>The GDK gave no absolute folder.</summary>
        NoFolder = 7,

        /// <summary>The game's subfolder could not be made.</summary>
        Subfolder = 8,

        /// <summary>The build has no GDK support.</summary>
        NoGdkSupport = 9,
    }

    /// <summary>The end of one preparation of the save folder. It holds no path and no ID.</summary>
    public readonly struct SaveFolderEnd
    {
        internal SaveFolderEnd(SaveFolderOutcome outcome, SaveFolderProblem problem, int code, bool? godotFolderFound)
        {
            Outcome = outcome;
            Problem = problem;
            Code = code;
            GodotFolderFound = godotFolderFound;
        }

        /// <summary>How the preparation ended.</summary>
        public SaveFolderOutcome Outcome { get; }

        /// <summary>Where it failed, or None.</summary>
        public SaveFolderProblem Problem { get; }

        /// <summary>The HRESULT of the GDK call that failed, or 0.</summary>
        public int Code { get; }

        /// <summary>
        /// For a ready folder that this preparation opened: true when the folder holds Godot NetRumble's subfolder.
        /// Null when the preparation did not look, for example when the saves were bound already.
        /// </summary>
        public bool? GodotFolderFound { get; }
    }

    /// <summary>A read or a write of a save.</summary>
    public enum SaveAccess : byte
    {
        /// <summary>A read of a save.</summary>
        Read = 1,

        /// <summary>A write of a save.</summary>
        Write = 2,
    }

    /// <summary>The end of one read or write of a save: the save and its status, never its content.</summary>
    public readonly struct SaveFileEnd
    {
        internal SaveFileEnd(SaveAccess access, SaveFile file, SaveStatus status)
        {
            Access = access;
            File = file;
            Status = status;
        }

        /// <summary>A read or a write.</summary>
        public SaveAccess Access { get; }

        /// <summary>The save.</summary>
        public SaveFile File { get; }

        /// <summary>Its status.</summary>
        public SaveStatus Status { get; }
    }
}
