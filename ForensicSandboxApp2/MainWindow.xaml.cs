using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ForensicsSandboxApp.Core;
using ForensicsSandboxApp.IO;
using ForensicsSandboxApp.Models;

namespace ForensicsSandboxApp
{
    public class FeatureRow
    {
        public string Feature { get; set; } = "";
        public string Value { get; set; } = "";
        public bool IsNew { get; set; }
        public bool IsChanged { get; set; }
        public bool IsGone { get; set; }
        public Thickness TopMargin { get; set; } = new(0);
        public bool ShowDivider { get; set; }
    }

    public class EntityGroupViewModel
    {
        public string EntityTitle { get; set; } = "";
        public List<FeatureRow> Rows { get; set; } = new();
    }

    public class VersionColumnViewModel
    {
        public string VersionName { get; set; } = "";
        public List<EntityGroupViewModel> EntityGroups { get; set; } = new();
    }

    public partial class MainWindow : Window
    {
        private readonly ColumnProfiler _profiler = new();
        private List<(string version, List<ColumnProfileModel> profiles)> _versions = new();
        private List<SummaryRow> _summary = new();
        private string _folder = "";
        private bool _ready;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void BtnSelectFolder_Click(object sender, RoutedEventArgs e)
        {
            string? folder = PickValidFolder();
            if (folder == null) return;

            _folder = folder;
            TxtFolderPath.Text = _folder;
            await RunProfileAsync();
        }

        private string? PickValidFolder()
        {
            while (true)
            {
                var dlg = new OpenFolderDialog { Title = "Select folder with SQLite version files (v1.db, version1.db, ...)" };
                if (dlg.ShowDialog() != true) return null;

                string folder = dlg.FolderName;
                var dbFiles = FindVersionDatabases(folder);

                if (dbFiles.Count >= 2)
                    return folder;

                string msg = dbFiles.Count == 0
                    ? "Tiada fail versi SQLite dijumpai. Sila pilih folder yang mengandungi fail seperti v1.db, v2.db, version1.db, dll."
                    : "Hanya satu fail versi dijumpai. Perlu sekurang-kurangnya 2 versi.";

                var ans = MessageBox.Show(msg + "\n\nSila pilih folder lain?",
                    "Invalid Folder", MessageBoxButton.OKCancel, MessageBoxImage.Warning);

                if (ans == MessageBoxResult.Cancel) return null;
            }
        }

        private static List<(string version, string path)> FindVersionDatabases(string folder)
        {
            var rx = new Regex(
                @"^v(?:er(?:si(?:on)?)?)?[\s_\-]*(\d+)(?:[\s_\-]*(?:\d+|final|fixed|new|old|test))?\.(?:db|sqlite|sqlite3)$",
                RegexOptions.IgnoreCase | RegexOptions.Compiled);

            var byVersion = new Dictionary<int, (string path, string rawName)>();

            foreach (var f in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(f);
                var m = rx.Match(name);
                if (!m.Success) continue;

                if (!int.TryParse(m.Groups[1].Value, out int num) || num <= 0) continue;

                if (!byVersion.ContainsKey(num) || name.Length < byVersion[num].rawName.Length)
                    byVersion[num] = (f, name);
            }

            return byVersion
                .OrderBy(kv => kv.Key)
                .Select(kv => ($"v{kv.Key}", kv.Value.path))
                .ToList();
        }

