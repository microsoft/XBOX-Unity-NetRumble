#nullable enable

using System;

namespace NetRumble.Core
{
    public readonly struct GameplayEventDropRule
    {
        public const decimal MinimumShare = 0m;
        public const decimal MaximumShare = 1m;

        public GameplayEventDropRule(decimal share)
        {
            if (share < MinimumShare || share > MaximumShare)
            {
                throw new ArgumentOutOfRangeException(nameof(share));
            }

            Share = share;
            IsEnabled = true;
        }

        public decimal Share { get; }

        public bool IsEnabled { get; }

        public bool ShouldDrop(int messageNumber)
            => IsEnabled
                && messageNumber > 0
                && decimal.Floor(messageNumber * Share) > decimal.Floor((messageNumber - 1) * Share);
    }
}
