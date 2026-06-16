using System;
using System.Collections.Generic;
using Stashie.Classes;

namespace Stashie.Compartments;

public static class TabAssignmentMigration
{
    // Maps a name-keyed assignment dict (key = ParentMenuName + FilterName) to an id-keyed one.
    // `clone` lets callers deep-copy the value (ListIndexNode in production; identity in tests).
    public static Dictionary<string, T> Migrate<T>(
        FilterEditor.FilterParent filters,
        Dictionary<string, T> byName,
        Func<T, T> clone)
    {
        var byId = new Dictionary<string, T>();
        if (filters?.ParentMenu == null) return byId;

        foreach (var group in filters.ParentMenu)
        foreach (var filter in group.Filters)
        {
            if (string.IsNullOrEmpty(filter.Id)) continue;
            var nameKey = group.MenuName + filter.FilterName;
            if (byName.TryGetValue(nameKey, out var value))
                byId[filter.Id] = clone(value);
        }

        return byId;
    }
}
