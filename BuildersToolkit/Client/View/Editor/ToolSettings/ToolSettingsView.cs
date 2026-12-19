using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class ToolSettingsView : UserControl
    {
        readonly List<UserControl> _sections = new List<UserControl>();

        public ToolSettingsView()
        {
            InitializeComponent();
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen
        {
            get
            {
                foreach (UserControl section in _sections)
                    if ((section as IDropDownView)?.IsDropDownOpen ?? false)
                        return true;
                return false;
            }
        }

        // TODO: build the sections' views from their view models' types (an ItemsControl with typed DataTemplates, as
        // Avalonia's) once Acrux has them; tools then give only their settings' view models.
        /// <summary>Shows the current tool's sections, in order; the same views as shown keep their place.</summary>
        internal void SetSections(IReadOnlyList<UserControl> sections)
        {
            if (Same(sections))
                return;
            foreach (UserControl section in _sections)
                SectionHost.RemoveChild(section);
            _sections.Clear();
            foreach (UserControl section in sections)
            {
                _sections.Add(section);
                SectionHost.AddChild<VisualElement>(section);
            }
        }

        bool Same(IReadOnlyList<UserControl> sections)
        {
            if (sections.Count != _sections.Count)
                return false;
            for (int i = 0; i < sections.Count; i++)
                if (!ReferenceEquals(sections[i], _sections[i]))
                    return false;
            return true;
        }
    }
}