        private async Task RunProfileAsync()
        {
            TxtStatus.Text = "Profiling...";
            BtnSelectFolder.IsEnabled = false;
            BtnExport.IsEnabled = false;

            try
            {
                var dbFiles = FindVersionDatabases(_folder);
                var result = await Task.Run(() => _profiler.ProfileAll(dbFiles));

                _versions = result;

                for (int i = 1; i < _versions.Count; i++)
                    VersionComparator.Compare(_versions[i - 1].profiles, _versions[i].profiles);

                _summary = SummaryTableBuilder.Build(_versions);
                _ready = true;

                BuildSummaryGrid();
                var changeCards = ChangeCards.Build(_versions);
                int total = changeCards.Skip(1)
                    .Sum(k => k.Tables.SelectMany(t => t.Sections).Sum(s => s.Rows.Count(r => r.Status != "\u2014")));

                TxtHeadline.Text = $"{_versions.Count} versions compared, {total} change(s) found.";
                LbCards.ItemsSource = changeCards;
                FitCards();

                RefreshCards();
                TxtStatus.Text = $"Done. {_versions.Count} versions profiled: " +
                                 string.Join(", ", _versions.Select(v =>
                                     $"{v.version} ({v.profiles.Select(p => (p.TableName, p.OriginalColumnName)).Distinct().Count()} cols)"));
            }
            catch (Exception ex)
            {
                TxtStatus.Text = "Error: " + ex.Message;
                MessageBox.Show(ex.ToString(), "Error");
            }
            finally
            {
                BtnSelectFolder.IsEnabled = true;
                BtnExport.IsEnabled = _ready;
            }
        }

        private void LbCards_SizeChanged(object sender, SizeChangedEventArgs e) => FitCards();

        private void FitCards()
        {
            if (LbCards.Items.Count == 0 || LbCards.ActualWidth <= 0) return;
            Resources["CardWidth"] = Math.Max(340, (LbCards.ActualWidth - 8 - 46 * (LbCards.Items.Count - 1)) / LbCards.Items.Count);
        }

        private void Mode_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            RefreshCards();
        }

        private void RefreshCards()
        {
            bool showData = RbData.IsChecked == true;

            var cards = _versions
                .Select(v => BuildCard(v.version, v.profiles, showData))
                .ToList();

            IcVersionColumns.ItemsSource = cards;

            TxtModeInfo.Text = showData
                ? "Showing extracted sample values per entity."
                : "Showing 9-feature column profiles per entity.";
        }

        private VersionColumnViewModel BuildCard(string versionName, List<ColumnProfileModel> profiles, bool showData)
        {
            var groups = new List<EntityGroupViewModel>();
            int index = _versions.FindIndex(v => v.version == versionName);

            var prevTables = index > 0
                ? _versions[index - 1].profiles.Select(p => p.TableName).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entity in new[] { "ADS_ID", "PHONE_NUMBER", "EMAIL", "GPS_COORDINATE" })
            {
                var matching = profiles.Where(p => p.RegexClassification == entity).ToList();
                if (matching.Count == 0 && !(showData && index > 0 && _versions[index - 1].profiles.Any(q => q.RegexClassification == entity)))
                    continue;

                var rows = new List<FeatureRow>();
                var before = index > 0
                    ? _versions[index - 1].profiles.Where(q => q.RegexClassification == entity).ToList()
                    : new List<ColumnProfileModel>();
                var pairs = ChangeCards.Pair(before, matching);

                for (int c = 0; c < matching.Count; c++)
                {
                    var p = matching[c];
                    pairs.TryGetValue(p, out var a);
                    bool isNewTable = index > 0 && !prevTables.Contains(p.TableName);

                    void Add(
                        string feature,
                        string value,
                        string? was = null,
                        string label = "Changed",
                        bool divider = false,
                        bool forceNew = false,
                        Thickness? topMargin = null)
                    {
                        bool changed = !forceNew && was != null && was != value;
                        rows.Add(new FeatureRow
                        {
                            Feature = feature,
                            Value = forceNew
                                ? $"{value}   (NEW)"
                                : changed ? $"{value}   ({label.ToUpperInvariant()})" : value,
                            IsNew = forceNew,
                            IsChanged = changed,
                            TopMargin = topMargin ?? new Thickness(0),
                            ShowDivider = divider
                        });
                    }

                    Add(
                        "Table name",
                        p.TableName,
                        a?.TableName,
                        "Renamed",
                        forceNew: isNewTable,
                        topMargin: c > 0 ? new Thickness(0, 4, 0, 0) : new Thickness(0));

                    if (showData)
                    {
                        Add("Column name", p.OriginalColumnName, a?.OriginalColumnName, "Renamed");
                        Add("Extracted count", p.MatchedRows.ToString());
                        var old = before.SelectMany(q => q.MatchedValues).ToHashSet();
                        var samples = p.MatchedValues.OrderBy(v => old.Contains(v)).Take(200).ToList();
                        for (int s = 0; s < samples.Count; s++)
                        {
                            bool isLast = s == samples.Count - 1 && c < matching.Count - 1;
                            rows.Add(new FeatureRow
                            {
                                Feature = "  value",
                                Value = samples[s],
                                IsNew = index > 0 && !old.Contains(samples[s]),
                                ShowDivider = isLast
                            });
                        }
                    }
                    else
                    {
                        bool addDivider = c < matching.Count - 1;
                        Add("Original column name", p.OriginalColumnName, a?.OriginalColumnName, "Renamed");
                        Add("Normalised column name", p.NormalisedColumnName);
                        Add("Declared data type", p.DeclaredDataType, a?.DeclaredDataType);
                        Add("Regex classification", p.RegexClassification);
                        Add("Regex match ratio", p.RegexMatchRatioText);
                        Add("Average character length", p.AverageCharLengthText);
                        Add("Column position", p.ColumnPosition.ToString(), a?.ColumnPosition.ToString());
                        Add("Unique value ratio", p.UniqueValueRatioText);
                        Add("Value overlap", index > 0 ? p.ValueOverlapText : "\u2014", divider: addDivider);
                    }
                }

                if (showData)
                {
                    var current = matching.SelectMany(q => q.MatchedValues).ToHashSet();
                    foreach (var s in before.SelectMany(q => q.MatchedValues).Distinct().Where(v => !current.Contains(v)).Take(200))
                        rows.Add(new FeatureRow { Feature = "  removed", Value = s, IsGone = true });
                }

                groups.Add(new EntityGroupViewModel
                {
                    EntityTitle = $"{entity} ({matching.Count} column{(matching.Count > 1 ? "s" : "")})",
                    Rows = rows
                });
            }

