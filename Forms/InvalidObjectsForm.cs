using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Oraclover;

internal sealed class InvalidObjectsForm : Form
{
    private readonly string? connectionString;
    private readonly DataGridView resultsGrid = new DataGridView();
    private readonly Button refreshButton = new Button { AutoSize = true, Text = "Refresh" };
    private readonly Button recompileButton = new Button { AutoSize = true, Text = "Recompile selected" };
    private readonly Button recompileAllButton = new Button { AutoSize = true, Text = "Recompile all" };
    private readonly Label statusLabel = new Label();
    private bool busy;

    public InvalidObjectsForm(string? connectionString, string connectionIdentity, Icon? icon)
    {
        this.connectionString = connectionString;
        Text = connectionString == null ? "Invalid Objects - OFFLINE DEMO" : "Invalid Objects";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1100, 650);
        MinimumSize = new Size(700, 400);
        Icon = icon;

        Label connectionLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Padding = new Padding(8, 0, 0, 0),
            AutoEllipsis = true,
            Text = $"Connection: {connectionIdentity}",
            TextAlign = ContentAlignment.MiddleLeft
        };
        FlowLayoutPanel commands = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(4),
            WrapContents = false
        };
        commands.Controls.Add(refreshButton);
        commands.Controls.Add(recompileButton);
        commands.Controls.Add(recompileAllButton);
        resultsGrid.Dock = DockStyle.Fill;
        resultsGrid.ReadOnly = true;
        resultsGrid.AllowUserToAddRows = false;
        resultsGrid.AllowUserToDeleteRows = false;
        resultsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
        resultsGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        resultsGrid.MultiSelect = false;
        statusLabel.Dock = DockStyle.Bottom;
        statusLabel.Height = 28;
        statusLabel.Padding = new Padding(8, 0, 0, 0);
        statusLabel.AutoEllipsis = true;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        statusLabel.Text = "Loading invalid objects...";
        Controls.Add(resultsGrid);
        Controls.Add(statusLabel);
        Controls.Add(commands);
        Controls.Add(connectionLabel);

        refreshButton.Click += async (_, _) => await RefreshObjectsAsync();
        recompileButton.Click += async (_, _) => await RecompileAsync(all: false);
        recompileAllButton.Click += async (_, _) => await RecompileAsync(all: true);
        resultsGrid.SelectionChanged += (_, _) => UpdateControls();
        Shown += async (_, _) => await RefreshObjectsAsync();
        FormClosing += (_, e) =>
        {
            if (!busy) return;
            e.Cancel = true;
            MessageBox.Show(this, "Wait for the current operation to finish.",
                "Invalid Objects", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        UpdateControls();
        ThemeManager.Apply(this, ThemeManager.CurrentProfile);
    }

    private void UpdateControls()
    {
        refreshButton.Enabled = !busy;
        recompileAllButton.Enabled = !busy && connectionString != null;
        recompileButton.Enabled = !busy && connectionString != null && resultsGrid.CurrentRow != null;
        UseWaitCursor = busy;
    }

    private async Task<DataTable> LoadRowsAsync()
    {
        DataTable results = await Task.Run(() => InvalidObjectsService.Load(connectionString));
        DataTable? old = resultsGrid.DataSource as DataTable;
        resultsGrid.DataSource = results;
        old?.Dispose();
        return results;
    }

    private async Task RefreshObjectsAsync()
    {
        if (busy) return;
        busy = true;
        UpdateControls();
        statusLabel.Text = "Loading invalid objects...";
        try
        {
            DataTable results = await LoadRowsAsync();
            statusLabel.Text = connectionString == null
                ? $"OFFLINE DEMO - {results.Rows.Count:N0} fictional row(s)."
                : $"{results.Rows.Count:N0} row(s) returned.";
        }
        catch (Exception ex)
        {
            ReportError(ex, "Loading invalid objects");
            statusLabel.Text = "Refresh failed; displayed results may be stale.";
        }
        finally
        {
            busy = false;
            UpdateControls();
        }
    }

    private async Task RecompileAsync(bool all)
    {
        if (busy || connectionString == null) return;
        string? objectName = null;
        string? objectType = null;
        if (!all)
        {
            if (resultsGrid.CurrentRow?.DataBoundItem is not DataRowView selected) return;
            objectName = Convert.ToString(selected["OBJECT_NAME"]);
            objectType = Convert.ToString(selected["OBJECT_TYPE"]);
            try
            {
                InvalidObjectsService.BuildCompileStatement(objectName ?? "", objectType ?? "");
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(this, ex.Message, "Recompile object",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        string target = all ? "all invalid objects in the connected user's schema"
            : $"{objectType} {objectName}";
        if (MessageBox.Show(this,
            $"Recompile {target}? Oracle DDL commits implicitly and recompilation can affect dependent objects.",
            "Recompile invalid objects", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        busy = true;
        UpdateControls();
        statusLabel.Text = "Recompiling...";
        Exception? compileError = null;
        int remaining = 0;
        try
        {
            if (all)
                remaining = await Task.Run(() => InvalidObjectsService.RecompileAll(connectionString));
            else
                await Task.Run(() => InvalidObjectsService.RecompileOne(connectionString, objectName!, objectType!));
        }
        catch (Exception ex)
        {
            compileError = ex;
            AppErrorLog.Write(ex, "Recompiling invalid objects");
        }

        try
        {
            DataTable results = await LoadRowsAsync();
            bool stillInvalid = !all && results.Rows.Cast<DataRow>().Any(row =>
                Convert.ToString(row["OBJECT_NAME"]) == objectName &&
                Convert.ToString(row["OBJECT_TYPE"]) == objectType);
            statusLabel.Text = compileError != null
                ? "Recompilation failed; results refreshed."
                : all ? $"Recompilation completed. {remaining:N0} invalid object(s) remain."
                : stillInvalid ? $"{objectType} {objectName} remains invalid."
                : $"{objectType} {objectName} is no longer listed as invalid.";
        }
        catch (Exception ex)
        {
            ReportError(ex, "Refreshing invalid objects after recompilation");
            statusLabel.Text = "Refresh failed; displayed results may be stale.";
        }
        finally
        {
            busy = false;
            UpdateControls();
        }
        if (compileError != null)
            MessageBox.Show(this, $"Unable to recompile {target}: {compileError.Message}",
                "Recompilation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void ReportError(Exception ex, string operation)
    {
        AppErrorLog.Write(ex, operation);
        MessageBox.Show(this, $"{operation}: {ex.Message}", "Invalid Objects",
            MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
