using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Editing;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The placement option buttons over the vanilla toolbar (<see cref="View.ToolOptionsView"/>): each shows its
    /// state ("Keep Existing: Yes"), its tooltip what it does, and a click (Alt shows the cursor) moves it to the next
    /// one. The texts follow <see cref="PlacementOptions"/> through <see cref="Refresh"/>, so Ctrl+O shows here too.
    /// </summary>
    public sealed partial class ToolOptionsViewModel : ObservableObject
    {
        public ToolOptionsViewModel()
        {
            KeepExistingCommand = new DelegateCommand(_ =>
            {
                PlacementOptions.KeepExisting = !PlacementOptions.KeepExisting;
                Refresh();
            });
            CopyEmptyCommand = new DelegateCommand(_ =>
            {
                PlacementOptions.CopyEmpty = !PlacementOptions.CopyEmpty;
                Refresh();
            });
            PartialCommand = new DelegateCommand(_ =>
            {
                PlacementOptions.AllowPartial = !PlacementOptions.AllowPartial;
                Refresh();
            });
            CopyEntitiesCommand = new DelegateCommand(_ =>
            {
                PlacementOptions.CopyEntities = !PlacementOptions.CopyEntities;
                Refresh();
            });
            Refresh();
        }

        public ICommand KeepExistingCommand { get; }
        public ICommand CopyEmptyCommand { get; }
        public ICommand PartialCommand { get; }
        public ICommand CopyEntitiesCommand { get; }

        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("Keep Existing: Yes")] [ObservableProperty]
        string _keepExistingText;

        [PreviewWith(true)] [ObservableProperty]
        bool _keepExisting;

        [PreviewWith("Copy Empty: No")] [ObservableProperty]
        string _copyEmptyText;

        [PreviewWith(false)] [ObservableProperty]
        bool _copyEmpty;

        [PreviewWith("Allow Partial: Yes")] [ObservableProperty]
        string _partialText;

        [PreviewWith(true)] [ObservableProperty]
        bool _allowPartial;

        [PreviewWith("Copy Entities: No")] [ObservableProperty]
        string _copyEntitiesText;

        [PreviewWith(false)] [ObservableProperty]
        bool _copyEntities;

        [PreviewWith("Keep Existing\nBlocks already where a copy lands stay and block it. Off, they are replaced (undo brings them back). Ctrl+O toggles it.")] [ObservableProperty]
        string _keepExistingTip = "Keep Existing\nBlocks already where a copy lands stay and block it. Off, they are replaced (undo brings them back). Ctrl+O toggles it.";

        [PreviewWith("Copy Empty\nThe selection's empty cells are copied too, clearing the blocks where they land.")] [ObservableProperty]
        string _copyEmptyTip = "Copy Empty\nThe selection's empty cells are copied too, clearing the blocks where they land.";

        [PreviewWith("Allow Partial\nStack and Smear place the blocks that fit and leave out the blocked ones. Off, one blocked block stops the whole edit. Move and Clone always need their whole destination.")] [ObservableProperty]
        string _partialTip = "Allow Partial\nStack and Smear place the blocks that fit and leave out the blocked ones. Off, one blocked block stops the whole edit. Move and Clone always need their whole destination.";

        [PreviewWith("Copy Entities\nPlacements take along what lies inside the selection: subgrids on rotors, pistons and hinges, floating objects, bags and characters. Mirrored copies take none.")] [ObservableProperty]
        string _copyEntitiesTip = "Copy Entities\nPlacements take along what lies inside the selection: subgrids on rotors, pistons and hinges, floating objects, bags and characters. Mirrored copies take none.";

        [PreviewWith(660f)] [ObservableProperty]
        float _rowWidth = 660f;

        [PreviewWith(24f)] [ObservableProperty]
        float _rowHeight = 24f;

        [PreviewWith("0 0 4 0")] [ObservableProperty]
        Vector4 _buttonGap = new Vector4(0f, 0f, 4f, 0f);

        [PreviewWith("White")] [ObservableProperty]
        string _font = "White";

        [PreviewWith(0.55f)] [ObservableProperty]
        float _textScale = 0.55f;

        /// <summary>Reads <see cref="PlacementOptions"/> again; unchanged values raise nothing.</summary>
        public void Refresh()
        {
            KeepExisting = PlacementOptions.KeepExisting;
            KeepExistingText = "Keep Existing: " + YesNo(PlacementOptions.KeepExisting);
            CopyEmpty = PlacementOptions.CopyEmpty;
            CopyEmptyText = "Copy Empty: " + YesNo(CopyEmpty);
            AllowPartial = PlacementOptions.AllowPartial;
            PartialText = "Allow Partial: " + YesNo(PlacementOptions.AllowPartial);
            CopyEntities = PlacementOptions.CopyEntities;
            CopyEntitiesText = "Copy Entities: " + YesNo(CopyEntities);
        }

        static string YesNo(bool value)
        {
            return PlacementOptions.YesNo(value);
        }
    }
}
