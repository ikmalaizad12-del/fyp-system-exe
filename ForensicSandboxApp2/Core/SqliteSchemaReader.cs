using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;

namespace ForensicsSandboxApp.Core
{
    public class SchemaColumn
    {
        public string TableName { get; set; } = "";
        public string ColumnName { get; set; } = "";
        public string DeclaredType { get; set; } = "";
        public int Position { get; set; }       // 1-based
    }

    public static class SqliteSchemaReader
    {
        /// <summary>
        /// Baca semua table + column dari SQLite file.
        /// Skip sqlite_* internal tables.
        /// </summary>
        public static List<SchemaColumn> ReadSchema(string dbPath)
        {
            var result = new List<SchemaColumn>();
            if (!File.Exists(dbPath)) return result;

            var csb = new SQLiteConnectionStringBuilder
            {
                DataSource = dbPath,
                Version = 3,
                ReadOnly = true,
                FailIfMissing = true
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
            {
                using var cmd = new SQLiteCommand($"PRAGMA table_info(\"{table.Replace("\"", "\"\"")}\")", conn);
                using var rd = cmd.ExecuteReader();
                while (rd.Read())
                {
                    result.Add(new SchemaColumn
                    {
                        TableName = table,
                        ColumnName = rd.GetString(1),
                        DeclaredType = rd.IsDBNull(2) ? "" : rd.GetString(2).ToUpperInvariant(),
                        Position = rd.GetInt32(0) + 1
                    });
                }
            }
            return result;
        }
    }
}