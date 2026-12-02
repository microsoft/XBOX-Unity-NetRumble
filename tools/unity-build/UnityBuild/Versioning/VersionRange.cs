using System;

namespace UnityBuild.Versioning;

/// <summary>
/// A Unity version define expression in interval notation, such as "[1.3,3.4.1]", "(,2.0)" or "6000.0.11f1".
/// The accepted forms follow UnityEditor.Scripting.ScriptCompilation.ExpressionTypeFactory:
/// "v" means x &gt;= v; "[v]" means x == v; "(v,)" means x &gt; v; "(,v]" and "(,v)" set only an upper bound;
/// "[a,b]", "[a,b)", "(a,b]" and "(a,b)" set both bounds. Every other form, such as "[v,)" or "(v)", is invalid.
/// An empty expression is not a range: the caller treats it as "the resource is present".
/// </summary>
internal sealed class VersionRange<T>
    where T : IComparable<T>
{
    private readonly T? _lower;
    private readonly T? _upper;
    private readonly bool _hasLower;
    private readonly bool _hasUpper;
    private readonly bool _lowerInclusive;
    private readonly bool _upperInclusive;

    private VersionRange(T? lower, bool hasLower, bool lowerInclusive, T? upper, bool hasUpper, bool upperInclusive)
    {
        _lower = lower;
        _hasLower = hasLower;
        _lowerInclusive = lowerInclusive;
        _upper = upper;
        _hasUpper = hasUpper;
        _upperInclusive = upperInclusive;
    }

    public delegate bool VersionParser(string text, out T version);

    /// <summary>Returns null when the expression is invalid.</summary>
    public static VersionRange<T>? TryParse(string expression, VersionParser parse)
    {
        if (expression.Length == 0 || expression.Contains(' ', StringComparison.Ordinal))
        {
            return null;
        }
        char first = expression[0];
        char last = expression[^1];
        bool bracketed = first is '[' or '(';
        if (!bracketed)
        {
            return parse(expression, out T single) ? new VersionRange<T>(single, true, true, default, false, false) : null;
        }
        if (expression.Length < 2 || last is not (']' or ')'))
        {
            return null;
        }
        string inner = expression[1..^1];
        int comma = inner.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            // Only "[v]" is valid without a comma. "(v)" is invalid.
            if (first == '[' && last == ']' && parse(inner, out T exact))
            {
                return new VersionRange<T>(exact, true, true, exact, true, true);
            }
            return null;
        }
        string leftText = inner[..comma];
        string rightText = inner[(comma + 1)..];
        bool hasLeft = leftText.Length > 0;
        bool hasRight = rightText.Length > 0;
        T? left = default;
        T? right = default;
        if ((hasLeft && !parse(leftText, out left)) || (hasRight && !parse(rightText, out right)))
        {
            return null;
        }
        if (hasLeft && hasRight)
        {
            return new VersionRange<T>(left, true, first == '[', right, true, last == ']');
        }
        if (hasLeft && first == '(' && last == ')')
        {
            return new VersionRange<T>(left, true, false, default, false, false);
        }
        if (hasRight && first == '(')
        {
            return new VersionRange<T>(default, false, false, right, true, last == ']');
        }
        return null;
    }

    public bool Contains(T version)
    {
        if (_hasLower)
        {
            int compare = version.CompareTo(_lower!);
            if (compare < 0 || (compare == 0 && !_lowerInclusive))
            {
                return false;
            }
        }
        if (_hasUpper)
        {
            int compare = version.CompareTo(_upper!);
            if (compare > 0 || (compare == 0 && !_upperInclusive))
            {
                return false;
            }
        }
        return true;
    }
}
