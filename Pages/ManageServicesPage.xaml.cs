using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace NHS_project
{
    public partial class ManageServicesPage : Page, INotifyPropertyChanged
    {
        private readonly string _connStr;
        private bool _hasLoaded;

        public List<string> Types { get; } = new()
        {
            "GP", "Dentist", "Optician", "School"
        };

        public ObservableCollection<ServiceRow> Rows { get; } = new();

        private ServiceRow? _selectedRow;
        public ServiceRow? SelectedRow
        {
            get => _selectedRow;
            set { _selectedRow = value; OnPropertyChanged(); }
        }

        private string _status = "";
        public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }

        public ManageServicesPage()
            : this("Server=localhost;Port=3306;Database=indutral_project_s1;Uid=root;Pwd=paulhon06;")
        { }

        public ManageServicesPage(string connStr)
        {
            InitializeComponent();
            _connStr = connStr;
            DataContext = this;
            Loaded += ManageServicesPage_Loaded;
        }

        private void ManageServicesPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasLoaded) return;
            _hasLoaded = true;
            LoadData();
        }

        private void BtnReload_Click(object sender, RoutedEventArgs e) => LoadData();

        private void LoadData()
        {
            try
            {
                Rows.Clear();

                using var con = new MySqlConnection(_connStr);
                con.Open();

                const string sql = @"
                    SELECT DISTINCT
                        s.name,
                        s.address,
                        s.post_code,
                        s.type,
                        s.phone_number,
                        s.age
                    FROM services s
                    ORDER BY s.type, s.name;";

                using var cmd = new MySqlCommand(sql, con);
                using var rd = cmd.ExecuteReader();

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int count = 0;

                while (rd.Read())
                {
                    var name = rd.IsDBNull(0) ? "" : rd.GetString(0);
                    var addr = rd.IsDBNull(1) ? "" : rd.GetString(1);
                    var pc = rd.IsDBNull(2) ? "" : rd.GetString(2);
                    var type = rd.IsDBNull(3) ? "" : rd.GetString(3);
                    var tel = rd.IsDBNull(4) ? "" : rd.GetString(4);
                    var age = rd.IsDBNull(5) ? "" : rd.GetString(5);

                    var key = $"{name}|{pc}|{type}|{addr}|{age}";
                    if (!seen.Add(key)) continue;

                    Rows.Add(new ServiceRow
                    {
                        Name = name,
                        Address = addr,
                        Postcode = pc,
                        Type = type,
                        Phone = tel,
                        Age = age,
                        IsNew = false,
                        OriginalName = name,
                        OriginalPostcode = pc,
                        OriginalType = type,
                        OriginalAddress = addr,
                        OriginalAge = age
                    });
                    count++;
                }

                SelectedRow = null; // nothing selected on load
                Status = $"Loaded {count} rows.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Load Services", MessageBoxButton.OK, MessageBoxImage.Error);
                Status = "Load failed.";
            }
        }

        private ServiceRow? Current => SelectedRow;

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            SelectedRow = new ServiceRow
            {
                Name = "",
                Address = "",
                Postcode = "",
                Type = "",
                Phone = "",
                Age = "",
                IsNew = true
            };

            // Focus first field after layout
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            }));

            Status = "Type details and press Enter or click Save.";
        }

        // Press Enter in the details form => Save
        private void Details_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BtnSave_Click(sender, e);
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var r = Current;
            if (r == null)
            {
                MessageBox.Show("No row selected.", "Save", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (string.IsNullOrWhiteSpace(r.Name) ||
                string.IsNullOrWhiteSpace(r.Postcode) ||
                string.IsNullOrWhiteSpace(r.Type))
            {
                MessageBox.Show("Name, Postcode, and Type are required.", "Save", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using var con = new MySqlConnection(_connStr);
                con.Open();

                if (r.IsNew)
                {
                    const string insertSql = @"
                        INSERT INTO services (name, address, post_code, type, phone_number, age)
                        VALUES (@name, @addr, @pc, @type, @tel, @age);";

                    using var cmd = new MySqlCommand(insertSql, con);
                    cmd.Parameters.AddWithValue("@name", r.Name);
                    cmd.Parameters.AddWithValue("@addr", r.Address ?? "");
                    cmd.Parameters.AddWithValue("@pc", r.Postcode ?? "");
                    cmd.Parameters.AddWithValue("@type", r.Type ?? "");
                    cmd.Parameters.AddWithValue("@tel", r.Phone ?? "");
                    cmd.Parameters.AddWithValue("@age", r.Age ?? "");
                    cmd.ExecuteNonQuery();

                    r.IsNew = false;
                    r.OriginalName = r.Name;
                    r.OriginalPostcode = r.Postcode;
                    r.OriginalType = r.Type;
                    r.OriginalAddress = r.Address ?? "";
                    r.OriginalAge = r.Age ?? "";

                    // Also add to the grid list if it isn't already there
                    if (!Rows.Contains(r)) Rows.Add(r);

                    Status = "Inserted.";
                }
                else
                {
                    const string updateSql = @"
                        UPDATE services
                           SET name=@name, address=@addr, post_code=@pc, type=@type, phone_number=@tel, age=@age
                         WHERE name=@oname AND post_code=@opc AND type=@otype AND IFNULL(address,'')=@oaddr AND IFNULL(age,'')=@oage
                         LIMIT 1;";

                    using var cmd = new MySqlCommand(updateSql, con);
                    cmd.Parameters.AddWithValue("@name", r.Name);
                    cmd.Parameters.AddWithValue("@addr", r.Address ?? "");
                    cmd.Parameters.AddWithValue("@pc", r.Postcode ?? "");
                    cmd.Parameters.AddWithValue("@type", r.Type ?? "");
                    cmd.Parameters.AddWithValue("@tel", r.Phone ?? "");
                    cmd.Parameters.AddWithValue("@age", r.Age ?? "");

                    cmd.Parameters.AddWithValue("@oname", r.OriginalName ?? "");
                    cmd.Parameters.AddWithValue("@opc", r.OriginalPostcode ?? "");
                    cmd.Parameters.AddWithValue("@otype", r.OriginalType ?? "");
                    cmd.Parameters.AddWithValue("@oaddr", r.OriginalAddress ?? "");
                    cmd.Parameters.AddWithValue("@oage", r.OriginalAge ?? "");

                    var rows = cmd.ExecuteNonQuery();
                    if (rows == 0)
                    {
                        MessageBox.Show("Nothing updated. The original row could not be found. Try Refresh.", "Save", MessageBoxButton.OK, MessageBoxImage.Information);
                        Status = "No rows updated.";
                        return;
                    }

                    r.OriginalName = r.Name;
                    r.OriginalPostcode = r.Postcode;
                    r.OriginalType = r.Type;
                    r.OriginalAddress = r.Address ?? "";
                    r.OriginalAge = r.Age ?? "";

                    Status = "Updated.";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Save", MessageBoxButton.OK, MessageBoxImage.Error);
                Status = "Save failed.";
            }
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            var r = Current;
            if (r == null)
            {
                MessageBox.Show("Select a row to delete.", "Delete", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show($"Delete \"{r.Name}\" ({r.Postcode})?", "Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                using var con = new MySqlConnection(_connStr);
                con.Open();

                if (r.IsNew)
                {
                    // Not in DB—just remove from UI
                    SelectedRow = null;
                    Rows.Remove(r);
                    Status = "Removed (new row).";
                    return;
                }

                const string sql = @"
                    DELETE FROM services
                     WHERE name=@oname AND post_code=@opc AND type=@otype AND IFNULL(address,'')=@oaddr AND IFNULL(age,'')=@oage
                     LIMIT 1;";

                using var cmd = new MySqlCommand(sql, con);
                cmd.Parameters.AddWithValue("@oname", r.OriginalName ?? "");
                cmd.Parameters.AddWithValue("@opc", r.OriginalPostcode ?? "");
                cmd.Parameters.AddWithValue("@otype", r.OriginalType ?? "");
                cmd.Parameters.AddWithValue("@oaddr", r.OriginalAddress ?? "");
                cmd.Parameters.AddWithValue("@oage", r.OriginalAge ?? "");

                var rows = cmd.ExecuteNonQuery();
                if (rows == 0)
                {
                    MessageBox.Show("Nothing deleted. The original row could not be found. Try Refresh.", "Delete", MessageBoxButton.OK, MessageBoxImage.Information);
                    Status = "No rows deleted.";
                    return;
                }

                SelectedRow = null;
                Rows.Remove(r);
                Status = "Deleted.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Delete", MessageBoxButton.OK, MessageBoxImage.Error);
                Status = "Delete failed.";
            }
        }

        // INotifyPropertyChanged
        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public class ServiceRow : INotifyPropertyChanged
    {
        private string _name = "";
        private string _address = "";
        private string _postcode = "";
        private string _type = "";
        private string _phone = "";
        private string _age = "";

        public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
        public string Address { get => _address; set { _address = value; OnPropertyChanged(); } }
        public string Postcode { get => _postcode; set { _postcode = value; OnPropertyChanged(); } }
        public string Type { get => _type; set { _type = value; OnPropertyChanged(); } }
        public string Phone { get => _phone; set { _phone = value; OnPropertyChanged(); } }
        public string Age { get => _age; set { _age = value; OnPropertyChanged(); } }  // NEW

        public bool IsNew { get; set; }

        public string? OriginalName { get; set; }
        public string? OriginalPostcode { get; set; }
        public string? OriginalType { get; set; }
        public string? OriginalAddress { get; set; }
        public string? OriginalAge { get; set; }  // NEW

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
