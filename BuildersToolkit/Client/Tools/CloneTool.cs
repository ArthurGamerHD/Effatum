using BuildersToolkit.Common.Editing;
namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Copies the selection's blocks within their grid: the Move tool's placing, with the originals left in place.
    /// See <see cref="PlacementToolBase"/>.
    /// </summary>
    public sealed class CloneTool : PlacementToolBase
    {
        protected override PlacementKind Kind => PlacementKind.Clone;
    }
}
