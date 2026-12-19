using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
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
    /// Whether the toolkit's slot is the selected one, and its activation blink. Pressing the slot's key
    /// (<see cref="Keybinds.Toolbar.SelectSlot"/>, by default the one left of "1") selects it and blinks it, as a
    /// vanilla slot does when activated; selecting anything on the vanilla toolbar deselects it. Selecting it puts away
    /// what is in hand, as vanilla's SLOT0 does, whether or not the player left that key on SLOT0.
    /// Holding <see cref="Keybinds.Toolbar.ToolPicker"/> (Alt) while selected opens the tool picker: the mouse wheel
    /// moves its highlight, releasing it picks. <see cref="Keybinds.Toolbar.SettingsMenu"/> (Ctrl+Alt) opens the menu
    /// with the slot not selected, for its settings alone; Ctrl may then be let go.
    /// </summary>
    public sealed class ToolbarSlotSelection
    {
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
            if (Keybinds.Toolbar.SelectSlot.IsNewPressed())
                Select();
            else if (input.IsNewGameControlPressed(MyControlsSpace.SLOT0))
            {
                // SLOT0 from another key (0) empties the hands, our slot included (our key is handled above); the
                // game's holster plays no click (MyToolbar.ActivateItemAtSlot, Unselect), a slot does.
                if (IsSelected || vanillaActive)
                    AudioHelper.Play(AudioHelper.HudClick);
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
            if (_tools.Tools.Count == 0)
            {
                CancelPicker();
                return;
            }
            if (!IsPickerOpen && !IsSelected && Keybinds.Toolbar.SettingsMenu.IsHeld())
            {
                IsPickerOpen = true;
                IsSettingsOnly = true;
                return;
            }
            if (IsSettingsOnly)
            {
                // Held loosely, the settings stay open as the menu's chord is let go down to the picker's.
                if (!Keybinds.Toolbar.SettingsMenu.IsHeld(false) && !Keybinds.Toolbar.ToolPicker.IsHeld(false))
                {
                    IsPickerOpen = false;
                    IsSettingsOnly = false;
                }
                return;
            }

            bool pickerHeld = IsSelected && (IsPickerOpen
                ? Keybinds.Toolbar.ToolPicker.IsHeld(false)
                : Keybinds.Toolbar.ToolPicker.IsHeld());
            if (pickerHeld && !IsPickerOpen)
            {
                IsPickerOpen = true;
                PickerSlotIndex = _tools.CurrentIndex;
                PickerIndex = PickerSlotIndex;
                _pickerPosition = _tools.Tools.Count - 1;
            }
            else if (!pickerHeld && IsPickerOpen)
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
            int wheel = WheelInput.Delta(input);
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

        /// <summary>Selects the slot as its key does: puts away what is in hand, blinks and clicks.</summary>
        public void Select()
        {
            Holster();
            IsSelected = true;
            _blinkStart = DateTime.UtcNow;
            AudioHelper.Play(AudioHelper.HudClick);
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

        // The game's SLOT0, which the player may have moved off our key: MyToolbar.Unselect puts away the block or
        // hand tool (SwitchToWeapon(null)). Mods cannot reach the holster slot, but activating an empty slot of the
        // page runs the same Unselect (MyToolbar.ActivateItemAtIndex). With the page full, only the block placer can
        // be put away.
        internal static void Holster()
        {
            var toolbar = ToolbarPages.Current;
            if (toolbar != null)
            {
                int first = ToolbarPages.CurrentPage * toolbar.SlotCount;
                for (int slot = 0; slot < toolbar.SlotCount; slot++)
                {
                    MyToolbarItemInfo item;
                    if (toolbar.TryGetItem(first + slot, out item))
                        continue;
                    MyVisualScriptLogicProvider.SwitchToolbarToSlotLocal(slot);
                    break;
                }
            }
            if (MyAPIGateway.CubeBuilder != null && MyAPIGateway.CubeBuilder.IsActivated)
                MyAPIGateway.CubeBuilder.Deactivate();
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
