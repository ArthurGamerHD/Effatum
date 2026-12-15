using System;
using BuildersToolkit.Client.Tools;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.Utils;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// Whether the toolkit's slot is the selected one, and its activation blink. Pressing the slot's key selects it
    /// and blinks it, as a vanilla slot does when activated; selecting anything on the vanilla toolbar deselects it.
    /// The key is also vanilla's SLOT0 (unequip), so selecting our slot puts the hand tool away on its own.
    /// Holding Alt while selected opens the tool picker: the mouse wheel moves its highlight, releasing Alt picks it.
    /// Ctrl+Alt opens the menu with the slot not selected, for its settings alone; Ctrl may then be let go.
    /// </summary>
    public sealed class ToolbarSlotSelection
    {
        /// <summary>The key left of "1": ` on US layouts, ' on ABNT2.</summary>
        public const MyKeys SLOT_KEY = MyKeys.OemTilde;

        // MyGuiGridItem.MILISSECONDS_TO_BLINK.
        const double BLINK_MS = 400.0;

        static readonly MyStringId[] VanillaSlotControls =
        {
            MyControlsSpace.SLOT1, MyControlsSpace.SLOT2, MyControlsSpace.SLOT3, MyControlsSpace.SLOT4,
            MyControlsSpace.SLOT5, MyControlsSpace.SLOT6, MyControlsSpace.SLOT7, MyControlsSpace.SLOT8,
            MyControlsSpace.SLOT9
        };

        readonly ToolRegistry _tools;
        DateTime _blinkStart = DateTime.MinValue;
        bool _vanillaWasActive;

        public ToolbarSlotSelection(ToolRegistry tools)
        {
            _tools = tools;
        }

        public bool IsSelected { get; private set; }

        /// <summary>The Alt menu is open: the settings and the cursor, with the tool picker unless <see cref="IsSettingsOnly"/>.</summary>
        public bool IsPickerOpen { get; private set; }

        /// <summary>Opened with Ctrl+Alt while the slot was not selected: no tool picker, as no tool would be picked.</summary>
        public bool IsSettingsOnly { get; private set; }

        public bool IsToolPickerOpen => IsPickerOpen && !IsSettingsOnly;

        public int PickerIndex { get; private set; }

        /// <summary>
        /// While the picker is open, the tool the slot shows: the current tool when it opened. The picker's rows hold
        /// every other tool in order, above the slot; nothing moves while it is open.
        /// </summary>
        public int PickerSlotIndex { get; private set; }

        int _pickerPosition;

        public bool IsBlinking => (DateTime.UtcNow - _blinkStart).TotalMilliseconds <= BLINK_MS;

        /// <summary>MyGuiGridItem.blinkingTransparency: (3 + cos(4 pi t / 400 ms)) / 4, three peaks over the blink.</summary>
        public float BlinkAlpha
        {
            get
            {
                double t = (DateTime.UtcNow - _blinkStart).TotalMilliseconds;
                if (t > BLINK_MS)
                    return 1f;
                return (float)((3.0 + Math.Cos(t * 4.0 * Math.PI / BLINK_MS)) / 4.0);
            }
        }

        public void HandleInput()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;

            bool vanillaActive = IsVanillaSelectionActive();
            if (input.IsNewKeyPressed(SLOT_KEY))
            {
                IsSelected = true;
                _blinkStart = DateTime.UtcNow;
                HudSounds.Click();
            }
            else if (input.IsNewGameControlPressed(MyControlsSpace.SLOT0))
            {
                // SLOT0 from another key (0) empties the hands, our slot included (our key is handled above); the
                // game's holster plays no click (MyToolbar.ActivateItemAtSlot, Unselect), a slot does.
                if (IsSelected || vanillaActive)
                    HudSounds.Click();
                IsSelected = false;
            }
            else if (IsSelected && (IsNewVanillaSlotPressed(input) || (vanillaActive && !_vanillaWasActive)))
            {
                // Only a change counts: the frame our key is pressed the hand tool may still be out until SLOT0 runs.
                IsSelected = false;
            }

            _vanillaWasActive = vanillaActive;
            HandlePicker(input);
        }

        void HandlePicker(VRage.ModAPI.IMyInput input)
        {
            bool alt = input.IsAnyAltKeyPressed() && _tools.Tools.Count > 0;
            if (alt && !IsPickerOpen && !IsSelected && input.IsAnyCtrlKeyPressed())
            {
                IsPickerOpen = true;
                IsSettingsOnly = true;
                return;
            }
            if (IsSettingsOnly)
            {
                if (!alt)
                {
                    IsPickerOpen = false;
                    IsSettingsOnly = false;
                }
                return;
            }

            bool altHeld = IsSelected && alt;
            if (altHeld && !IsPickerOpen)
            {
                IsPickerOpen = true;
                PickerSlotIndex = _tools.CurrentIndex;
                PickerIndex = PickerSlotIndex;
                _pickerPosition = _tools.Tools.Count - 1;
            }
            else if (!altHeld && IsPickerOpen)
            {
                IsPickerOpen = false;
                if (IsSelected && PickerIndex != _tools.CurrentIndex)
                {
                    _tools.Select(PickerIndex);
                    _blinkStart = DateTime.UtcNow;
                }
            }

            if (!IsPickerOpen)
                return;
            int wheel = input.DeltaMouseScrollWheelValue();
            if (wheel > 0)
                _pickerPosition = Math.Max(0, _pickerPosition - 1);
            else if (wheel < 0)
                _pickerPosition = Math.Min(_tools.Tools.Count - 1, _pickerPosition + 1);
            PickerIndex = ToolAt(_pickerPosition);
        }

        public int ToolAt(int position)
        {
            if (position >= _tools.Tools.Count - 1)
                return PickerSlotIndex;
            return position < PickerSlotIndex ? position : position + 1;
        }

        public void CancelPicker()
        {
            IsPickerOpen = false;
            IsSettingsOnly = false;
        }

        public void Clear()
        {
            IsSelected = false;
            IsPickerOpen = false;
            IsSettingsOnly = false;
            _blinkStart = DateTime.MinValue;
        }

        static bool IsNewVanillaSlotPressed(VRage.ModAPI.IMyInput input)
        {
            foreach (var control in VanillaSlotControls)
                if (input.IsNewGameControlPressed(control))
                    return true;
            return false;
        }

        static bool IsVanillaSelectionActive()
        {
            if (MyAPIGateway.CubeBuilder != null && MyAPIGateway.CubeBuilder.IsActivated)
                return true;
            var session = MyAPIGateway.Session;
            var character = session != null && session.ControlledObject != null
                ? session.ControlledObject.Entity as IMyCharacter
                : null;
            return character != null && character.EquippedTool != null;
        }
    }
}
