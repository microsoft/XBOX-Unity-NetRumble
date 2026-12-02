#nullable enable

using UnityEngine.InputSystem;
using UnityEngine.Scripting;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// Gives a binding the raw value of its control: the value before the control's own
    /// processors, such as the dead zone that the Input System puts on each gamepad stick.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Godot reads a stick raw, and each Godot action brings its own dead zone. So the
    /// bindings that follow Godot's rules put this processor first. Godot's dead zone comes
    /// after it: from a second processor on the binding, or from the code that reads the
    /// action.
    /// </para>
    /// <para>
    /// It reads the control's current state, the same state that the value it replaces comes
    /// from. A key or a button has no processor of its own, so its value does not change.
    /// </para>
    /// <para>
    /// The Input System makes processors by reflection, so the class keeps its constructor in
    /// a stripped player build.
    /// </para>
    /// </remarks>
    [Preserve]
    internal sealed class RawValueProcessor : InputProcessor<float>
    {
        /// <summary>
        /// The name that bindings use for this processor. The name is global to the Input
        /// System, so it starts with the game's name.
        /// </summary>
        public const string Name = "NetRumbleRawValue";

        /// <summary>Makes the name known to the Input System. A second call changes nothing.</summary>
        public static void Register() => InputSystem.RegisterProcessor<RawValueProcessor>(Name);

        /// <summary>Returns the control's raw value, or the value as it is when no control gave it.</summary>
        public override float Process(float value, InputControl? control)
            => control is InputControl<float> axis ? axis.ReadUnprocessedValue() : value;
    }
}
