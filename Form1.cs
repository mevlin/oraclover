using System;
using System.Data;
using System.Reflection;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class Form1 : Form
    {
        // Adjust to your host, port, service name, and user
        private readonly string connectionString;
        private List<string> allTables = new List<string>();

        public Form1(string connectionString)
        {
            InitializeComponent();
            this.Text = "Oraclover";
            this.connectionString = connectionString;

            Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;

            string versionText = appVersion != null ? $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}" : "";
            this.Text = $"Oraclover {versionText}";

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath)) this.Icon = new Icon(iconPath);

            UpdateConnectionStatus(TestConnection());

            if (TestConnection())
            {
                LoadTables();
            }
        }

        private bool TestConnection()
        {
            try
            {
                using OracleConnection connection =
                    new OracleConnection(connectionString);

                connection.Open();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateConnectionStatus(bool isConnected)
        {
            lblStatus.BackColor = isConnected ? Color.Green : Color.Red;
            lblStatus.ForeColor = Color.Black;
            lblStatus.Text = isConnected ? "Connected" : "Disconnected";
        }

        private void LoadTables()
        {
            try
            {
                allTables.Clear();
                lstTables.Items.Clear();
                
                using (OracleConnection connection = new OracleConnection(connectionString))
                {
                    connection.Open();
                    
                    using (OracleCommand command = new OracleCommand(
                        "SELECT TABLE_NAME FROM USER_TABLES ORDER BY TABLE_NAME", connection))
                    {
                        using (OracleDataReader reader = command.ExecuteReader())
                        {
                            while (reader.Read())
                            {   
                                allTables.Add(reader["TABLE_NAME"].ToString());
                                lstTables.Items.Add(reader["TABLE_NAME"].ToString());
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error");
            }
        }

        /*private void LoadTables()
        {
            try
            {
                lstTables.Items.Clear();
                
                using (OracleConnection connection = new OracleConnection(connectionString))
                {
                    connection.Open();
                    
                    using (OracleCommand command = new OracleCommand(
                        "SELECT TABLE_NAME FROM USER_TABLES ORDER BY TABLE_NAME", connection))
                    {
                        using (OracleDataReader reader = command.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                lstTables.Items.Add(reader["TABLE_NAME"].ToString());
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error");
            }
        }*/
    }
}