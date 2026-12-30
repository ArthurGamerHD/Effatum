using System;
using System.Collections.Generic;
using Adk.Mvvm;
using Sandbox.Definitions;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>A block, picked by its icon among <see cref="Blocks"/> in a menu that searches them by name.</summary>
    public sealed partial class BlockRowViewModel : SettingRowViewModel
    {
        readonly List<BlockOptionViewModel> _options = new List<BlockOptionViewModel>();

        public BlockRowViewModel()
        {
            PropertyChanged += (_, property) => OnChanged(property);
        }

        /// <summary>The blocks offered, in the menu's order.</summary>
        [ObservableProperty]
        IReadOnlyList<MyCubeBlockDefinition> _blocks;

        /// <summary>The block picked, or null.</summary>
        [ObservableProperty]
        MyCubeBlockDefinition _block;

        [PreviewWith("Light Armor Block")] [ObservableProperty]
        string _name = "";

        [PreviewWith("CubeBlock/LargeBlockArmorBlock")] [ObservableProperty]
        string _icon;

        [PreviewWith(false)] [ObservableProperty]
        bool _isOpen;

        [ObservableProperty]
        string _search = "";

        /// <summary>The blocks with every word of <see cref="Search"/> in their name.</summary>
        [ObservableProperty]
        IReadOnlyList<BlockOptionViewModel> _found;

        // The game draws a definition's icon by its id (MyScreenSpaceSprite).
        internal static string IconOf(MyCubeBlockDefinition block)
        {
            return block == null ? null : block.Id.ToString();
        }

        void OnChanged(string property)
        {
            switch (property)
            {
                case nameof(Blocks):
                    ListOptions();
                    break;
                case nameof(Search):
                    Find();
                    break;
                case nameof(Block):
                    Name = Block == null ? "" : Block.DisplayNameText;
                    Icon = IconOf(Block);
                    foreach (BlockOptionViewModel option in _options)
                        option.IsSelected = option.Block == Block;
                    break;
                case nameof(IsOpen):
                    if (IsOpen)
                        Search = "";
                    break;
            }
        }

        void ListOptions()
        {
            _options.Clear();
            if (Blocks != null)
                foreach (MyCubeBlockDefinition block in Blocks)
                    _options.Add(new BlockOptionViewModel(block, Pick) { IsSelected = block == Block });
            Find();
        }

        // As the game's block menu searches.
        void Find()
        {
            string[] words = (Search ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var found = new List<BlockOptionViewModel>();
            foreach (BlockOptionViewModel option in _options)
                if (HasAll(option.Name, words))
                    found.Add(option);
            Found = found;
        }

        static bool HasAll(string name, string[] words)
        {
            foreach (string word in words)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            return true;
        }

        void Pick(MyCubeBlockDefinition block)
        {
            Block = block;
            IsOpen = false;
        }
    }
}
