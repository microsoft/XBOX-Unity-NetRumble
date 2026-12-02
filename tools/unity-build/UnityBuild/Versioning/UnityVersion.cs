using System;
using System.Globalization;
using UnityBuild.Infrastructure;

namespace UnityBuild.Versioning;

internal enum UnityReleaseType
{
    Alpha,
    Beta,
    Public,
    China,
    Patch,
    Experimental,
}

/// <summary>
/// A Unity Editor version such as 6000.3.25f1. Parsing follows UnityEditor.Scripting.ScriptCompilation.UnityVersionParser:
/// missing parts default to 0, a missing release type defaults to "f", and an "x" release has no increment.
/// Ordering follows the Unity Manual: a &lt; b &lt; f = c &lt; p &lt; x.
/// </summary>
internal readonly record struct UnityVersion(int Major, int Minor, int Revision, UnityReleaseType ReleaseType, int Increment)
    : IComparable<UnityVersion>
{
    public static UnityVersion Parse(string text, string source)
    {
        if (!TryParse(text, out UnityVersion version))
        {
            throw new BuildConfigurationException($"{source}: '{text}' is not a valid Unity version.");
        }
        return version;
    }

    public static bool TryParse(string text, out UnityVersion version)
    {
        version = default;
        int position = 0;
        if (!TryReadNumber(text, ref position, out int major))
        {
            return false;
        }
        int minor = 0;
        int revision = 0;
        int increment = 0;
        UnityReleaseType releaseType = UnityReleaseType.Public;
        if (position < text.Length)
        {
            if (!TrySkipDot(text, ref position) || !TryReadNumber(text, ref position, out minor))
            {
                return false;
            }
        }
        if (position < text.Length)
        {
            if (!TrySkipDot(text, ref position) || !TryReadNumber(text, ref position, out revision))
            {
                return false;
            }
        }
        if (position < text.Length)
        {
            if (!TryReadReleaseType(text[position], out releaseType))
            {
                return false;
            }
            position++;
            if (position < text.Length && releaseType != UnityReleaseType.Experimental && !TryReadNumber(text, ref position, out increment))
            {
                return false;
            }
        }
        if (position != text.Length)
        {
            return false;
        }
        version = new UnityVersion(major, minor, revision, releaseType, increment);
        return true;
    }

    public int CompareTo(UnityVersion other)
    {
        int result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }
        if (result == 0)
        {
            result = Revision.CompareTo(other.Revision);
        }
        if (result == 0)
        {
            result = Rank(ReleaseType).CompareTo(Rank(other.ReleaseType));
        }
        if (result == 0)
        {
            result = Increment.CompareTo(other.Increment);
        }
        return result;
    }

    public override string ToString()
    {
        string letter = ReleaseType switch
        {
            UnityReleaseType.Alpha => "a",
            UnityReleaseType.Beta => "b",
            UnityReleaseType.Public => "f",
            UnityReleaseType.China => "c",
            UnityReleaseType.Patch => "p",
            _ => "x",
        };
        string increment = ReleaseType == UnityReleaseType.Experimental ? string.Empty : Increment.ToString(CultureInfo.InvariantCulture);
        return $"{Major}.{Minor}.{Revision}{letter}{increment}";
    }

    private static int Rank(UnityReleaseType type)
    {
        return type switch
        {
            UnityReleaseType.Alpha => 0,
            UnityReleaseType.Beta => 1,
            UnityReleaseType.Public or UnityReleaseType.China => 2,
            UnityReleaseType.Patch => 3,
            _ => 4,
        };
    }

    private static bool TryReadReleaseType(char letter, out UnityReleaseType type)
    {
        switch (letter)
        {
            case 'a':
                type = UnityReleaseType.Alpha;
                return true;
            case 'b':
                type = UnityReleaseType.Beta;
                return true;
            case 'f':
                type = UnityReleaseType.Public;
                return true;
            case 'c':
                type = UnityReleaseType.China;
                return true;
            case 'p':
                type = UnityReleaseType.Patch;
                return true;
            case 'x':
                type = UnityReleaseType.Experimental;
                return true;
            default:
                type = UnityReleaseType.Public;
                return false;
        }
    }

    private static bool TrySkipDot(string text, ref int position)
    {
        if (text[position] != '.')
        {
            return false;
        }
        position++;
        return true;
    }

    private static bool TryReadNumber(string text, ref int position, out int value)
    {
        int start = position;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            position++;
        }
        return int.TryParse(text.AsSpan(start, position - start), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
