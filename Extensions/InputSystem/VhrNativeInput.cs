#if ENABLE_INPUT_SYSTEM && VHR_INPUT_PACKAGE && (!UNITY_WEBGL || UNITY_EDITOR)
using UnityEngine;
using UnityEngine.InputSystem;

namespace VhrGames.Sdk
{
    internal static class VhrNativeInput
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            VhrInput.Keyboard = KeyHeld;
            VhrInput.Gamepad = PadHeld;
        }

        private static bool KeyHeld(KeyCode code)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            if (code >= KeyCode.A && code <= KeyCode.Z)
                return keyboard[(Key)((int)Key.A + (int)code - (int)KeyCode.A)].isPressed;
            if (code >= KeyCode.Alpha0 && code <= KeyCode.Alpha9)
                return keyboard[code == KeyCode.Alpha0 ? Key.Digit0 : (Key)((int)Key.Digit1 + (int)code - (int)KeyCode.Alpha1)].isPressed;
            return code switch {
                KeyCode.LeftArrow => keyboard.leftArrowKey.isPressed,
                KeyCode.RightArrow => keyboard.rightArrowKey.isPressed,
                KeyCode.UpArrow => keyboard.upArrowKey.isPressed,
                KeyCode.DownArrow => keyboard.downArrowKey.isPressed,
                KeyCode.Space => keyboard.spaceKey.isPressed,
                KeyCode.Return => keyboard.enterKey.isPressed,
                KeyCode.Escape => keyboard.escapeKey.isPressed,
                KeyCode.LeftShift => keyboard.leftShiftKey.isPressed,
                KeyCode.RightShift => keyboard.rightShiftKey.isPressed,
                _ => false
            };
        }

        private static bool PadHeld(int button)
        {
            var p = Gamepad.current;
            if (p == null) return false;
            return button switch {
                0 => p.buttonSouth.isPressed, 1 => p.buttonEast.isPressed,
                2 => p.buttonWest.isPressed, 3 => p.buttonNorth.isPressed,
                4 => p.leftShoulder.isPressed, 5 => p.rightShoulder.isPressed,
                6 => p.leftTrigger.isPressed, 7 => p.rightTrigger.isPressed,
                8 => p.selectButton.isPressed, 9 => p.startButton.isPressed,
                10 => p.leftStickButton.isPressed, 11 => p.rightStickButton.isPressed,
                12 => p.dpad.up.isPressed || p.leftStick.up.isPressed,
                13 => p.dpad.down.isPressed || p.leftStick.down.isPressed,
                14 => p.dpad.left.isPressed || p.leftStick.left.isPressed,
                15 => p.dpad.right.isPressed || p.leftStick.right.isPressed,
                _ => false
            };
        }
    }
}
#endif
