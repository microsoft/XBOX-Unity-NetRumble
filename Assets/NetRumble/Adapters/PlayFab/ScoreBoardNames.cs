using System;
using NetRumble.Adapters.PlayFab.Leaderboards;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;

namespace NetRumble.Adapters.PlayFab
{
    internal static class ScoreBoardNames
    {
        internal const string Prefix = "GlobalScore_";

        private const char Replacement = '_';

        internal static string ForSandbox(string sandboxId)
        {
            if (string.IsNullOrEmpty(sandboxId))
            {
                throw new ArgumentException("The sandbox ID must not be empty.", nameof(sandboxId));
            }

            int kept = Math.Min(sandboxId.Length, PlayerLeaderboards.MaxLeaderboardNameLength - Prefix.Length);
            Span<char> name = stackalloc char[Prefix.Length + kept];
            Prefix.AsSpan().CopyTo(name);

            for (int index = 0; index < kept; index++)
            {
                char character = sandboxId[index];
                name[Prefix.Length + index] = IsAsciiLetterOrDigit(character) ? character : Replacement;
            }

            return name.ToString();
        }

        internal static KitResult ForSession(PlayerSignIn signIn, out string boardName)
        {
            boardName = null;
            KitResult read = signIn.ReadSandboxId(out string sandboxId);

            if (read.Succeeded)
            {
                boardName = ForSandbox(sandboxId);
            }

            return read;
        }

        private static bool IsAsciiLetterOrDigit(char character)
            => (character >= 'A' && character <= 'Z')
                || (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9');
    }
}
