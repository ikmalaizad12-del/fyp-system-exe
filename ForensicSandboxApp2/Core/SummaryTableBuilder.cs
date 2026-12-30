using System;
using System.Collections.Generic;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public static class SummaryTableBuilder
    {
        public static List<SummaryRow> Build(
            List<(string version, List<ColumnProfileModel> profiles)> versions)
        {
            var entities = new[] { "ADS_ID", "PHONE_NUMBER", "EMAIL", "GPS_COORDINATE" };
            var rows = new List<SummaryRow>();

            foreach (var entity in entities)
            {
                var row = new SummaryRow { Entity = entity };

                // 1. Per-version count + match%
                foreach (var (version, profiles) in versions)
                {
                    var matching = profiles.Where(p => p.RegexClassification == entity).ToList();
                    int count = matching.Sum(p => p.MatchedRows);
                    double match = matching.Count == 0 ? 0 : matching.Average(p => p.RegexMatchRatio);

                    row.VersionCounts[version] = count;
                    row.VersionMatchRatios[version] = match;
                }

                // 2. Step-by-step changes: V1→V2, V2→V3, ...
                for (int i = 1; i < versions.Count; i++)
                {
                    string from = versions[i - 1].version;
                    string to = versions[i].version;
                    int c1 = row.VersionCounts[from];
                    int c2 = row.VersionCounts[to];
                    row.StepChanges.Add((from, to, c2 - c1));
                }

                rows.Add(row);
            }
            return rows;
        }
    }
}