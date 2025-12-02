using MySql.Data.MySqlClient;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Input;

namespace NHS_project.Pages
{
    public partial class HomePage : Page, INotifyPropertyChanged
    {
        // --- DB connection ---
        private const string ConnStr =
            "Server=localhost;Port=3306;Database=indutral_project_s1;Uid=root;Pwd=paulhon06;";

        // limit distance to search within (km)
        private const double SearchRadiusKm = 25.0;

        public ObservableCollection<ServiceCategory> Categories { get; } = new();

        public HomePage()
        {
            InitializeComponent();
            DataContext = this;

            // accordion categories
            Categories.Add(new ServiceCategory("GP", "🩺"));
            Categories.Add(new ServiceCategory("School", "🏫"));
            Categories.Add(new ServiceCategory("Dentist", "🦷"));
            Categories.Add(new ServiceCategory("Optician", "👓"));
        }

        // ========== SEARCH BAR ==========
        private void HeaderSearch_Click(object sender, RoutedEventArgs e) => DoSearch();

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                DoSearch();
            }
        }

        private void DoSearch()
        {
            var q = (SearchBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(q))
            {
                StatusText.Text = "Type GP, School, Dentist or Optician, then press Enter.";
                return;
            }

            var match = ResolveCategory(q);
            if (match == null)
            {
                StatusText.Text = "No category matched. Try: GP, School, Dentist, Optician.";
                return;
            }

            foreach (var c in Categories) c.IsExpanded = false;
            match.IsExpanded = true;
            FetchNearest(match);
        }

        private ServiceCategory? ResolveCategory(string text)
        {
            var s = text.Trim().ToLowerInvariant();

            string? normalized = s switch
            {
                "gp" or "g.p" or "doctor" or "doctors" or "general practitioner" => "GP",
                "school" or "schools" => "School",
                "dentist" or "dentists" or "dentst" or "dental" => "Dentist",
                "optician" or "opticians" or "opticain" or "optometry" or "optometrist" => "Optician",
                _ => null
            };

            if (normalized == null)
            {
                if (s.Contains("gp") || s.Contains("doctor")) normalized = "GP";
                else if (s.Contains("school")) normalized = "School";
                else if (s.Contains("dent")) normalized = "Dentist";
                else if (s.Contains("optic") || s.Contains("opti")) normalized = "Optician";
            }

            return normalized == null
                ? null
                : Categories.FirstOrDefault(c => string.Equals(c.Name, normalized, StringComparison.OrdinalIgnoreCase));
        }

        // ========== CATEGORY HEADER CLICK ==========
        private void CategoryHeader_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.CommandParameter is not ServiceCategory cat) return;

            var willExpand = !cat.IsExpanded;
            foreach (var c in Categories)
                if (c != cat) c.IsExpanded = false;
            cat.IsExpanded = willExpand;

            if (willExpand) FetchNearest(cat);
        }

        // ========== RESULT ROW CLICK (name row -> select + show details) ==========
        private void ResultRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            if (btn.DataContext is not ServiceResult res) return;

            foreach (var cat in Categories)
            {
                if (!cat.Results.Contains(res)) continue;

                // 1) remember current state of the clicked row
                bool wasOpen = res.IsOpen;

                // 2) close all rows in this category
                foreach (var r in cat.Results) r.IsOpen = false;

                // 3) toggle: if it was open, leave it closed; if it was closed, open it
                res.IsOpen = !wasOpen;

                // keep SelectedResult in sync (optional)
                cat.SelectedResult = res.IsOpen ? res : null;
                break;
            }
        }


        // ========== LOAD NEAREST ==========
        private void FetchNearest(ServiceCategory cat)
        {
            var postcode = (PostcodeBox.Text ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(postcode))
            {
                MessageBox.Show(
                    "⚠️ Please enter a postcode before searching.",
                    "Missing Postcode",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                    );

                StatusText.Text = "Enter a postcode to start.";
                cat.IsExpanded = false;
                return;
            }

            try
            {
                using var con = new MySqlConnection(ConnStr);
                con.Open();

                if (!TableExists(con, "postcodelatlng") || !TableExists(con, "services"))
                {
                    MessageBox.Show(
                    "⚠️ No tables been found (Please check table name: postcodelatlng/services).",
                    "Missing Table",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                    );

                    StatusText.Text = "Required tables not found (postcodelatlng/services).";
                    cat.Subtitle = "Missing table";
                    cat.Results.Clear();
                    return;
                }

                if (!TableHasAnyRows(con, "postcodelatlng") || !TableHasAnyRows(con, "services"))
                {
                    MessageBox.Show(
                    "⚠️ Tables are empty (Please check MySQl database.",
                    "Empty Table",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                    );
                    cat.Subtitle = "Tables exist but are empty";
                    cat.Results.Clear();
                    return;
                }

                var pc = GetPostcodeLatLng(con, postcode);
                if (pc == null)
                {
                    StatusText.Text = "Postcode not found.";
                    cat.IsExpanded = false;
                    return;
                }

                // If the search text is just a category word, ignore it as a name filter.
                var rawText = (SearchBox.Text ?? "").Trim();
                var textFilter = ResolveCategory(rawText) != null &&
                                 string.Equals(rawText, ResolveCategory(rawText)?.Name, StringComparison.OrdinalIgnoreCase)
                                 ? ""
                                 : rawText;

                var services = LoadServicesWithCoords(con, cat.Name, textFilter);

                int resultLimit = GetSelectedLimit();

                IEnumerable<ServiceResult> nearest = services
                    .Select(s => new ServiceResult
                    {
                        Name = s.Name,
                        Provider = s.Provider,
                        Type = s.Type,
                        Address = s.Address,
                        Telephone = s.Telephone,
                        Postcode = s.Postcode,
                        Age = s.Age,
                        Lat = s.Lat,
                        Lng = s.Lng,
                        DistanceKm = HaversineKm(pc.Value.Lat, pc.Value.Lng, s.Lat, s.Lng),
                        Icon = cat.Icon
                    })
                    .Where(r => r.DistanceKm <= SearchRadiusKm);

                // Age filter for School
                if (string.Equals(cat.Name, "School", StringComparison.OrdinalIgnoreCase))
                {
                    var ageInput = (AgeBox.Text ?? "").Trim();
                    if (TryParseAgeInput(ageInput, out var wantedAge))
                        nearest = nearest.Where(r => AgeInRange(wantedAge, r.Age));
                }

                nearest = nearest.OrderBy(r => r.DistanceKm);

                if (resultLimit > 0)
                    nearest = nearest.Take(resultLimit);

                var nearestList = nearest.ToList();

                cat.Results.Clear();
                foreach (var r in nearestList) cat.Results.Add(r);
                cat.SelectedResult = null; // IMPORTANT: hide details until a row is clicked

                cat.Subtitle = nearestList.Count == 0
                    ? "No results nearby"
                    : $"Showing {nearestList.Count} result(s)";
                StatusText.Text = cat.Subtitle;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Database error.";
                ShowDbError(ex);
                cat.IsExpanded = false;
            }
        }

        // Safe read of the result limit from ComboBox
        private int GetSelectedLimit()
        {
            var combo = FindName("ResultLimitBox") as ComboBox;
            if (combo?.SelectedItem is ComboBoxItem item &&
                int.TryParse(item.Tag?.ToString(), out int limit))
            {
                return limit;
            }
            return 1;
        }

        // ---------- Age helpers ----------
        private static bool TryParseAgeInput(string input, out int age)
        {
            age = 0;
            if (string.IsNullOrWhiteSpace(input)) return false;

            var s = input.Trim();
            if (s.Contains('-'))
            {
                var parts = s.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 2 && int.TryParse(parts[0], out var lo)) { age = lo; return true; }
                return false;
            }
            return int.TryParse(s, out age);
        }

        private static bool AgeInRange(int age, string serviceAgeText)
        {
            if (string.IsNullOrWhiteSpace(serviceAgeText)) return false;
            var s = serviceAgeText.Trim();
            if (!s.Contains('-')) return int.TryParse(s, out var only) && age == only;

            var parts = s.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out var lo)) return false;
            if (!int.TryParse(parts[1], out var hi)) return false;
            return age >= lo && age <= hi;
        }

        // ---------- DB helpers ----------
        private static bool TableExists(MySqlConnection con, string tableName)
        {
            const string sql = @"SELECT COUNT(*) FROM information_schema.tables
                                 WHERE table_schema = DATABASE() AND table_name = @t;";
            using var cmd = new MySqlCommand(sql, con);
            cmd.Parameters.AddWithValue("@t", tableName);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        private static bool TableHasAnyRows(MySqlConnection con, string tableName)
        {
            using var cmd = new MySqlCommand($"SELECT 1 FROM `{tableName}` LIMIT 1;", con);
            using var rd = cmd.ExecuteReader();
            return rd.Read();
        }

        private (double Lat, double Lng)? GetPostcodeLatLng(MySqlConnection con, string postcode)
        {
            const string sql = @"
                SELECT latitude, longitude
                FROM postcodelatlng
                WHERE REPLACE(UPPER(postcode), ' ', '') = REPLACE(@pc, ' ', '')
                LIMIT 1;";
            using var cmd = new MySqlCommand(sql, con);
            cmd.Parameters.AddWithValue("@pc", postcode);
            using var rd = cmd.ExecuteReader();
            if (rd.Read()) return (rd.GetDouble(0), rd.GetDouble(1));
            return null;
        }

        private class ServiceRow
        {
            public string Name { get; set; } = "";
            public string Provider { get; set; } = "";
            public string Type { get; set; } = "";
            public string Address { get; set; } = "";
            public string Telephone { get; set; } = "";
            public string Postcode { get; set; } = "";
            public string Age { get; set; } = "";
            public double Lat { get; set; }
            public double Lng { get; set; }
        }

        private List<ServiceRow> LoadServicesWithCoords(
            MySqlConnection con, string typeFilter, string textFilter)
        {
            var where = "WHERE s.type = @type";
            if (!string.IsNullOrWhiteSpace(textFilter))
                where += " AND (s.name LIKE @q OR s.post_code LIKE @q OR s.address LIKE @q)";

            var sql = $@"
                SELECT 
                    s.name,
                    s.type,
                    s.address,
                    s.phone_number,
                    s.post_code,
                    s.age,
                    p.latitude,
                    p.longitude
                FROM services s
                LEFT JOIN postcodelatlng p
                  ON REPLACE(UPPER(s.post_code), ' ', '') = REPLACE(UPPER(p.postcode), ' ', '')
                {where};";

            using var cmd = new MySqlCommand(sql, con);
            cmd.Parameters.AddWithValue("@type", typeFilter);
            if (!string.IsNullOrWhiteSpace(textFilter))
                cmd.Parameters.AddWithValue("@q", $"%{textFilter}%");

            var list = new List<ServiceRow>();
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                if (rd.IsDBNull(rd.GetOrdinal("latitude")) || rd.IsDBNull(rd.GetOrdinal("longitude")))
                    continue;

                list.Add(new ServiceRow
                {
                    Name = rd.GetString("name"),
                    Provider = "",
                    Type = rd.GetString("type"),
                    Address = rd.IsDBNull(rd.GetOrdinal("address")) ? "" : rd.GetString("address"),
                    Telephone = rd.IsDBNull(rd.GetOrdinal("phone_number")) ? "" : rd.GetString("phone_number"),
                    Postcode = rd.IsDBNull(rd.GetOrdinal("post_code")) ? "" : rd.GetString("post_code"),
                    Age = rd.IsDBNull(rd.GetOrdinal("age")) ? "" : rd.GetString("age"),
                    Lat = rd.GetDouble("latitude"),
                    Lng = rd.GetDouble("longitude"),
                });
            }
            return list;
        }

        private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0;
            static double ToRad(double d) => Math.PI * d / 180.0;

            var dLat = ToRad(lat2 - lat1);
            var dLon = ToRad(lon2 - lon1);
            lat1 = ToRad(lat1);
            lat2 = ToRad(lat2);

            var a = Math.Pow(Math.Sin(dLat / 2), 2)
                    + Math.Cos(lat1) * Math.Cos(lat2) * Math.Pow(Math.Sin(dLon / 2), 2);
            var c = 2 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
            return R * c;
        }

        private static void ShowDbError(Exception ex)
        {
            Clipboard.SetText(ex.ToString());
            MessageBox.Show(ex.Message + "\n\n" + ex.GetType().FullName,
                            "Database error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        // ---------- Bindable models ----------
        public class ServiceCategory : INotifyPropertyChanged
        {
            public string Name { get; }
            public string Icon { get; }

            private bool _isExpanded;
            public bool IsExpanded
            {
                get => _isExpanded;
                set { _isExpanded = value; OnPropertyChanged(); OnPropertyChanged(nameof(Chevron)); }
            }

            private string _subtitle = "Tap to view nearest options";
            public string Subtitle { get => _subtitle; set { _subtitle = value; OnPropertyChanged(); } }

            public ObservableCollection<ServiceResult> Results { get; } = new();

            private ServiceResult? _selectedResult;
            public ServiceResult? SelectedResult
            {
                get => _selectedResult;
                set { _selectedResult = value; OnPropertyChanged(); }
            }

            public string Chevron => IsExpanded ? "▾" : "▸";

            public ServiceCategory(string name, string icon) { Name = name; Icon = icon; }

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged([CallerMemberName] string? name = null) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public class ServiceResult : INotifyPropertyChanged
        {
            private bool _isOpen;

            public string Name { get; set; } = "";
            public string Provider { get; set; } = "";
            public string Type { get; set; } = "";
            public string Address { get; set; } = "";
            public string Telephone { get; set; } = "";
            public string Postcode { get; set; } = "";
            public string Age { get; set; } = "";
            public double Lat { get; set; }
            public double Lng { get; set; }
            public double DistanceKm { get; set; }   // computed
            public string Icon { get; set; } = "";

            public bool IsOpen
            {
                get => _isOpen;
                set { _isOpen = value; OnPropertyChanged(); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged([CallerMemberName] string? name = null) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }


        public event PropertyChangedEventHandler? PropertyChanged;
    }

    // ====== Address + Postcode converter (same file, top-level) ======
    public class AddressPostcodeConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            var address = values.Length > 0 ? values[0]?.ToString() : "";
            var postcode = values.Length > 1 ? values[1]?.ToString() : "";

            if (string.IsNullOrWhiteSpace(address) && string.IsNullOrWhiteSpace(postcode)) return "";
            if (string.IsNullOrWhiteSpace(postcode)) return address?.Trim();
            if (string.IsNullOrWhiteSpace(address)) return postcode?.Trim();
            return $"{address?.Trim()}, {postcode?.Trim()}";
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
