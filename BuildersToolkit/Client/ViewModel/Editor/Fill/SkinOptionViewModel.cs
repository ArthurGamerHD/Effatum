using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Fill
{
    /// <summary>
    /// A skin the Fill window offers, by its subtype name (empty for no skin); the view shows it by the mod's
    /// Effatum_Skin_* text, after its icon.
    /// </summary>
    public sealed partial class SkinOptionViewModel : ObservableObject
    {
        public SkinOptionViewModel(string subtype, string icon)
        {
            Subtype = subtype;
            Icon = icon;
        }

        [PreviewWith("", "Frozen_Armor", "Concrete_Armor")]
        public string Subtype { get; }

        /// <summary>The icon's transparent material, or null for none.</summary>
        [PreviewWith("Cross", "BuildersToolkit_SkinIcon_Frozen_Armor", "BuildersToolkit_SkinIcon_Concrete_Armor")]
        public string Icon { get; }
    }
}
