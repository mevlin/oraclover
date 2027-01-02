using System;
using System.Collections.Generic;
using System.Data;
using System.Windows.Forms;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void InitializeDemo()
        {
            txtWhereFilter.Enabled = false;
            txtWhereFilter.PlaceholderText = "Unavailable in offline demo";
            btnApplyWhere.Enabled = false;
            Shown += (_, _) => gridRows.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.DisplayedCells);
            foreach (string name in DemoData.TableNames)
            {
                using DataTable table = DemoData.CreateTable(name);
                TableListEntry entry = new TableListEntry(name, table.Rows.Count, null, true);
                allTables.Add(entry);
            }
            RebuildTableList();
            if (lstTables.Items.Count > 0) lstTables.SelectedIndex = 0;
        }

        private void LoadDemoTable(string tableName, bool preserveFilters, List<SortTerm>? requestedSort)
        {
            string textFilter = preserveFilters ? txtRowFilter.Text : "";
            List<SortTerm> sort = requestedSort ??
                (preserveFilters ? new List<SortTerm>(appliedSort) : new List<SortTerm>());
            DataTable table = DemoData.CreateTable(tableName);
            SetCurrentTableName(tableName);
            metadataRequestVersion++;
            hasMoreRows = false;
            totalRowCountPending = false;
            exactTableRowCount = table.Rows.Count;
            currentPrimaryKeyColumns = new List<string> { table.Columns[0].ColumnName };
            currentUniqueKeyColumns = new List<string>();
            currentColumnTypes.Clear();
            currentLargeObjectColumns.Clear();
            currentBlobColumns.Clear();
            currentRowIdColumnName = null;
            editingWithoutPrimaryKey = false;
            pendingBlobEdits.Clear();
            gridColumns.DataSource = null;
            gridConstraints.DataSource = null;
            gridTriggers.DataSource = null;
            gridIndexes.DataSource = null;
            gridTableDetails.DataSource = null;
            BindLoadedTable(table, textFilter, "", "", sort);
            if (Visible) gridRows.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.DisplayedCells);
            if (sort.Count > 0)
            {
                SortTerm term = sort[0];
                table.DefaultView.Sort =
                    $"[{term.ColumnName.Replace("]", "]]")}] {(term.Descending ? "DESC" : "ASC")}";
            }
            _ = LoadSelectedMetadataAsync();
        }
    }

    internal static class DemoData
    {
        internal static IReadOnlyList<string> TableNames { get; } =
            Array.AsReadOnly(new[] { "CUSTOMERS", "ORDERS", "PRODUCTS" });

        internal static DataTable CreateTable(string name)
        {
            DataTable table = new DataTable(name);
            switch (name)
            {
                case "CUSTOMERS":
                    table.Columns.Add("CUSTOMER_ID", typeof(int));
                    table.Columns.Add("CUSTOMER_NAME", typeof(string));
                    table.Columns.Add("EMAIL", typeof(string));
                    table.Columns.Add("CITY", typeof(string));
                    table.Columns.Add("STATUS", typeof(string));
                    table.Columns.Add("JOINED_ON", typeof(DateTime));
                    string[] names = { "Avery Stone", "Morgan Bell", "Jordan Lee", "Casey Lane",
                        "Riley Hart", "Taylor Brooks", "Quinn Parker", "Alex Rivera",
                        "Cameron Wells", "Drew Morgan", "Skyler Reed", "Rowan Blake" };
                    string[] cities = { "Portland", "Austin", "Denver", "Seattle", "Boston", "Chicago" };
                    for (int i = 0; i < names.Length; i++)
                    {
                        table.Rows.Add(1001 + i, names[i], $"customer{i + 1}@example.com",
                            cities[i % cities.Length], i % 5 == 0 ? "INACTIVE" : "ACTIVE",
                            new DateTime(2023, 1, 12).AddDays(i * 42));
                    }
                    break;
                case "ORDERS":
                    table.Columns.Add("ORDER_ID", typeof(int));
                    table.Columns.Add("CUSTOMER_ID", typeof(int));
                    table.Columns.Add("ORDER_DATE", typeof(DateTime));
                    table.Columns.Add("STATUS", typeof(string));
                    table.Columns.Add("TOTAL_AMOUNT", typeof(decimal));
                    string[] statuses = { "SHIPPED", "PROCESSING", "DELIVERED", "PENDING" };
                    for (int i = 0; i < 20; i++)
                    {
                        table.Rows.Add(5001 + i, 1001 + i % 12,
                            new DateTime(2025, 1, 8).AddDays(i * 3),
                            statuses[i % statuses.Length], 24.50m + i * 18.75m);
                    }
                    break;
                case "PRODUCTS":
                    table.Columns.Add("PRODUCT_ID", typeof(int));
                    table.Columns.Add("PRODUCT_NAME", typeof(string));
                    table.Columns.Add("CATEGORY", typeof(string));
                    table.Columns.Add("UNIT_PRICE", typeof(decimal));
                    table.Columns.Add("STOCK_QUANTITY", typeof(int));
                    table.Rows.Add(201, "Desk Lamp", "Home", 42.00m, 86);
                    table.Rows.Add(202, "Notebook Set", "Stationery", 15.50m, 230);
                    table.Rows.Add(203, "Water Bottle", "Outdoors", 22.00m, 147);
                    table.Rows.Add(204, "Canvas Tote", "Accessories", 19.75m, 98);
                    table.Rows.Add(205, "Wireless Mouse", "Electronics", 34.99m, 61);
                    table.Rows.Add(206, "Plant Pot", "Home", 27.50m, 112);
                    break;
                default:
                    table.Dispose();
                    throw new ArgumentException("Unknown offline demo table.", nameof(name));
            }
            table.AcceptChanges();
            return table;
        }

        internal static DataTable CreateColumnMetadata(DataTable source)
        {
            DataTable metadata = new DataTable();
            metadata.Columns.Add("COLUMN_NAME", typeof(string));
            metadata.Columns.Add("DATA_TYPE", typeof(string));
            metadata.Columns.Add("NULLABLE", typeof(string));
            metadata.Columns.Add("KEY", typeof(string));
            foreach (DataColumn column in source.Columns)
            {
                string type = column.DataType == typeof(int) || column.DataType == typeof(decimal)
                    ? "NUMBER"
                    : column.DataType == typeof(DateTime) ? "DATE" : "VARCHAR2";
                bool primaryKey = column.Ordinal == 0;
                metadata.Rows.Add(column.ColumnName, type, primaryKey ? "N" : "Y",
                    primaryKey ? "PRIMARY KEY" : "");
            }
            return metadata;
        }

        internal static DataTable CreateMetadata(DataTable source, string kind)
        {
            DataTable table = new DataTable();
            string name = source.TableName;
            string primaryKey = source.Columns[0].ColumnName;
            switch (kind)
            {
                case "Constraints":
                    foreach (string column in new[] { "CONSTRAINT_NAME", "CONSTRAINT_TYPE", "STATUS",
                        "VALIDATED", "COLUMN_NAME", "POSITION", "REFERENCED_OWNER", "REFERENCED_TABLE" })
                        table.Columns.Add(column, typeof(string));
                    table.Rows.Add($"PK_{name}", "PRIMARY KEY", "ENABLED", "VALIDATED", primaryKey, "1", "", "");
                    if (name == "ORDERS")
                        table.Rows.Add("FK_ORDERS_CUSTOMER", "FOREIGN KEY", "ENABLED", "VALIDATED",
                            "CUSTOMER_ID", "1", "DEMO_USER", "CUSTOMERS");
                    break;
                case "Triggers":
                    foreach (string column in new[] { "TRIGGER_NAME", "TRIGGER_TYPE", "TRIGGERING_EVENT",
                        "STATUS", "WHEN_CLAUSE", "DESCRIPTION" })
                        table.Columns.Add(column, typeof(string));
                    if (name == "ORDERS")
                        table.Rows.Add("TRG_ORDERS_STATUS", "BEFORE EACH ROW", "INSERT",
                            "ENABLED", "", "Sets a default order status.");
                    break;
                case "Indexes":
                    foreach (string column in new[] { "INDEX_NAME", "UNIQUENESS", "STATUS", "INDEX_TYPE",
                        "TABLESPACE_NAME", "COLUMN_NAME", "COLUMN_POSITION", "DESCEND" })
                        table.Columns.Add(column, typeof(string));
                    table.Rows.Add($"PK_{name}", "UNIQUE", "VALID", "NORMAL", "DEMO_DATA", primaryKey, "1", "ASC");
                    break;
                case "Details":
                    table.Columns.Add("TABLE_NAME", typeof(string));
                    table.Columns.Add("TABLESPACE_NAME", typeof(string));
                    table.Columns.Add("NUM_ROWS", typeof(int));
                    table.Columns.Add("LAST_ANALYZED", typeof(DateTime));
                    table.Columns.Add("PARTITIONED", typeof(string));
                    table.Columns.Add("TEMPORARY", typeof(string));
                    table.Columns.Add("COMMENTS", typeof(string));
                    table.Rows.Add(name, "DEMO_DATA", source.Rows.Count, new DateTime(2025, 3, 10),
                        "NO", "N", "Fictional example table.");
                    break;
                default:
                    table.Dispose();
                    throw new ArgumentException("Unknown offline demo metadata.", nameof(kind));
            }
            return table;
        }

        internal static DataTable CreateObjects()
        {
            DataTable table = new DataTable();
            table.Columns.Add("OBJECT_NAME", typeof(string));
            table.Columns.Add("OBJECT_TYPE", typeof(string));
            table.Columns.Add("STATUS", typeof(string));
            table.Columns.Add("CREATED", typeof(DateTime));
            table.Columns.Add("LAST_DDL_TIME", typeof(DateTime));
            DateTime created = new DateTime(2024, 3, 1);
            table.Rows.Add("V_ACTIVE_CUSTOMERS", "VIEW", "VALID", created, created.AddDays(40));
            table.Rows.Add("TRG_ORDERS_STATUS", "TRIGGER", "VALID", created, created.AddDays(42));
            table.Rows.Add("PKG_ORDER_REPORTS", "PACKAGE", "VALID", created, created.AddDays(44));
            table.Rows.Add("PK_ORDERS", "INDEX", "VALID", created, created.AddDays(40));
            return table;
        }

        internal static string GetObjectDefinition(string objectName) => objectName switch
        {
            "V_ACTIVE_CUSTOMERS" =>
                "CREATE OR REPLACE VIEW V_ACTIVE_CUSTOMERS AS\n" +
                "SELECT CUSTOMER_ID, CUSTOMER_NAME, EMAIL, CITY\n" +
                "FROM CUSTOMERS\nWHERE STATUS = 'ACTIVE';",
            "TRG_ORDERS_STATUS" =>
                "CREATE OR REPLACE TRIGGER TRG_ORDERS_STATUS\n" +
                "BEFORE INSERT ON ORDERS FOR EACH ROW\nBEGIN\n" +
                "  IF :NEW.STATUS IS NULL THEN\n    :NEW.STATUS := 'PENDING';\n" +
                "  END IF;\nEND;",
            "PKG_ORDER_REPORTS" =>
                "CREATE OR REPLACE PACKAGE PKG_ORDER_REPORTS AS\n" +
                "  FUNCTION ORDER_COUNT RETURN NUMBER;\nEND PKG_ORDER_REPORTS;",
            "PK_ORDERS" => "Definition text is not available for INDEX.",
            _ => throw new ArgumentException("Unknown offline demo object.", nameof(objectName))
        };

        internal static DataTable CreateDiagnostic(string title)
        {
            DataTable table = new DataTable();
            switch (title)
            {
                case "Invalid Objects":
                    foreach (string name in new[] { "OBJECT_NAME", "OBJECT_TYPE", "STATUS", "LINE",
                        "POSITION", "ERROR_TEXT" }) table.Columns.Add(name, typeof(string));
                    table.Rows.Add("PKG_EXAMPLE_REPORT", "PACKAGE BODY", "INVALID", "12", "5",
                        "PL/SQL: example compilation message");
                    break;
                case "Blocking Sessions":
                    foreach (string name in new[] { "WAITING_INSTANCE", "WAITING_SID", "WAITING_SERIAL",
                        "WAITING_USER", "BLOCKING_INSTANCE", "BLOCKING_SID", "BLOCKING_SERIAL",
                        "BLOCKING_USER", "EVENT", "SECONDS_IN_WAIT", "WAITING_SQL_ID",
                        "BLOCKING_SQL_ID", "BLOCKING_SQL_SOURCE", "BLOCKING_SQL" })
                        table.Columns.Add(name, typeof(string));
                    table.Rows.Add("1", "124", "1357", "DEMO_USER", "1", "107", "4281", "DEMO_USER",
                        "enq: TX - row lock contention", "18", "example_wait", "example_block",
                        "Previous", "UPDATE orders SET status = 'PENDING' WHERE order_id = 5020");
                    break;
                case "Current User Sessions":
                    foreach (string name in new[] { "INSTANCE_ID", "SID", "SERIAL#", "USERNAME", "STATUS", "LOGON_TIME",
                        "MACHINE", "PROGRAM", "SQL_ID", "EVENT" }) table.Columns.Add(name, typeof(string));
                    table.Rows.Add("1", "107", "4281", "DEMO_USER", "ACTIVE", "2025-03-10 09:00",
                        "DEMO-WORKSTATION", "Oraclover", "example_sql", "SQL*Net message from client");
                    table.Rows.Add("1", "124", "1357", "DEMO_USER", "INACTIVE", "2025-03-10 09:05",
                        "DEMO-WORKSTATION", "Sample application", "", "SQL*Net message from client");
                    break;
                default:
                    table.Dispose();
                    throw new ArgumentException("Unknown offline demo diagnostic.", nameof(title));
            }
            return table;
        }
    }
}
