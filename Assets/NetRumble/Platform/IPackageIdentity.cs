#nullable enable

namespace NetRumble.Platform
{
    public enum PackageIdentityState : byte
    {
        NotApplicable,
        Unavailable,
        Present,
        Missing,
    }

    public interface IPackageIdentity
    {
        PackageIdentityState State { get; }
    }
}
