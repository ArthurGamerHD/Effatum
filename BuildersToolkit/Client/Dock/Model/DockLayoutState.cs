using System.Collections.Generic;
using System.Xml.Serialization;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>
    /// A layout as saved: the docked tree, the floating windows and the closed tools, the tools named by
    /// <see cref="Dockable.Id"/>. Built and read by <see cref="DockLayoutSerializer"/>.
    /// </summary>
    public sealed class DockLayoutState
    {
        [XmlAttribute]
        public int Version = DockLayoutSerializer.VERSION;

        public DockNodeState Docked;

        [XmlArrayItem("Window")]
        public List<DockWindowState> Windows = new List<DockWindowState>();

        [XmlArrayItem("Tool")]
        public List<string> Hidden = new List<string>();
    }

    public sealed class DockNodeState
    {
        /// <summary>"split", "tools" or "tool".</summary>
        [XmlAttribute]
        public string Kind;

        /// <summary>A tool's id; docks are given new ids when read.</summary>
        [XmlAttribute]
        public string Id;

        [XmlAttribute]
        public DockOrientation Orientation;

        [XmlAttribute]
        public float Proportion = float.NaN;

        /// <summary>A tool dock's shown tab.</summary>
        [XmlAttribute]
        public int Active;

        /// <summary>A tool dock folded to its title band.</summary>
        [XmlAttribute]
        public bool Collapsed;

        [XmlElement("Node")]
        public List<DockNodeState> Children = new List<DockNodeState>();
    }

    public sealed class DockWindowState
    {
        [XmlAttribute]
        public float X;

        [XmlAttribute]
        public float Y;

        [XmlAttribute]
        public float Width;

        [XmlAttribute]
        public float Height;

        public DockNodeState Layout;
    }
}
