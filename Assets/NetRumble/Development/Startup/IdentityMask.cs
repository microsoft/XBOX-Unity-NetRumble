// DEVELOPMENT ONLY. --mask-identity: X characters for each name and identifying value.
#nullable enable

using NetRumble.Screens;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// DEVELOPMENT ONLY. The mask of <c>--mask-identity</c>: one X for each character of a name or an
    /// identifying value, so the layout keeps about the same width.
    /// </summary>
    internal sealed class IdentityMask : IIdentityMask
    {
        public bool LabelsPlayers => false;

        public string Show(string value, string xboxUserId) => new string('X', ScreenText.CharacterCount(value));

        public string ShowLocal(string name) => Show(name, string.Empty);
    }
}