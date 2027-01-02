using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void InitializeCellContextMenu()
        {
            ContextMenuStrip contextMenu = new ContextMenuStrip();
            ToolStripMenuItem openContentsItem =
                new ToolStripMenuItem("Open cell contents...");
            openContentsItem.Click += OpenCellContents_Click;
            contextMenu.Items.Add(openContentsItem);

            components ??= new System.ComponentModel.Container();
            components.Add(contextMenu);
            gridRows.CellContextMenuStripNeeded += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                {
                    gridRows.CurrentCell = gridRows.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    e.ContextMenuStrip = contextMenu;
                }
            };
            gridRows.CellMouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0)
                {
                    gridRows.CurrentCell = gridRows.Rows[e.RowIndex].Cells[e.ColumnIndex];
                }
            };
        }

        private async void OpenCellContents_Click(object? sender, EventArgs e)
        {
            DataGridViewCell? cell = gridRows.CurrentCell;
            string? tableName = currentTableName;
            if (cell == null || tableName == null || cell.RowIndex < 0 ||
                cell.ColumnIndex < 0)
            {
                return;
            }

            DataGridViewColumn? owningColumn = cell.OwningColumn;
            DataGridViewRow? owningRow = cell.OwningRow;
            if (owningColumn == null || owningRow == null) return;

            string columnName = owningColumn.DataPropertyName;
            if (string.IsNullOrEmpty(columnName) ||
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal))
            {
                return;
            }

            object? value = cell.Value;
            try
            {
                if (currentBlobColumns.Contains(columnName))
                {
                    if (owningRow.DataBoundItem is not DataRowView rowView)
                    {
                        throw new InvalidOperationException(
                            "The selected grid row is not bound to a database row.");
                    }

                    DataRow row = rowView.Row;
                    RowLocator locator = BuildRowLocator(tableName, row);
                    UseWaitCursor = true;
                    try
                    {
                        PendingBlobEdit? pendingEdit =
                            FindPendingBlobEdit(row, columnName);
                        (BlobPreview blobContents, byte[]? originalBytes) = pendingEdit == null
                            ? await LoadBlobContentsAsync(tableName, columnName, locator)
                            : (CreateBlobContents(pendingEdit.Bytes), pendingEdit.OriginalBytes);
                        ShowBlobContentsWindow(
                            tableName, columnName, row, locator, blobContents, originalBytes);
                    }
                    finally
                    {
                        UseWaitCursor = false;
                    }
                    return;
                }

                string contents;
                if (currentLargeObjectColumns.Contains(columnName) ||
                    value is OracleClob or OracleBlob)
                {
                    contents = await LoadLargeCellContentsAsync(
                        tableName, owningRow, columnName);
                }
                else if (value is byte[])
                {
                    contents = await Task.Run(() => FormatCellContents(value));
                }
                else
                {
                    contents = FormatCellContents(value);
                }
                ShowCellContentsWindow(tableName, columnName, contents);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(
                    ex,
                    $"Opening cell contents: {tableName}.{columnName}");
                MessageBox.Show(
                    $"Unable to open the cell contents: {ex.Message}" +
                        $"{Environment.NewLine}{Environment.NewLine}" +
                        $"Diagnostic details: {AppErrorLog.LogFilePath}",
                    "Cell contents",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task<string> LoadLargeCellContentsAsync(
            string tableName,
            DataGridViewRow gridRow,
            string columnName)
        {
            if (gridRow.DataBoundItem is not DataRowView rowView)
            {
                throw new InvalidOperationException(
                    "The selected grid row is not bound to a database row.");
            }

            DataRow row = rowView.Row;
            RowLocator locator = BuildRowLocator(tableName, row);

            return await Task.Run(() =>
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand(
                    $"SELECT {QuoteIdentifier(columnName)} FROM {QuoteIdentifier(tableName)} " +
                    $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                    connection);
                command.BindByName = true;
                command.Parameters.AddRange(locator.CloneParameters());
                return FormatCellContents(command.ExecuteScalar());
            });
        }

        private RowLocator BuildRowLocator(string tableName, DataRow row)
        {
            List<string> whereClauses = new List<string>();
            List<OracleParameter> parameters = new List<OracleParameter>();
            foreach (string keyColumn in currentPrimaryKeyColumns)
            {
                object originalValue = row[keyColumn, DataRowVersion.Original];
                string quotedColumn = QuoteIdentifier(keyColumn);
                if (originalValue == DBNull.Value)
                {
                    whereClauses.Add($"{quotedColumn} IS NULL");
                }
                else
                {
                    string parameterName = $"key{parameters.Count}";
                    whereClauses.Add($"{quotedColumn} = :{parameterName}");
                    parameters.Add(new OracleParameter(parameterName, originalValue));
                }
            }

            if (currentPrimaryKeyColumns.Count == 0)
            {
                if (currentRowIdColumnName == null)
                {
                    throw new InvalidOperationException(
                        $"Cannot identify the selected row in {tableName}.");
                }

                string parameterName = $"rowId{parameters.Count}";
                whereClauses.Add($"ROWIDTOCHAR(ROWID) = :{parameterName}");
                parameters.Add(new OracleParameter(parameterName, OracleDbType.Varchar2)
                {
                    Value = row[currentRowIdColumnName, DataRowVersion.Original]
                });
            }

            return new RowLocator(whereClauses, parameters);
        }

        private static string FormatCellContents(object? value)
        {
            if (value == null || value == DBNull.Value) return "NULL";
            if (value is OracleClob clob)
            {
                using (clob)
                {
                    return clob.IsNull ? "NULL" : clob.Value;
                }
            }
            if (value is OracleBlob blob)
            {
                using (blob)
                {
                    return blob.IsNull
                        ? "NULL"
                        : FormatBinaryContents(blob.Value);
                }
            }
            if (value is byte[] bytes) return FormatBinaryContents(bytes);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static string FormatBinaryContents(byte[] bytes)
        {
            return $"Binary data ({bytes.Length:N0} bytes), hexadecimal:{Environment.NewLine}" +
                Convert.ToHexString(bytes);
        }

        private void ShowCellContentsWindow(
            string tableName,
            string columnName,
            string contents)
        {
            Form contentsWindow = new Form
            {
                FormBorderStyle = FormBorderStyle.Sizable,
                MaximizeBox = true,
                MinimizeBox = false,
                MinimumSize = new Size(480, 320),
                Size = new Size(900, 600),
                StartPosition = FormStartPosition.CenterParent,
                Text = $"{tableName}.{columnName} - Cell contents"
            };
            TextBox contentTextBox = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                Dock = DockStyle.Fill,
                Font = new Font(FontFamily.GenericMonospace, 9F),
                MaxLength = int.MaxValue,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = contents
            };
            contentsWindow.Controls.Add(contentTextBox);
            contentsWindow.Controls.Add(CreateConnectionLabel());
            ThemeManager.Apply(contentsWindow, ThemeManager.CurrentProfile);
            contentsWindow.Show(this);
        }

    }
}
