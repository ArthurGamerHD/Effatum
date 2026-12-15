using System.Collections.Generic;
using ProtoBuf;
using VRage;
using VRage.Game;
using VRage.ObjectBuilders;

namespace BuildersToolkit.Server.Editing
{
    // The heavy part of an undo snapshot, as written to its file. Derived block and entity builders keep their types
    // through SerializeToBinary (the game's protobuf model knows every object builder).
    [ProtoContract]
    public class OffloadedSnapshot
    {
        [ProtoMember(1)] public List<MyObjectBuilder_CubeBlock> Blocks = new List<MyObjectBuilder_CubeBlock>();
        [ProtoMember(2)] public List<SerializableVector3I> Mins = new List<SerializableVector3I>();
        [ProtoMember(3)] public List<SerializableVector3I> Maxs = new List<SerializableVector3I>();
        [ProtoMember(4)] public List<MyObjectBuilder_EntityBase> Removed = new List<MyObjectBuilder_EntityBase>();
    }
}
