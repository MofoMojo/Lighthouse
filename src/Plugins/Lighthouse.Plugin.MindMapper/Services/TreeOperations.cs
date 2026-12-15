using MindMapper.Models;

namespace MindMapper.Services;

public enum NavDirection
{
    Up,
    Down,
    Left,
    Right
}

public enum DropPosition
{
    Inside = 0,
    Before = 1,
    After = 2
}

public static class TreeOperations
{
    public static TopicNode? FindNode(MindMapDocument doc, string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var found = FindNodeInTree(doc.Root, id);
        if (found != null) return found;

        foreach (var f in doc.FloatingTopics)
        {
            found = FindNodeInTree(f, id);
            if (found != null) return found;
        }
        return null;
    }

    public static TopicNode? FindNodeInTree(TopicNode root, string id)
    {
        if (root.Id == id) return root;
        foreach (var child in root.Children)
        {
            var found = FindNodeInTree(child, id);
            if (found != null) return found;
        }
        return null;
    }

    public static TopicNode? FindParent(MindMapDocument doc, string childId)
    {
        var parent = FindParentInTree(doc.Root, childId);
        if (parent != null) return parent;

        foreach (var f in doc.FloatingTopics)
        {
            parent = FindParentInTree(f, childId);
            if (parent != null) return parent;
        }
        return null;
    }

    public static TopicNode? FindParentInTree(TopicNode current, string childId)
    {
        foreach (var child in current.Children)
        {
            if (child.Id == childId) return current;
            var found = FindParentInTree(child, childId);
            if (found != null) return found;
        }
        return null;
    }

    public static IEnumerable<TopicNode> EnumerateVisibleNodes(MindMapDocument doc)
    {
        foreach (var n in EnumerateVisibleSubtree(doc.Root))
            yield return n;

        foreach (var f in doc.FloatingTopics)
        {
            foreach (var n in EnumerateVisibleSubtree(f))
                yield return n;
        }
    }

    public static IEnumerable<TopicNode> EnumerateVisibleSubtree(TopicNode node)
    {
        yield return node;
        if (node.IsCollapsed) yield break;

        foreach (var child in node.Children)
        {
            foreach (var desc in EnumerateVisibleSubtree(child))
                yield return desc;
        }
    }

    public static IEnumerable<TopicNode> EnumerateAllNodes(MindMapDocument doc)
    {
        foreach (var n in EnumerateAllSubtree(doc.Root))
            yield return n;

        foreach (var f in doc.FloatingTopics)
        {
            foreach (var n in EnumerateAllSubtree(f))
                yield return n;
        }
    }