            return new VersionColumnViewModel
            {
                VersionName = versionName,
                EntityGroups = groups
            };
        }

        private void BuildSummaryGrid()
        {
            DgSummary.Columns.Clear();
            DgSummary.AutoGenerateColumns = false;

            DgSummary.Columns.Add(new DataGridTextColumn
            {
                Header = "Entity",
                Binding = new Binding("Entity"),
                Width = 140
            });

            foreach (var (version, _) in _versions)
            {
                DgSummary.Columns.Add(new DataGridTextColumn
                {
                    Header = $"{version} Count",
                    Binding = new Binding($"VersionCounts[{version}]"),
                    Width = 90
                });
                DgSummary.Columns.Add(new DataGridTextColumn
                {
                    Header = $"{version} Match%",
                    Binding = new Binding($"VersionMatchRatios[{version}]")
                    {
                        StringFormat = "P1"
                    },
                    Width = 100
                });
            }

            DgSummary.Columns.Add(new DataGridTextColumn
            {
                Header = "Change Summary",
                Binding = new Binding("ChangeSummaryText"),
                Width = 320
            });

            DgSummary.ItemsSource = _summary;
        }

        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Report",
                Filter = "HTML (*.html)|*.html|CSV profile (*.csv)|*.csv|CSV summary (*.csv)|*.csv",
                FileName = $"ColumnProfile_{DateTime.Now:yyyyMMdd_HHmmss}"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var all = _versions.SelectMany(v => v.profiles).ToList();
                if (dlg.FilterIndex == 2)
                    ReportExporter.ExportProfileCsv(dlg.FileName, all);
                else if (dlg.FilterIndex == 3)
                    ReportExporter.ExportSummaryCsv(dlg.FileName, _summary);
                else
                    ReportExporter.ExportHtmlReport(dlg.FileName, _folder, all, _versions, _summary);

                TxtStatus.Text = "Exported: " + dlg.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Export Error");
            }
        }
    }
}