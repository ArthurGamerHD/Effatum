using System;
using System.Collections.Generic;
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
    /// building tools fill with. The blocks are the one-cell box blocks of the context grid's size. The choices outlive
    /// the editor; the colour starts as the player's build colour.
    /// </summary>
    sealed class EditorFill
    {
        static readonly Dictionary<MyCubeSize, MyDefinitionId> ChosenBlock = new Dictionary<MyCubeSize, MyDefinitionId>();
        static MyStringHash _chosenSkin = MyStringHash.NullOrEmpty;
        static Vector3? _chosenColor;

        readonly FillViewModel _model;
        readonly List<MyCubeBlockDefinition> _blocks = new List<MyCubeBlockDefinition>();
        readonly List<MyStringHash> _skins = new List<MyStringHash>();
        MyCubeSize? _size;
        Color _shownColor;

        public EditorFill(FillViewModel model, List<MyStringHash> skins)
        {
            _model = model;
            _skins.AddRange(skins);
            _model.SkinIndex = Math.Max(0, _skins.IndexOf(_chosenSkin));
            IMyPlayer player = MyAPIGateway.Session.Player;
            if (player != null)
            {
                var palette = new List<Color>();
                foreach (Vector3 slot in player.BuildColorSlots)
                    palette.Add(ToColor(slot));
                _model.PaletteColors = palette;
            }
            ColorMaskHsv = _chosenColor ?? (player != null ? player.SelectedBuildColor : Vector3.Zero);
            _shownColor = ToColor(ColorMaskHsv);
            _model.Color = _shownColor;
        }

        /// <summary>
        /// The armor skins the player may use, with no skin first, as ids and display names. A mod cannot read the
        /// player's game inventory, so only skins of DLCs they own are offered, as the server allows them.
        /// </summary>
        public static void Skins(List<MyStringHash> ids, List<string> names)
        {
            ids.Add(MyStringHash.NullOrEmpty);
            names.Add("No Skin");
            ulong player = MyAPIGateway.Multiplayer.MyId;
            var found = new List<MyAssetModifierDefinition>();
            foreach (MyAssetModifierDefinition definition in MyDefinitionManager.Static.GetAssetModifierDefinitions())
                if (IsUsableSkin(definition, player))
                    found.Add(definition);
            found.Sort((a, b) => string.Compare(a.DisplayNameText, b.DisplayNameText, StringComparison.CurrentCulture));
            foreach (MyAssetModifierDefinition definition in found)
            {
                ids.Add(definition.Id.SubtypeId);
                names.Add(string.IsNullOrEmpty(definition.DisplayNameText)
                    ? definition.Id.SubtypeName
                    : definition.DisplayNameText);
            }
        }

        /// <summary>An armor skin (the game names them *_Armor) in a DLC <paramref name="player"/> owns.</summary>
        public static bool IsUsableSkin(MyAssetModifierDefinition definition, ulong player)
        {
            return definition != null && definition.Id.SubtypeName.EndsWith("_Armor", StringComparison.Ordinal) &&
                   definition.DLCs != null && definition.DLCs.Length > 0 &&
                   MyAPIGateway.DLC.HasDefinitionDLC(definition, player);
        }

        /// <summary>Null when the game has no one-cell box block of the context grid's size, or there is no grid.</summary>
        public MyCubeBlockDefinition Block =>
            _model.BlockIndex >= 0 && _model.BlockIndex < _blocks.Count ? _blocks[_model.BlockIndex] : null;

        public MyStringHash Skin =>
            _model.SkinIndex >= 0 && _model.SkinIndex < _skins.Count ? _skins[_model.SkinIndex] : MyStringHash.NullOrEmpty;

        /// <summary>In the game's HSV offset form, as build colour slots and blocks keep it.</summary>
        public Vector3 ColorMaskHsv { get; private set; }

        /// <summary>The context grid's size picks the blocks offered; null without a grid.</summary>
        public void UseGridSize(MyCubeSize? size)
        {
            if (size == _size)
                return;
            _size = size;
            _blocks.Clear();
            if (size != null)
                FindBlocks(size.Value, _blocks);
            var names = new List<string>(_blocks.Count);
            foreach (MyCubeBlockDefinition block in _blocks)
                names.Add(block.DisplayNameText);
            _model.Blocks = names;
            int index = 0;
            MyDefinitionId chosen;
            if (size != null && ChosenBlock.TryGetValue(size.Value, out chosen))
                index = Math.Max(0, _blocks.FindIndex(block => block.Id == chosen));
            _model.BlockIndex = index;
        }

        /// <summary>Each frame: takes what was picked in the window.</summary>
        public void Refresh()
        {
            MyCubeBlockDefinition block = Block;
            if (block != null && _size != null)
                ChosenBlock[_size.Value] = block.Id;
            _chosenSkin = Skin;
            if (_model.Color == _shownColor)
                return;
            _shownColor = _model.Color;
            ColorMaskHsv = MyColorPickerConstants.HSVToHSVOffset(_shownColor.ColorToHSV());
            _chosenColor = ColorMaskHsv;
        }

        static Color ToColor(Vector3 colorMaskHsv)
        {
            return MyColorPickerConstants.HSVOffsetToHSV(colorMaskHsv).HSVtoColor();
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
