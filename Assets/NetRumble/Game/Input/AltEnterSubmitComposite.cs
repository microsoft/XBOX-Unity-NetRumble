#nullable enable

using System;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.Scripting;

namespace NetRumble.Game.Input
{
    [Preserve]
    public sealed class AltEnterSubmitComposite : InputBindingComposite<float>
    {
        internal const string BindingName = "AltEnterSubmit";

        [InputControl(layout = "Button")]
        public int enter;

        [InputControl(layout = "Button")]
        public int keypadEnter;

        [InputControl(layout = "Button")]
        public int alt;

        private bool _enterSuppressed;
        private bool _keypadEnterSuppressed;
        private double _enterPressTime;
        private double _keypadEnterPressTime;

        public override float ReadValue(ref InputBindingCompositeContext context)
        {
            var enterValue = ReadButton(ref context, enter, alt, ref _enterSuppressed, ref _enterPressTime);
            var keypadEnterValue =
                ReadButton(ref context, keypadEnter, alt, ref _keypadEnterSuppressed, ref _keypadEnterPressTime);
            return enterValue > keypadEnterValue ? enterValue : keypadEnterValue;
        }

        private static float ReadButton(
            ref InputBindingCompositeContext context,
            int button,
            int alt,
            ref bool suppressed,
            ref double suppressedPressTime)
        {
            if (!context.ReadValueAsButton(button))
            {
                suppressed = false;
                suppressedPressTime = -1d;
                return 0f;
            }

            var pressTime = context.GetPressTime(button);

            if (context.ReadValueAsButton(alt))
            {
                suppressed = true;
                suppressedPressTime = pressTime;
            }
            else if (suppressed && pressTime >= 0d && pressTime != suppressedPressTime)
            {
                suppressed = false;
                suppressedPressTime = -1d;
            }

            return suppressed ? 0f : context.ReadValue<float>(button);
        }

        public override float EvaluateMagnitude(ref InputBindingCompositeContext context)
            => ReadValue(ref context);

        internal static void Register()
        {
            var registeredType = InputSystem.TryGetBindingComposite(BindingName);
            if (registeredType == null)
            {
                InputSystem.RegisterBindingComposite<AltEnterSubmitComposite>(BindingName);
                return;
            }

            if (registeredType != typeof(AltEnterSubmitComposite))
            {
                throw new InvalidOperationException("The AltEnterSubmit binding name is registered to another type.");
            }
        }
    }
}
