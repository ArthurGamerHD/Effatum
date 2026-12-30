using System;
using Acrux.Core.Input;
using Adk.Mvvm;
using Sandbox.Definitions;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>A block in a block picker's grid; a click picks it.</summary>
    public sealed partial class BlockOptionViewModel : ObservableObject
    {
        public BlockOptionViewModel(MyCubeBlockDefinition block, Action<MyCubeBlockDefinition> pick)
        {
            Block = block;
            Name = block.DisplayNameText;
            Icon = BlockRowViewModel.IconOf(block);
            PickCommand = new DelegateCommand(_ => pick(block));
        }

        public MyCubeBlockDefinition Block { get; }

        [PreviewWith("Light Armor Block")]
        public string Name { get; }

        [PreviewWith("CubeBlock/LargeBlockArmorBlock")]
        public string Icon { get; }

        public ICommand PickCommand { get; }

        [PreviewWith(false)] [ObservableProperty]
        bool _isSelected;
    }
}
