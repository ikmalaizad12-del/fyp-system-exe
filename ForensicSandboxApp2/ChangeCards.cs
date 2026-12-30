using System;
using System.Collections.Generic;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public record ChangeRow(string Table, string Column, string Values, string Status, string OldTable = "");
    public record EntitySection(string Entity, List<ChangeRow> Rows);
    public record TableGroup(string Title, bool IsRenamed, bool IsNew, List<EntitySection> Sections);
    public record ChangeCard(string Title, string Summary, bool HasArrow, List<TableGroup> Tables);

    public static class ChangeCards
    {
        private static readonly string[] Entities = { "ADS_ID", "PHONE_NUMBER", "EMAIL", "GPS_COORDINATE" };

        public static List<ChangeCard> Build(List<(string version, List<ColumnProfileModel> profiles)> versions)
        {
            var cards = new List<ChangeCard>();
            for (int i = 0; i < versions.Count; i++)
            {
                var all = new List<(string entity, ChangeRow row)>();
                int added = 0, removed = 0;

                var prevTables = i > 0
                    ? versions[i - 1].profiles.Select(p => p.TableName).ToHashSet(StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entity in Entities)
                {
                    var now = versions[i].profiles.Where(p => p.RegexClassification == entity).ToList();
                    if (i == 0)
                    {
                        all.AddRange(now.Select(p => (entity, Row(p, p.MatchedRows.ToString(), "\u2014"))));
                        continue;
                    }

                    var before = versions[i - 1].profiles;
                    var oldValues = before.Where(p => p.RegexClassification == entity).SelectMany(p => p.MatchedValues).ToHashSet();
                    var newValues = now.SelectMany(p => p.MatchedValues).ToHashSet();

                    added += newValues.Except(oldValues).Count();
                    removed += oldValues.Except(newValues).Count();

                    all.AddRange(Compare(before, versions[i].profiles, entity, now, prevTables).Select(r => (entity, r)));
                }

                var tables = all.GroupBy(x => x.row.Table).Select(g =>
                {
                    bool isNewTable = i > 0 && !prevTables.Contains(g.Key);
                    var was = g.Select(x => x.row.OldTable).FirstOrDefault(t => t != "" && !string.Equals(t, g.Key, StringComparison.OrdinalIgnoreCase));
                    bool isRenamedTable = !isNewTable && was != null;

                    string title = isNewTable ? $"Table: {g.Key} (NEW)" : $"Table: {g.Key}";
                    var sections = g.GroupBy(x => x.entity)
                        .Select(s => new EntitySection(s.Key, s.Select(x => x.row).ToList()))
                        .ToList();

                    return new TableGroup(title, isRenamedTable, isNewTable, sections);
                }).ToList();

                int tableRenamedCount = tables.Count(t => t.IsRenamed);
                int tableNewCount = tables.Count(t => t.IsNew);

                int Count(string status) => all.Count(x => x.row.Status == status);
                int colNewCount = Count("New");
                int colRemovedCount = Count("Removed");
                int colRenamedCount = Count("RENAMED");

                var tableParts = new List<string>();
                if (tableNewCount > 0) tableParts.Add($"{tableNewCount} new");
                if (tableRenamedCount > 0) tableParts.Add($"{tableRenamedCount} renamed");

                string summary = i == 0
                    ? "Starting version"
                    : $"Values: {added} added, {removed} removed\nColumns: {colNewCount} added, {colRemovedCount} removed, {colRenamedCount} renamed" +
                      (tableParts.Count > 0 ? $"\nTables: {string.Join(", ", tableParts)}" : "");

                cards.Add(new(versions[i].version, summary, i > 0, tables));
            }
            return cards;
        }

        // Key = column in the newer version, value = the same column in the older version
        public static Dictionary<ColumnProfileModel, ColumnProfileModel> Pair(
            List<ColumnProfileModel> old, List<ColumnProfileModel> now)
        {
            var free = now.ToList();
            var pairs = new Dictionary<ColumnProfileModel, ColumnProfileModel>();
            var pairedOld = new HashSet<ColumnProfileModel>();

            Func<ColumnProfileModel, ColumnProfileModel, bool>[] rules =
            {
                (a, b) => a.TableName == b.TableName && a.NormalisedColumnName == b.NormalisedColumnName,
                (a, b) => a.NormalisedColumnName == b.NormalisedColumnName,
                // Nama dan jadual berubah: sekurang-kurangnya separuh nilai set yang lebih kecil mesti sama
                (a, b) => a.MatchedValues.Count > 0 && b.MatchedValues.Count > 0 &&
                    a.MatchedValues.Intersect(b.MatchedValues).Count() * 2 >= Math.Min(a.MatchedValues.Count, b.MatchedValues.Count)
            };

            foreach (var rule in rules)
            {
                foreach (var a in old.Where(a => !pairedOld.Contains(a)))
                {
                    var b = free.Where(b => rule(a, b))
                        .OrderByDescending(b => VersionComparator.Jaccard(a.MatchedValues, b.MatchedValues))
                        .FirstOrDefault();

                    if (b != null)
                    {
                        pairs[b] = a;
                        pairedOld.Add(a);
                        free.Remove(b);
                    }
                }
            }
            return pairs;
        }

        private static ChangeRow Row(ColumnProfileModel p, string values, string status) =>
            new(p.TableName, p.OriginalColumnName, values, status);

        private static List<ChangeRow> Compare(
            List<ColumnProfileModel> before,
            List<ColumnProfileModel> after,
            string entity,
            List<ColumnProfileModel> now,
            HashSet<string> prevTables)
        {
            var old = before.Where(p => p.RegexClassification == entity).ToList();
            var pairs = Pair(old, now);
            var pairedOld = pairs.Values.ToHashSet();

            var newTableNames = after.Select(p => p.TableName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var rows = new List<ChangeRow>();
            foreach (var b in now)
            {
                bool inNewTable = !prevTables.Contains(b.TableName);

                if (!pairs.TryGetValue(b, out var a))
                {
                    string newStatus = inNewTable ? "In new table" : "New";
                    rows.Add(Row(b, b.MatchedRows.ToString(), newStatus));
                    continue;
                }

                int plus = b.MatchedValues.Except(a.MatchedValues).Count();
                int minus = a.MatchedValues.Except(b.MatchedValues).Count();
                string count = plus + minus == 0 ? $"{b.MatchedRows}" : $"{b.MatchedRows} (+{plus} / -{minus})";

                bool tableChanged = !string.Equals(a.TableName, b.TableName, StringComparison.OrdinalIgnoreCase);
                bool oldTableStillExists = newTableNames.Contains(a.TableName);
                string tableStatus = oldTableStillExists ? "Table changed" : "Table renamed";

                string status =
                    a.OriginalColumnName != b.OriginalColumnName ? "RENAMED"
                    : tableChanged ? tableStatus
                    : a.DeclaredDataType != b.DeclaredDataType ? "Type changed"
                    : !a.MatchedValues.SetEquals(b.MatchedValues) ? "Values changed"
                    : "\u2014";

                rows.Add(Row(b, count, status) with { OldTable = a.TableName });
            }

            foreach (var a in old.Where(a => !pairedOld.Contains(a)))
            {
                bool stillThere = after.Any(p => p.TableName == a.TableName && p.NormalisedColumnName == a.NormalisedColumnName);
                rows.Add(Row(a, "0", stillThere ? "Not detected" : "Removed"));
            }

            return rows;
        }
    }
}