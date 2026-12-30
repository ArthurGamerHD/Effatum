using System;
using System.Collections.Generic;
using System.IO;
using Adk.Utils;
using BuildersToolkit.Client.Dock.Model;
using BuildersToolkit.Client.ViewModel.Editor;
using Sandbox.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// The editor's dock layout: the player's own, saved in the mod's local storage after each change (a drop, a
    /// splitter or window let go, a tab shown, a window folded, closed or opened), or the default one (the tools on the
    /// left, the grid's windows on the right, the world between them and the selection's or placement's options
    /// floating over its top right corner).
    /// </summary>
    sealed class EditorLayout
    {
        const string FILE = "EditorLayout.xml";

        readonly EditorWindows _windows;
        readonly ViewportDock _viewport = new ViewportDock();
        bool _changed;

        public EditorLayout(EditorWindows windows)
        {
            _windows = windows;
            Factory = new DockFactory(new RootDock("editor"));
            if (!DockLayoutSerializer.Load(Factory, Read(), Tools(), _viewport))
                Reset();
            // Saved at once: closing the editor by unloading the world comes too late to write a file.
            Factory.LayoutChanged += () =>
            {
                _changed = true;
                Save();
            };
            foreach (Tool tool in Tools())
                ((EditorWindowViewModel)tool).Dock = Factory;
        }

        public DockFactory Factory { get; }

        /// <summary>Puts every window back where the default layout has it.</summary>
        public void Reset()
        {
            Default(Factory, _viewport, _windows.Tools, _windows.ToolSettings, _windows.SelectionOptions,
                _windows.PlacementOptions, _windows.Clipboard, _windows.ContextGrid, _windows.Fill, _windows.Environment,
                _windows.Operation);
        }

        /// <summary>Lays the windows out as the default layout has them (also the IDE preview's layout).</summary>
        public static void Default(DockFactory f, ViewportDock viewport, Tool toolsWindow, Tool toolSettings,
            Tool selectionOptions, Tool placementOptions, Tool clipboardWindow, Tool contextGrid, Tool fillWindow,
            Tool environmentWindow, Tool operationWindow)
        {
            ToolDock tools = f.CreateToolDock(toolsWindow);
            tools.Proportion = 0.4f;
            ToolDock settings = f.CreateToolDock(toolSettings);
            settings.Proportion = 0.6f;
            ProportionalDock left = f.CreateProportionalDock(DockOrientation.Vertical, tools, settings);
            left.Proportion = 0.16f;

            ToolDock clipboard = f.CreateToolDock(clipboardWindow);
            clipboard.Proportion = 0.3f;
            ToolDock grid = f.CreateToolDock(contextGrid);
            grid.Proportion = 0.15f;
            ToolDock fill = f.CreateToolDock(fillWindow);
            fill.Proportion = 0.2f;
            ToolDock environment = f.CreateToolDock(environmentWindow);
            environment.Proportion = 0.35f;
            ProportionalDock right = f.CreateProportionalDock(DockOrientation.Vertical, clipboard, grid, fill,
                environment);
            right.Proportion = 0.16f;

            viewport.Proportion = 0.68f;
            f.SetLayout(f.CreateProportionalDock(DockOrientation.Horizontal, left, viewport, right), new Tool[0]);
            // One window for both: the game has a selection's options or a placement's, never both, and the window
            // hides while it has neither.
            f.AddWindow(new DockWindow(f.CreateToolDock(selectionOptions, placementOptions))
            {
                X = 1290, Y = 8, Width = 300, Height = 250
            });
            // Hidden until an operation is picked in the Operations menu.
            f.AddWindow(new DockWindow(f.CreateToolDock(operationWindow))
            {
                X = 340, Y = 60, Width = 300, Height = 420
            });
        }

        /// <summary>Saves the layout if it changed since it was last saved.</summary>
        public void Save()
        {
            if (!_changed)
                return;
            _changed = false;
            try
            {
                using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FILE, typeof(EditorLayout)))
                    writer.Write(MyAPIGateway.Utilities.SerializeToXML(DockLayoutSerializer.Save(Factory)));
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: could not write " + FILE + ": " + e.Message);
            }
        }

        List<Tool> Tools()
        {
            return new List<Tool>
            {
                _windows.Tools, _windows.ToolSettings, _windows.SelectionOptions, _windows.PlacementOptions,
                _windows.Clipboard, _windows.ContextGrid, _windows.Fill, _windows.Environment, _windows.Operation
            };
        }

        static DockLayoutState Read()
        {
            try
            {
                if (!MyAPIGateway.Utilities.FileExistsInLocalStorage(FILE, typeof(EditorLayout)))
                    return null;
                string xml;
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(FILE, typeof(EditorLayout)))
                    xml = reader.ReadToEnd();
                return MyAPIGateway.Utilities.SerializeFromXML<DockLayoutState>(xml);
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: could not read " + FILE + ", using the default: " +
                                                   e.Message);
                return null;
            }
        }
    }
}
