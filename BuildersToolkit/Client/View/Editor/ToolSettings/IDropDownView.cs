namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    /// <summary>A tool's settings view with drop-downs, whose open lists may reach past the window.</summary>
    public interface IDropDownView
    {
        bool IsDropDownOpen { get; }
    }
}
