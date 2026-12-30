using System;
using Acrux.Controls;
using Acrux.Core;
using BuildersToolkit.Client.Dock.Model;
using BuildersToolkit.Client.Editor;
using BuildersToolkit.Client.View.Editor.Clipboard;
using BuildersToolkit.Client.View.Editor.ContextGrid;
using BuildersToolkit.Client.View.Editor.Environment;
using BuildersToolkit.Client.View.Editor.Fill;
using BuildersToolkit.Client.View.Editor.Operations;
using BuildersToolkit.Client.View.Editor.PlacementOptions;
using BuildersToolkit.Client.View.Editor.SelectionOptions;
using BuildersToolkit.Client.View.Editor.Tools;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor;
using BuildersToolkit.Client.ViewModel.Editor.Clipboard;
using BuildersToolkit.Client.ViewModel.Editor.ContextGrid;
using BuildersToolkit.Client.ViewModel.Editor.Environment;
using BuildersToolkit.Client.ViewModel.Editor.Fill;
using BuildersToolkit.Client.ViewModel.Editor.Operations;
using BuildersToolkit.Client.ViewModel.Editor.PlacementOptions;
using BuildersToolkit.Client.ViewModel.Editor.SelectionOptions;
using BuildersToolkit.Client.ViewModel.Editor.Tools;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using BuildersToolkit.Common.Editing;

namespace BuildersToolkit.Client.View.Editor
{
    /// <summary>
    /// EditorView's preview data: the editor's preview model with every window open in the default layout, each
    /// window its own view over its preview model. A *.AcruxDesign.cs file: MDK does not pack it.
    /// </summary>
    internal static class EditorViewDesign
    {
        public static EditorViewModelPreviewModel Default
        {
            get
            {
                EditorViewModelPreviewModel model = EditorViewModelPreview.Default;
                var factory = new DockFactory(new RootDock("editor"));
                EditorLayout.Default(factory, new ViewportDock(),
                    Window("TOOLS", () => new ToolsView(), ToolsViewModelPreview.Default),
                    Window("BOX SELECT", () => new ToolSettingsView(), BoxSelectSettings()),
                    Window("SELECTION OPTIONS", () => new SelectionOptionsView(), SelectionOptionsViewModelPreview.Default),
                    Window("PLACEMENT OPTIONS", () => new PlacementOptionsView(), PlacementOptionsViewModelPreview.Default),
                    Window("CLIPBOARD", () => new ClipboardView(), ClipboardViewModelPreview.Default),
                    Window(ContextGridViewModelPreview.GridName, () => new ContextGridView(),
                        ContextGridViewModelPreview.Default),
                    Window("FILL", () => new FillView(), FillViewModelPreview.Default),
                    Window("ENVIRONMENT", () => new EnvironmentView(), EnvironmentViewModelPreview.Default),
                    Window("GRADIENT", () => new OperationView(), GradientOptions()));
                model.Dock = factory;
                return model;
            }
        }

        // The settings window as Box Select fills it in game: its box input section over the selection's.
        static ToolSettingsViewModel BoxSelectSettings()
        {
            var model = new ToolSettingsViewModel { ToolName = "BOX SELECT" };
            model.Rows = new SettingRowViewModel[]
            {
                new SectionRowViewModel { Label = "Box Select" },
                new ChoiceRowViewModel { Label = "Input", Items = new[] { "Position & Size", "Start & End" } },
                new CellsRowViewModel { Label = "Position", X = -3, Y = 1, Z = 4 },
                new CellsRowViewModel { Label = "Size", X = 12, Y = 3, Z = 8 },
                new ButtonRowViewModel { Label = "Shrink" },
                new SectionRowViewModel { Label = "Selection" },
                new ChoiceRowViewModel { Label = "Mode", Items = new[] { "Replace", "Add", "Subtract", "Intersect" }, SelectedIndex = 1 },
                new ToggleRowViewModel { Label = "Surface only", IsChecked = true },
                new NumberRowViewModel { Label = "Limit", Value = 10000 },
                new SectionRowViewModel { Label = "Actions" },
                new ButtonRowViewModel { Label = "Confirm" },
                new ButtonRowViewModel { Label = "Clear Selection" }
            };
            return model;
        }

        static OperationViewModel GradientOptions()
        {
            var model = new OperationViewModel(() => { })
            {
                OperationName = "GRADIENT", ApplyText = "Paint Gradient", HasApply = true
            };
            model.Rows = new SettingRowViewModel[]
            {
                new ChoiceRowViewModel { Label = "Blend Mode", Items = new[] { "Normal" } },
                new NumberRowViewModel { Label = "Opacity %", Value = 100 },
                new GradientRowViewModel
                {
                    Label = "Gradient",
                    Ramp = new ColorRamp(new ColorStop(0f, new VRageMath.Color(98, 182, 224)),
                        new ColorStop(0.4f, new VRageMath.Color(246, 98, 110)), new ColorStop(1f, VRageMath.Color.White)),
                    SelectedIndex = 1
                },
                new ChoiceRowViewModel { Label = "Method", Items = new[] { "Perceptual" } },
                new ChoiceRowViewModel { Label = "Style", Items = new[] { "Linear" } },
                new DirectionRowViewModel { Label = "Angle", Azimuth = 40, Elevation = 30 },
                new NumberRowViewModel { Label = "Scale %", Value = 100 },
                new CellsRowViewModel { Label = "Offset %" },
                new NumberRowViewModel { Label = "Dither %", Value = 0 },
                new ToggleRowViewModel { Label = "Armor only" }
            };
            return model;
        }

        // A view the preview host cannot build shows why in its window, and the rest of the layout still previews.
        static Tool Window(string title, Func<VisualElement> create, object model)
        {
            VisualElement view;
            try
            {
                view = create();
                view.DataContext = model;
            }
            catch (Exception e)
            {
                view = new TextBlock { Text = e.GetType().Name + ": " + e.Message };
            }
            return new DesignWindow(title) { Content = view };
        }

        sealed class DesignWindow : Tool
        {
            public DesignWindow(string title) : base(title)
            {
                Title = title;
            }
        }
    }
}
