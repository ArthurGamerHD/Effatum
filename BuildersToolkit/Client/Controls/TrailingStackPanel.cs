using System;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Layout;
using VRageMath;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// A row that, when its children do not all fit, shows the last ones that do and none of the ones before.
    /// </summary>
    public sealed class TrailingStackPanel : Panel
    {
        public TrailingStackPanel()
        {
            ClipToBounds = true;
        }

        public float Spacing { get; set; }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            float width = 0, height = 0;
            foreach (VisualElement child in LogicalChildren)
            {
                Vector2 size = child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
                if (size.X <= 0)
                    continue;
                width += size.X + (width > 0 ? Spacing : 0);
                height = Math.Max(height, size.Y);
            }
            // Without a limit it asks for nothing, so that it takes the room left rather than pushing it wider.
            return new Vector2(float.IsInfinity(availableSize.X) ? 0 : Math.Min(width, availableSize.X), height);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var children = LogicalChildren;
            int first = children.Count;
            float width = 0;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                float wanted = children[i].DesiredSize.X;
                if (wanted > 0)
                {
                    wanted += width > 0 ? Spacing : 0;
                    if (width + wanted > finalSize.X + 0.5f)
                        break;
                    width += wanted;
                }
                first = i;
            }

            float x = 0;
            for (int i = 0; i < children.Count; i++)
            {
                VisualElement child = children[i];
                Vector2 size = child.DesiredSize;
                // Hiding a child here would start the layout over: it goes past the edge instead, which is clipped.
                bool shown = i >= first;
                child.Arrange(new RectangleF(shown ? x : finalSize.X + size.X, 0, size.X, finalSize.Y));
                if (shown && size.X > 0)
                    x += size.X + Spacing;
            }
            return finalSize;
        }
    }
}
