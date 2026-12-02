using System.Collections.Generic;

namespace IlScan.Analysis;

/// <summary>Allocation categories reported by the scanner, in report order.</summary>
public static class AllocationCategory
{
    public const string Array = "array";
    public const string Object = "object";
    public const string Delegate = "delegate";
    public const string Closure = "closure";
    public const string Boxing = "boxing";
    public const string BoxingGeneric = "boxing-generic";
    public const string CallAllocates = "call-allocates";
    public const string InterfaceEnumerator = "interface-enumerator";
    public const string GcHandle = "gchandle";

    public static readonly IReadOnlyList<string> All =
    [
        Array, Object, Delegate, Closure, Boxing, BoxingGeneric, CallAllocates, InterfaceEnumerator, GcHandle,
    ];
}

/// <summary>Why a site allocates at most once.</summary>
public static class OnceReason
{
    public const string None = "";
    public const string LambdaCache = "lambda-cache";
    public const string StaticConstructor = "static-constructor";
}
