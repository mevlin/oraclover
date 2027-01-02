using System;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace Oraclover
{
    internal sealed class SqlLibraryForm : Form
    {
        private readonly bool favorites;
        private readonly ListBox entries = new ListBox();
        private readonly TextBox preview = new TextBox();
        private readonly CheckBox historyEnabled = new CheckBox
        {
            AutoSize = true,
            Text = "Record SQL history",
            Margin = new Padding(12, 8, 3, 3)
        };
        public string? SelectedSql { get; private set; }

        private sealed record Entry(string Sql)
        {
            public override string ToString()
            {
                string text = Sql.Replace("\r", " ").Replace("\n", " ").Trim();
                return text.Length > 120 ? text.Substring(0, 120) + "..." : text;
            }
        }

        public SqlLibraryForm(bool favorites)
        {
            this.favorites = favorites;
            Text = favorites ? "SQL favorites" : "SQL history";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(800, 500);
            MinimumSize = new Size(600, 400);
            entries.Dock = DockStyle.Fill;
            preview.Dock = DockStyle.Fill;
            preview.Multiline = true;
            preview.ReadOnly = true;
            preview.ScrollBars = ScrollBars.Both;
            preview.WordWrap = false;
            SplitContainer split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Size = new Size(780, 400),
                SplitterDistance = 200
            };
            split.Panel1.Controls.Add(entries);
            split.Panel2.Controls.Add(preview);

            Button load = new Button { AutoSize = true, Text = "Load into editor" };
            Button remove = new Button { AutoSize = true, Text = "Remove" };
            Button favorite = new Button { AutoSize = true, Text = "Add to favorites", Visible = !favorites };
            FlowLayoutPanel commands = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                Padding = new Padding(4)
            };
            commands.Controls.Add(load);
            commands.Controls.Add(remove);
            commands.Controls.Add(favorite);
            historyEnabled.Visible = !favorites;
            commands.Controls.Add(historyEnabled);
            Controls.Add(split);
            Controls.Add(commands);

            entries.SelectedIndexChanged += (_, _) =>
                preview.Text = (entries.SelectedItem as Entry)?.Sql ?? "";
            entries.DoubleClick += (_, _) => LoadSelection();
            load.Click += (_, _) => LoadSelection();
            remove.Click += (_, _) => ChangeSelection(false);
            favorite.Click += (_, _) => ChangeSelection(true);
            historyEnabled.Click += (_, _) => ChangeHistorySetting();
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            ReloadEntries();
        }

        private void LoadSelection()
        {
            if (entries.SelectedItem is not Entry entry) return;
            SelectedSql = entry.Sql;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ChangeSelection(bool addFavorite)
        {
            if (entries.SelectedItem is not Entry entry) return;
            try
            {
                if (addFavorite) LocalDataStore.AddFavorite(entry.Sql);
                else LocalDataStore.RemoveWorksheetEntry(entry.Sql, favorites);
                ReloadEntries();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or JsonException or NotSupportedException)
            {
                ReportError(ex);
            }
        }

        private void ChangeHistorySetting()
        {
            try
            {
                LocalDataStore.SetHistoryEnabled(historyEnabled.Checked);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or JsonException or NotSupportedException)
            {
                historyEnabled.Checked = !historyEnabled.Checked;
                ReportError(ex);
            }
        }

        private void ReloadEntries()
        {
            try
            {
                WorksheetData data = LocalDataStore.LoadWorksheet();
                historyEnabled.Checked = data.HistoryEnabled;
                historyEnabled.Enabled = true;
                entries.Items.Clear();
                foreach (string sql in favorites ? data.Favorites : data.History)
                {
                    entries.Items.Add(new Entry(sql));
                }
                preview.Clear();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or JsonException or NotSupportedException)
            {
                historyEnabled.Enabled = false;
                ReportError(ex);
            }
        }

        private void ReportError(Exception ex)
        {
            AppErrorLog.Write(ex, "Accessing SQL history and favorites");
            MessageBox.Show(this, $"Unable to access SQL history and favorites: {ex.Message}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
