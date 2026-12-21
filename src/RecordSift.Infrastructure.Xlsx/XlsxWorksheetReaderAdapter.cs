using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml;
using ExcelDataReader;
using RecordSift.Application.Ports.Xlsx;
using RecordSift.Domain.Diagnostics;

namespace RecordSift.Infrastructure.Xlsx
{
    /// <summary>ExcelDataReader-backed XLSX-only reader; never returns vendor types.</summary>
    public sealed class XlsxWorksheetReaderAdapter : IXlsxWorksheetReader
    {
        // Release 0.1 defense-in-depth: cap ZIP entry count and expanded bytes in addition
        // to the caller's compressed byte limit; these budgets are not caller overrides.
        private const int MaximumPackageEntries = 512;
        private const int MaximumUncompressedBytes = 67108864;
        private const int MaximumSharedStringItems = 1000000;
        private const int BufferSize = 8192;

        /// <summary>Reads a selected XLSX worksheet using ExcelDataReader, first enforcing compressed-byte and ZIP expansion safeguards; failures are atomic and never expose cell values or vendor exceptions.</summary>
        /// <param name="source">Caller-owned TextReader or Stream, which remains open after this call.</param>
        /// <param name="maxBytes">Positive maximum compressed input bytes.</param>
        /// <param name="maxRows">Positive maximum physical worksheet row index.</param>
        /// <param name="maxColumns">Positive maximum decoded fields in any row.</param>
        /// <param name="maxCellCharacters">Positive maximum UTF-16 code units per decoded cell.</param>
        /// <param name="worksheetName">Optional exact-case worksheet name; null uses first available worksheet.</param>
        /// <remarks>Release 0.1 package preflight independently limits the archive to 512 ZIP entries and total expansion verified by streaming each ZIP entry to the smaller of 64 MiB or 32 times the supplied compressed-byte budget. Shared-string capacity hints and item counts are limited to one million. Entries containing macro binaries or external-link parts are rejected. Relationship-linked binary workbook, worksheet, style and shared-string parts are rejected before vendor parsing. These internal guards supplement the caller's row, column and cell-character budgets.</remarks>
        /// <remarks>Stored worksheet values are formatted using invariant culture; DateTime cell values use the round-trip ISO 8601 format. No formula or macro code is evaluated by this reader.</remarks>
        public XlsxReadResult Read(Stream source, int maxBytes,
            int maxRows, int maxColumns, int maxCellCharacters,
            string worksheetName = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (maxBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            if (maxRows < 1) throw new ArgumentOutOfRangeException(nameof(maxRows));
            if (maxColumns < 1) throw new ArgumentOutOfRangeException(nameof(maxColumns));
            if (maxCellCharacters < 1)
                throw new ArgumentOutOfRangeException(nameof(maxCellCharacters));
            if (worksheetName != null && string.IsNullOrWhiteSpace(worksheetName))
                throw new ArgumentException(DomainMessageResources.DiagnosticWorksheetBlank,
                    nameof(worksheetName));

            using (var buffer = new MemoryStream())
            {
                var sourceError = BufferSource(source, buffer, maxBytes);
                if (sourceError != null)
                    return Error(sourceError);

                buffer.Position = 0;
                string packageError;
                try
                {
                    packageError = CheckPackage(buffer, maxBytes);
                }
                catch (IOException)
                {
                    return Error(DiagnosticCodes.SourceUnreadable);
                }
                catch (UnauthorizedAccessException)
                {
                    return Error(DiagnosticCodes.SourceUnreadable);
                }
                catch (Exception error) when (error is InvalidDataException ||
                    error is XmlException || error is NotSupportedException)
                {
                    return Error(DiagnosticCodes.MalformedSource);
                }

                if (packageError != null)
                    return Error(packageError);

                buffer.Position = 0;
                return ReadWorkbook(buffer, maxRows, maxColumns, maxCellCharacters, worksheetName);
            }
        }

        private static string BufferSource(Stream source, MemoryStream buffer, int maxBytes)
        {
            var bytes = new byte[BufferSize];
            while (true)
            {
                int count;
                try
                {
                    count = source.Read(bytes, 0, bytes.Length);
                }
                catch (IOException)
                {
                    return DiagnosticCodes.SourceUnreadable;
                }
                catch (UnauthorizedAccessException)
                {
                    return DiagnosticCodes.SourceUnreadable;
                }
                catch (Exception error) when (IsNonFatal(error))
                {
                    // Caller-provided streams can throw arbitrary exceptions.
                    return DiagnosticCodes.MalformedSource;
                }

                if (count == 0)
                    return null;
                if (count > maxBytes - buffer.Length)
                    return DiagnosticCodes.SourceLimitExceeded;
                // A custom stream must not report an invalid number of bytes.
                if (count < 0 || count > bytes.Length)
                    return DiagnosticCodes.MalformedSource;
                buffer.Write(bytes, 0, count);
            }
        }

        private static XlsxReadResult ReadWorkbook(Stream buffer, int maxRows,
            int maxColumns, int maxCellCharacters, string worksheetName)
        {
            try
            {
                using (var workbook = ExcelReaderFactory.CreateOpenXmlReader(buffer,
                    new ExcelReaderConfiguration { LeaveOpen = true }))
                {
                    if (workbook.ResultsCount == 0)
                        return Error(DiagnosticCodes.MalformedSource);

                    if (worksheetName != null)
                    {
                        var selected = false;
                        do
                        {
                            if (string.Equals(workbook.Name, worksheetName,
                                StringComparison.Ordinal))
                            {
                                selected = true;
                                break;
                            }
                        } while (workbook.NextResult());

                        if (!selected)
                            return Error(DiagnosticCodes.WorksheetNotFound);
                    }

                    var worksheet = workbook.Name;
                    var records = new List<XlsxRecord>();
                    long totalCells = 0;
                    while (workbook.Read())
                    {
                        if (workbook.Depth >= maxRows || workbook.FieldCount > maxColumns ||
                            !TryAddCells(ref totalCells, workbook.FieldCount, maxRows, maxColumns))
                            return Error(DiagnosticCodes.SourceLimitExceeded);

                        var values = new List<string>();
                        var hasContent = false;
                        for (var i = 0; i < workbook.FieldCount; i++)
                        {
                            var value = workbook.GetValue(i);
                            var cell = value is DateTime
                                ? ((DateTime)value).ToString("o", CultureInfo.InvariantCulture)
                                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                            if (cell.Length > maxCellCharacters)
                                return Error(DiagnosticCodes.SourceLimitExceeded);
                            values.Add(cell);
                            if (!string.IsNullOrWhiteSpace(cell)) hasContent = true;
                        }
                        if (hasContent)
                            records.Add(new XlsxRecord(workbook.Depth + 1, values));
                    }
                    return XlsxReadResult.Success(worksheet, records);
                }
            }
            catch (IOException)
            {
                return Error(DiagnosticCodes.SourceUnreadable);
            }
            catch (UnauthorizedAccessException)
            {
                return Error(DiagnosticCodes.SourceUnreadable);
            }
            catch (Exception error) when (IsNonFatal(error))
            {
                // The vendor can raise ordinary .NET exceptions for malformed XML
                // and ZIP content. Keep this fallback within the parser session.
                return Error(DiagnosticCodes.MalformedSource);
            }
        }

        private static bool IsNonFatal(Exception error)
        {
            return !(error is OutOfMemoryException) &&
                !(error is StackOverflowException) &&
                !(error is System.Threading.ThreadAbortException);
        }

        internal static bool TryAddCells(ref long totalCells, int fieldCount, int maxRows, int maxColumns)
        {
            if (fieldCount > (long)maxRows * maxColumns - totalCells)
                return false;

            totalCells += fieldCount;
            return true;
        }

        private static string CheckPackage(Stream stream, int maxBytes)
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
            {
                if (zip.Entries.Count == 0)
                    return DiagnosticCodes.MalformedSource;
                if (zip.Entries.Count > MaximumPackageEntries)
                    return DiagnosticCodes.SourceLimitExceeded;
                long declaredExpanded = 0;
                long actualExpanded = 0;
                var expandedLimit = Math.Min((long)MaximumUncompressedBytes, (long)maxBytes * 32);
                var bytes = new byte[BufferSize];
                foreach (var entry in zip.Entries)
                {
                    if (entry.Length > expandedLimit - declaredExpanded)
                        return DiagnosticCodes.SourceLimitExceeded;
                    declaredExpanded += entry.Length;
                    var path = entry.FullName.Replace('\\', '/');
                    if (path.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
                        return DiagnosticCodes.MalformedSource;

                    // ZIP central-directory lengths are supplied by the archive.
                    // Count real inflated bytes before handing any part to the
                    // eager workbook parser; do not trust declared sizes alone.
                    using (var content = entry.Open())
                    {
                        int count;
                        while ((count = content.Read(bytes, 0, bytes.Length)) != 0)
                        {
                            if (count > expandedLimit - actualExpanded)
                                return DiagnosticCodes.SourceLimitExceeded;
                            actualExpanded += count;
                        }
                    }

                    // ExcelDataReader 3.9.0 preallocates its shared-string list
                    // from the untrusted <sst uniqueCount> hint before RecordSift
                    // can apply worksheet limits. The relationship target may use
                    // an arbitrary XML part name, so inspect every XML part root.
                    if (path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        var sharedStringError = CheckSharedStringPart(entry, expandedLimit);
                        if (sharedStringError != null)
                            return sharedStringError;
                    }

                    // ExcelDataReader 3.9.0 also accepts BIFF .bin worksheet,
                    // style and shared-string relationship targets in otherwise
                    // XML workbooks. Its BIFF reader allocates a buffer from an
                    // untrusted record-length header before reading the body.
                    // RecordSift 0.1 supports XML XLSX only: fail closed on these
                    // relationships rather than handing them to the BIFF parser.
                    if (path.EndsWith(".rels", StringComparison.OrdinalIgnoreCase) &&
                        ContainsBinarySpreadsheetRelationship(entry, expandedLimit))
                        return DiagnosticCodes.MalformedSource;
                }
                return zip.GetEntry("xl/workbook.xml") == null
                    ? DiagnosticCodes.MalformedSource : null;
            }
        }

        private static bool ContainsBinarySpreadsheetRelationship(
            ZipArchiveEntry entry, long maxCharacters)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxCharacters
            };
            using (var content = entry.Open())
            using (var reader = XmlReader.Create(content, settings))
            {
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element ||
                        !string.Equals(reader.LocalName, "Relationship",
                            StringComparison.Ordinal))
                        continue;
                    var target = reader.GetAttribute("Target");
                    if (target == null ||
                        !target.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var type = reader.GetAttribute("Type");
                    if (IsVendorBinarySpreadsheetPartType(type))
                        return true;
                }
            }
            return false;
        }

        private static bool IsVendorBinarySpreadsheetPartType(string type)
        {
            const string Transitional =
                "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
            const string Strict =
                "http://purl.oclc.org/ooxml/officeDocument/relationships/";
            string kind;
            if (type != null && type.StartsWith(Transitional, StringComparison.Ordinal))
                kind = type.Substring(Transitional.Length);
            else if (type != null && type.StartsWith(Strict, StringComparison.Ordinal))
                kind = type.Substring(Strict.Length);
            else
                return false;

            return kind == "officeDocument" || kind == "worksheet" ||
                kind == "styles" || kind == "sharedStrings";
        }

        private static string CheckSharedStringPart(ZipArchiveEntry entry, long maxCharacters)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxCharacters
            };
            using (var content = entry.Open())
            using (var reader = XmlReader.Create(content, settings))
            {
                if (reader.MoveToContent() != XmlNodeType.Element ||
                    !string.Equals(reader.LocalName, "sst", StringComparison.Ordinal) ||
                    (reader.NamespaceURI != "http://schemas.openxmlformats.org/spreadsheetml/2006/main" &&
                     reader.NamespaceURI != "http://purl.oclc.org/ooxml/spreadsheetml/main"))
                    return null;

                // The vendor's XmlSharedStringsReader uses int.TryParse, then
                // XlsxWorkbook assigns List<string>.Capacity from this value.
                var hint = reader.GetAttribute("uniqueCount");
                int advertisedCount;
                if (int.TryParse(hint, NumberStyles.Integer, CultureInfo.InvariantCulture,
                        out advertisedCount) && advertisedCount > MaximumSharedStringItems)
                    return DiagnosticCodes.SourceLimitExceeded;

                var actualCount = 0;
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element ||
                        !string.Equals(reader.LocalName, "si", StringComparison.Ordinal))
                        continue;
                    if (++actualCount > MaximumSharedStringItems)
                        return DiagnosticCodes.SourceLimitExceeded;
                }
                return null;
            }
        }

        private static XlsxReadResult Error(string code)
        {
            return XlsxReadResult.Failure(ImportDiagnostic.ForSource(null, code));
        }
    }
}