    public static IEnumerable<TopicNode> EnumerateAllSubtree(TopicNode node)
    {
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var desc in EnumerateAllSubtree(child))
                yield return desc;
        }
    }

    public static TopicNode InsertChild(TopicNode parent, string text = "Subtopic", BranchSide side = BranchSide.Auto)
    {
        parent.IsCollapsed = false;
        var child = new TopicNode { Text = text, Side = side };
        parent.Children.Add(child);
        return child;
    }

    public static TopicNode InsertSibling(MindMapDocument doc, TopicNode reference, bool insertAbove, string text = "Topic")
    {
        var parent = FindParent(doc, reference.Id);
        if (parent == null)
        {
            // Root (or floating root) selected: Enter adds a child topic
            return InsertChild(reference, text);
        }

        var index = parent.Children.IndexOf(reference);
        var insertIndex = insertAbove ? Math.Max(0, index) : index + 1;
        var sibling = new TopicNode
        {
            Text = text,
            Side = parent.Id == doc.Root.Id ? reference.EffectiveSide : BranchSide.Auto
        };
        parent.Children.Insert(insertIndex, sibling);
        return sibling;
    }

    public static TopicNode? InsertParent(MindMapDocument doc, TopicNode node, string text = "Parent Topic")
    {
        var parent = FindParent(doc, node.Id);
        if (parent == null) return null; // Cannot wrap root

        var index = parent.Children.IndexOf(node);
        var wrapper = new TopicNode
        {
            Text = text,
            Side = parent.Id == doc.Root.Id ? node.EffectiveSide : BranchSide.Auto
        };
        node.Side = BranchSide.Auto;
        wrapper.Children.Add(node);
        parent.Children[index] = wrapper;
        return wrapper;
    }

    public static TopicNode? DeleteNode(MindMapDocument doc, TopicNode node)
    {
        if (node.Id == doc.Root.Id) return doc.Root;

        var removedIds = EnumerateAllSubtree(node).Select(n => n.Id).ToHashSet();
        doc.Relationships.RemoveAll(r => removedIds.Contains(r.SourceId) || removedIds.Contains(r.TargetId));
        foreach (var b in doc.Boundaries) b.NodeIds.RemoveAll(id => removedIds.Contains(id));
        doc.Boundaries.RemoveAll(b => b.NodeIds.Count == 0);
        foreach (var s in doc.Summaries) s.NodeIds.RemoveAll(id => removedIds.Contains(id));
        doc.Summaries.RemoveAll(s => s.NodeIds.Count == 0);

        // Check floating root
        var floatingIdx = doc.FloatingTopics.IndexOf(node);
        if (floatingIdx >= 0)
        {
            doc.FloatingTopics.RemoveAt(floatingIdx);
            return doc.Root;
        }

        var parent = FindParent(doc, node.Id);
        if (parent == null) return doc.Root;

        var idx = parent.Children.IndexOf(node);
        parent.Children.RemoveAt(idx);

        if (parent.Children.Count == 0) return parent;
        return parent.Children[Math.Min(idx, parent.Children.Count - 1)];
    }

    public static TopicNode? DuplicateNode(MindMapDocument doc, TopicNode node)
    {
        var parent = FindParent(doc, node.Id);
        if (parent == null) return null;

        var clone = node.CloneWithNewIds();
        var idx = parent.Children.IndexOf(node);
        parent.Children.Insert(idx + 1, clone);
        return clone;
    }

    public static TopicNode InsertSiblingWithSameStyle(MindMapDocument doc, TopicNode reference, string text = "Topic")
    {
        var sibling = InsertSibling(doc, reference, insertAbove: false, text: text);
        sibling.Style = reference.Style.Clone();
        return sibling;
    }

    public static TopicBoundary? AddOrToggleBoundary(MindMapDocument doc, IReadOnlyList<TopicNode> nodes)
    {
        var ids = nodes
            .Where(n => n.Id != doc.Root.Id)
            .Select(n => n.Id)
            .Distinct()
            .ToList();
        if (ids.Count == 0) return null;

        var idSet = ids.ToHashSet();
        var existing = doc.Boundaries.FirstOrDefault(b => b.NodeIds.Count == idSet.Count && b.NodeIds.All(idSet.Contains));
        if (existing != null)
        {
            doc.Boundaries.Remove(existing);
            return null;
        }

        // Also migrate legacy single-node HasBoundary if set
        if (ids.Count == 1 && nodes[0].HasBoundary)
        {
            nodes[0].HasBoundary = false;
            return null;
        }

        var boundary = new TopicBoundary { NodeIds = ids };
        doc.Boundaries.Add(boundary);
        return boundary;
    }

    public static TopicSummary? AddSummary(MindMapDocument doc, IReadOnlyList<TopicNode> nodes, string text = "Summary")
    {
        var ids = nodes
            .Where(n => n.Id != doc.Root.Id)
            .Select(n => n.Id)
            .Distinct()
            .ToList();
        if (ids.Count == 0) return null;

        var summary = new TopicSummary
        {
            NodeIds = ids,
            Text = text
        };
        doc.Summaries.Add(summary);
        return summary;
    }

    public static bool MoveSiblingOrder(MindMapDocument doc, TopicNode node, int delta)
    {
        var parent = FindParent(doc, node.Id);
        if (parent == null) return false;

        // For Level-1 radial/custom nodes, reorder within same side so Ctrl+Up/Down feels visual!
        if (parent.Id == doc.Root.Id && doc.Layout is LayoutMode.MindomoBalanced or LayoutMode.Custom)
        {
            var sameSide = parent.Children.Where(c => c.EffectiveSide == node.EffectiveSide).ToList();
            var sideIdx = sameSide.IndexOf(node);
            var targetSideIdx = sideIdx + delta;
            if (targetSideIdx < 0 || targetSideIdx >= sameSide.Count) return false;

            var swapWith = sameSide[targetSideIdx];
            var idxA = parent.Children.IndexOf(node);
            var idxB = parent.Children.IndexOf(swapWith);
            (parent.Children[idxA], parent.Children[idxB]) = (parent.Children[idxB], parent.Children[idxA]);
            return true;
        }

        var idx = parent.Children.IndexOf(node);
        var newIdx = idx + delta;
        if (newIdx < 0 || newIdx >= parent.Children.Count) return false;

        parent.Children.RemoveAt(idx);
        parent.Children.Insert(newIdx, node);
        return true;
    }

    public static bool MoveNodeHorizontal(MindMapDocument doc, TopicNode node, bool moveRight)
    {
        var parent = FindParent(doc, node.Id);
        if (parent == null) return false;

        // If direct child of root in Balanced/Custom, Ctrl+Left / Ctrl+Right switches branch side (and promotes to Custom)
        if (parent.Id == doc.Root.Id && doc.Layout is LayoutMode.MindomoBalanced or LayoutMode.Custom)
        {
            var desiredSide = moveRight ? BranchSide.Right : BranchSide.Left;
            if (node.EffectiveSide != desiredSide)
            {
                PinAllMainBranchSidesAndSwitchToCustom(doc);
                node.Side = desiredSide;
                return true;
            }
            return false;
        }

        // Otherwise indent/outdent relative to branch direction
        var isIndent = (node.EffectiveSide == BranchSide.Right && moveRight) ||
                       (node.EffectiveSide == BranchSide.Left && !moveRight);

        if (isIndent)
        {
            var idx = parent.Children.IndexOf(node);
            if (idx <= 0) return false;
            var newParent = parent.Children[idx - 1];
            parent.Children.RemoveAt(idx);
            newParent.IsCollapsed = false;
            newParent.Children.Add(node);
            return true;
        }
        else
        {
            var grandParent = FindParent(doc, parent.Id);
            if (grandParent == null) return false;
            var parentIdx = grandParent.Children.IndexOf(parent);
            parent.Children.Remove(node);
            if (grandParent.Id == doc.Root.Id)
            {
                node.Side = parent.EffectiveSide;
            }
            grandParent.Children.Insert(parentIdx + 1, node);
            return true;
        }
    }

    public static void PinAllMainBranchSidesAndSwitchToCustom(MindMapDocument doc)
    {
        if (doc.Layout == LayoutMode.MindomoBalanced)
        {
            foreach (var child in doc.Root.Children)
            {
                child.Side = child.EffectiveSide;
            }
            doc.Layout = LayoutMode.Custom;
        }
    }

    public static void BalanceChildren(MindMapDocument doc, TopicNode node, bool recursive)
    {
        if (node.Id == doc.Root.Id)
        {
            foreach (var child in node.Children)
            {
                child.Side = BranchSide.Auto;
            }
            if (doc.Layout == LayoutMode.Custom)
            {
                doc.Layout = LayoutMode.MindomoBalanced;
            }
        }
        else if (node.Children.Count > 2)
        {
            // Arrange children symmetrically by subtree weight (heaviest centered, lighter flanking above & below)
            var byWeight = node.Children
                .OrderByDescending(c => 1 + c.CountDescendants())
                .ToList();

            var balanced = new LinkedList<TopicNode>();
            var addFirst = false;
            foreach (var item in byWeight)
            {
                item.Side = BranchSide.Auto;
                if (balanced.Count == 0 || !addFirst)
                    balanced.AddLast(item);
                else
                    balanced.AddFirst(item);
                addFirst = !addFirst;
            }
            node.Children = balanced.ToList();
        }
        else
        {
            foreach (var child in node.Children) child.Side = BranchSide.Auto;
        }

        if (recursive)
        {
            foreach (var child in node.Children)
            {
                BalanceChildren(doc, child, recursive: true);
            }
        }
    }

    public static bool ReparentNode(MindMapDocument doc, TopicNode node, TopicNode newParent, BranchSide? forceSide = null)
    {
        if (node.Id == doc.Root.Id || node.Id == newParent.Id) return false;
        if (IsDescendant(node, newParent.Id)) return false; // Prevent cycles

        // Pin existing L1 sides & switch to Custom so untouched branches never auto-rebalance
        if (newParent.Id == doc.Root.Id || FindParent(doc, node.Id)?.Id == doc.Root.Id)
        {
            PinAllMainBranchSidesAndSwitchToCustom(doc);
        }

        // Detach from floating or old parent
        if (!doc.FloatingTopics.Remove(node))
        {
            var oldParent = FindParent(doc, node.Id);
            oldParent?.Children.Remove(node);
        }

        node.IsFloating = false;
        if (newParent.Id == doc.Root.Id && forceSide.HasValue)
        {
            node.Side = forceSide.Value;
        }
        else if (newParent.Id != doc.Root.Id)
        {
            node.Side = BranchSide.Auto;
        }

        newParent.IsCollapsed = false;
        newParent.Children.Add(node);
        return true;
    }

    public static bool MoveNodeRelativeTo(
        MindMapDocument doc,
        TopicNode node,
        TopicNode target,
        DropPosition position,
        BranchSide? forceRootSide = null)
    {
        if (position == DropPosition.Inside || target.Id == doc.Root.Id)
        {
            return ReparentNode(doc, node, target, forceRootSide);
        }

        if (node.Id == doc.Root.Id || node.Id == target.Id) return false;
        if (IsDescendant(node, target.Id)) return false;

        var targetParent = FindParent(doc, target.Id);
        if (targetParent == null) return false;

        // Pin existing L1 sides & switch to Custom so moving a branch allows off-balance layouts without shifting others
        if (targetParent.Id == doc.Root.Id || FindParent(doc, node.Id)?.Id == doc.Root.Id)
        {
            PinAllMainBranchSidesAndSwitchToCustom(doc);
        }

        if (!doc.FloatingTopics.Remove(node))
        {
            var oldParent = FindParent(doc, node.Id);
            oldParent?.Children.Remove(node);
        }

        node.IsFloating = false;
        if (targetParent.Id == doc.Root.Id)
        {
            node.Side = target.EffectiveSide;
        }
        else
        {
            node.Side = BranchSide.Auto;
        }

        var targetIdx = targetParent.Children.IndexOf(target);
        if (targetIdx < 0)
        {
            targetParent.Children.Add(node);
            return true;
        }

        var insertIdx = position == DropPosition.Before ? targetIdx : targetIdx + 1;
        targetParent.Children.Insert(insertIdx, node);
        return true;
    }

    public static bool DetachTopic(MindMapDocument doc, TopicNode node)
    {
        if (node.Id == doc.Root.Id || doc.FloatingTopics.Contains(node)) return false;

        var parent = FindParent(doc, node.Id);
        if (parent == null) return false;

        parent.Children.Remove(node);
        node.FloatingX = node.X;
        node.FloatingY = node.Y;
        node.Side = BranchSide.Right;
        node.IsFloating = true;
        doc.FloatingTopics.Add(node);
        return true;
    }

    public static (AnchorSide SourceAnchor, AnchorSide TargetAnchor) ComputeSmartAnchors(
        TopicNode src,
        TopicNode dst,
        TopicNode root)
    {
        var dx = dst.Bounds.CenterX - src.Bounds.CenterX;
        var dy = dst.Bounds.CenterY - src.Bounds.CenterY;

        var srcOnRight = src.Id == root.Id
            ? dst.Bounds.CenterX >= root.Bounds.CenterX
            : src.Bounds.CenterX >= root.Bounds.CenterX;
        var dstOnRight = dst.Id == root.Id
            ? src.Bounds.CenterX >= root.Bounds.CenterX
            : dst.Bounds.CenterX >= root.Bounds.CenterX;

        // Directly stacked vertically with a small gap -> Bottom of top topic <-> Top of bottom topic
        var horizOverlap = Math.Min(src.Bounds.Right, dst.Bounds.Right) - Math.Max(src.Bounds.Left, dst.Bounds.Left);
        var vertGap = Math.Max(dst.Bounds.Top - src.Bounds.Bottom, src.Bounds.Top - dst.Bounds.Bottom);
        if (horizOverlap > -24.0 && vertGap >= -4.0 && vertGap <= 64.0 && Math.Abs(dy) > 10.0)
        {
            return dy > 0
                ? (AnchorSide.Bottom, AnchorSide.Top)
                : (AnchorSide.Top, AnchorSide.Bottom);
        }

        // Opposite sides of the central topic -> connect facing edges (or Top/Bottom if strongly vertical)
        if (srcOnRight != dstOnRight)
        {
            if (Math.Abs(dy) > Math.Abs(dx) * 1.4)
            {
                return dy > 0 ? (AnchorSide.Bottom, AnchorSide.Top) : (AnchorSide.Top, AnchorSide.Bottom);
            }
            return srcOnRight
                ? (AnchorSide.Left, AnchorSide.Right)
                : (AnchorSide.Right, AnchorSide.Left);
        }

        // Same side of the central topic -> default to outer edges (Right->Right on right side, Left->Left on left side)
        var outerSide = srcOnRight ? AnchorSide.Right : AnchorSide.Left;
        return (outerSide, outerSide);
    }

    public static bool IsDescendant(TopicNode ancestor, string candidateId)
    {
        foreach (var child in ancestor.Children)
        {
            if (child.Id == candidateId || IsDescendant(child, candidateId)) return true;
        }
        return false;
    }

    public static void FoldToLevel(TopicNode root, int maxVisibleDepth)
    {
        // maxVisibleDepth <= 0 or >= 4 => expand all
        void Apply(TopicNode node, int depth)
        {
            if (maxVisibleDepth >= 4)
            {
                node.IsCollapsed = false;
            }
            else
            {
                node.IsCollapsed = depth >= maxVisibleDepth && node.Children.Count > 0;
            }

            foreach (var child in node.Children)
            {
                Apply(child, depth + 1);
            }
        }

        Apply(root, 0);
    }

    public static TopicNode? Navigate(MindMapDocument doc, TopicNode current, NavDirection dir)
    {
        if (doc.Layout == LayoutMode.OrgChart)
        {
            return NavigateOrgChart(doc, current, dir);
        }

        var parent = FindParent(doc, current.Id);

        if (current.Id == doc.Root.Id)
        {
            if (dir == NavDirection.Right)
            {
                var rightChildren = current.Children.Where(c => c.EffectiveSide == BranchSide.Right).ToList();
                return rightChildren.Count > 0 ? rightChildren[rightChildren.Count / 2] : current;
            }
            if (dir == NavDirection.Left)
            {
                var leftChildren = current.Children.Where(c => c.EffectiveSide == BranchSide.Left).ToList();
                return leftChildren.Count > 0 ? leftChildren[leftChildren.Count / 2] : current;
            }
            return current;
        }

        var side = current.EffectiveSide;
        var towardsChildren = (side == BranchSide.Right && dir == NavDirection.Right) ||
                              (side == BranchSide.Left && dir == NavDirection.Left);
        var towardsParent = (side == BranchSide.Right && dir == NavDirection.Left) ||
                            (side == BranchSide.Left && dir == NavDirection.Right);

        if (towardsChildren)
        {
            if (!current.IsCollapsed && current.Children.Count > 0)
            {
                return current.Children[current.Children.Count / 2];
            }
            return current;
        }

        if (towardsParent)
        {
            return parent ?? current;
        }

        // Up / Down among visible siblings on same side
        if (parent != null)
        {
            var siblings = parent.Id == doc.Root.Id
                ? parent.Children.Where(c => c.EffectiveSide == side).ToList()
                : parent.Children;

            var idx = siblings.IndexOf(current);
            if (dir == NavDirection.Up && idx > 0) return siblings[idx - 1];
            if (dir == NavDirection.Down && idx >= 0 && idx < siblings.Count - 1) return siblings[idx + 1];
        }

        // Fallback: spatially closest visible node in that direction
        return FindSpatiallyClosest(doc, current, dir) ?? current;
    }

    private static TopicNode NavigateOrgChart(MindMapDocument doc, TopicNode current, NavDirection dir)
    {
        var parent = FindParent(doc, current.Id);
        if (dir == NavDirection.Up) return parent ?? current;
        if (dir == NavDirection.Down)
        {
            return !current.IsCollapsed && current.Children.Count > 0
                ? current.Children[current.Children.Count / 2]
                : current;
        }

        if (parent != null)
        {
            var idx = parent.Children.IndexOf(current);
            if (dir == NavDirection.Left && idx > 0) return parent.Children[idx - 1];
            if (dir == NavDirection.Right && idx >= 0 && idx < parent.Children.Count - 1) return parent.Children[idx + 1];
        }
        return current;
    }

    private static TopicNode? FindSpatiallyClosest(MindMapDocument doc, TopicNode current, NavDirection dir)
    {
        var cx = current.Bounds.CenterX;
        var cy = current.Bounds.CenterY;
        TopicNode? best = null;
        var bestScore = double.MaxValue;

        foreach (var candidate in EnumerateVisibleNodes(doc))
        {
            if (candidate.Id == current.Id) continue;
            var dx = candidate.Bounds.CenterX - cx;
            var dy = candidate.Bounds.CenterY - cy;

            var valid = dir switch
            {
                NavDirection.Up => dy < -5,
                NavDirection.Down => dy > 5,
                NavDirection.Left => dx < -5,
                NavDirection.Right => dx > 5,
                _ => false
            };

            if (!valid) continue;
            var score = dir is NavDirection.Up or NavDirection.Down
                ? Math.Abs(dy) + Math.Abs(dx) * 2.5
                : Math.Abs(dx) + Math.Abs(dy) * 2.5;

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    public static List<TopicNode> Search(MindMapDocument doc, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return new List<TopicNode>();
        var q = query.Trim();
        return EnumerateAllNodes(doc)
            .Where(n =>
                n.Text.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                n.Notes.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                n.Hyperlink.Contains(q, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static void ExpandPathToNode(MindMapDocument doc, string nodeId)
    {
        var currentId = nodeId;
        while (true)
        {
            var parent = FindParent(doc, currentId);
            if (parent == null) break;
            parent.IsCollapsed = false;
            currentId = parent.Id;
        }
    }
}
