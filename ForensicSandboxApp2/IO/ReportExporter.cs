using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.IO
{
    public static class ReportExporter
    {
        private static readonly UTF8Encoding Utf8Bom = new(true);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");

        public static void ExportProfileCsv(string path, List<ColumnProfileModel> profiles)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Version,Table,Column,OriginalColumn,NormalisedColumn,Type,Position,Classification,MatchRatio,AvgLen,UniqueRatio,ValueOverlap,TotalRows,MatchedRows,SourceFile,SHA256");
            foreach (var p in profiles)
            {
                sb.AppendLine(string.Join(",",
                    Csv(p.Version), Csv(p.TableName), Csv(p.OriginalColumnName), Csv(p.NormalisedColumnName),
                    Csv(p.DeclaredDataType), p.ColumnPosition, Csv(p.RegexClassification),
                    p.RegexMatchRatio.ToString("F4", Inv), p.AverageCharLength.ToString("F2", Inv),
                    p.UniqueValueRatio.ToString("F4", Inv), p.ValueOverlap.ToString("F4", Inv),
                    p.TotalRows, p.MatchedRows, Csv(p.SourceFile), Csv(p.SourceHash)));
            }
            File.WriteAllText(path, sb.ToString(), Utf8Bom);
        }

        public static void ExportSummaryCsv(string path, List<SummaryRow> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Entity,FirstCount,LastCount,FirstMatch%,LastMatch%,OverallOverlap%,AvgStepOverlap%,ChangeSummary");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",",
                    Csv(r.Entity),
                    r.FirstCount, r.LastCount,
                    r.VersionMatchRatios.Values.FirstOrDefault().ToString("F4", Inv),
                    r.VersionMatchRatios.Values.LastOrDefault().ToString("F4", Inv),
                    r.ValueOverlap.ToString("F4", Inv),
                    r.AvgStepOverlap.ToString("F4", Inv),
                    Csv(r.ChangeSummaryText)));
            }
            File.WriteAllText(path, sb.ToString(), Utf8Bom);
        }

        public static void ExportHtmlReport(
            string path,
            string folder,
            List<ColumnProfileModel> allProfiles,
            List<(string version, List<ColumnProfileModel> profiles)> versions,
            List<SummaryRow> summary)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Column Profile Report</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial;margin:24px;font-size:13px}table{border-collapse:collapse;width:100%;margin:8px 0}th,td{border:1px solid #ccc;padding:4px 8px;text-align:left;vertical-align:top}th{background:#eef3fa}h2{border-bottom:2px solid #007bff;padding-bottom:4px}</style>");
            sb.AppendLine("</head><body>");
            sb.AppendLine("<h1>Version-Resilient Column Profiling Report</h1>");
            sb.AppendLine($"<p>Folder: {H(folder)} &nbsp;|&nbsp; Generated: {H(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv))}</p>");

            sb.AppendLine("<h3>Evidence file integrity (SHA-256)</h3><table><tr><th>Version</th><th>File</th><th>SHA-256</th></tr>");
            foreach (var f in allProfiles.Select(p => (p.Version, p.SourceFile, p.SourceHash)).Distinct())
                sb.AppendLine($"<tr><td>{H(f.Version)}</td><td>{H(f.SourceFile)}</td><td>{H(f.SourceHash)}</td></tr>");
            sb.AppendLine("</table>");
            sb.AppendLine("<h2>1. Summary Table</h2><table><tr><th>Entity</th>");
            foreach (var (version, _) in versions)
                sb.Append($"<th>{H(version)} Count</th><th>{H(version)} Match%</th>");
            sb.AppendLine("<th>Overall Overlap%</th><th>Avg Step Overlap%</th><th>Change Summary</th></tr>");

            foreach (var r in summary)
            {
                sb.Append($"<tr><td>{H(r.Entity)}</td>");
                foreach (var (version, _) in versions)
                {
                    sb.Append($"<td>{r.VersionCounts.GetValueOrDefault(version)}</td>");
                    sb.Append($"<td>{(r.VersionMatchRatios.GetValueOrDefault(version) * 100):F1}%</td>");
                }
                sb.AppendLine($"<td>{H(r.ValueOverlapText)}</td><td>{H(r.AvgStepOverlapText)}</td><td>{H(r.ChangeSummaryText)}</td></tr>");
            }
            sb.AppendLine("</table>");

            for (int i = 0; i < versions.Count; i++)
            {
                var (ver, profiles) = versions[i];
                AppendProfileSection(sb, $"{i + 2}. {ver} Column Profiles", profiles);
            }

            sb.AppendLine("</body></html>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void AppendProfileSection(StringBuilder sb, string title, List<ColumnProfileModel> profiles)
        {
            sb.AppendLine($"<h2>{H(title)}</h2><table>");
            sb.AppendLine("<tr><th>Feature</th>");
            foreach (var p in profiles)
                sb.Append($"<th>{H(p.OriginalColumnName)}</th>");
            sb.AppendLine("</tr>");

            void Row(string feature, Func<ColumnProfileModel, string> getter)
            {
                sb.Append($"<tr><td>{H(feature)}</td>");
                foreach (var p in profiles) sb.Append($"<td>{H(getter(p))}</td>");
                sb.AppendLine("</tr>");
            }
            Row("Table name", p => p.TableName);
            Row("Original column name", p => p.OriginalColumnName);
            Row("Normalised column name", p => p.NormalisedColumnName);
            Row("Declared data type", p => p.DeclaredDataType);
            Row("Regex classification", p => p.RegexClassification);
            Row("Regex match ratio", p => p.RegexMatchRatioText);
            Row("Average char length", p => p.AverageCharLengthText);
            Row("Column position", p => p.ColumnPosition.ToString());
            Row("Value overlap", p => p.ValueOverlapText);
            Row("Unique value ratio", p => p.UniqueValueRatioText);
            sb.AppendLine("</table>");
        }

        private static string Csv(string s)
        {
            s ??= "";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}