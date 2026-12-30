using System;
using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Client.View.Converters;
using BuildersToolkit.Client.ViewModel.Editor.Fill;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Feeds the editor's Fill window (<see cref="FillViewModel"/>) and reads it: the block, skin and colour the
    /// building tools fill with. The blocks are the one-cell box blocks of the context grid's size (large blocks
    /// without a grid); the chosen block outlives the editor. The skin starts as the player's build skin; the colour is
    /// the player's selected build colour slot: picking a sample selects its slot, as the game's picker does,
    /// right-clicking one resets its slot to the default, and every other change is made in the selected slot.
    /// </summary>
    sealed class EditorFill
    {
        static readonly Dictionary<MyCubeSize, MyDefinitionId> ChosenBlock = new Dictionary<MyCubeSize, MyDefinitionId>();

        readonly FillViewModel _model;
        readonly List<MyCubeBlockDefinition> _blocks = new List<MyCubeBlockDefinition>();
        readonly List<MyStringHash> _skins = new List<MyStringHash>();
        MyCubeSize? _size;
        Color _shownColor;

        public EditorFill(FillViewModel model, List<MyStringHash> skins)
        {
            _model = model;
            _skins.AddRange(skins);
            _model.SkinIndex = Math.Max(0, _skins.IndexOf(BuildSkin()));
            IMyPlayer player = MyAPIGateway.Session.Player;
            ColorMaskHsv = player != null ? player.SelectedBuildColor : Vector3.Zero;
            _model.SelectedSlot = player != null ? player.SelectedBuildColorSlot : 0;
            _model.ResetSlot = ResetSlot;
            ShowPalette(player);
            _shownColor = PaintColors.ToColor(ColorMaskHsv);
            _model.Color = _shownColor;
        }

        // The player's build skin, which IMyPlayer does not give: the session's checkpoint keeps it per player, by
        // identity (an offline game files its player under client 0, not the Steam id). On a dedicated server the
        // client's checkpoint may be stale; a skin no longer offered falls back to no skin.
        static MyStringHash BuildSkin()
        {
            try
            {
                IMyPlayer player = MyAPIGateway.Session.Player;
                MyObjectBuilder_Checkpoint checkpoint = MyAPIGateway.Session.GetCheckpoint("");
                if (player == null || checkpoint == null || checkpoint.AllPlayersData == null)
                    return MyStringHash.NullOrEmpty;
                foreach (var entry in checkpoint.AllPlayersData.Dictionary)
                    if (entry.Value.IdentityId == player.IdentityId && entry.Key.SerialId == 0)
                        return MyStringHash.GetOrCompute(entry.Value.BuildArmorSkin ?? "");
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not read the build skin: " + e.Message);
            }
            return MyStringHash.NullOrEmpty;
        }

        void ShowPalette(IMyPlayer player)
        {
            if (player == null)
                return;
            var palette = new List<Color>();
            foreach (Vector3 slot in player.BuildColorSlots)
                palette.Add(PaintColors.ToColor(slot));
            _model.PaletteColors = palette;
        }

        /// <summary>
        /// The armor skins the player may use, with no skin first, as ids and subtype names (empty for none; the view
        /// shows them by the mod's Effatum_Skin_* texts): those the server's probe found they own, or until it answers,
        /// those of DLCs they own, as the server allows them.
        /// </summary>
        public static void Skins(List<MyStringHash> ids, List<string> names)
        {
            ids.Add(MyStringHash.NullOrEmpty);
            names.Add("");
            ulong player = MyAPIGateway.Multiplayer.MyId;
            HashSet<string> owned = SkinProbeClient.Owned;
            foreach (MyAssetModifierDefinition definition in ArmorSkins.All)
            {
                bool usable = owned != null
                    ? owned.Contains(definition.Id.SubtypeName)
                    : definition.DLCs != null && definition.DLCs.Length > 0 &&
                      MyAPIGateway.DLC.HasDefinitionDLC(definition, player);
                if (!usable)
                    continue;
                ids.Add(definition.Id.SubtypeId);
                names.Add(definition.Id.SubtypeName);
            }
        }

        /// <summary>The mod's text for a skin, by its subtype (empty for none).</summary>
        public static string SkinName(string subtype)
        {
            return (string)new LocKeyConverter().Convert(subtype, typeof(string), "Effatum_Skin_", null);
        }

        /// <summary>
        /// The skin's icon in the list: the mod's material for it (Data/BuildersToolkit_SkinIcons.sbc, the vanilla
        /// skins'), or null. No skin has the cross the game's colour picker shows for it.
        /// </summary>
        public static string SkinIcon(string subtype)
        {
            if (string.IsNullOrEmpty(subtype))
                return "Cross";
            string material = "BuildersToolkit_SkinIcon_" + subtype;
            MyDefinitionBase definition;
            return MyDefinitionManager.Static.TryGetDefinition(
                new MyDefinitionId(typeof(MyObjectBuilder_TransparentMaterialDefinition), material), out definition)
                ? material
                : null;
        }

        /// <summary>Null when the game has no one-cell box block of the context grid's size, or there is no grid.</summary>
        public MyCubeBlockDefinition Block =>
            _model.BlockIndex >= 0 && _model.BlockIndex < _blocks.Count ? _blocks[_model.BlockIndex] : null;

        public MyStringHash Skin =>
            _model.SkinIndex >= 0 && _model.SkinIndex < _skins.Count ? _skins[_model.SkinIndex] : MyStringHash.NullOrEmpty;

        /// <summary>In the game's HSV offset form, as build colour slots and blocks keep it.</summary>
        public Vector3 ColorMaskHsv { get; private set; }

        /// <summary>The context grid's size picks the blocks offered; null without a grid offers large blocks.</summary>
        public void UseGridSize(MyCubeSize? gridSize)
        {
            MyCubeSize size = gridSize ?? MyCubeSize.Large;
            if (size == _size)
                return;
            _size = size;
            _blocks.Clear();
            FindBlocks(size, _blocks);
            var names = new List<string>(_blocks.Count);
            foreach (MyCubeBlockDefinition block in _blocks)
                names.Add(block.DisplayNameText);
            _model.Blocks = names;
            int index = 0;
            MyDefinitionId chosen;
            if (ChosenBlock.TryGetValue(size, out chosen))
                index = Math.Max(0, _blocks.FindIndex(block => block.Id == chosen));
            _model.BlockIndex = index;
        }

        /// <summary>Each frame: takes what was picked in the window.</summary>
        public void Refresh()
        {
            MyCubeBlockDefinition block = Block;
            if (block != null && _size != null)
                ChosenBlock[_size.Value] = block.Id;
            IMyPlayer player = MyAPIGateway.Session.Player;
            // A sample picked: its slot becomes the selected one, as in the game's picker, and keeps its colour (the
            // click's colour change is the sample's own).
            if (player != null && _model.SelectedSlot != player.SelectedBuildColorSlot &&
                _model.SelectedSlot >= 0 && _model.SelectedSlot < player.BuildColorSlots.Count)
            {
                player.SelectedBuildColorSlot = _model.SelectedSlot;
                ColorMaskHsv = player.SelectedBuildColor;
                _shownColor = PaintColors.ToColor(ColorMaskHsv);
                _model.Color = _shownColor;
                return;
            }
            if (_model.Color == _shownColor)
                return;
            _shownColor = _model.Color;
            ColorMaskHsv = PaintColors.ToMask(_shownColor);
            if (player == null)
                return;
            player.SelectedBuildColor = ColorMaskHsv;
            ShowPalette(player);
        }


        // The selected slot through SelectedBuildColor, which the game also keeps as the last used colour (the game puts
        // it back on load); the others in the slot list.
        void ResetSlot(int slot)
        {
            IMyPlayer player = MyAPIGateway.Session.Player;
            if (player == null || slot < 0 || slot >= player.BuildColorSlots.Count ||
                slot >= player.DefaultBuildColorSlots.Count)
                return;
            Vector3 color = player.DefaultBuildColorSlots[slot];
            if (slot == player.SelectedBuildColorSlot)
            {
                player.SelectedBuildColor = color;
                ColorMaskHsv = color;
                _shownColor = PaintColors.ToColor(color);
                _model.Color = _shownColor;
            }
            else
            {
                var slots = new List<Vector3>(player.BuildColorSlots);
                slots[slot] = color;
                player.BuildColorSlots = slots;
            }
            ShowPalette(player);
        }

        // Light armor first, then by name.
        static void FindBlocks(MyCubeSize size, List<MyCubeBlockDefinition> blocks)
        {
            foreach (MyDefinitionBase definition in MyDefinitionManager.Static.GetAllDefinitions())
            {
                var block = definition as MyCubeBlockDefinition;
                if (block != null && block.Public && block.Enabled && block.CubeSize == size &&
                    block.Size == Vector3I.One && block.CubeDefinition != null &&
                    block.CubeDefinition.CubeTopology == MyCubeTopology.Box)
                    blocks.Add(block);
            }

            blocks.Sort((a, b) =>
            {
                bool aLight = IsLightArmor(a), bLight = IsLightArmor(b);
                if (aLight != bLight)
                    return aLight ? -1 : 1;
                return string.Compare(a.DisplayNameText, b.DisplayNameText, StringComparison.CurrentCulture);
            });
        }

        static bool IsLightArmor(MyCubeBlockDefinition block)
        {
            string subtype = block.Id.SubtypeName;
            return subtype == "LargeBlockArmorBlock" || subtype == "SmallBlockArmorBlock";
        }
    }
}
