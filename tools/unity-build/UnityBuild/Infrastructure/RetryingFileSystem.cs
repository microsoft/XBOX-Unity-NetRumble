using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace UnityBuild.Infrastructure;

/// <summary>
/// File system steps that another program can block for a moment. On Windows, antivirus scanners and the search indexer
/// open files right after a program writes them. While they hold a file, Windows refuses to rename or delete the file
/// or a folder that contains it. Each step here waits and tries again a few times before it gives up.
/// </summary>
internal sealed class RetryingFileSystem
{
    // The waits between attempts, in one place. A step runs once more than there are waits.
    private static readonly TimeSpan[] Waits =
    {
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(1600),
        TimeSpan.FromMilliseconds(3200),
        TimeSpan.FromMilliseconds(6400),
    };

    private readonly TextWriter _log;

    public RetryingFileSystem(TextWriter log)
    {
        _log = log;
    }

    private static int MaxAttempts => Waits.Length + 1;

    /// <summary>Deletes a folder and everything in it. A folder that does not exist counts as deleted.</summary>
    public void DeleteDirectoryIfPresent(OutputPath directory)
    {
        Run($"delete the folder {directory}", () =>
        {
            try
            {
                Directory.Delete(directory.FullPath, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // Nothing to delete.
            }
        });
    }

    public void CreateDirectory(OutputPath directory)
    {
        Run($"create the folder {directory}", () => Directory.CreateDirectory(directory.FullPath));
    }

    public void MoveDirectory(OutputPath source, OutputPath destination)
    {
        Run($"rename the folder {source} to {destination}", () => Directory.Move(source.FullPath, destination.FullPath));
    }

    /// <summary>Moves a file and replaces the destination file if it exists.</summary>
    public void ReplaceFile(OutputPath source, OutputPath destination)
    {
        Run($"rename the file {source} to {destination}", () => File.Move(source.FullPath, destination.FullPath, overwrite: true));
    }

    public void DeleteFile(OutputPath path)
    {
        Run($"delete the file {path}", () => File.Delete(path.FullPath));
    }

    private void Run(string step, Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (IsBlocked(e) && attempt < MaxAttempts)
            {
                TimeSpan wait = Waits[attempt - 1];
                _log.WriteLine($"Could not {step} (attempt {attempt} of {MaxAttempts}): {e.Message} Trying again in {Seconds(wait)} s.");
                Thread.Sleep(wait);
            }
            catch (Exception e) when (IsBlocked(e))
            {
                throw new BuildConfigurationException(
                    $"Could not {step} after {MaxAttempts} attempts in {Seconds(TotalWait())} s. Last error: {e.Message} " +
                    "Another program, such as an antivirus scanner or the Windows Search indexer, may still hold a file there. Run the build again.",
                    e);
            }
        }
    }

    // Access and sharing errors can clear when the other program lets go. A missing path or a path that is too long cannot.
    private static bool IsBlocked(Exception e)
    {
        return e is UnauthorizedAccessException
            || (e is IOException and not (FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or PathTooLongException));
    }

    private static TimeSpan TotalWait()
    {
        TimeSpan total = TimeSpan.Zero;
        foreach (TimeSpan wait in Waits)
        {
            total += wait;
        }
        return total;
    }

    private static string Seconds(TimeSpan time)
    {
        return time.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
