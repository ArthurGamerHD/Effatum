using BuildersToolkit.Client.Editing;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>Move's options (<see cref="MoveOptions"/>).</summary>
    [ToolSettings]
    sealed partial class MoveSettings
    {
        [Section("Options")]
        [Toggle("Include connected grids", Tooltip = "Grids held by connectors move too; unchecked, those connections open")]
        public bool IncludeConnected
        {
            get { return MoveOptions.IncludeConnected; }
            set { MoveOptions.IncludeConnected = value; }
        }

        [Toggle("Include magnetic lock", Tooltip = "Grids held by landing gear and magnetic plates move too; unchecked, those locks open")]
        public bool IncludeMagnetic
        {
            get { return MoveOptions.IncludeMagnetic; }
            set { MoveOptions.IncludeMagnetic = value; }
        }

        [Toggle("Include mechanical connections", Tooltip = "Grids on rotors, hinges, pistons and suspensions move too; unchecked, those parts detach")]
        public bool IncludeMechanical
        {
            get { return MoveOptions.IncludeMechanical; }
            set { MoveOptions.IncludeMechanical = value; }
        }

        [Toggle("Check for collision", Tooltip = "A move that would put blocks into another grid or the terrain is refused")]
        public bool CheckCollision
        {
            get { return MoveOptions.CheckCollision; }
            set { MoveOptions.CheckCollision = value; }
        }

        [Toggle("Free rotation", Tooltip = "The gizmo's rings and the block rotation keys turn by any angle; unchecked, in quarter turns")]
        public bool FreeRotation
        {
            get { return MoveOptions.FreeRotation; }
            set { MoveOptions.FreeRotation = value; }
        }
    }
}
