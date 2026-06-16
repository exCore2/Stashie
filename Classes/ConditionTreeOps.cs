using System.Collections.Generic;

namespace Stashie.Classes;

// Pure structural mutations on a ConditionNode tree. No ImGui, no I/O — unit-testable.
// All identity is reference identity (ConditionNode does not override Equals).
public static class ConditionTreeOps
{
    public static bool IsGroup(ConditionNode n) => n != null && (n.Kind == "And" || n.Kind == "Or");

    public static Dictionary<ConditionNode, ConditionNode> BuildParentMap(ConditionNode root)
    {
        var map = new Dictionary<ConditionNode, ConditionNode>();
        void Walk(ConditionNode n)
        {
            if (n?.Children == null) return;
            foreach (var c in n.Children) { map[c] = n; Walk(c); }
        }
        Walk(root);
        return map;
    }

    // All groups in pre-order (root first).
    public static List<ConditionNode> Groups(ConditionNode root)
    {
        var list = new List<ConditionNode>();
        void Walk(ConditionNode n)
        {
            if (!IsGroup(n)) return;
            list.Add(n);
            if (n.Children == null) return;
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        return list;
    }

    // True if 'ancestor' is 'node' or contains it anywhere in its subtree.
    public static bool Contains(ConditionNode ancestor, ConditionNode node)
    {
        if (ancestor == null) return false;
        if (ReferenceEquals(ancestor, node)) return true;
        if (ancestor.Children == null) return false;
        foreach (var c in ancestor.Children)
            if (Contains(c, node)) return true;
        return false;
    }

    // Replace 'node' in parent.Children with a new group of 'kind' that contains 'node'.
    public static ConditionNode Wrap(ConditionNode parent, ConditionNode node, string kind)
    {
        if (parent?.Children == null) return null;
        var idx = parent.Children.IndexOf(node);
        if (idx < 0) return null;
        var group = new ConditionNode { Kind = kind, Children = [node] };
        parent.Children[idx] = group;
        return group;
    }

    public static void Convert(ConditionNode group)
    {
        if (!IsGroup(group)) return;
        if (group.Kind == "And") group.Kind = "Or";
        else group.Kind = "And";
    }

    // Reparent 'node' to the end of 'dest'. Rejected if dest is not a group, or moving
    // would create a cycle (dest == node or a descendant of node), or dest is the current parent.
    public static bool Move(ConditionNode root, ConditionNode node, ConditionNode dest)
    {
        if (!IsGroup(dest)) return false;
        if (Contains(node, dest)) return false;
        var map = BuildParentMap(root);
        if (!map.TryGetValue(node, out var parent)) return false;
        if (ReferenceEquals(parent, dest)) return false;
        parent.Children.Remove(node);
        dest.Children.Add(node);
        return true;
    }

    // Safe only when parent has the same connective, or the group has <=1 child —
    // otherwise inlining would silently change boolean meaning.
    public static bool CanUngroup(ConditionNode root, ConditionNode group)
    {
        if (!IsGroup(group)) return false;
        var map = BuildParentMap(root);
        if (!map.TryGetValue(group, out var parent)) return false; // root can't ungroup
        return parent.Kind == group.Kind || group.Children.Count <= 1;
    }

    public static bool Ungroup(ConditionNode root, ConditionNode group)
    {
        if (!CanUngroup(root, group)) return false;
        var parent = BuildParentMap(root)[group];
        var idx = parent.Children.IndexOf(group);
        parent.Children.RemoveAt(idx);
        parent.Children.InsertRange(idx, group.Children);
        return true;
    }

    public static bool Delete(ConditionNode root, ConditionNode node)
    {
        var map = BuildParentMap(root);
        if (!map.TryGetValue(node, out var parent)) return false;
        return parent.Children.Remove(node);
    }

    // Replace 'oldNode' with 'newNode' in its parent. Returns true if replaced.
    public static bool Replace(ConditionNode root, ConditionNode oldNode, ConditionNode newNode)
    {
        if (newNode == null) return false;
        var map = BuildParentMap(root);
        if (!map.TryGetValue(oldNode, out var parent)) return false;
        var idx = parent.Children.IndexOf(oldNode);
        if (idx < 0) return false;
        parent.Children[idx] = newNode;
        return true;
    }
}
