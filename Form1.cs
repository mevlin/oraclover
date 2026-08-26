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
        private string connectionString = "User Id=MY_USER;Password=MY_PASSWORD;Data Source=192.168.1.100:1521/ORCL;";

        public Form1(string connectionString)
        {
            InitializeComponent();
            this.Text = "Oraclover";
            this.connectionString = connectionString;

            Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;

            string versionText = appVersion != null ? $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}" : "";
            this.Text = $"Oraclover v{versionText}";
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                using (OracleConnection conn = new OracleConnection(connectionString))
                {
                    conn.Open();
                    string query = "SELECT table_name FROM user_tables ORDER BY table_name";

                    using (OracleCommand cmd = new OracleCommand(query, conn))
                    using (OracleDataReader reader = cmd.ExecuteReader())
                    {
                        lstTables.Items.Clear();
                        while (reader.Read())
                        {
                            lstTables.Items.Add(reader.GetString(0));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Connection Error: " + ex.Message);
            }
        }

        private void lstTables_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lstTables.SelectedItem == null) return;
            string selectedTable = lstTables.SelectedItem.ToString();

            try
            {
                using (OracleConnection conn = new OracleConnection(connectionString))
                {
                    conn.Open();
                    string query = $"SELECT * FROM \"{selectedTable}\" WHERE ROWNUM <= 200";

                    using (OracleDataAdapter adapter = new OracleDataAdapter(query, conn))
                    {
                        DataTable dt = new DataTable();
                        adapter.Fill(dt);
                        dataGridView1.DataSource = dt;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Data Error: " + ex.Message);
            }
        }
    }
}