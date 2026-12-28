using System.Collections.Generic;
using System.Linq;

namespace ForensicsSandboxApp.Models
{
    public class ColumnProfileModel
    {
        public string Version { get; set; } = "";
        public string SourceFile { get; set; } = "";
        public string SourceHash { get; set; } = "";
        public string TableName { get; set; } = "";

        public string OriginalColumnName { get; set; } = "";
        public string NormalisedColumnName { get; set; } = "";
        public string DeclaredDataType { get; set; } = "";
        public string RegexClassification { get; set; } = "NONE";
        public double RegexMatchRatio { get; set; }
        public double AverageCharLength { get; set; }
        public int ColumnPosition { get; set; }
        public double ValueOverlap { get; set; }
        public double UniqueValueRatio { get; set; }

        public int TotalRows { get; set; }
        public int NonNullRows { get; set; }
        public int MatchedRows { get; set; }
        public int FalsePositiveRows { get; set; }
        public int DistinctValues { get; set; }

        public HashSet<string> SampleValues { get; set; } = new();
        public HashSet<string> MatchedValues { get; set; } = new();
        public List<string> ExtractedSamples { get; set; } = new();

        public string RegexMatchRatioText => $"{RegexMatchRatio * 100:F1}%";
        public string ValueOverlapText => $"{ValueOverlap * 100:F1}%";
        public string UniqueValueRatioText => $"{UniqueValueRatio * 100:F1}%";
        public string AverageCharLengthText => $"{AverageCharLength:F1}";
    }

    public class SummaryRow
    {
        public string Entity { get; set; } = "";
        public Dictionary<string, int> VersionCounts { get; set; } = new();
        public Dictionary<string, double> VersionMatchRatios { get; set; } = new();

        public double ValueOverlap { get; set; }
        public double AvgStepOverlap { get; set; }

        /// <summary>Step-by-step changes: (fromVersion, toVersion, delta).</summary>
        public List<(string from, string to, int delta)> StepChanges { get; set; } = new();

        public int FirstCount => VersionCounts.Count > 0 ? VersionCounts.Values.First() : 0;
        public int LastCount => VersionCounts.Count > 0 ? VersionCounts.Values.Last() : 0;
        public int Change => LastCount - FirstCount;

        public string ValueOverlapText => $"{ValueOverlap * 100:F1}%";
        public string AvgStepOverlapText => $"{AvgStepOverlap * 100:F1}%";

        public string ChangeText
        {
            get
            {
                if (Change == 0) return "No change";
                return Change > 0
                    ? $"{Change} added"
                    : $"{System.Math.Abs(Change)} removed";
            }
        }

        /// <summary>Ayat ringkas yang tunjuk perubahan berlaku pada versi mana.</summary>
        public string ChangeSummaryText
        {
            get
            {
                if (StepChanges.Count == 0) return "No change";

                var parts = new List<string>();
                foreach (var (from, to, delta) in StepChanges)
                {
                    if (delta == 0) continue;
                    string verb = delta > 0
                        ? $"{delta} added"
                        : $"{System.Math.Abs(delta)} removed";
                    parts.Add($"{verb} ({from}→{to})");
                }

                return parts.Count == 0 ? "No change" : string.Join(", ", parts);
            }
        }
    }
}