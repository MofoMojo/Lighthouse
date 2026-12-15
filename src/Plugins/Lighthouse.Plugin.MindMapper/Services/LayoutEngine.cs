using MindMapper.Models;

namespace MindMapper.Services;

public readonly record struct MeasuredSize(double Width, double Height);

public delegate MeasuredSize TextMeasureFunc(string text, double fontSize, bool isBold, bool isItalic, double maxWidth);
public delegate MeasuredSize ImageMeasureFunc(string imagePath, double maxWidth);

public sealed class LayoutEngine
{
    public const double RootHorizontalGap = 185.0;
    public const double MainBranchVerticalGap = 44.0;
    public const double SubtopicHorizontalGap = 34.0;
    public const double SubtopicVerticalGap = 14.0;
    public const double OrgHorizontalGap = 28.0;
    public const double OrgVerticalGap = 46.0;
    public const double BoundaryPadding = 14.0;

    private readonly TextMeasureFunc _measureText;
    private readonly ImageMeasureFunc? _measureImage;
    private double _spacingScale = 1.0;

    public LayoutEngine(TextMeasureFunc? measureText = null, ImageMeasureFunc? measureImage = null)
    {
        _measureText = measureText ?? DefaultEstimateText;
        _measureImage = measureImage;
    }

    public static MeasuredSize DefaultEstimateText(string text, double fontSize, bool isBold, bool isItalic, double maxWidth)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new MeasuredSize(40, fontSize * 1.35);
        }

        var charWidth = fontSize * (isBold ? 0.62 : 0.56);
        var lineHeight = fontSize * 1.35;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var totalLines = 0;
        var maxLineW = 0.0;

        foreach (var rawLine in lines)
        {
            var w = Math.Max(charWidth, rawLine.Length * charWidth);
            if (maxWidth > 0 && w > maxWidth)
            {
                var wrappedLines = (int)Math.Ceiling(w / maxWidth);
                totalLines += wrappedLines;
                maxLineW = Math.Max(maxLineW, maxWidth);
            }
            else
            {
                totalLines += 1;
                maxLineW = Math.Max(maxLineW, w);
            }
        }

        return new MeasuredSize(maxLineW, Math.Max(lineHeight, totalLines * lineHeight));
    }

    public LayoutRect Layout(MindMapDocument doc)
    {
        _spacingScale = doc.CompactMode ? 0.65 : 1.0;
        MeasureTree(doc.Root, 0, branchIndex: 0, isFloating: false);

        switch (doc.Layout)
        {
            case LayoutMode.RightTree:
                LayoutSingleSideTree(doc.Root, BranchSide.Right);
                break;
            case LayoutMode.LeftTree:
                LayoutSingleSideTree(doc.Root, BranchSide.Left);
                break;
            case LayoutMode.OrgChart:
                LayoutOrgChart(doc.Root);
                break;
            case LayoutMode.Custom:
            case LayoutMode.MindomoBalanced:
            default:
                LayoutMindomoBalanced(doc.Root);
                break;
        }

        ComputeSubtreeBoundsAndBadges(doc.Root, doc.Layout);

        var totalBounds = doc.Root.SubtreeBounds;

        foreach (var floating in doc.FloatingTopics)
        {
            MeasureTree(floating, 1, branchIndex: 0, isFloating: true);
            LayoutFloatingTree(floating);
            ComputeSubtreeBoundsAndBadges(floating, LayoutMode.RightTree);
            totalBounds = LayoutRect.Union(totalBounds, floating.SubtreeBounds);
        }

        return totalBounds;
    }

    public static double GetEffectiveFontSize(TopicNode node)
    {
        if (node.Style.FontSize is > 0) return node.Style.FontSize.Value;
        return node.Depth switch
        {
            0 => 16.5,
            1 => 13.0,
            _ => 12.0
        };
    }

    public static bool GetEffectiveBold(TopicNode node)
    {
        if (node.Style.IsBold.HasValue) return node.Style.IsBold.Value;
        return node.Depth <= 1;
    }

    public static TopicShape GetEffectiveShape(TopicNode node)
    {
        if (node.Style.Shape != TopicShape.Auto) return node.Style.Shape;
        return node.Depth switch
        {
            0 => TopicShape.RoundedRect,
            1 => TopicShape.Pill,
            _ => TopicShape.Underline
        };
    }

    private void MeasureTree(TopicNode node, int depth, int branchIndex, bool isFloating)
    {
        node.Depth = depth;
        node.BranchIndex = branchIndex;
        node.IsFloating = isFloating;

        var fontSize = GetEffectiveFontSize(node);
        var isBold = GetEffectiveBold(node);
        var shape = GetEffectiveShape(node);

        var maxTextWidth = depth switch
        {
            0 => 280.0,
            1 => 220.0,
            _ => 290.0
        };

        var displayText = string.IsNullOrWhiteSpace(node.Text) ? " " : node.Text;
        var textSize = _measureText(displayText, fontSize, isBold, node.Style.IsItalic, maxTextWidth);

        var extraLeft = 0.0;
        if (node.IsTask) extraLeft += 20.0;
        if (node.Icons.Count > 0) extraLeft += node.Icons.Count * 19.0 + 4.0;

        var extraRight = 0.0;
        if (!string.IsNullOrWhiteSpace(node.Notes)) extraRight += 18.0;
        if (!string.IsNullOrWhiteSpace(node.Hyperlink)) extraRight += 18.0;
        if (node.Attachments.Count > 0) extraRight += 18.0;

        // Embedded local image sizing
        node.RenderedImageWidth = 0;
        node.RenderedImageHeight = 0;
        var imgExtraHeight = 0.0;
        if (!string.IsNullOrWhiteSpace(node.ImagePath) && _measureImage != null)
        {
            var imgSize = _measureImage(node.ImagePath, node.ImageWidth > 20 ? node.ImageWidth : 160.0);
            if (imgSize.Width > 0 && imgSize.Height > 0)
            {
                node.RenderedImageWidth = imgSize.Width;
                node.RenderedImageHeight = imgSize.Height;
                imgExtraHeight = imgSize.Height + 8.0;
            }
        }

        double padX, padY, minW, minH;
        if (depth == 0)
        {
            padX = 26.0;
            padY = 14.0;
            minW = 140.0;
            minH = 48.0;
        }
        else if (shape == TopicShape.Underline)
        {
            padX = 10.0;
            padY = 5.0;
            minW = 54.0;
            minH = 24.0;
        }
        else
        {
            padX = 16.0;
            padY = 7.0;
            minW = 86.0;
            minH = 30.0;
        }

        var labelExtraHeight = node.Labels.Count > 0 ? 20.0 : 0.0;
        var contentW = Math.Max(textSize.Width + extraLeft + extraRight, node.RenderedImageWidth);
        node.Width = Math.Max(minW, contentW + padX * 2);
        node.Height = Math.Max(minH, textSize.Height + padY * 2 + labelExtraHeight + imgExtraHeight);

        for (var i = 0; i < node.Children.Count; i++)
        {
            var childBranchIdx = depth == 0 ? i : branchIndex;
            MeasureTree(node.Children[i], depth + 1, childBranchIdx, isFloating);
        }
    }

    private void LayoutMindomoBalanced(TopicNode root)
    {
        root.X = -root.Width / 2.0;
        root.Y = -root.Height / 2.0;
        root.EffectiveSide = BranchSide.Right;

        if (root.IsCollapsed || root.Children.Count == 0) return;

        var rightBranches = new List<TopicNode>();
        var leftBranches = new List<TopicNode>();

        // Pre-compute heights so Auto branches balance symmetrically
        var subtreeHeights = new Dictionary<string, double>();
        foreach (var child in root.Children)
        {
            subtreeHeights[child.Id] = MeasureHorizontalSubtreeHeight(child);
        }

        var rightTotalH = 0.0;
        var leftTotalH = 0.0;

        foreach (var child in root.Children)
        {
            if (child.Side == BranchSide.Right)
            {
                rightBranches.Add(child);
                rightTotalH += subtreeHeights[child.Id];
            }
            else if (child.Side == BranchSide.Left)
            {
                leftBranches.Add(child);
                leftTotalH += subtreeHeights[child.Id];
            }
            else
            {
                // Auto: place on lighter side (right first)
                if (rightTotalH <= leftTotalH)
                {
                    rightBranches.Add(child);
                    rightTotalH += subtreeHeights[child.Id];
                }
                else
                {
                    leftBranches.Add(child);
                    leftTotalH += subtreeHeights[child.Id];
                }
            }
        }

        PositionMainBranches(root, rightBranches, BranchSide.Right, subtreeHeights);
        PositionMainBranches(root, leftBranches, BranchSide.Left, subtreeHeights);
    }

    private void LayoutSingleSideTree(TopicNode root, BranchSide side)
    {
        root.X = -root.Width / 2.0;
        root.Y = -root.Height / 2.0;
        root.EffectiveSide = side;

        if (root.IsCollapsed || root.Children.Count == 0) return;

        var subtreeHeights = new Dictionary<string, double>();
        foreach (var child in root.Children)
        {
            subtreeHeights[child.Id] = MeasureHorizontalSubtreeHeight(child);
        }

        PositionMainBranches(root, root.Children, side, subtreeHeights);
    }

    private void LayoutFloatingTree(TopicNode floatingRoot)
    {
        floatingRoot.X = floatingRoot.FloatingX;
        floatingRoot.Y = floatingRoot.FloatingY;
        floatingRoot.EffectiveSide = BranchSide.Right;

        if (floatingRoot.IsCollapsed || floatingRoot.Children.Count == 0) return;

        var totalH = MeasureChildrenHeight(floatingRoot);
        var startY = floatingRoot.Bounds.CenterY - totalH / 2.0;
        PositionHorizontalChildren(floatingRoot, BranchSide.Right, startY);
    }

    private void PositionMainBranches(
        TopicNode root,
        List<TopicNode> branches,
        BranchSide side,
        Dictionary<string, double> subtreeHeights)
    {
        if (branches.Count == 0) return;

        var mainVGap = MainBranchVerticalGap * _spacingScale;
        var rootHGap = RootHorizontalGap * _spacingScale;

        var totalHeight = branches.Sum(b => subtreeHeights[b.Id]) +
                          Math.Max(0, branches.Count - 1) * mainVGap;

        var curY = root.Bounds.CenterY - totalHeight / 2.0;
        var count = branches.Count;

        for (var i = 0; i < count; i++)
        {
            var branch = branches[i];
            var h = subtreeHeights[branch.Id];
            var centerY = curY + h / 2.0;

            // Gentle organic radial spread so top/bottom L1 branches fan gracefully like Mindomo
            var normalizedOffset = count > 1 ? Math.Abs((i / (double)(count - 1)) * 2.0 - 1.0) : 0.0;
            var radialBonus = normalizedOffset * 28.0 * _spacingScale;
            var gap = rootHGap + radialBonus;

            branch.EffectiveSide = side;
            branch.X = side == BranchSide.Right
                ? root.Bounds.Right + gap
                : root.Bounds.Left - gap - branch.Width;
            branch.Y = centerY - branch.Height / 2.0;

            if (!branch.IsCollapsed && branch.Children.Count > 0)
            {
                var childrenH = MeasureChildrenHeight(branch);
                var childStartY = branch.Bounds.CenterY - childrenH / 2.0;
                PositionHorizontalChildren(branch, side, childStartY);
            }

            curY += h + mainVGap;
        }
    }

    private double MeasureHorizontalSubtreeHeight(TopicNode node)
    {
        var pad = node.HasBoundary ? BoundaryPadding * 2 : 0.0;
        if (node.IsCollapsed || node.Children.Count == 0)
        {
            return node.Height + pad;
        }

        var childrenH = MeasureChildrenHeight(node);
        return Math.Max(node.Height, childrenH) + pad;
    }

    private double MeasureChildrenHeight(TopicNode parent)
    {
        var vGap = SubtopicVerticalGap * _spacingScale;
        var total = 0.0;
        for (var i = 0; i < parent.Children.Count; i++)
        {
            total += MeasureHorizontalSubtreeHeight(parent.Children[i]);
            if (i < parent.Children.Count - 1)
            {
                total += vGap;
            }
        }
        return total;
    }

    private void PositionHorizontalChildren(TopicNode parent, BranchSide side, double startY)
    {
        var hGap = SubtopicHorizontalGap * _spacingScale;
        var vGap = SubtopicVerticalGap * _spacingScale;
        var curY = startY;
        foreach (var child in parent.Children)
        {
            child.EffectiveSide = side;
            var childSubtreeH = MeasureHorizontalSubtreeHeight(child);
            var centerY = curY + childSubtreeH / 2.0;

            var gap = hGap + (child.HasBoundary ? BoundaryPadding : 0.0);
            child.X = side == BranchSide.Right
                ? parent.Bounds.Right + gap
                : parent.Bounds.Left - gap - child.Width;
            child.Y = centerY - child.Height / 2.0;

            if (!child.IsCollapsed && child.Children.Count > 0)
            {
                var grandH = MeasureChildrenHeight(child);
                var grandStartY = child.Bounds.CenterY - grandH / 2.0;
                PositionHorizontalChildren(child, side, grandStartY);
            }

            curY += childSubtreeH + vGap;
        }
    }

    private void LayoutOrgChart(TopicNode root)
    {
        root.X = -root.Width / 2.0;
        root.Y = -root.Height / 2.0;
        root.EffectiveSide = BranchSide.Right;

        if (root.IsCollapsed || root.Children.Count == 0) return;

        var totalW = MeasureOrgChildrenWidth(root);
        var startX = root.Bounds.CenterX - totalW / 2.0;
        PositionOrgChildren(root, startX);
    }

    private double MeasureOrgSubtreeWidth(TopicNode node)
    {
        var pad = node.HasBoundary ? BoundaryPadding * 2 : 0.0;
        if (node.IsCollapsed || node.Children.Count == 0)
        {
            return node.Width + pad;
        }

        var childrenW = MeasureOrgChildrenWidth(node);
        return Math.Max(node.Width, childrenW) + pad;
    }

    private double MeasureOrgChildrenWidth(TopicNode parent)
    {
        var total = 0.0;
        for (var i = 0; i < parent.Children.Count; i++)
        {
            total += MeasureOrgSubtreeWidth(parent.Children[i]);
            if (i < parent.Children.Count - 1) total += OrgHorizontalGap;
        }
        return total;
    }

    private void PositionOrgChildren(TopicNode parent, double startX)
    {
        var curX = startX;
        var childY = parent.Bounds.Bottom + OrgVerticalGap;

        foreach (var child in parent.Children)
        {
            child.EffectiveSide = BranchSide.Right;
            var subW = MeasureOrgSubtreeWidth(child);
            var centerX = curX + subW / 2.0;

            child.X = centerX - child.Width / 2.0;
            child.Y = childY + (child.HasBoundary ? BoundaryPadding : 0.0);

            if (!child.IsCollapsed && child.Children.Count > 0)
            {
                var grandW = MeasureOrgChildrenWidth(child);
                PositionOrgChildren(child, child.Bounds.CenterX - grandW / 2.0);
            }

            curX += subW + OrgHorizontalGap;
        }
    }

    private void ComputeSubtreeBoundsAndBadges(TopicNode node, LayoutMode layoutMode)
    {
        // Compute interactive badge hitboxes inside/around node
        var padX = node.Depth == 0 ? 18.0 : (GetEffectiveShape(node) == TopicShape.Underline ? 6.0 : 10.0);
        var leftCursor = node.X + padX;
        var centerY = node.Y + node.Height / 2.0;

        if (node.IsTask)
        {
            node.CheckboxBounds = new LayoutRect(leftCursor, centerY - 7, 14, 14);
        }
        else
        {
            node.CheckboxBounds = default;
        }

        var rightCursor = node.X + node.Width - padX;
        if (!string.IsNullOrWhiteSpace(node.Hyperlink))
        {
            rightCursor -= 16;
            node.LinkBadgeBounds = new LayoutRect(rightCursor, centerY - 8, 16, 16);
            rightCursor -= 2;
        }
        else
        {
            node.LinkBadgeBounds = default;
        }

        if (!string.IsNullOrWhiteSpace(node.Notes))
        {
            rightCursor -= 16;
            node.NoteBadgeBounds = new LayoutRect(rightCursor, centerY - 8, 16, 16);
            rightCursor -= 2;
        }
        else
        {
            node.NoteBadgeBounds = default;
        }

        if (node.Attachments.Count > 0)
        {
            rightCursor -= 16;
            node.AttachmentBadgeBounds = new LayoutRect(rightCursor, centerY - 8, 16, 16);
        }
        else
        {
            node.AttachmentBadgeBounds = default;
        }

        if (node.Children.Count > 0 && node.Depth > 0)
        {
            const double btnSize = 16.0;
            if (layoutMode == LayoutMode.OrgChart)
            {
                node.CollapseButtonBounds = new LayoutRect(
                    node.Bounds.CenterX - btnSize / 2.0,
                    node.Bounds.Bottom + 2,
                    btnSize,
                    btnSize);
            }
            else if (node.EffectiveSide == BranchSide.Right)
            {
                var bx = node.Bounds.Right + 2;
                var by = GetEffectiveShape(node) == TopicShape.Underline
                    ? node.Bounds.Bottom - btnSize / 2.0
                    : centerY - btnSize / 2.0;
                node.CollapseButtonBounds = new LayoutRect(bx, by, btnSize, btnSize);
            }
            else
            {
                var bx = node.Bounds.Left - btnSize - 2;
                var by = GetEffectiveShape(node) == TopicShape.Underline
                    ? node.Bounds.Bottom - btnSize / 2.0
                    : centerY - btnSize / 2.0;
                node.CollapseButtonBounds = new LayoutRect(bx, by, btnSize, btnSize);
            }
        }
        else
        {
            node.CollapseButtonBounds = default;
        }

        var bounds = node.Bounds;
        if (node.CollapseButtonBounds.Width > 0)
        {
            bounds = LayoutRect.Union(bounds, node.CollapseButtonBounds);
        }

        if (!node.IsCollapsed)
        {
            foreach (var child in node.Children)
            {
                ComputeSubtreeBoundsAndBadges(child, layoutMode);
                bounds = LayoutRect.Union(bounds, child.SubtreeBounds);
            }
        }

        if (node.HasBoundary)
        {
            bounds = bounds.Inflate(BoundaryPadding, BoundaryPadding);
        }

        node.SubtreeBounds = bounds;
    }
}
