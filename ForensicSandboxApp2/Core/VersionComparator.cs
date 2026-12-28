using System;
using System.Collections.Generic;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public static class VersionComparator
    {
        /// <summary>Guna padanan yang sama seperti paparan "What changed".</summary>
        public static void Compare(List<ColumnProfileModel> older, List<ColumnProfileModel> newer)
        {
            foreach (var group in newer.GroupBy(p => p.RegexClassification))
            {
                var pairs = ChangeCards.Pair(
                    older.Where(p => p.RegexClassification == group.Key).ToList(), group.ToList());
                foreach (var (b, a) in pairs)
                    b.ValueOverlap = group.Key == "NONE"
                        ? Jaccard(a.SampleValues, b.SampleValues)
                        : Jaccard(a.MatchedValues, b.MatchedValues);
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