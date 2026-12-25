using System;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editing
{
    // Shared by the editor's Link and the toolbar's.
    sealed class LinkPicker
    {
        const float HOVER_ALPHA = 0.2f;
        const double INFLATE = 0.05;

        readonly Action _onSent;
        readonly Action _onAnswered;
        readonly BlockHighlight _highlight = new BlockHighlight(Color.White, true);
        IMySlimBlock _picked;
        LinkPart _pickedKind;

        public LinkPicker(Action onSent = null, Action onAnswered = null)
        {
            _onSent = onSent;
            _onAnswered = onAnswered;
        }

        public bool HasPick => _picked != null;

        public bool IsWaiting { get; private set; }

        public void Validate()
        {
            if (_picked != null && IsGone(_picked))
                Clear();
        }

        public bool CanLink(IMySlimBlock aimed)
        {
            return _picked != null && aimed != _picked && LinkParts.Matches(_pickedKind, KindOf(aimed));
        }

        public void Click(IMySlimBlock aimed, bool force, bool allowLoops)
        {
            if (IsWaiting)
                return;
            LinkPart kind = KindOf(aimed);
            if (kind == LinkPart.None)
            {
                Clear();
                return;
            }
            AudioHelper.Play(AudioHelper.HudClick);
            if (!CanLink(aimed))
            {
                _picked = aimed;
                _pickedKind = kind;
                _highlight.Show(aimed.CubeGrid, new[] { aimed });
                return;
            }
            Begin();
            JobClient.Send(new LinkJobPacket
            {
                FirstGridId = _picked.CubeGrid.EntityId, FirstCell = _picked.Position,
                SecondGridId = aimed.CubeGrid.EntityId, SecondCell = aimed.Position,
                Force = force, AllowLoops = allowLoops
            }, End);
        }

        public void Unlink(IMySlimBlock aimed)
        {
            if (IsWaiting)
                return;
            if (KindOf(aimed) == LinkPart.None)
            {
                Clear();
                return;
            }
            AudioHelper.Play(AudioHelper.HudClick);
            Begin();
            JobClient.Send(new UnlinkJobPacket { GridId = aimed.CubeGrid.EntityId, Cell = aimed.Position }, End);
        }

        void Begin()
        {
            IsWaiting = true;
            if (_onSent != null)
                _onSent();
        }

        void End(JobResultPacket result)
        {
            IsWaiting = false;
            if (_onAnswered != null)
                _onAnswered();
            if (result.Success)
                Clear();
        }

        public void Draw(IMySlimBlock aimed)
        {
            if (!IsWaiting && aimed != _picked && KindOf(aimed) != LinkPart.None)
                DrawPart(aimed, CanLink(aimed) ? SelectionColors.Second : Color.White);
            _highlight.Update();
        }

        public static void DrawPart(IMySlimBlock part, Color color)
        {
            SelectionContext.DrawRegion(part.CubeGrid, part.Min, part.Max, color, HOVER_ALPHA, INFLATE);
        }

        public void Clear()
        {
            _picked = null;
            _pickedKind = LinkPart.None;
            _highlight.Clear();
        }

        public static LinkPart KindOf(IMySlimBlock block)
        {
            return block != null && block.FatBlock != null ? LinkParts.KindOf(block.FatBlock) : LinkPart.None;
        }

        static bool IsGone(IMySlimBlock block)
        {
            return block.IsDestroyed || block.CubeGrid.MarkedForClose || block.CubeGrid.GetCubeBlock(block.Position) != block;
        }
    }
}
