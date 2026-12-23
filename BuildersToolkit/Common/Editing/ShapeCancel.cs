namespace BuildersToolkit.Common.Editing
{
    /// <summary>Stops a shape being worked out on another thread (<see cref="ShapeCells.GetBlocks"/>).</summary>
    public sealed class ShapeCancel
    {
        volatile bool _isCancelled;

        public bool IsCancelled => _isCancelled;

        public void Cancel()
        {
            _isCancelled = true;
        }
    }
}
