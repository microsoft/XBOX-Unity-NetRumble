namespace UnityBuild.Infrastructure;

/// <summary>The process exit codes. The README documents the same values.</summary>
internal static class ExitCodes
{
    /// <summary>Every assembly that the requested profiles must compile compiled with zero errors.</summary>
    public const int Success = 0;

    /// <summary>At least one assembly failed, or a PlayFab adapter assembly has a warning.</summary>
    public const int BuildFailed = 1;

    /// <summary>
    /// The tool could not build: bad arguments, a bad manifest, a package that cannot resolve, a missing Unity install,
    /// or an environment failure such as a failed download or a file that another program holds.
    /// </summary>
    public const int ConfigurationError = 2;
}
