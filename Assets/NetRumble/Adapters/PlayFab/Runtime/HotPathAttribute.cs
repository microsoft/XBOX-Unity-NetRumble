using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Marks a method that runs every frame or in steady state.
    /// </summary>
    /// <remarks>
    /// The static allocation gate starts its scan at each marked method.
    /// The gate fails the build when a marked method can reach an allocation that its allow list does not permit.
    /// The attribute does nothing at run time.
    /// Mark the accessor of a property, not the property.
    /// Do not mark a method that runs only at setup or during warm-up.
    /// A marked method must have IL, so mark the managed caller of a native function, not the native declaration.
    /// A marked interface or abstract method stands for every implementation in the PlayFab adapter assemblies.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class HotPathAttribute : Attribute
    {
    }
}
