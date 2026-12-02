namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Says who runs the pump of a <see cref="KitRuntime"/> each frame.
    /// </summary>
    public enum KitPumpMode
    {
        /// <summary>
        /// The PlayFab adapter adds its pump to Unity's player loop, as the first system of the EarlyUpdate stage.
        /// The pump runs once a frame, before Netcode for GameObjects reads its transport.
        /// </summary>
        PlayerLoop = 0,

        /// <summary>
        /// The game calls <see cref="KitRuntime.Pump"/> itself, once a frame, on the main thread.
        /// </summary>
        Manual = 1,
    }
}
