namespace BuildersToolkit.Client.Tools
{
    /// <summary>A registered tool: what the toolbar slot and the tool picker show, and the handler they drive.</summary>
    public sealed class ToolRegistration
    {
        public ToolRegistration(string name, string icon, string description, IInGameTool handler)
        {
            Name = name;
            Icon = icon;
            Description = description;
            Handler = handler;
        }

        public string Name { get; }

        /// <summary>A sprite id screen-space sprites resolve: an LCD texture, GUI texture or transparent material.</summary>
        public string Icon { get; }

        /// <summary>What the tool does, shown at the top of its panel.</summary>
        public string Description { get; }

        public IInGameTool Handler { get; }
    }
}
