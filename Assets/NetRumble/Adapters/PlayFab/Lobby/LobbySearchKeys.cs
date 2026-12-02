using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // The rules of PlayFab's search property keys: string_keyN or number_keyN,
    // where N is 1 to the largest number of search properties (the GDK 260404 header
    // windows/include/playfab/multiplayer/PFLobby.h, lines 635-636). Only these keys are visible to a search.
    internal static class LobbySearchKeys
    {
        internal const int MaxSearchProperties = (int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxSearchPropertyCount;

        private const string StringPrefix = "string_key";
        private const string NumberPrefix = "number_key";

        // Keeps the parse of N far from an overflow. The real limit is MaxSearchProperties.
        private const int MaxDigits = 9;

        [HotPath]
        internal static bool IsSearchKey(string key) => IsStringKey(key) || IsNumberKey(key);

        [HotPath]
        internal static bool IsStringKey(string key) => HasForm(key, StringPrefix);

        [HotPath]
        internal static bool IsNumberKey(string key) => HasForm(key, NumberPrefix);

        [HotPath]
        private static bool HasForm(string key, string prefix)
        {
            if (key == null || key.Length <= prefix.Length || key.Length > prefix.Length + MaxDigits)
            {
                return false;
            }

            for (int index = 0; index < prefix.Length; index++)
            {
                if (key[index] != prefix[index])
                {
                    return false;
                }
            }

            if (key[prefix.Length] == '0')
            {
                return false;
            }

            int number = 0;
            for (int index = prefix.Length; index < key.Length; index++)
            {
                char character = key[index];
                if (character < '0' || character > '9')
                {
                    return false;
                }

                number = (number * 10) + (character - '0');
            }

            return number <= MaxSearchProperties;
        }
    }
}
