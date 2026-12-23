using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private async void BtnLoadAllRows_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null || !hasMoreRows) return;

            string tableName = currentTableName;
            if (!ConfirmDiscardStagedChanges("Loading all rows")) return;

            string rowCount = exactTableRowCount.HasValue
                ? $"The database reports {exactTableRowCount.Value:N0} matching rows. "
                : "The table has more rows than the current limit. ";
            DialogResult result = MessageBox.Show(
                this,
                $"{rowCount}Loading every matching row may take a long time, use substantial " +
                    "memory, and make the application slow or unresponsive. Continue?",
                "Load all rows",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            await LoadTableAsync(
                tableName,
                preserveFilters: true,
                loadAllRows: true);
        }

        private async void BtnRefreshTable_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null) return;
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("Correct or roll back the invalid cell value before refreshing.",
                    "Cannot refresh", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (HasStagedChanges())
            {
                DialogResult result = MessageBox.Show(
                    "Refreshing will discard staged changes. Continue?",
                    "Discard staged changes",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }

            await LoadTableAsync(currentTableName, preserveFilters: true);
        }

        private void BtnExportCsv_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            using SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "csv",
                FileName = $"{currentTableName}.csv",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                List<DataGridViewColumn> columns = new List<DataGridViewColumn>();
                foreach (DataGridViewColumn column in gridRows.Columns)
                {
                    if (column.Visible &&
                        !string.Equals(column.Name, currentRowIdColumnName, StringComparison.Ordinal))
                    {
                        columns.Add(column);
                    }
                }

                using StreamWriter writer = new StreamWriter(dialog.FileName, false, new UTF8Encoding(true));
                writer.WriteLine(string.Join(",", columns.ConvertAll(column => EscapeCsv(column.HeaderText))));
                foreach (DataGridViewRow row in gridRows.Rows)
                {
                    if (row.IsNewRow) continue;

                    List<string> values = new List<string>(columns.Count);
                    foreach (DataGridViewColumn column in columns)
                    {
                        values.Add(EscapeCsv(row.Cells[column.Index].Value));
                    }
                    writer.WriteLine(string.Join(",", values));
                }
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Exporting table to CSV: {currentTableName}");
                MessageBox.Show($"Unable to export CSV: {ex.Message}", "Export failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void TxtRowFilter_TextChanged(object? sender, EventArgs e)
        {
            if (currentTable == null) return;

            currentTable.DefaultView.RowFilter = BuildRowFilter(
                currentTable, txtRowFilter.Text.Trim());
            UpdateTableInfo();
        }

        private async void GridRows_ColumnHeaderMouseClick(
            object? sender,
            DataGridViewCellMouseEventArgs e)
        {
            if (currentTable == null || currentTableName == null ||
                e.ColumnIndex < 0 || e.ColumnIndex >= gridRows.Columns.Count)
            {
                return;
            }

            DataGridViewColumn column = gridRows.Columns[e.ColumnIndex];
            string columnName = column.DataPropertyName;
            if (string.IsNullOrEmpty(columnName) ||
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal) ||
                currentLargeObjectColumns.Contains(columnName))
            {
                return;
            }

            bool descending = appliedSort.Count > 0 &&
                string.Equals(
                    appliedSort[0].ColumnName,
                    columnName,
                    StringComparison.OrdinalIgnoreCase) &&
                !appliedSort[0].Descending;
            if (!ConfirmDiscardStagedChanges("Sorting the table"))
            {
                return;
            }

            await LoadTableAsync(
                currentTableName,
                preserveFilters: true,
                requestedSort: new List<SortTerm>
                {
                    new SortTerm(columnName, descending)
                });
        }

        private async void BtnApplyWhere_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            try
            {
                (string Filter, List<SortTerm> Sort) expression =
                    ParseWhereAndOrder(txtWhereFilter.Text, currentTable);
                if (!ConfirmDiscardStagedChanges("Applying the database filter or sort"))
                {
                    return;
                }

                await LoadTableAsync(
                    currentTableName,
                    preserveFilters: true,
                    requestedWhereFilter: expression.Filter,
                    requestedSort: expression.Sort,
                    requestedWhereText: txtWhereFilter.Text);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Applying table filter or ordering expression");
                MessageBox.Show($"Invalid filter or ordering expression: {ex.Message}", "Filter rows",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static (string Filter, List<SortTerm> Sort) ParseWhereAndOrder(
            string input,
            DataTable table)
        {
            string expression = input.Trim();
            if (expression.Length == 0) return ("", new List<SortTerm>());
            if (expression.Contains(';'))
            {
                throw new FormatException("Semicolons are not allowed in this field.");
            }

            bool hasWhereKeyword = StartsWithKeyword(expression, "WHERE");
            if (hasWhereKeyword)
            {
                expression = expression.Substring("WHERE".Length).TrimStart();
            }

            int orderByIndex = FindOrderByClause(expression);
            string filter = orderByIndex < 0
                ? expression.Trim()
                : expression.Substring(0, orderByIndex).Trim();
            string orderBy = orderByIndex < 0
                ? ""
                : expression.Substring(GetOrderByTermsStart(expression, orderByIndex)).Trim();

            if (hasWhereKeyword && filter.Length == 0)
            {
                throw new FormatException("Enter a condition after WHERE.");
            }
            if (orderByIndex >= 0 && orderBy.Length == 0)
            {
                throw new FormatException("Enter at least one column after ORDER BY.");
            }

            List<SortTerm> sort = NormalizeOrderBy(orderBy, table);
            return (filter, sort);
        }

        private static List<SortTerm> NormalizeOrderBy(string orderBy, DataTable table)
        {
            if (orderBy.Length == 0) return new List<SortTerm>();

            string[] terms = orderBy.Split(',');
            List<SortTerm> sortTerms = new List<SortTerm>(terms.Length);
            foreach (string term in terms)
            {
                string[] parts = term.Split(
                    (char[]?)null, StringSplitOptions.RemoveEmptyEntries) ??
                    Array.Empty<string>();
                if (parts.Length is < 1 or > 2)
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                string direction = parts.Length == 1
                    ? "ASC"
                    : parts[1].ToUpperInvariant();
                if (direction is not "ASC" and not "DESC" ||
                    !IsSimpleColumnIdentifier(parts[0]))
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                DataColumn? column = null;
                foreach (DataColumn candidate in table.Columns)
                {
                    if (string.Equals(
                        candidate.ColumnName,
                        parts[0],
                        StringComparison.OrdinalIgnoreCase))
                    {
                        column = candidate;
                        break;
                    }
                }

                if (column == null)
                {
                    throw new FormatException(
                        $"Column '{parts[0]}' is not present in the loaded table.");
                }

                sortTerms.Add(new SortTerm(column.ColumnName, direction == "DESC"));
            }

            return sortTerms;
        }

        private static bool IsSimpleColumnIdentifier(string value)
        {
            if (value.Length == 0 ||
                !(char.IsLetter(value[0]) || value[0] is '_' or '$' or '#'))
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!(char.IsLetterOrDigit(value[i]) || value[i] is '_' or '$' or '#'))
                {
                    return false;
                }
            }

            return true;
        }

        private static int FindOrderByClause(string expression)
        {
            bool inString = false;
            bool inBracketedIdentifier = false;
            for (int i = 0; i < expression.Length; i++)
            {
                char character = expression[i];
                if (inString)
                {
                    if (character == '\'' &&
                        i + 1 < expression.Length &&
                        expression[i + 1] == '\'')
                    {
                        i++;
                    }
                    else if (character == '\'')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (inBracketedIdentifier)
                {
                    if (character == '\\' && i + 1 < expression.Length)
                    {
                        i++;
                    }
                    else if (character == ']')
                    {
                        inBracketedIdentifier = false;
                    }

                    continue;
                }

                if (character == '\'')
                {
                    inString = true;
                    continue;
                }

                if (character == '[')
                {
                    inBracketedIdentifier = true;
                    continue;
                }

                if (MatchesKeywordAt(expression, i, "ORDER"))
                {
                    int byIndex = i + "ORDER".Length;
                    if (byIndex >= expression.Length ||
                        !char.IsWhiteSpace(expression[byIndex]))
                    {
                        continue;
                    }

                    while (byIndex < expression.Length &&
                        char.IsWhiteSpace(expression[byIndex]))
                    {
                        byIndex++;
                    }

                    if (MatchesKeywordAt(expression, byIndex, "BY"))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static int GetOrderByTermsStart(string expression, int orderByIndex)
        {
            int index = orderByIndex + "ORDER".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            index += "BY".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            return index;
        }

        private static bool StartsWithKeyword(string expression, string keyword)
        {
            return MatchesKeywordAt(expression, 0, keyword);
        }

        private static bool MatchesKeywordAt(string expression, int index, string keyword)
        {
            if (index < 0 || index + keyword.Length > expression.Length ||
                !expression.AsSpan(index, keyword.Length).Equals(
                    keyword.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int end = index + keyword.Length;
            return (index == 0 || !IsIdentifierCharacter(expression[index - 1])) &&
                (end == expression.Length || !IsIdentifierCharacter(expression[end]));
        }

        private static bool IsIdentifierCharacter(char character)
        {
            return char.IsLetterOrDigit(character) || character is '_' or '$' or '#';
        }

        private string BuildRowFilter(DataTable table, string searchText)
        {
            if (searchText.Length == 0) return "";

            StringBuilder escapedSearch = new StringBuilder();
            foreach (char character in searchText)
            {
                switch (character)
                {
                    case '\'':
                        escapedSearch.Append("''");
                        break;
                    case '[':
                        escapedSearch.Append("[[]");
                        break;
                    case '%':
                        escapedSearch.Append("[%]");
                        break;
                    case '*':
                        escapedSearch.Append("[*]");
                        break;
                    default:
                        escapedSearch.Append(character);
                        break;
                }
            }

            List<string> expressions = new List<string>();
            foreach (DataColumn column in table.Columns)
            {
                if (column.DataType != typeof(string) ||
                    currentLargeObjectColumns.Contains(column.ColumnName) ||
                    string.Equals(column.ColumnName, currentRowIdColumnName, StringComparison.Ordinal))
                {
                    continue;
                }

                string escapedColumn = column.ColumnName.Replace("]", "]]");
                expressions.Add($"[{escapedColumn}] LIKE '%{escapedSearch}%'");
            }

            return string.Join(" OR ", expressions);
        }

        private static string EscapeCsv(object? value)
        {
            string text = value == null || value == DBNull.Value
                ? ""
                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

            if (StartsWithSpreadsheetFormula(text))
            {
                text = "'" + text;
            }

            return $"\"{text.Replace("\"", "\"\"")}\"";
        }

        private static bool StartsWithSpreadsheetFormula(string value)
        {
            foreach (char character in value)
            {
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    continue;
                }

                return character is '=' or '+' or '-' or '@';
            }

            return false;
        }

    }
}
