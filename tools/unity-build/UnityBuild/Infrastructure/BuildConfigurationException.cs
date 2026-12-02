using System;

namespace UnityBuild.Infrastructure;

/// <summary>
/// A problem in the inputs or in the environment that stops the build, such as a bad manifest, a missing Unity install,
/// a failed download, or a file that another program holds. It maps to <see cref="ExitCodes.ConfigurationError"/>.
/// </summary>
internal sealed class BuildConfigurationException : Exception
{
    public BuildConfigurationException(string message)
        : base(message)
    {
    }

    public BuildConfigurationException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
