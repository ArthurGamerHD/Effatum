using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Editing;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The placement option buttons over the vanilla toolbar (<see cref="View.ToolOptionsView"/>): each shows its
    /// state ("Keep Existing: Yes") and a click (Alt shows the cursor) moves it to the next one. The texts follow <see cref="PlacementOptions"/> through <see cref="Refresh"/>, so Ctrl+O shows here too.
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
