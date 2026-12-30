using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp.Core
{
    public class ColumnProfiler
    {
        private const int SampleLimit = 100;
        private const int ExtractedLimit = 50;   // dinaikkan dari 10 → 50

        public List<(string version, List<ColumnProfileModel> profiles)> ProfileAll(
            List<(string version, string path)> files)
        {
            var knownAds = new HashSet<string>();
            // Pusingan 1: kumpul ads ID daripada lajur yang namanya jelas
            foreach (var (version, path) in files)
                foreach (var p in ProfileDatabase(path, version, knownAds))
                    if (p.RegexClassification == "ADS_ID") knownAds.UnionWith(p.MatchedValues);
            // Pusingan 2: ID yang sama tetap dikesan walaupun lajur dinamakan semula
            return files.Select(f => (f.version, ProfileDatabase(f.path, f.version, knownAds))).ToList();
        }

        private static string Hash(string path)
        {
            using var fs = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(fs));
        }

        private List<ColumnProfileModel> ProfileDatabase(string dbPath, string version, ISet<string> knownAds)
        {
            var profiles = new List<ColumnProfileModel>();
            if (!File.Exists(dbPath)) return profiles;

            string before = Hash(dbPath);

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
                profiles.AddRange(ProfileTable(conn, dbPath, version, table, knownAds));

            conn.Close();
            if (Hash(dbPath) != before)
                throw new IOException($"Fail bukti berubah semasa dibaca: {dbPath}");
            foreach (var p in profiles) p.SourceHash = before;

            return profiles;
        }

        private List<ColumnProfileModel> ProfileTable(
            SQLiteConnection conn, string dbPath, string version, string table, ISet<string> knownAds)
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

            // Lajur latitud dan longitud yang berasingan
            var names = cols.Select(c => PatternLibrary.NormaliseColumnName(c.name)).ToList();
            var lonOf = new Dictionary<int, int>();
            for (int i = 0; i < names.Count; i++)
            {
                var parts = names[i].Split('_').ToList();
                int k = parts.FindIndex(x => x is "lat" or "latitude");
                if (k < 0) continue;
                foreach (var word in new[] { "lon", "lng", "long", "longitude" })
                {
                    parts[k] = word;
                    int j = names.IndexOf(string.Join("_", parts));
                    if (j >= 0) { lonOf[i] = j; break; }
                }
            }

            var adsColumn = names.Select(n => PatternLibrary.RxKeyAds.IsMatch(n)).ToArray();
            var lonColumn = names.Select(n => PatternLibrary.RxKeyLon.IsMatch(n)).ToArray();
            var pairedLonCols = new HashSet<int>(lonOf.Values);

            string Text(object v) => v == DBNull.Value ? "" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";

            using (var cmd = new SQLiteCommand($"SELECT * FROM \"{table.Replace("\"", "\"\"")}\"", conn))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    for (int i = 0; i < acc.Length; i++)
                    {
                        string s = Text(rd.GetValue(i));
                        if (s.Length == 0) continue;

                        acc[i].Total++;
                        acc[i].SumLen += s.Length;
                        acc[i].Distinct.Add(s);
                        if (acc[i].Distinct.Count <= SampleLimit)
                            acc[i].Sample.Add(s);

                        var hits = Classifier.Find(s, adsColumn[i], knownAds);
                        if (lonOf.TryGetValue(i, out int j))
                        {
                            string lon = Text(rd.GetValue(j));
                            if (Classifier.IsValidGps(s, lon))
                                hits = new() { ("GPS_COORDINATE", $"{s},{lon}") };
                        }
                        else if (Classifier.TryClassifyStandaloneLon(s, lonColumn[i] || pairedLonCols.Contains(i), out string lonVal))
                        {
                            hits.Add(("GPS_COORDINATE", lonVal));
                        }

                        foreach (var group in hits.GroupBy(h => h.entity))
                        {
                            if (!acc[i].Found.TryGetValue(group.Key, out var found))
                                acc[i].Found[group.Key] = found = new Found();
                            found.Rows++;
                            foreach (var (_, value) in group) found.Values.Add(value);
                        }
                    }
                }
            }

            // Satu profil bagi setiap (lajur, entiti), supaya lajur teks boleh ada e-mel dan telefon
            foreach (var a in acc)
            {
                var found = a.Found.Count > 0 ? a.Found : new() { ["NONE"] = new Found() };
                foreach (var (entity, f) in found)
                    result.Add(new ColumnProfileModel
                    {
                        Version = version,
                        SourceFile = Path.GetFileName(dbPath),
                        TableName = table,
                        OriginalColumnName = a.Name,
                        NormalisedColumnName = PatternLibrary.NormaliseColumnName(a.Name),
                        DeclaredDataType = a.Type,
                        RegexClassification = entity,
                        RegexMatchRatio = a.Total == 0 ? 0 : (double)f.Rows / a.Total,
                        AverageCharLength = a.Total == 0 ? 0 : (double)a.SumLen / a.Total,
                        ColumnPosition = a.Pos,
                        UniqueValueRatio = a.Total == 0 ? 0 : (double)a.Distinct.Count / a.Total,
                        TotalRows = a.Total,
                        MatchedRows = f.Rows,
                        DistinctValues = a.Distinct.Count,
                        SampleValues = a.Sample,
                        ExtractedSamples = f.Values.Take(ExtractedLimit).ToList(),
                        MatchedValues = f.Values
                    });
            }
            return result;
        }

        private class Found
        {
            public int Rows;
            public HashSet<string> Values = new(StringComparer.Ordinal);
        }

        private class Acc
        {
            public string Name = "";
            public string Type = "";
            public int Pos;
            public int Total;
            public long SumLen;
            public HashSet<string> Distinct = new();
            public HashSet<string> Sample = new(StringComparer.Ordinal);
            public Dictionary<string, Found> Found = new();
        }
    }
}
