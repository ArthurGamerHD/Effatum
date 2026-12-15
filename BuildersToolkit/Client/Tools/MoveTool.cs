using BuildersToolkit.Common.Editing;
namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Moves the selection's blocks within their grid: hidden while placing, removed from where they were on confirm.
    /// See <see cref="PlacementToolBase"/>.
    /// </summary>
    public sealed class MoveTool : PlacementToolBase
    {
        protected override PlacementKind Kind => PlacementKind.Move;
    }
}
