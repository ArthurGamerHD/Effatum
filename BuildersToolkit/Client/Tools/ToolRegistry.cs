using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Keybinding;
using System;
using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Client.Networking;
using Sandbox.Game.SessionComponents;
using Sandbox.ModAPI;
using VRage.Input;
using VRage.Utils;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// The tools of the toolkit's toolbar slot, in picker order. The current tool is active while the slot is
    /// selected; each activation gets a new <see cref="SelectionContext"/>, disposed when the tool stops being active.
    /// The <see cref="Clipboard"/> (Ctrl+C, Ctrl+V, Delete) works on that selection whatever the tool, and takes the
    /// input from the tool while it pastes.
    /// </summary>
    public sealed class ToolRegistry
    {
        readonly List<ToolRegistration> _tools = new List<ToolRegistration>();
        readonly Clipboard _clipboard = new Clipboard();
        ToolRegistration _active;
        SelectionContext _selection;
        bool _slotSelected;
        bool _suspended;

        public IReadOnlyList<ToolRegistration> Tools => _tools;

        public int CurrentIndex { get; private set; }

        public ToolRegistration Current => _tools.Count > 0 ? _tools[CurrentIndex] : null;

        public ToolRegistration Active => _active;

        public SelectionContext Selection => _selection;

        public Clipboard Clipboard => _clipboard;

        /// <param name="description">What the tool does, shown at the top of its panel.</param>
        public ToolRegistration Register(string name, string icon, string description, IInGameTool handler)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("A tool needs a name.", "name");
            if (handler == null)
                throw new ArgumentNullException("handler");
            var registration = new ToolRegistration(name, icon, description, handler);
            _tools.Add(registration);
            return registration;
        }

        public void Select(int index)
        {
            if (index < 0 || index >= _tools.Count || index == CurrentIndex)
                return;
            CurrentIndex = index;
            Refresh();
        }

        public void SetSlotSelected(bool selected)
        {
            if (_slotSelected == selected)
                return;
            _slotSelected = selected;
            Refresh();
        }

        /// <summary>
        /// While the full-screen editor is open, which runs its own jobs: the current tool is deselected, dropping what
        /// it had pending (a Move being placed, a paste, a half-made selection), and comes back fresh after.
        /// </summary>
        public void SetSuspended(bool suspended)
        {
            if (_suspended == suspended)
                return;
            _suspended = suspended;
            Refresh();
        }

        public void HandleInput()
        {
            if (_active == null)
                return;
            bool taken = false;
            Run(_active, "clipboard input", () => taken = _clipboard.HandleInput(_selection));
            if (taken)
                return;
            Run(_active, "selection input", _selection.HandleInput);
            Run(_active, "HandleInput", _active.Handler.HandleInput);
        }

        public void Draw()
        {
            if (_active == null)
                return;
            Run(_active, "selection draw", _selection.Draw);
            Run(_active, "symmetry planes", () => SymmetryPlanes.Draw(_selection.Grid ?? _selection.AimGrid));
            Run(_active, "Draw", _active.Handler.Draw);
            Run(_active, "clipboard draw", _clipboard.Draw);
        }

        public void GetHints(List<ToolHint> hints)
        {
            hints.Clear();
            if (_active == null)
                return;
            if (_clipboard.IsPasting)
                _clipboard.GetHints(_selection, false, hints);
            else
            {
                Run(_active, "GetHints", () => _active.Handler.GetHints(hints));
                _clipboard.GetHints(_selection, _active.Handler is EraseTool, hints);
            }
            if (JobClient.UndoCount > 0)
                Keybinds.Global.Undo.AddHint(hints, "Undo");
            if (JobClient.RedoCount > 0)
                Keybinds.Global.Redo.AddHint(hints, "Redo");
        }

        public void Shutdown()
        {
            _slotSelected = false;
            Refresh();
            _clipboard.Dispose();
        }

        void Refresh()
        {
            ToolRegistration wanted = _slotSelected && !_suspended ? Current : null;
            if (wanted == _active)
                return;
            _clipboard.SetSlotActive(wanted != null);
            if (_active != null)
            {
                Run(_active, "OnDeselected", _active.Handler.OnDeselected);
                _selection.Dispose();
                _selection = null;
            }

            _active = wanted;
            if (_active != null)
            {
                var selection = _selection = new SelectionContext();
                Run(_active, "OnSelected", () => _active.Handler.OnSelected(selection));
            }
        }

        // A failing tool is logged instead of taking the session down with it.
        static void Run(ToolRegistration tool, string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: tool '" + tool.Name + "' failed in " + what + ": " + e);
            }
        }
    }
}
