using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public class ColumnProfiler
    {
        private const int SampleLimit = 100;
        private const int ExtractedLimit = 50;   // dinaikkan dari 10 → 50

        public List<ColumnProfileModel> ProfileDatabase(string dbPath, string version)
        {
            var profiles = new List<ColumnProfileModel>();
            if (!File.Exists(dbPath)) return profiles;

            var csb = new SQLiteConnectionStringBuilder
            {
                DataSource = dbPath, Version = 3, ReadOnly = true, FailIfMissing = true
            };

            using var conn = new SQLiteConnection(csb.ConnectionString);
            conn.Open();

            var tables = new List<string>();
            using (var cmd = new SQLiteCommand(
                "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'", conn))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                    tables.Add(rd.GetString(0));

            foreach (var table in tables)
                profiles.AddRange(ProfileTable(conn, dbPath, version, table));

            return profiles;
        }

        private List<ColumnProfileModel> ProfileTable(
            SQLiteConnection conn, string dbPath, string version, string table)
        {
            var result = new List<ColumnProfileModel>();

            var cols = new List<(string name, string type, int pos)>();
            using (var cmd = new SQLiteCommand($"PRAGMA table_info(\"{table.Replace("\"", "\"\"")}\")", conn))
            using (var rd = cmd.ExecuteReader())
                while (rd.Read())
                    cols.Add((rd.GetString(1),
                              rd.IsDBNull(2) ? "" : rd.GetString(2).ToUpperInvariant(),
                              rd.GetInt32(0) + 1));

            if (cols.Count == 0) return result;

            var acc = cols.Select(c => new Acc
            {
                Name = c.name,
                Type = c.type,
                Pos = c.pos,
                Distinct = new HashSet<string>(StringComparer.Ordinal)
            }).ToArray();

            using (var cmd = new SQLiteCommand($"SELECT * FROM \"{table.Replace("\"", "\"\"")}\"", conn))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    for (int i = 0; i < acc.Length; i++)
                    {
                        object v = rd.GetValue(i);
                        if (v == null || v == DBNull.Value) continue;
                        string s = v.ToString() ?? "";
                        if (s.Length == 0) continue;

                        acc[i].Total++;
                        acc[i].SumLen += s.Length;
                        acc[i].Distinct.Add(s);
                        if (acc[i].Distinct.Count <= SampleLimit)
                            acc[i].Sample.Add(s);

                        string entity = Classify(s);
                        if (entity != "NONE")
                        {
                            acc[i].Matched++;
                            acc[i].EntityCounts[entity] = acc[i].EntityCounts.GetValueOrDefault(entity) + 1;
                            if (acc[i].Extracted.Count < ExtractedLimit)
                                acc[i].Extracted.Add(s);
                        }
                    }
                }
            }

            foreach (var a in acc)
            {
                string bestEntity = a.EntityCounts.Count == 0
                    ? "NONE"
                    : a.EntityCounts.OrderByDescending(kv => kv.Value).First().Key;

                double matchRatio = a.Total == 0 ? 0 : (double)a.Matched / a.Total;
                double avgLen = a.Total == 0 ? 0 : (double)a.SumLen / a.Total;
                double uniqueRatio = a.Total == 0 ? 0 : (double)a.Distinct.Count / a.Total;

                result.Add(new ColumnProfileModel
                {
                    Version = version,
                    SourceFile = Path.GetFileName(dbPath),
                    TableName = table,
                    OriginalColumnName = a.Name,
                    NormalisedColumnName = PatternLibrary.NormaliseColumnName(a.Name),
                    DeclaredDataType = a.Type,
                    RegexClassification = bestEntity,
                    RegexMatchRatio = matchRatio,
                    AverageCharLength = avgLen,
                    ColumnPosition = a.Pos,
                    UniqueValueRatio = uniqueRatio,
                    TotalRows = a.Total,
                    MatchedRows = a.Matched,
                    DistinctValues = a.Distinct.Count,
                    SampleValues = a.Sample,
                    ExtractedSamples = a.Extracted
                });
            }
            return result;
        }

        public static string Classify(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "NONE";
            string s = value.Trim();

            if (PatternLibrary.RxEmail.IsMatch(s) && IsValidEmail(s))
                return "EMAIL";

            if (PatternLibrary.RxPhoneMy.IsMatch(s) || PatternLibrary.RxPhoneIntl.IsMatch(s))
                if (IsPlausiblePhone(s))
                    return "PHONE_NUMBER";

            if (PatternLibrary.RxUuid.IsMatch(s) && IsValidUuid(s))
                return "ADS_ID";
            if (PatternLibrary.RxHex16.IsMatch(s) && IsPlausibleHex16(s))
                return "ADS_ID";

            if (PatternLibrary.RxGpsPair.IsMatch(s) && IsValidGpsPair(s))
                return "GPS_COORDINATE";

            return "NONE";
        }

        private static bool IsValidEmail(string s)
        {
            int at = s.IndexOf('@');
            if (at <= 0) return false;
            string local = s[..at], dom = s[(at + 1)..].ToLowerInvariant();
            if (dom.Contains(' ')) return false;
            if (!dom.Contains('.')) return false;
            string tld = dom[(dom.LastIndexOf('.') + 1)..];
            if (tld.Length < 2) return false;
            if (PatternLibrary.FileLikeTld.Contains(tld)) return false;
            if (PatternLibrary.NoiseHosts.Contains(dom)) return false;
            if (local.Length >= 24 && local.All(Uri.IsHexDigit)) return false;
            return true;
        }

        private static bool IsPlausiblePhone(string s)
        {
            string d = new string(s.Where(char.IsDigit).ToArray());
            if (d.Length < 8 || d.Length > 15) return false;
            if (d.Distinct().Count() <= 3) return false;
            int up = 1, down = 1;
            for (int i = 1; i < d.Length; i++)
            {
                up = d[i] == d[i - 1] + 1 ? up + 1 : 1;
                down = d[i] == d[i - 1] - 1 ? down + 1 : 1;
                if (up >= 6 || down >= 6) return false;
            }
            return true;
        }

        private static bool IsValidUuid(string s)
        {
            string id = s.ToLowerInvariant();
            if (id.Replace("-", "").Distinct().Count() <= 1) return false;
            return true;
        }

        private static bool IsPlausibleHex16(string s)
        {
            string l = s.ToLowerInvariant();
            if (l.Distinct().Count() <= 1) return false;
            if (l == "0000000000000000") return false;
            return true;
        }

        private static bool IsValidGpsPair(string s)
        {
            var m = PatternLibrary.RxGpsPair.Match(s);
            if (!m.Success) return false;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)) return false;
            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)) return false;
            if (Math.Abs(lat) > 90 || Math.Abs(lon) > 180) return false;
            if (Math.Abs(lat) < 1e-6 && Math.Abs(lon) < 1e-6) return false;
            return true;
        }

        private class Acc
        {
            public string Name = "";
            public string Type = "";
            public int Pos;
            public int Total;
            public int Matched;
            public long SumLen;
            public HashSet<string> Distinct = new();
            public HashSet<string> Sample = new(StringComparer.Ordinal);
            public List<string> Extracted = new();
            public Dictionary<string, int> EntityCounts = new();
        }
    }
}