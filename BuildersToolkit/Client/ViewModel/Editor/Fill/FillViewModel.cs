using System.Collections.Generic;
using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel.Editor.Fill
{
    /// <summary>
    /// The editor's Fill window (<see cref="View.Editor.Fill.FillView"/>): what the tools that build fill with, its
    /// block, skin and colour. <see cref="Client.Editor.EditorFill"/> feeds it and reads it.
    /// </summary>
    public sealed partial class FillViewModel : EditorWindowViewModel
    {
        public FillViewModel(IReadOnlyList<string> skins) : base("FILL")
        {
            Skins = skins;
        }

        /// <summary>The one-cell box blocks of the context grid's size, by display name.</summary>
        [PreviewWith("Light Armor Block")] [ObservableProperty]
        IReadOnlyList<string> _blocks;

        [PreviewWith(0)] [ObservableProperty]
        int _blockIndex;

        /// <summary>No skin, then the armor skins the player may use.</summary>
        [PreviewWith("No Skin")]
        public IReadOnlyList<string> Skins { get; }

        [PreviewWith(0)] [ObservableProperty]
        int _skinIndex;

        /// <summary>The fill colour: the picker sets it, starting from the player's build colour.</summary>
        [ObservableProperty]
        Color _color;

        /// <summary>The player's build colour slots, as the picker's samples.</summary>
        [ObservableProperty]
        IList<Color> _paletteColors;
    }
}
