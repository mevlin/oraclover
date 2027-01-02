using System;
using System.Data;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void ShowBlobContentsWindow(
            string tableName,
            string columnName,
            DataRow row,
            RowLocator locator,
            BlobPreview preview,
            byte[]? originalBytes)
        {
            bool canEdit = currentTable != null &&
                ReferenceEquals(row.Table, currentTable) &&
                string.Equals(currentTableName, tableName, StringComparison.Ordinal) &&
                !gridRows.ReadOnly;
            BlobPreview workingPreview = preview;
            bool hasUnstagedChanges = false;
            bool updatingContentText = false;
            bool suppressViewChange = false;
            bool activeBase64View = !preview.IsText;
            Form contentsWindow = new Form
            {
                FormBorderStyle = FormBorderStyle.Sizable,
                MaximizeBox = true,
                MinimizeBox = false,
                MinimumSize = new Size(480, 320),
                Size = new Size(900, 600),
                StartPosition = FormStartPosition.CenterParent,
                Text = $"{tableName}.{columnName} - BLOB contents"
            };
            Label sizeLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Padding = new Padding(8, 0, 0, 0),
                Text = $"BLOB size: {preview.Length:N0} bytes | Detected: {preview.ContentType}",
                TextAlign = ContentAlignment.MiddleLeft
            };
            FlowLayoutPanel viewOptions = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(6, 2, 0, 2),
                WrapContents = false
            };
            RadioButton textViewButton = new RadioButton
            {
                Appearance = Appearance.Button,
                AutoSize = true,
                Checked = preview.IsText,
                Text = canEdit ? "Text (editable)" : "Text"
            };
            RadioButton base64ViewButton = new RadioButton
            {
                Appearance = Appearance.Button,
                AutoSize = true,
                Checked = !preview.IsText,
                Text = canEdit ? "Base64 (editable)" : "Base64"
            };
            viewOptions.Controls.Add(textViewButton);
            viewOptions.Controls.Add(base64ViewButton);
            TextBox contentTextBox = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                Dock = DockStyle.Fill,
                Font = new Font(FontFamily.GenericMonospace, 9F),
                MaxLength = int.MaxValue,
                Multiline = true,
                ReadOnly = !canEdit,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = preview.IsText
                    ? "Converting BLOB to text..."
                    : "Preparing Base64 view..."
            };
            Button saveButton = new Button
            {
                AutoSize = true,
                Text = "Save BLOB..."
            };
            Button importButton = new Button
            {
                AutoSize = true,
                Enabled = canEdit,
                Text = "Import file..."
            };
            Button stageButton = new Button
            {
                AutoSize = true,
                Enabled = false,
                Text = "Stage changes"
            };
            FlowLayoutPanel actionButtons = new FlowLayoutPanel
            {
                AutoSize = false,
                Dock = DockStyle.Bottom,
                Height = 40,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(6, 4, 6, 2),
                WrapContents = false
            };
            actionButtons.Controls.Add(saveButton);
            if (canEdit)
            {
                actionButtons.Controls.Add(stageButton);
                actionButtons.Controls.Add(importButton);
            }
            async Task DisplayContentsAsync(bool showBase64)
            {
                base64ViewButton.Enabled = false;
                textViewButton.Enabled = false;
                contentTextBox.ReadOnly = !canEdit;
                updatingContentText = true;
                contentTextBox.Text = showBase64
                    ? "Converting BLOB to Base64..."
                    : "Converting BLOB to text...";
                updatingContentText = false;
                try
                {
                    int codePage = GetSelectedBlobTextCodePage(workingPreview);
                    string contents = await Task.Run(() => showBase64
                        ? Convert.ToBase64String(workingPreview.Bytes)
                        : DecodeBlobText(workingPreview.Bytes, codePage));
                    bool stillSelected = showBase64
                        ? base64ViewButton.Checked
                        : textViewButton.Checked;
                    if (!contentsWindow.IsDisposed && stillSelected)
                    {
                        updatingContentText = true;
                        contentTextBox.Text = contents;
                        updatingContentText = false;
                    }
                }
                catch (Exception ex)
                {
                    updatingContentText = false;
                    AppErrorLog.Write(
                        ex,
                        $"Converting BLOB to {(showBase64 ? "Base64" : "text")}: " +
                            $"{tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to convert the BLOB: {ex.Message}" +
                            $"{Environment.NewLine}{Environment.NewLine}" +
                            $"Diagnostic details: {AppErrorLog.LogFilePath}",
                        "BLOB conversion failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed)
                    {
                        base64ViewButton.Enabled = true;
                        textViewButton.Enabled = true;
                    }
                }
            }

            textViewButton.CheckedChanged += async (_, _) =>
            {
                if (!suppressViewChange && textViewButton.Checked)
                {
                    if (hasUnstagedChanges)
                    {
                        base64ViewButton.Checked = activeBase64View;
                        textViewButton.Checked = !activeBase64View;
                        return;
                    }
                    activeBase64View = false;
                    await DisplayContentsAsync(showBase64: false);
                }
            };
            base64ViewButton.CheckedChanged += async (_, _) =>
            {
                if (!suppressViewChange && base64ViewButton.Checked)
                {
                    if (hasUnstagedChanges)
                    {
                        textViewButton.Checked = !activeBase64View;
                        base64ViewButton.Checked = activeBase64View;
                        return;
                    }
                    activeBase64View = true;
                    await DisplayContentsAsync(showBase64: true);
                }
            };
            contentTextBox.TextChanged += (_, _) =>
            {
                if (updatingContentText || !contentTextBox.Enabled ||
                    contentTextBox.ReadOnly)
                {
                    return;
                }

                hasUnstagedChanges = true;
                stageButton.Enabled = true;
                saveButton.Enabled = false;
            };
            EventHandler encodingChanged = async (_, _) =>
            {
                if (!contentsWindow.IsDisposed &&
                    !hasUnstagedChanges &&
                    textViewButton.Checked)
                {
                    await DisplayContentsAsync(showBase64: false);
                }
            };
            cmbTextEncoding.SelectedIndexChanged += encodingChanged;
            contentsWindow.FormClosed += (_, _) =>
                cmbTextEncoding.SelectedIndexChanged -= encodingChanged;
            importButton.Click += async (_, _) =>
            {
                if (hasUnstagedChanges &&
                    MessageBox.Show(
                        contentsWindow,
                        "Importing a file will replace the current unstaged BLOB changes. Continue?",
                        "Replace unstaged changes",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }

                using OpenFileDialog dialog = new OpenFileDialog
                {
                    CheckFileExists = true,
                    Multiselect = false,
                    Title = "Import file into BLOB"
                };
                if (dialog.ShowDialog(contentsWindow) != DialogResult.OK) return;

                importButton.Enabled = false;
                stageButton.Enabled = false;
                try
                {
                    byte[] importedBytes = await File.ReadAllBytesAsync(dialog.FileName);
                    workingPreview = CreateBlobContents(importedBytes);
                    sizeLabel.Text =
                        $"BLOB size: {workingPreview.Length:N0} bytes | " +
                        $"Detected: {workingPreview.ContentType} | " +
                        $"Imported: {Path.GetFileName(dialog.FileName)}";
                    hasUnstagedChanges = false;
                    activeBase64View = !workingPreview.IsText;
                    suppressViewChange = true;
                    if (workingPreview.IsText)
                    {
                        textViewButton.Checked = true;
                    }
                    else
                    {
                        base64ViewButton.Checked = true;
                    }
                    suppressViewChange = false;
                    await DisplayContentsAsync(activeBase64View);
                    hasUnstagedChanges = true;
                    stageButton.Enabled = true;
                    saveButton.Enabled = true;
                }
                catch (Exception ex)
                {
                    suppressViewChange = false;
                    AppErrorLog.Write(
                        ex, $"Importing file into BLOB: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to import the file: {ex.Message}",
                        "BLOB import failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed)
                    {
                        importButton.Enabled = canEdit;
                        stageButton.Enabled = canEdit && hasUnstagedChanges;
                    }
                }
            };
            stageButton.Click += (_, _) =>
            {
                try
                {
                    if (!ReferenceEquals(currentTable, row.Table) ||
                        !string.Equals(
                            currentTableName, tableName, StringComparison.Ordinal) ||
                        gridRows.ReadOnly)
                    {
                        throw new InvalidOperationException(
                            "Editing is no longer enabled for this table. Reopen the BLOB " +
                            "contents after enabling table editing.");
                    }

                    byte[] bytesToStage = workingPreview.Bytes;
                    if (textViewButton.Checked)
                    {
                        int codePage = GetSelectedBlobTextCodePage(workingPreview);
                        Encoding encoding = Encoding.GetEncoding(
                            codePage,
                            EncoderFallback.ExceptionFallback,
                            DecoderFallback.ExceptionFallback);
                        byte[] textBytes = encoding.GetBytes(contentTextBox.Text);
                        int preambleLength =
                            GetEncodingPreambleLength(workingPreview.Bytes, codePage);
                        if (preambleLength > 0)
                        {
                            bytesToStage = new byte[preambleLength + textBytes.Length];
                            Buffer.BlockCopy(
                                workingPreview.Bytes, 0,
                                bytesToStage, 0, preambleLength);
                            Buffer.BlockCopy(
                                textBytes, 0,
                                bytesToStage, preambleLength, textBytes.Length);
                        }
                        else
                        {
                            bytesToStage = textBytes;
                        }
                    }
                    else
                    {
                        bytesToStage = Convert.FromBase64String(contentTextBox.Text);
                    }

                    StageBlobEdit(row, columnName, locator, bytesToStage, originalBytes);
                    workingPreview = CreateBlobContents(bytesToStage);
                    hasUnstagedChanges = false;
                    stageButton.Enabled = false;
                    saveButton.Enabled = true;
                    sizeLabel.Text =
                        $"BLOB size: {workingPreview.Length:N0} bytes | " +
                        $"Detected: {workingPreview.ContentType} | Changes staged";
                    UpdateActionButtons();
                    MessageBox.Show(
                        contentsWindow,
                        "BLOB changes are staged. Select Commit to save them to the database.",
                        "BLOB changes staged",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(
                        ex, $"Staging BLOB changes: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to stage the BLOB changes: {ex.Message}",
                        "BLOB edit failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };
            contentsWindow.FormClosing += (_, e) =>
            {
                if (hasUnstagedChanges &&
                    MessageBox.Show(
                        contentsWindow,
                        "Discard the unstaged BLOB changes?",
                        "Unstaged BLOB changes",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    e.Cancel = true;
                }
            };
            saveButton.Click += async (_, _) =>
            {
                using SaveFileDialog dialog = new SaveFileDialog
                {
                    AddExtension = true,
                    DefaultExt = workingPreview.FileExtension,
                    FileName = $"{tableName}_{columnName}.{workingPreview.FileExtension}",
                    Filter = $"{workingPreview.ContentType} (*.{workingPreview.FileExtension})|*.{workingPreview.FileExtension}|All files (*.*)|*.*",
                    OverwritePrompt = true
                };
                if (dialog.ShowDialog(contentsWindow) != DialogResult.OK) return;

                saveButton.Enabled = false;
                try
                {
                    await File.WriteAllBytesAsync(
                        dialog.FileName, workingPreview.Bytes);
                    MessageBox.Show(
                        contentsWindow,
                        "The BLOB was saved successfully.",
                        "BLOB saved",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(
                        ex, $"Saving BLOB: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to save the BLOB: {ex.Message}" +
                            $"{Environment.NewLine}{Environment.NewLine}" +
                            $"Diagnostic details: {AppErrorLog.LogFilePath}",
                        "BLOB save failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed) saveButton.Enabled = true;
                }
            };

            contentsWindow.Controls.Add(contentTextBox);
            contentsWindow.Controls.Add(viewOptions);
            contentsWindow.Controls.Add(sizeLabel);
            contentsWindow.Controls.Add(actionButtons);
            contentsWindow.Controls.Add(CreateConnectionLabel());
            ThemeManager.Apply(contentsWindow, ThemeManager.CurrentProfile);
            contentsWindow.Show(this);
            if (preview.IsText)
            {
                textViewButton.Checked = false;
                textViewButton.Checked = true;
            }
            else
            {
                base64ViewButton.Checked = false;
                base64ViewButton.Checked = true;
            }
        }

    }
}
