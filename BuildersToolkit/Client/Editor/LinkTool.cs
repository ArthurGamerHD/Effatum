using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Keybinding;

namespace BuildersToolkit.Client.Editor
{
    sealed class LinkTool : IEditorTool
    {
        readonly LinkPicker _picker;

        public LinkTool(Action holdCamera, Action releaseCamera)
        {
            _picker = new LinkPicker(holdCamera, releaseCamera);
            Settings = new IToolSettings[] { new LinkSettings(this) };
        }

        public string Name => "Link";

        public string Icon => "BuildersToolkit_Link";

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status => "Click a part, then the one it joins";

        public string Description => "Links mechanical parts: click a rotor, hinge, suspension or piston (its base, its " +
                                     "head or a wheel) or a connector, on any grid, then the part it should join: a head " +
                                     "for a base, a base for a head, or another connector. The grid free to move is " +
                                     "brought to the other one; parts already joined elsewhere are detached first. " +
                                     "Allow loops links parts already joined another way, moving " +
                                     "the rotors, hinges and pistons between until they meet; Force link skips every " +
                                     "check and leaves a head on the base it already has, so it hangs from both. Undo parts them and puts the grids back.";

        public void HandleInput(EditorAim aim, bool free)
        {
            _picker.Validate();
            if (free && Keybinds.Editor.UseTool.IsNewPressed())
                _picker.Click(aim.AnyBlock, LinkSettings.IsForced, LinkSettings.AreLoopsAllowed);
        }

        public void Draw(EditorAim aim)
        {
            _picker.Draw(aim.AnyBlock);
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
            _picker.Clear();
        }
    }
}
