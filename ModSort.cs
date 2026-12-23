using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkshopManager
{
    /// <summary>
    /// The order of the mod list when a column header is clicked. Only the
    /// list shown is sorted: the order mods are installed or archived in is
    /// the order they were added in, whatever the list shows.
    ///
    /// Each column sorts by what it means, not by its text: sizes and dates
    /// by value ("9.8 MB" before "10 MB"), ids by number, the rest as text.
    /// Mods that tie keep the order they were added in.
    /// </summary>
    public static class ModSort
    {
        // Column order of the mod list
        public const int Title = 0, ModId = 1, Game = 2, Size = 3, Updated = 4, Status = 5, Requires = 6;

        /// <summary>
        /// The mods in the order of <paramref name="column"/>; unchanged for a
        /// column below 0 (no sorting chosen).
        /// </summary>
        public static IEnumerable<WorkshopItem> Apply(IEnumerable<WorkshopItem> mods, int column, bool descending)
        {
            if (column < 0) return mods;

            var text = StringComparer.CurrentCultureIgnoreCase;
            return column switch
            {
                Title => Order(mods, m => m.Title ?? "", text, descending),
                ModId => Order(mods, m => Number(m.ModId), Comparer<long>.Default, descending),
                Game => Order(mods, m => Number(m.AppId), Comparer<long>.Default, descending),
                Size => Order(mods, m => m.FileSize, Comparer<long>.Default, descending),
                Updated => Order(mods, m => m.TimeUpdated, Comparer<long>.Default, descending),
                Status => Order(mods, m => m.StatusText ?? "", text, descending),
                Requires => Order(mods, m => m.RequirementsText ?? "", text, descending),
                _ => mods
            };
        }

        // OrderBy keeps ties in their order, which is the order of adding
        private static IEnumerable<WorkshopItem> Order<T>(IEnumerable<WorkshopItem> mods, Func<WorkshopItem, T> key,
            IComparer<T> comparer, bool descending) =>
            descending ? mods.OrderByDescending(key, comparer) : mods.OrderBy(key, comparer);

        // An id that is not a number (empty, for a mod gone from Steam) sorts first
        private static long Number(string id) => long.TryParse(id, out var n) ? n : -1;
    }
}
