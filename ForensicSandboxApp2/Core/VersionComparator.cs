using System;
using System.Collections.Generic;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public static class VersionComparator
    {
        /// <summary>
        /// Banding V1 profiles vs V2 profiles.
        /// Match column: normalised name → position → Jaccard sample.
        /// Isi ValueOverlap pada kedua-dua profile.
        /// </summary>
        public static void Compare(
            List<ColumnProfileModel> v1,
            List<ColumnProfileModel> v2)
        {
            if (v1 == null || v2 == null) return;

            // Build lookup by normalised name
            var v2ByName = v2.GroupBy(p => p.NormalisedColumnName)
                             .ToDictionary(g => g.Key, g => g.First());

            foreach (var p1 in v1)
            {
                ColumnProfileModel? match = null;

                // 1. normalised name
                if (v2ByName.TryGetValue(p1.NormalisedColumnName, out var m1))
                    match = m1;

                // 2. position + type
                if (match == null)
                    match = v2.FirstOrDefault(p =>
                        p.ColumnPosition == p1.ColumnPosition &&
                        p.DeclaredDataType == p1.DeclaredDataType);

                // 3. Jaccard sample
                if (match == null)
                {
                    double best = 0;
                    foreach (var cand in v2)
                    {
                        double j = Jaccard(p1.SampleValues, cand.SampleValues);
                        if (j > best) { best = j; match = cand; }
                    }
                    if (best < 0.3) match = null;
                }

                if (match != null)
                {
                    double overlap = Jaccard(p1.SampleValues, match.SampleValues);
                    p1.ValueOverlap = overlap;
                    match.ValueOverlap = overlap;
                }
            }
        }

        public static double Jaccard(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count == 0 && b.Count == 0) return 1;
            int inter = a.Intersect(b).Count();
            int union = a.Union(b).Count();
            return union == 0 ? 0 : (double)inter / union;
        }
    }
}