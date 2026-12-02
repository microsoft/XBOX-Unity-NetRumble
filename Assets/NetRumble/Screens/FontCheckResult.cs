// The counts of one run of the development check of the fonts.
#nullable enable

namespace NetRumble.Screens
{
    /// <summary>The counts of one run of the font check, for the start-up's outcome line.</summary>
    public readonly struct FontCheckResult
    {
        public FontCheckResult(int texts, int missingCharacters, int uncheckedTexts)
        {
            Texts = texts;
            MissingCharacters = missingCharacters;
            UncheckedTexts = uncheckedTexts;
        }

        /// <summary>The number of texts of the string table that the check read.</summary>
        public int Texts { get; }

        /// <summary>The number of different characters that no font has.</summary>
        public int MissingCharacters { get; }

        /// <summary>
        /// The number of texts that TextMeshPro could not check, because the font asset has no character table.
        /// </summary>
        public int UncheckedTexts { get; }

        /// <summary>True when every character has a glyph and every text was checked.</summary>
        public bool Passed => MissingCharacters == 0 && UncheckedTexts == 0;
    }
}
