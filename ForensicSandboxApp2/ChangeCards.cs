using System;
using System.Collections.Generic;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public record ChangeRow(string Table, string Column, string Values, string Status, string OldTable = "");
    public record EntitySection(string Entity, List<ChangeRow> Rows);
    public record TableGroup(string Title, bool IsRenamed, List<EntitySection> Sections);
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
                    all.AddRange(Compare(before, versions[i].profiles, entity, now).Select(r => (entity, r)));
                }

                var tables = all.GroupBy(x => x.row.Table).Select(g =>
                {
                    var was = g.Select(x => x.row.OldTable).FirstOrDefault(t => t != "" && t != g.Key);
                    return new TableGroup($"Table: {g.Key}", was != null, g.GroupBy(x => x.entity)
                        .Select(s => new EntitySection(s.Key, s.Select(x => x.row).ToList())).ToList());
                }).ToList();

                int Count(string status) => all.Count(x => x.row.Status == status);
                string summary = i == 0 ? "Starting version"
                    : $"Values: {added} added, {removed} removed\nColumns: {Count("New")} added, {Count("Removed")} removed, {Count("RENAMED")} renamed";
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
            Func<ColumnProfileModel, ColumnProfileModel, bool>[] rules =
            {
                (a, b) => a.TableName == b.TableName && a.NormalisedColumnName == b.NormalisedColumnName,
                (a, b) => a.NormalisedColumnName == b.NormalisedColumnName,
                // Nama dan jadual berubah: sekurang-kurangnya separuh nilai set yang lebih kecil mesti sama
                (a, b) => a.MatchedValues.Count > 0 && b.MatchedValues.Count > 0 &&
                    a.MatchedValues.Intersect(b.MatchedValues).Count() * 2 >= Math.Min(a.MatchedValues.Count, b.MatchedValues.Count)
            };
            foreach (var rule in rules)
                foreach (var a in old.Where(a => !pairs.Values.Contains(a)))
                {
                    var b = free.Where(b => rule(a, b))
                        .OrderByDescending(b => VersionComparator.Jaccard(a.MatchedValues, b.MatchedValues))
                        .FirstOrDefault();
                    if (b != null) { pairs[b] = a; free.Remove(b); }
                }
            return pairs;
        }

        private static ChangeRow Row(ColumnProfileModel p, string values, string status) =>
            new(p.TableName, p.OriginalColumnName, values, status);

        private static List<ChangeRow> Compare(List<ColumnProfileModel> before, List<ColumnProfileModel> after,
            string entity, List<ColumnProfileModel> now)
        {
            var old = before.Where(p => p.RegexClassification == entity).ToList();
            var pairs = Pair(old, now);

            var rows = new List<ChangeRow>();
            foreach (var b in now)
            {
                if (!pairs.TryGetValue(b, out var a))
                {
                    rows.Add(Row(b, b.MatchedRows.ToString(), "New"));
                    continue;
                }
                int plus = b.MatchedValues.Except(a.MatchedValues).Count();
                int minus = a.MatchedValues.Except(b.MatchedValues).Count();
                string count = plus + minus == 0 ? $"{b.MatchedRows}" : $"{b.MatchedRows}  (+{plus} / -{minus})";
                string status =
                    a.OriginalColumnName != b.OriginalColumnName ? "RENAMED"
                    : a.TableName != b.TableName ? "Table changed"
                    : a.DeclaredDataType != b.DeclaredDataType ? "Type changed"
                    : !a.MatchedValues.SetEquals(b.MatchedValues) ? "Values changed"
                    : "\u2014";
                rows.Add(Row(b, count, status) with { OldTable = a.TableName });
            }
            foreach (var a in old.Where(a => !pairs.Values.Contains(a)))
            {
                bool stillThere = after.Any(p => p.TableName == a.TableName && p.NormalisedColumnName == a.NormalisedColumnName);
                rows.Add(Row(a, "0", stillThere ? "Not detected" : "Removed"));
            }
            return rows;
        }
    }
}