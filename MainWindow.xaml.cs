using System.Windows;

namespace NHS_project
{
    public partial class MainWindow : Window
    {
        // Your MySQL connection string (used by ManageServicesPage)
        private const string ConnStr =
            "Server=localhost;Port=3306;Database=indutral_project_s1;Uid=root;Pwd=paulhon06;";

        public MainWindow()
        {
            InitializeComponent();

            // Start on HomePage when the app launches
            MainFrame.Navigate(new Pages.HomePage());
        }

        // Jump to Home page
        private void MenuHome_Click(object sender, RoutedEventArgs e)
        {
            MainFrame.Navigate(new Pages.HomePage());
        }

        // Jump to Manager page
        private void Manager_Click(object sender, RoutedEventArgs e)
        {
            MainFrame.Navigate(new ManageServicesPage(ConnStr));
        }
    }
}
