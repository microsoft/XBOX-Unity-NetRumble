using System;
using System.Globalization;

namespace UnityBuild.Versioning;

/// <summary>
/// A Semantic Versioning 2.0 version. <see cref="TryParse"/> with <c>allowPartial</c> also accepts "1" and "1.3",
/// as Unity version define expressions do ("1.3" means 1.3.0).
/// </summary>
internal readonly struct SemVersion : IComparable<SemVersion>, IEquatable<SemVersion>
{
    private SemVersion(int major, int minor, int patch, string prerelease, string text)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Text = text;
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    public string Prerelease { get; }

    /// <summary>The text that the version was parsed from.</summary>
    public string Text { get; }

    public static bool TryParse(string? text, bool allowPartial, out SemVersion version)
    {
        version = default;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        string core = text;
        int plus = core.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            // Build metadata does not affect order, but a version also names a cache file, so it must be well formed.
            if (!AreValidIdentifiers(core[(plus + 1)..]))
            {
                return false;
            }
            core = core[..plus];
        }
        string prerelease = string.Empty;
        int dash = core.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            prerelease = core[(dash + 1)..];
            core = core[..dash];
            if (!AreValidIdentifiers(prerelease))
            {
                return false;
            }
        }
        string[] parts = core.Split('.');
        if (parts.Length > 3 || (!allowPartial && parts.Length != 3))
        {
            return false;
        }
        var numbers = new int[3];
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }
        version = new SemVersion(numbers[0], numbers[1], numbers[2], prerelease, text);
        return true;
    }

    public int CompareTo(SemVersion other)
    {
        int result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }
        if (result == 0)
        {
            result = Patch.CompareTo(other.Patch);
        }
        return result != 0 ? result : ComparePrerelease(Prerelease, other.Prerelease);
    }

    public bool Equals(SemVersion other)
    {
        return CompareTo(other) == 0;
    }

    public override bool Equals(object? obj)
    {
        return obj is SemVersion other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Major, Minor, Patch, Prerelease);
    }

    public override string ToString()
    {
        return Text;
    }

    public static bool operator <(SemVersion left, SemVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(SemVersion left, SemVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(SemVersion left, SemVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SemVersion left, SemVersion right) => left.CompareTo(right) >= 0;

    public static bool operator ==(SemVersion left, SemVersion right) => left.Equals(right);

    public static bool operator !=(SemVersion left, SemVersion right) => !left.Equals(right);

    /// <summary>Semantic Versioning 2.0 prerelease and build identifiers: dot-separated, not empty, ASCII letters, digits and '-'.</summary>
    private static bool AreValidIdentifiers(string identifiers)
    {
        foreach (string identifier in identifiers.Split('.'))
        {
            if (identifier.Length == 0)
            {
                return false;
            }
            foreach (char c in identifier)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c != '-')
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static int ComparePrerelease(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            // A version without a prerelease label ranks above any prerelease of the same core version.
            return (left.Length == 0).CompareTo(right.Length == 0);
        }
        string[] a = left.Split('.');
        string[] b = right.Split('.');
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            bool aNumeric = int.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out int aNumber);
            bool bNumeric = int.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out int bNumber);
            int result = (aNumeric, bNumeric) switch
            {
                (true, true) => aNumber.CompareTo(bNumber),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(a[i], b[i]),
            };
            if (result != 0)
            {
                return result;
            }
        }
        return a.Length.CompareTo(b.Length);
    }
}
