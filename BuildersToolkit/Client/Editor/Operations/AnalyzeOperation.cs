using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.Editor.Operations
{
    sealed class AnalyzeOperation : IEditorOperation, IToolSettings
    {
        const int MAX_KINDS = 60;

        List<SettingRowViewModel> _rows = new List<SettingRowViewModel>();
        SelectionBlocks _shownBlocks;
        int _shownVersion = -1;

        public string Name => "Analyze";
        public string ApplyText => null;
        public IToolSettings Settings => this;
        public IReadOnlyList<SettingRowViewModel> Rows => _rows;

        public void Refresh()
        {
        }

        public void Refresh(OperationContext context)
        {
            SelectionBlocks blocks = context.Blocks;
            if (_shownBlocks == blocks && _shownVersion == blocks.Version)
                return;
            _shownBlocks = blocks;
            _shownVersion = blocks.Version;
            var rows = new List<SettingRowViewModel>
            {
                new SectionRowViewModel { Label = "Total" },
                Info("Blocks", blocks.Count.ToString("N0")),
                Info("Empty cells", blocks.EmptyCells.ToString("N0") + " of " + blocks.Cells.ToString("N0")),
                Info("Mass", blocks.Mass.ToString("N0") + " kg"),
                Info("PCU", blocks.Pcu.ToString("N0")),
                Info("Colors", blocks.Paints.Count.ToString("N0")),
                new SectionRowViewModel { Label = "Blocks" }
            };
            for (int i = 0; i < blocks.Kinds.Count && i < MAX_KINDS; i++)
            {
                SelectionBlocks.Kind kind = blocks.Kinds[i];
                rows.Add(Info(kind.Definition.DisplayNameText, kind.Count.ToString("N0") + " (" +
                                                               (100f * kind.Count / blocks.Count).ToString("0.#") + "%)"));
            }
            if (blocks.Kinds.Count > MAX_KINDS)
                rows.Add(Info("Other types", (blocks.Kinds.Count - MAX_KINDS).ToString("N0")));
            _rows = rows;
        }

        public void Apply(OperationContext context)
        {
        }

        static SettingRowViewModel Info(string label, string value)
        {
            return new InfoRowViewModel { Label = label, Value = value, Tooltip = label };
        }
    }
}
