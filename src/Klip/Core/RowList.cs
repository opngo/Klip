namespace Klip.Core;

public static class RowList
{
    /// <summary>
    /// Turns one list into the other row by row, so the list view does not jump back to the top. A row that moves is
    /// taken out and put in again, and its neighbors are left alone. <paramref name="removed"/> hears of each row taken out.
    /// </summary>
    public static void Sync<T>(IList<T> rows, List<T> target, Action<T> removed) where T : class
    {
        var keep = target.ToHashSet();
        for (var i = rows.Count - 1; i >= 0; i--)
            if (!keep.Contains(rows[i])) RemoveAt(i);
        for (var i = 0; i < target.Count; i++)
        {
            if (i < rows.Count && ReferenceEquals(rows[i], target[i])) continue;
            if (i + 1 < rows.Count && ReferenceEquals(rows[i + 1], target[i])) { RemoveAt(i); continue; } // Moved down: put in again further on.
            if (rows.IndexOf(target[i]) is var from and >= 0) RemoveAt(from);
            rows.Insert(i, target[i]);
        }

        void RemoveAt(int index)
        {
            var row = rows[index];
            rows.RemoveAt(index);
            removed(row);
        }
    }
}
