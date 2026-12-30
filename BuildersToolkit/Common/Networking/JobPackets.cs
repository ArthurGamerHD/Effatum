using System.Collections.Generic;
using Generated;
using ProtoBuf;
using VRage;
using VRage.Game;

namespace BuildersToolkit.Common.Networking
{
    // The jobs a client asks the server for. They carry coordinates and instructions only (which grid, which cells,
    // which tool and options); the server finds the blocks itself, checks the player may edit the grid and does the
    // edit. Each job answers with a JobResultPacket of the same RequestId, a random GUID: a client accepts only
    // answers to its own jobs, so results relayed from other clients cannot be forged.

    /// <summary>A job: the server answers it with a <see cref="JobResultPacket"/> of the same request id.</summary>
    public interface IJobPacket
    {
        string RequestId { get; set; }
    }

    /// <summary>A job that builds blocks, some of which may have no surface to attach to.</summary>
    public interface IBuildJobPacket : IJobPacket
    {
        /// <summary>The player was warned (<see cref="JobResultPacket.Asks"/>): build the others without them.</summary>
        bool LeaveUnsupported { get; set; }
    }

    /// <summary>Move, Clone, Stack or Smear the blocks inside a box of a grid (<see cref="Editing.PlacementPlan"/>).</summary>
    [ProtoContract]
    [NetworkPayload(1)]
    public partial class PlacementJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }

        /// <summary>A <see cref="Editing.PlacementKind"/>.</summary>
        [ProtoMember(3)] public int Kind { get; set; }

        [ProtoMember(4)] public SerializableVector3I SourceMin { get; set; }
        [ProtoMember(5)] public SerializableVector3I SourceMax { get; set; }

        /// <summary>The turn or flip, as the images of the unit axes (each a signed unit axis).</summary>
        [ProtoMember(6)] public SerializableVector3I RotationX { get; set; }
        [ProtoMember(7)] public SerializableVector3I RotationY { get; set; }
        [ProtoMember(8)] public SerializableVector3I RotationZ { get; set; }

        /// <summary>Each copy's offset, in cells.</summary>
        [ProtoMember(9)] public List<SerializableVector3I> Offsets { get; set; }

        [ProtoMember(10)] public bool KeepExisting { get; set; }
        [ProtoMember(11)] public bool AllowPartial { get; set; }
        [ProtoMember(12)] public bool CopyEntities { get; set; }
        [ProtoMember(13)] public bool UseSymmetry { get; set; }
        [ProtoMember(14)] public bool CopyEmpty { get; set; }
        [ProtoMember(15)] public bool LeaveUnsupported { get; set; }

        public PlacementJobPacket()
        {
            Offsets = new List<SerializableVector3I>();
        }
    }

    /// <summary>
    /// Erase every block with a cell in a box, or (<see cref="Connected"/>) the block at <see cref="Min"/> and the
    /// blocks of its type connected to it (<see cref="Editing.EraseSets"/>).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(2)]
    public partial class EraseJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public bool Connected { get; set; }
        [ProtoMember(4)] public SerializableVector3I Min { get; set; }
        [ProtoMember(5)] public SerializableVector3I Max { get; set; }
        [ProtoMember(6)] public bool UseSymmetry { get; set; }

        /// <summary>
        /// Remove as the game does, so it tests the grid for parts left disconnected and splits them off; else the
        /// grid keeps its shape (<see cref="Server.Editing.PlacementEdit"/>'s removal).
        /// </summary>
        [ProtoMember(7)] public bool SplitCheck { get; set; }
    }

    /// <summary>Extrude (or intrude) the face at a cell's side (<see cref="Editing.ExtrudeFace"/>).</summary>
    [ProtoContract]
    [NetworkPayload(3)]
    public partial class ExtrudeJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }

        /// <summary>The aimed side's outward normal, a signed unit axis.</summary>
        [ProtoMember(4)] public SerializableVector3I Face { get; set; }

        [ProtoMember(5)] public bool Intrude { get; set; }
        [ProtoMember(6)] public bool UseSymmetry { get; set; }
        [ProtoMember(7)] public int MaxBlocks { get; set; }
        [ProtoMember(8)] public bool LeaveUnsupported { get; set; }
    }

    /// <summary>
    /// Undo the sender's last edit, or (<see cref="Redo"/>) redo their last undo: each player has their own history on
    /// the server.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(4)]
    public partial class UndoJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public bool Redo { get; set; }
    }

    /// <summary>
    /// Replaces the block at <see cref="Cell"/> (and, by <see cref="Mode"/>, others of its type) with blocks of the
    /// definition <see cref="TypeId"/>/<see cref="SubtypeId"/>.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(6)]
    public partial class ReplaceJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }
        /// <summary>A <see cref="Editing.ReplaceMode"/>.</summary>
        [ProtoMember(4)] public int Mode { get; set; }
        [ProtoMember(5)] public string TypeId { get; set; }
        [ProtoMember(6)] public string SubtypeId { get; set; }
        [ProtoMember(7)] public bool UseSymmetry { get; set; }
        [ProtoMember(8)] public bool LeaveUnsupported { get; set; }
    }

    /// <summary>
    /// Paints the block at <see cref="Cell"/> (and, by <see cref="Mode"/>, others) in <see cref="ColorMaskHsv"/>, a
    /// colour in the game's HSV offset form (as build colour slots and blocks keep it).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(20)]
    public partial class PaintJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }
        /// <summary>A <see cref="Editing.PaintMode"/>.</summary>
        [ProtoMember(4)] public int Mode { get; set; }
        [ProtoMember(5)] public SerializableVector3 ColorMaskHsv { get; set; }
        [ProtoMember(6)] public bool UseSymmetry { get; set; }
    }

    /// <summary>
    /// A station the game made a ship after an edit split blocks off it, made static again by the server: the client
    /// does the same (Server.Editing.StaticRestore).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(7)]
    public partial class StaticRestorePacket
    {
        [ProtoMember(1)] public long GridId { get; set; }
    }

    /// <summary>
    /// Sent every few seconds while a job runs or waits its turn, so the client keeps waiting for its answer.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(8)]
    public partial class JobStillWorkingPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
    }

    /// <summary>
    /// A job of more than one step went on to the next: the editor shows "Running job <see cref="Step"/> of
    /// <see cref="Steps"/>". It also tells the client the job is not lost.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(29)]
    public partial class JobStepPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public int Step { get; set; }
        [ProtoMember(3)] public int Steps { get; set; }
    }

    /// <summary>
    /// Place one block in a grid, touching it or not (Angel): <see cref="Min"/> and the orientation on the grid's
    /// axes, in the player's build colour.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(9)]
    public partial class PlaceBlockJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Min { get; set; }
        [ProtoMember(4)] public int Forward { get; set; }
        [ProtoMember(5)] public int Up { get; set; }
        [ProtoMember(6)] public string TypeId { get; set; }
        [ProtoMember(7)] public string SubtypeId { get; set; }
        [ProtoMember(8)] public SerializableVector3 ColorMaskHsv { get; set; }
        // The block the vanilla placer just built for this click, moved here with its skin; 0 when there is none.
        [ProtoMember(9)] public long SourceGridId { get; set; }
        [ProtoMember(10)] public SerializableVector3I SourceCell { get; set; }
    }

    /// <summary>
    /// Stop (or let again) the vanilla block placer's place and remove clicks for the sender, while the build modes
    /// do them instead. Only the server may set a player's input blacklist
    /// (MyVisualScriptLogicProvider.SetPlayerInputBlacklistState).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(10)]
    public partial class PlacerInputPacket
    {
        [ProtoMember(1)] public bool BlockPlace { get; set; }
        [ProtoMember(2)] public bool BlockRemove { get; set; }
    }

    /// <summary>Where the sender's character flies through blocks (NoClip), a few times a second.</summary>
    [ProtoContract]
    [NetworkPayload(11)]
    public partial class PhasePacket
    {
        [ProtoMember(1)] public SerializableVector3D Position { get; set; }
    }

    /// <summary>The aimed block's quick action (Tinker, <see cref="Server.Editing.TinkerEdit"/>).</summary>
    [ProtoContract]
    [NetworkPayload(12)]
    public partial class TinkerJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }
    }

    /// <summary>Blocks the server's jobs added to a grid, as built (Server.Editing.GridSync).</summary>
    [ProtoContract]
    [NetworkPayload(13)]
    public partial class BlocksAddedPacket
    {
        [ProtoMember(1)] public long GridId { get; set; }

        // Derived block builders keep their types through SerializeToBinary, as in OffloadedSnapshot.
        [ProtoMember(2)] public List<MyObjectBuilder_CubeBlock> Blocks { get; set; }

        public BlocksAddedPacket()
        {
            Blocks = new List<MyObjectBuilder_CubeBlock>();
        }
    }

    /// <summary>
    /// Blocks the server's jobs merged into a grid with their terminal groups (Server.Editing.GridMerge), as the
    /// temporary grid they came in.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(33)]
    public partial class BlocksMergedPacket
    {
        [ProtoMember(1)] public long GridId { get; set; }
        [ProtoMember(2)] public MyObjectBuilder_CubeGrid Blocks { get; set; }
    }

    /// <summary>
    /// Grids the server split blocks off into and closed at once (PlacementEdit.Remove): each client made its own copy
    /// from the game's split event and is never told it is gone, since the server closed it before replicating it.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(14)]
    public partial class SplitsClosedPacket
    {
        [ProtoMember(1)] public List<long> GridIds { get; set; }

        public SplitsClosedPacket()
        {
            GridIds = new List<long>();
        }
    }

    /// <summary>
    /// Copy the blocks lying entirely inside a selection of a grid into the sender's clipboard on the server
    /// (<see cref="Editing.ClipboardContent"/>); the grid does not change. The selection is the box
    /// <see cref="Min"/> to <see cref="Max"/>, or when <see cref="RegionMins"/> has any, the boxes they and
    /// <see cref="RegionMaxes"/> make, inside it.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(18)]
    public partial class CopyJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Min { get; set; }
        [ProtoMember(4)] public SerializableVector3I Max { get; set; }

        /// <summary>Copy Empty: the selection's empty cells are copied too.</summary>
        [ProtoMember(5)] public bool CopyEmpty { get; set; }

        [ProtoMember(6)] public List<SerializableVector3I> RegionMins { get; set; }
        [ProtoMember(7)] public List<SerializableVector3I> RegionMaxes { get; set; }

        /// <summary>Cut: the copied blocks are removed from the grid, with an undo snapshot.</summary>
        [ProtoMember(8)] public bool Cut { get; set; }

        /// <summary>
        /// Into the duplicate slot (the editor's Duplicate) instead of the clipboard, which keeps the player's last
        /// copy.
        /// </summary>
        [ProtoMember(9)] public bool ToDuplicate { get; set; }

        /// <summary>A cut also removes the blocks in the selection's symmetry mirrors, as an erase does.</summary>
        [ProtoMember(10)] public bool UseSymmetry { get; set; }

        public CopyJobPacket()
        {
            RegionMins = new List<SerializableVector3I>();
            RegionMaxes = new List<SerializableVector3I>();
        }
    }

    /// <summary>
    /// Paste the sender's clipboard into a grid of its size: the clipboard's box turned by the rotation, its lowest
    /// corner at <see cref="Anchor"/>.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(19)]
    public partial class PasteJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Anchor { get; set; }
        [ProtoMember(4)] public SerializableVector3I RotationX { get; set; }
        [ProtoMember(5)] public SerializableVector3I RotationY { get; set; }
        [ProtoMember(6)] public SerializableVector3I RotationZ { get; set; }
        [ProtoMember(7)] public bool KeepExisting { get; set; }
        [ProtoMember(8)] public bool AllowPartial { get; set; }

        /// <summary>From the duplicate slot (<see cref="CopyJobPacket.ToDuplicate"/>) instead of the clipboard.</summary>
        [ProtoMember(9)] public bool FromDuplicate { get; set; }
        [ProtoMember(10)] public bool LeaveUnsupported { get; set; }

        /// <summary>Also in each of the grid's symmetry mirrors (<see cref="Grids.GridSymmetry"/>).</summary>
        [ProtoMember(11)] public bool UseSymmetry { get; set; }
    }

    /// <summary>
    /// Build a shape (<see cref="Editing.ShapeSpec"/>) of one-cell blocks of the definition
    /// <see cref="TypeId"/>/<see cref="SubtypeId"/> into the cells it covers, in <see cref="ColorMaskHsv"/> and
    /// <see cref="SkinSubtypeId"/>.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(28)]
    public partial class ShapeJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }

        /// <summary>A <see cref="Editing.ShapeKind"/>.</summary>
        [ProtoMember(3)] public int Kind { get; set; }

        [ProtoMember(4)] public SerializableVector3I Anchor { get; set; }
        [ProtoMember(5)] public SerializableVector3I Face { get; set; }
        /// <summary>The box the shape fills, in its own frame (<see cref="Editing.ShapeSpec.Size"/>).</summary>
        [ProtoMember(6)] public SerializableVector3I Size { get; set; }
        [ProtoMember(8)] public bool Hollow { get; set; }
        [ProtoMember(9)] public int Thickness { get; set; }
        [ProtoMember(10)] public string TypeId { get; set; }
        [ProtoMember(11)] public string SubtypeId { get; set; }
        [ProtoMember(12)] public SerializableVector3 ColorMaskHsv { get; set; }

        /// <summary>Cells already taken are left as they are; otherwise their blocks are replaced.</summary>
        [ProtoMember(13)] public bool KeepExisting { get; set; }

        /// <summary>An armor skin's subtype; empty for none.</summary>
        [ProtoMember(14)] public string SkinSubtypeId { get; set; }

        /// <summary>The shape's own numbers (<see cref="Editing.ShapeSpec.Parameter"/>).</summary>
        [ProtoMember(15)] public float Parameter { get; set; }
        [ProtoMember(16)] public float Parameter2 { get; set; }
        [ProtoMember(17)] public bool SeparateHv { get; set; }

        /// <summary>The server smooths the edges with the block's armor family (<see cref="Editing.ArmorFamily"/>).</summary>
        [ProtoMember(18)] public bool Smooth { get; set; }
        [ProtoMember(19)] public bool LeaveUnsupported { get; set; }

        /// <summary>Also in each of the grid's symmetry mirrors (<see cref="Grids.GridSymmetry"/>).</summary>
        [ProtoMember(20)] public bool UseSymmetry { get; set; }
    }

    /// <summary>
    /// Build a text (<see cref="Editing.TextSpec"/>) of the game's symbol blocks, in <see cref="ColorMaskHsv"/> and
    /// <see cref="SkinSubtypeId"/>.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(37)]
    public partial class TextJobPacket : IBuildJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public string Text { get; set; }
        [ProtoMember(4)] public SerializableVector3I Anchor { get; set; }
        [ProtoMember(5)] public SerializableVector3I Right { get; set; }
        [ProtoMember(6)] public SerializableVector3I Up { get; set; }

        /// <summary>A <see cref="Editing.TextAlign"/>.</summary>
        [ProtoMember(7)] public int Align { get; set; }

        [ProtoMember(8)] public int LetterSpacing { get; set; }
        [ProtoMember(9)] public int LineSpacing { get; set; }
        [ProtoMember(10)] public SerializableVector3 ColorMaskHsv { get; set; }

        /// <summary>An armor skin's subtype; empty for none.</summary>
        [ProtoMember(11)] public string SkinSubtypeId { get; set; }

        /// <summary>Cells already taken are left as they are; otherwise their blocks are replaced.</summary>
        [ProtoMember(12)] public bool KeepExisting { get; set; }
        [ProtoMember(13)] public bool LeaveUnsupported { get; set; }

        /// <summary>Also in each of the grid's symmetry mirrors (<see cref="Grids.GridSymmetry"/>).</summary>
        [ProtoMember(14)] public bool UseSymmetry { get; set; }
    }

    /// <summary>An operation on the editor's selection: the boxes <see cref="RegionMins"/> to <see cref="RegionMaxes"/>.</summary>
    public interface IRegionJobPacket : IJobPacket
    {
        long GridId { get; set; }
        List<SerializableVector3I> RegionMins { get; set; }
        List<SerializableVector3I> RegionMaxes { get; set; }

        /// <summary>Also in each of the grid's symmetry mirrors (<see cref="Grids.GridSymmetry"/>).</summary>
        bool UseSymmetry { get; set; }
    }

    /// <summary>Add, change or remove a selection's blocks (<see cref="Editing.RegionBuild"/>).</summary>
    [ProtoContract]
    [NetworkPayload(38)]
    public partial class RegionBuildJobPacket : IBuildJobPacket, IRegionJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public List<SerializableVector3I> RegionMins { get; set; }
        [ProtoMember(4)] public List<SerializableVector3I> RegionMaxes { get; set; }

        /// <summary>A <see cref="Editing.RegionBuild"/>.</summary>
        [ProtoMember(5)] public int Operation { get; set; }

        /// <summary>The block it builds, with its colour and skin, for the operations that use one.</summary>
        [ProtoMember(6)] public string TypeId { get; set; }
        [ProtoMember(7)] public string SubtypeId { get; set; }
        [ProtoMember(8)] public SerializableVector3 ColorMaskHsv { get; set; }

        /// <summary>An armor skin's subtype; empty for none.</summary>
        [ProtoMember(9)] public string SkinSubtypeId { get; set; }

        /// <summary>The block Replace looks for.</summary>
        [ProtoMember(10)] public string FromTypeId { get; set; }
        [ProtoMember(11)] public string FromSubtypeId { get; set; }

        /// <summary>A <see cref="Editing.FillMode"/>.</summary>
        [ProtoMember(12)] public int FillMode { get; set; }

        /// <summary>A Fill leaves cells already taken as they are; otherwise their blocks are replaced.</summary>
        [ProtoMember(13)] public bool KeepExisting { get; set; }

        /// <summary>Hollow's wall, or the widest gap Fill Gaps closes, in cells.</summary>
        [ProtoMember(14)] public int Width { get; set; }

        /// <summary>Hollow removes armor only.</summary>
        [ProtoMember(15)] public bool ArmorOnly { get; set; }

        /// <summary>Convert Armor makes light armor heavy; otherwise heavy armor light.</summary>
        [ProtoMember(16)] public bool ToHeavy { get; set; }

        [ProtoMember(17)] public bool LeaveUnsupported { get; set; }
        [ProtoMember(18)] public bool UseSymmetry { get; set; }

        public RegionBuildJobPacket()
        {
            RegionMins = new List<SerializableVector3I>();
            RegionMaxes = new List<SerializableVector3I>();
        }
    }

    /// <summary>Paint a selection's blocks (<see cref="Editing.RegionPainting"/>).</summary>
    [ProtoContract]
    [NetworkPayload(39)]
    public partial class RegionPaintJobPacket : IRegionJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public List<SerializableVector3I> RegionMins { get; set; }
        [ProtoMember(4)] public List<SerializableVector3I> RegionMaxes { get; set; }

        /// <summary>A <see cref="Editing.RegionPainting"/>.</summary>
        [ProtoMember(5)] public int Operation { get; set; }

        [ProtoMember(6)] public bool ArmorOnly { get; set; }

        /// <summary>
        /// Paint's colour, a gradient's in order, the noise's patches, Autoshade's shadows; or the colours a palette
        /// replaces.
        /// </summary>
        [ProtoMember(7)] public List<SerializableVector3> Colors { get; set; }

        /// <summary>The noise's other colour; or the colours a palette puts in their place.</summary>
        [ProtoMember(8)] public List<SerializableVector3> OtherColors { get; set; }

        /// <summary>Paint also sets the skin.</summary>
        [ProtoMember(9)] public bool SetSkin { get; set; }

        /// <summary>An armor skin's subtype; empty for none.</summary>
        [ProtoMember(10)] public string SkinSubtypeId { get; set; }

        /// <summary>A <see cref="Editing.GradientShape"/>.</summary>
        [ProtoMember(11)] public int Shape { get; set; }

        /// <summary>A <see cref="Editing.GradientMethod"/>.</summary>
        [ProtoMember(12)] public int Method { get; set; }

        [ProtoMember(13)] public int Steps { get; set; }

        /// <summary>A <see cref="Editing.NoiseKind"/>.</summary>
        [ProtoMember(14)] public int Noise { get; set; }

        [ProtoMember(15)] public float Scale { get; set; }
        [ProtoMember(16)] public int Octaves { get; set; }
        [ProtoMember(17)] public int Seed { get; set; }

        /// <summary>The share of the blocks the noise's patches take, 0 to 1.</summary>
        [ProtoMember(18)] public float Coverage { get; set; }

        /// <summary>The noise mixes the two colours instead of drawing patches.</summary>
        [ProtoMember(19)] public bool Mix { get; set; }

        /// <summary>How strong Autoshade's shadows are, 0 to 1.</summary>
        [ProtoMember(20)] public float Strength { get; set; }

        /// <summary>How far neighbours of a gradient or shadow may differ at random, 0 to 1.</summary>
        [ProtoMember(21)] public float Dither { get; set; }

        [ProtoMember(22)] public bool Sun { get; set; }

        /// <summary>See <see cref="Editing.ShadeSettings"/>.</summary>
        [ProtoMember(23)] public bool FromPoint { get; set; }
        [ProtoMember(24)] public SerializableVector3 Light { get; set; }
        [ProtoMember(25)] public float Ambient { get; set; }
        [ProtoMember(26)] public float Occlusion { get; set; }

        [ProtoMember(27)] public bool UseSymmetry { get; set; }

        /// <summary>Where along a gradient each of <see cref="Colors"/> lies, 0 to 1, rising.</summary>
        [ProtoMember(28)] public List<float> Positions { get; set; }

        /// <summary>A gradient's direction, see <see cref="Editing.SphereAngles"/>.</summary>
        [ProtoMember(29)] public int Azimuth { get; set; }
        [ProtoMember(30)] public int Elevation { get; set; }

        /// <summary>See <see cref="Editing.GradientSpace"/>.</summary>
        [ProtoMember(31)] public float Stretch { get; set; }
        [ProtoMember(32)] public SerializableVector3 Offset { get; set; }

        /// <summary>The gradient or picture lies in the grid's box, not the selection's.</summary>
        [ProtoMember(33)] public bool AcrossGrid { get; set; }

        /// <summary>A <see cref="Editing.BlendMode"/>.</summary>
        [ProtoMember(34)] public int BlendMode { get; set; }

        [ProtoMember(35)] public float Opacity { get; set; }

        /// <summary>See <see cref="Editing.ImageMap"/>.</summary>
        [ProtoMember(36)] public int ImageWidth { get; set; }
        [ProtoMember(37)] public int ImageHeight { get; set; }
        [ProtoMember(38)] public byte[] ImagePixels { get; set; }

        /// <summary>Of the picture as the player has it: the one sent is rounded to blocks.</summary>
        [ProtoMember(39)] public float ImageAspect { get; set; }

        /// <summary>See <see cref="Editing.ImageSpace"/>.</summary>
        [ProtoMember(40)] public int Projection { get; set; }
        [ProtoMember(41)] public int Fit { get; set; }
        [ProtoMember(42)] public int Rotation { get; set; }
        [ProtoMember(43)] public bool Mirror { get; set; }
        [ProtoMember(44)] public bool Repeat { get; set; }

        public RegionPaintJobPacket()
        {
            Positions = new List<float>();
            RegionMins = new List<SerializableVector3I>();
            RegionMaxes = new List<SerializableVector3I>();
            Colors = new List<SerializableVector3>();
            OtherColors = new List<SerializableVector3>();
        }
    }

    /// <summary>The server's answer to a job, to the player who sent it.</summary>
    [ProtoContract]
    [NetworkPayload(5)]
    public partial class JobResultPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }

        /// <summary>The grid changed (in part, for partial edits).</summary>
        [ProtoMember(2)] public bool Success { get; set; }

        [ProtoMember(3)] public bool IsUndo { get; set; }

        [ProtoMember(4)] public string Message { get; set; }

        [ProtoMember(5)] public bool IsError { get; set; }

        /// <summary>Edits this player can still undo.</summary>
        [ProtoMember(6)] public int UndoCount { get; set; }

        /// <summary>Undos this player can redo.</summary>
        [ProtoMember(7)] public int RedoCount { get; set; }

        /// <summary>
        /// Nothing done yet: <see cref="Message"/> warns of blocks with no surface to attach to, and the job sent
        /// again with <see cref="IBuildJobPacket.LeaveUnsupported"/> goes on without them.
        /// </summary>
        [ProtoMember(8)] public bool Asks { get; set; }
    }
}
