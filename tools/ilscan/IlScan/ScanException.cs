using System;

namespace IlScan;

/// <summary>An expected failure (bad input, unresolvable metadata) that must stop the scan with a clear message.</summary>
public sealed class ScanException : Exception
{
    public ScanException(string message)
        : base(message)
    {
    }
}
