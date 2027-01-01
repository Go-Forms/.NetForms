using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

public static partial class ToolStripManager
{
    // A merge moves actual items (including a hosted control and any event handlers).
    // Remember each collection index immediately before the move and undo in reverse order.
    private sealed record Move(ToolStripItem Item, ToolStrip PreviousOwner, int PreviousIndex, ToolStrip? Destination);
    private sealed record MergeRecord(ToolStrip Source, List<Move> Moves);
    private static readonly ConditionalWeakTable<ToolStrip, List<MergeRecord>> s_history = new();

    public static bool Merge(ToolStrip sourceToolStrip, string targetName)
    {
        ArgumentNullException.ThrowIfNull(sourceToolStrip);
        ArgumentNullException.ThrowIfNull(targetName);
        return FindToolStrip(targetName) is { } target && Merge(sourceToolStrip, target);
    }

    public static bool Merge(ToolStrip sourceToolStrip, ToolStrip targetToolStrip)
    {
        ArgumentNullException.ThrowIfNull(sourceToolStrip);
        ArgumentNullException.ThrowIfNull(targetToolStrip);
        if (sourceToolStrip == targetToolStrip) throw new ArgumentException("A strip cannot be merged into itself.");
        if (!sourceToolStrip.AllowMerge || !targetToolStrip.AllowMerge) return false;
        Type source = sourceToolStrip.GetType(), target = targetToolStrip.GetType();
        if (!source.IsAssignableFrom(target) && !target.IsAssignableFrom(source)) return false;

        var moves = new List<Move>();
        MergeItems(sourceToolStrip, targetToolStrip, moves);
        if (moves.Count == 0) return false;
        s_history.GetOrCreateValue(targetToolStrip).Add(new MergeRecord(sourceToolStrip, moves));
        return true;
    }

    private static void MergeItems(ToolStrip source, ToolStrip target, List<Move> moves)
    {
        if (source == target) return;
        source.SuspendLayout();
        target.SuspendLayout();
        try
        {
            foreach (var item in source.Items.ToArray())
            {
                if (item.Owner != source) continue;
                int index = item.MergeIndex;
                switch (item.MergeAction)
                {
                    case MergeAction.Append:
                        index = target.Items.Count;
                        break;
                    case MergeAction.Insert:
                        if (index < 0) continue;
                        index = Math.Min(index, target.Items.Count);
                        break;
                    case MergeAction.Replace:
                    case MergeAction.Remove:
                    case MergeAction.MatchOnly:
                        var match = target.Items.FirstOrDefault(other =>
                            string.Equals(item.Text, other.Text, StringComparison.CurrentCultureIgnoreCase));
                        if (match != null) index = target.Items.IndexOf(match);
                        if ((uint)index >= (uint)target.Items.Count) continue;
                        match = target.Items[index];
                        if (item.MergeAction == MergeAction.MatchOnly)
                        {
                            if (item is ToolStripDropDownItem { HasDropDownItems: true } child &&
                                match is ToolStripDropDownItem parent)
                                MergeItems(child.DropDown, parent.DropDown, moves);
                            continue;
                        }
                        moves.Add(new Move(match, target, index, null));
                        target.Items.RemoveAt(index);
                        if (item.MergeAction == MergeAction.Remove) continue;
                        break;
                    default:
                        continue;
                }
                moves.Add(new Move(item, source, source.Items.IndexOf(item), target));
                target.Items.Insert(index, item);
            }
        }
        finally
        {
            target.ResumeLayout();
            source.ResumeLayout();
        }
    }

    public static bool RevertMerge(string targetName) =>
        !string.IsNullOrEmpty(targetName) && FindToolStrip(targetName) is { } target && RevertMerge(target);

    public static bool RevertMerge(ToolStrip targetToolStrip)
    {
        ArgumentNullException.ThrowIfNull(targetToolStrip);
        return Revert(targetToolStrip, null);
    }

    public static bool RevertMerge(ToolStrip targetToolStrip, ToolStrip sourceToolStrip)
    {
        ArgumentNullException.ThrowIfNull(targetToolStrip);
        ArgumentNullException.ThrowIfNull(sourceToolStrip);
        if (targetToolStrip == sourceToolStrip) throw new ArgumentException("A strip cannot be merged into itself.");
        return Revert(targetToolStrip, sourceToolStrip);
    }

    private static bool Revert(ToolStrip target, ToolStrip? source)
    {
        if (!s_history.TryGetValue(target, out var history) || history.Count == 0) return false;
        int first = source == null ? 0 : history.FindLastIndex(entry => entry.Source == source);
        if (first < 0) return false;

        // A later merge may itself replace an item from the requested merge. Undo the
        // dependent merges first, then apply just those later merges to the new target.
        var records = history.GetRange(first, history.Count - first);
        history.RemoveRange(first, records.Count);
        target.SuspendLayout();
        try
        {
            for (int i = records.Count - 1; i >= 0; i--)
            {
                var moves = records[i].Moves;
                for (int j = moves.Count - 1; j >= 0; j--)
                {
                    var move = moves[j];
                    if (move.Item.IsDisposed || move.PreviousOwner.IsDisposed || move.Item.Owner != move.Destination) continue;
                    move.PreviousOwner.Items.Insert(Math.Min(move.PreviousIndex, move.PreviousOwner.Items.Count), move.Item);
                }
            }
            if (source != null)
                for (int i = 1; i < records.Count; i++)
                    if (!records[i].Source.IsDisposed) Merge(records[i].Source, target);
        }
        finally { target.ResumeLayout(); }
        return true;
    }

    internal static void ClearMergeHistory(ToolStrip target) => s_history.Remove(target);
}
