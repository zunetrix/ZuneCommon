using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ZuneCommon.Bars;

public enum BarDropPlace {
    Before,
    After,
    /// <summary>At the end of a bar, or of an item's submenu (a button becomes a submenu).</summary>
    Into,
}

/// <summary>Finds, moves and copies items across bars and submenus.</summary>
public static class BarTree {
    /// <summary>Where an item is: its bar, the submenu item holding it (null at the top of the bar), its list and index.</summary>
    public readonly record struct Location(BarConfig Bar, BarItem? Parent, List<BarItem> List, int Index) {
        public BarItem Item => List[Index];
    }

    public static Location? Find(IList<BarConfig> bars, Guid itemId) {
        foreach (var bar in bars) {
            var found = Find(bar, null, bar.Items, itemId);
            if (found != null)
                return found;
        }
        return null;
    }

    private static Location? Find(BarConfig bar, BarItem? parent, List<BarItem> items, Guid itemId) {
        for (var i = 0; i < items.Count; i++) {
            if (items[i].Id == itemId)
                return new Location(bar, parent, items, i);
            if (items[i].Submenu is { } submenu) {
                var found = Find(bar, items[i], submenu.Items, itemId);
                if (found != null)
                    return found;
            }
        }
        return null;
    }

    public static BarConfig? FindBar(IList<BarConfig> bars, Guid barId) {
        foreach (var bar in bars)
            if (bar.Id == barId)
                return bar;
        return null;
    }

    /// <summary>True when <paramref name="id"/> is <paramref name="item"/> or anything inside its submenus.</summary>
    public static bool Contains(BarItem item, Guid id) {
        if (item.Id == id)
            return true;
        if (item.Submenu == null)
            return false;
        foreach (var child in item.Submenu.Items)
            if (Contains(child, id))
                return true;
        return false;
    }

    /// <summary>
    /// Moves an item next to another item (<see cref="BarDropPlace.Before"/>/<see cref="BarDropPlace.After"/>) or to the end
    /// of a bar or submenu (<see cref="BarDropPlace.Into"/>; <paramref name="targetItemId"/> null = the bar). Moving into a
    /// button turns it into a submenu. Returns false, changing nothing, when the move is not possible (into itself).
    /// </summary>
    public static bool MoveItem(IList<BarConfig> bars, Guid itemId, Guid targetBarId, Guid? targetItemId, BarDropPlace place) {
        if (targetItemId == itemId)
            return false;
        var source = Find(bars, itemId);
        if (source == null)
            return false;
        var item = source.Value.Item;

        if (targetItemId is { } targetId) {
            if (Contains(item, targetId))
                return false; // into its own submenu
            if (Find(bars, targetId) == null)
                return false;
        } else if (place != BarDropPlace.Into || FindBar(bars, targetBarId) == null) {
            return false;
        }

        source.Value.List.RemoveAt(source.Value.Index);

        if (place == BarDropPlace.Into) {
            List<BarItem> list;
            if (targetItemId is { } id) {
                var target = Find(bars, id)!.Value.Item;
                if (target.Kind != BarItemKind.Submenu)
                    target.Kind = BarItemKind.Submenu;
                target.Submenu ??= new BarSubmenu();
                list = target.Submenu.Items;
            } else {
                list = FindBar(bars, targetBarId)!.Items;
            }
            list.Add(item);
            return true;
        }

        var location = Find(bars, targetItemId!.Value)!.Value;
        location.List.Insert(place == BarDropPlace.Before ? location.Index : location.Index + 1, item);
        return true;
    }

    /// <summary>Moves a bar before or after another one.</summary>
    public static bool MoveBar(IList<BarConfig> bars, Guid barId, Guid targetBarId, BarDropPlace place) {
        if (barId == targetBarId || place == BarDropPlace.Into)
            return false;
        var bar = FindBar(bars, barId);
        if (bar == null || FindBar(bars, targetBarId) == null)
            return false;

        bars.Remove(bar);
        var index = bars.IndexOf(FindBar(bars, targetBarId)!);
        bars.Insert(place == BarDropPlace.Before ? index : index + 1, bar);
        return true;
    }

    /// <summary>Deep copy with new ids (for duplicate and paste).</summary>
    public static BarItem Clone(BarItem item) {
        var copy = JsonSerializer.Deserialize<BarItem>(JsonSerializer.Serialize(item))!;
        RenewIds(copy);
        return copy;
    }

    /// <inheritdoc cref="Clone(BarItem)"/>
    public static BarConfig Clone(BarConfig bar) {
        var copy = JsonSerializer.Deserialize<BarConfig>(JsonSerializer.Serialize(bar))!;
        copy.Id = Guid.NewGuid();
        foreach (var item in copy.Items)
            RenewIds(item);
        return copy;
    }

    /// <summary>The images (<see cref="BarIcon.File"/>) the bars use, submenus included.</summary>
    public static HashSet<string> CustomIconNames(IEnumerable<BarConfig> bars) {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bar in bars) Add(bar.Items);
        return names;

        void Add(List<BarItem> items) {
            foreach (var item in items) {
                if (item.Icon is { IsCustom: true } icon) names.Add(icon.File!);
                if (item.Submenu != null) Add(item.Submenu.Items);
            }
        }
    }

    private static void RenewIds(BarItem item) {
        item.Id = Guid.NewGuid();
        if (item.Submenu != null)
            foreach (var child in item.Submenu.Items)
                RenewIds(child);
    }
}
