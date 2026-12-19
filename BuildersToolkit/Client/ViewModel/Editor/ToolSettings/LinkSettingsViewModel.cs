using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// Link's section of the tool settings window (<see cref="View.Editor.ToolSettings.LinkSettingsView"/>): what is
    /// picked and what to click next.
    /// </summary>
    public sealed partial class LinkSettingsViewModel : ObservableObject
    {
        public LinkSettingsViewModel(Action clearPick)
        {
            ClearPickCommand = new DelegateCommand(_ => clearPick());
        }

        public ICommand ClearPickCommand { get; }

        [PreviewWith("Picked: rotor base on Rover.\nNow click a head to attach.")] [ObservableProperty]
        string _text;
    }
}
