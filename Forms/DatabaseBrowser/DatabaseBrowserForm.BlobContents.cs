using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private PendingBlobEdit? FindPendingBlobEdit(DataRow row, string columnName)
        {
            foreach (PendingBlobEdit edit in pendingBlobEdits)
            {
                if (ReferenceEquals(edit.Row, row) &&
                    string.Equals(
                        edit.ColumnName, columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return edit;
                }
            }

            return null;
        }

        private void StageBlobEdit(
            DataRow row,
            string columnName,
            RowLocator locator,
            byte[] bytes)
        {
            PendingBlobEdit? existing = FindPendingBlobEdit(row, columnName);
            PendingBlobEdit staged = new PendingBlobEdit(
                row, columnName, locator, bytes);
            if (existing == null)
            {
                pendingBlobEdits.Add(staged);
            }
            else
            {
                pendingBlobEdits[pendingBlobEdits.IndexOf(existing)] = staged;
            }
        }

        private static OracleParameter[] CloneOracleParameters(
            IReadOnlyList<OracleParameter> parameters)
        {
            OracleParameter[] copies = new OracleParameter[parameters.Count];
            for (int i = 0; i < parameters.Count; i++)
            {
                OracleParameter parameter = parameters[i];
                copies[i] = new OracleParameter(
                    parameter.ParameterName, parameter.OracleDbType)
                {
                    Direction = parameter.Direction,
                    Size = parameter.Size,
                    Value = parameter.Value
                };
            }

            return copies;
        }

        private async Task<BlobPreview> LoadBlobContentsAsync(
            string tableName,
            string columnName,
            RowLocator locator)
        {
            return await Task.Run(() =>
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand lengthCommand = new OracleCommand(
                    $"SELECT DBMS_LOB.GETLENGTH({QuoteIdentifier(columnName)}) " +
                    $"FROM {QuoteIdentifier(tableName)} " +
                    $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                    connection);
                lengthCommand.BindByName = true;
                lengthCommand.Parameters.AddRange(
                    CloneOracleParameters(locator.Parameters));
                object? lengthValue = lengthCommand.ExecuteScalar();
                if (lengthValue == null || lengthValue == DBNull.Value)
                {
                    return CreateBlobContents(Array.Empty<byte>());
                }

                long blobLength = Convert.ToInt64(
                    lengthValue, CultureInfo.InvariantCulture);
                if (blobLength > int.MaxValue)
                {
                    throw new InvalidOperationException(
                        $"This BLOB is {blobLength:N0} bytes and is too large to display " +
                        "in the contents window.");
                }

                byte[] blobBytes = new byte[(int)blobLength];
                if (blobBytes.Length == 0)
                {
                    return CreateBlobContents(blobBytes);
                }

                string quotedColumn = QuoteIdentifier(columnName);
                string whereClause = string.Join(" AND ", locator.WhereClauses);
                using OracleCommand chunkCommand = new OracleCommand(
                    $"SELECT RAWTOHEX(DBMS_LOB.SUBSTR({quotedColumn}, " +
                    $"{BlobSqlChunkSize}, :lobOffset)) " +
                    $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                    connection);
                chunkCommand.BindByName = true;
                chunkCommand.Parameters.AddRange(
                    CloneOracleParameters(locator.Parameters));
                OracleParameter offsetParameter = chunkCommand.Parameters.Add(
                    "lobOffset", OracleDbType.Int64);

                int bytesRead = 0;
                while (bytesRead < blobBytes.Length)
                {
                    long offset = bytesRead + 1L;
                    offsetParameter.Value = offset;
                    using OracleDataReader reader =
                        chunkCommand.ExecuteReader(
                            System.Data.CommandBehavior.SequentialAccess);
                    if (!reader.Read() || reader.IsDBNull(0))
                    {
                        throw new IOException(
                            $"The BLOB ended unexpectedly after {bytesRead:N0} bytes.");
                    }

                    byte[] chunk = Convert.FromHexString(reader.GetString(0));
                    int expectedChunkSize = Math.Min(
                        blobBytes.Length - bytesRead, BlobSqlChunkSize);
                    if (chunk.Length != expectedChunkSize)
                    {
                        throw new IOException(
                            $"Expected {expectedChunkSize:N0} BLOB bytes at offset " +
                            $"{offset:N0}, but received {chunk.Length:N0}.");
                    }

                    Buffer.BlockCopy(chunk, 0, blobBytes, bytesRead, chunk.Length);
                    bytesRead += chunk.Length;
                }

                return CreateBlobContents(blobBytes);
            });
        }

        private static BlobPreview CreateBlobContents(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                return new BlobPreview(0, bytes, true, "Empty BLOB", "bin", 65001);
            }

            (string ContentType, string FileExtension)? binaryType =
                DetectBinaryType(bytes);
            if (binaryType.HasValue)
            {
                return new BlobPreview(
                    bytes.LongLength,
                    bytes,
                    false,
                    binaryType.Value.ContentType,
                    binaryType.Value.FileExtension,
                    null);
            }

            if (TryDecodeText(
                bytes, out string text, out string encodingName, out int codePage))
            {
                string contentType = DetectTextType(text);
                string extension = contentType switch
                {
                    "XML" => "xml",
                    "HTML" => "html",
                    "JSON" => "json",
                    "RTF" => "rtf",
                    _ => "txt"
                };
                return new BlobPreview(
                    bytes.LongLength,
                    bytes,
                    true,
                    $"{contentType} ({encodingName})",
                    extension,
                    codePage);
            }

            return new BlobPreview(
                bytes.LongLength,
                bytes,
                false,
                "Binary / unknown",
                "bin",
                null);
        }

        private static string DecodeBlobText(byte[] bytes, int codePage)
        {
            Encoding encoding = Encoding.GetEncoding(
                codePage,
                EncoderFallback.ReplacementFallback,
                DecoderFallback.ReplacementFallback);
            int startIndex = GetEncodingPreambleLength(bytes, codePage);
            return encoding.GetString(bytes, startIndex, bytes.Length - startIndex);
        }

        private int GetSelectedBlobTextCodePage(BlobPreview preview)
        {
            if (cmbTextEncoding.SelectedItem is TextEncodingOption option &&
                option.CodePage.HasValue)
            {
                return option.CodePage.Value;
            }

            return preview.DetectedCodePage ?? 65001;
        }

        private static int GetEncodingPreambleLength(byte[] bytes, int codePage)
        {
            if (codePage == 65001 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            {
                return 3;
            }
            if (codePage == 1200 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            {
                return 2;
            }
            if (codePage == 1201 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            {
                return 2;
            }

            return 0;
        }

        private static (string ContentType, string FileExtension)? DetectBinaryType(
            byte[] bytes)
        {
            if (bytes.AsSpan().StartsWith("%PDF-"u8))
            {
                return ("PDF", "pdf");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            {
                return ("PNG image", "png");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            {
                return ("JPEG image", "jpg");
            }
            if (bytes.AsSpan().StartsWith("GIF87a"u8) ||
                bytes.AsSpan().StartsWith("GIF89a"u8))
            {
                return ("GIF image", "gif");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }))
            {
                return ("ZIP archive", "zip");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x1F, 0x8B }))
            {
                return ("GZIP archive", "gz");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x49, 0x49, 0x2A, 0x00 }) ||
                bytes.AsSpan().StartsWith(new byte[] { 0x4D, 0x4D, 0x00, 0x2A }))
            {
                return ("TIFF image", "tiff");
            }
            return null;
        }

        private static bool TryDecodeText(
            byte[] bytes,
            out string text,
            out string encodingName,
            out int codePage)
        {
            text = "";
            encodingName = "";
            codePage = 65001;
            if (bytes.Length == 0) return false;

            Encoding encoding;
            int startIndex;
            if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            {
                encoding = new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                startIndex = 3;
                encodingName = "UTF-8";
                codePage = encoding.CodePage;
            }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            {
                encoding = new UnicodeEncoding(
                    bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
                startIndex = 2;
                encodingName = "UTF-16 LE";
                codePage = encoding.CodePage;
            }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            {
                encoding = new UnicodeEncoding(
                    bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
                startIndex = 2;
                encodingName = "UTF-16 BE";
                codePage = encoding.CodePage;
            }
            else
            {
                encoding = new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                startIndex = 0;
                encodingName = "UTF-8";
                codePage = encoding.CodePage;
            }

            int byteLength = bytes.Length - startIndex;
            for (int trim = 0; trim <= 3 && trim <= byteLength; trim++)
            {
                try
                {
                    string decoded = encoding.GetString(
                        bytes, startIndex, byteLength - trim);
                    if (!IsMostlyPrintableText(decoded)) return false;

                    text = decoded;
                    return true;
                }
                catch (DecoderFallbackException)
                {
                }
            }

            return false;
        }

        private static bool IsMostlyPrintableText(string text)
        {
            if (text.Length == 0) return false;

            foreach (char character in text)
            {
                if (char.IsControl(character) &&
                    character is not '\r' and not '\n' and not '\t' and not '\f')
                {
                    return false;
                }
            }

            return true;
        }

        private static string DetectTextType(string text)
        {
            string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (trimmed.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("<html", StringComparison.OrdinalIgnoreCase))
            {
                return "HTML";
            }
            if (trimmed.StartsWith("{\\rtf", StringComparison.OrdinalIgnoreCase))
            {
                return "RTF";
            }
            if (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                (trimmed.StartsWith('<') && trimmed.IndexOf('>') > 1))
            {
                return "XML";
            }
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                return "JSON or text";
            }

            return "Text";
        }

        private async Task SaveBlobToFileAsync(
            string tableName,
            string columnName,
            RowLocator locator,
            string filePath)
        {
            await Task.Run(() =>
            {
                string fullPath = Path.GetFullPath(filePath);
                string directory = Path.GetDirectoryName(fullPath)
                    ?? throw new InvalidOperationException(
                        "The selected file path does not have a parent directory.");
                string temporaryPath = Path.Combine(
                    directory, $".{Guid.NewGuid():N}.oraclover.tmp");
                try
                {
                    using OracleConnection connection =
                        new OracleConnection(connectionString);
                    connection.Open();
                    string quotedColumn = QuoteIdentifier(columnName);
                    string whereClause = string.Join(" AND ", locator.WhereClauses);
                    using OracleCommand lengthCommand = new OracleCommand(
                        $"SELECT DBMS_LOB.GETLENGTH({quotedColumn}) " +
                        $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                        connection);
                    lengthCommand.BindByName = true;
                    lengthCommand.Parameters.AddRange(
                        CloneOracleParameters(locator.Parameters));

                    object? lengthValue = lengthCommand.ExecuteScalar();
                    if (lengthValue == null || lengthValue == DBNull.Value)
                    {
                        throw new InvalidOperationException("The selected BLOB value is NULL.");
                    }
                    long expectedLength = Convert.ToInt64(
                        lengthValue, CultureInfo.InvariantCulture);

                    using OracleCommand chunkCommand = new OracleCommand(
                        $"SELECT RAWTOHEX(DBMS_LOB.SUBSTR({quotedColumn}, " +
                        $"{BlobSqlChunkSize}, :lobOffset)) " +
                        $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                        connection);
                    chunkCommand.BindByName = true;
                    chunkCommand.Parameters.AddRange(
                        CloneOracleParameters(locator.Parameters));
                    OracleParameter offsetParameter = chunkCommand.Parameters.Add(
                        "lobOffset", OracleDbType.Int64);

                    using FileStream output = new FileStream(
                        temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    long bytesWritten = 0;
                    while (bytesWritten < expectedLength)
                    {
                        long offset = bytesWritten + 1;
                        offsetParameter.Value = offset;
                        using OracleDataReader reader =
                            chunkCommand.ExecuteReader(
                                System.Data.CommandBehavior.SequentialAccess);
                        if (!reader.Read() || reader.IsDBNull(0))
                        {
                            throw new IOException(
                                $"The BLOB ended unexpectedly after {bytesWritten:N0} bytes.");
                        }
                        byte[] chunk = Convert.FromHexString(reader.GetString(0));

                        long remainingBytes = expectedLength - bytesWritten;
                        int expectedChunkSize = (int)Math.Min(
                            remainingBytes, BlobSqlChunkSize);
                        if (chunk.Length != expectedChunkSize)
                        {
                            throw new IOException(
                                $"Expected {expectedChunkSize:N0} BLOB bytes at offset " +
                                $"{offset:N0}, but received {chunk.Length:N0}.");
                        }

                        output.Write(chunk, 0, chunk.Length);
                        bytesWritten += chunk.Length;
                    }

                    output.Flush();
                    if (bytesWritten != expectedLength)
                    {
                        throw new IOException(
                            $"Only {bytesWritten:N0} of {expectedLength:N0} BLOB bytes " +
                            "were read; the incomplete file was discarded.");
                    }

                    output.Close();
                    File.Move(temporaryPath, fullPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            });
        }

    }
}
