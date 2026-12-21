using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using RecordSift.Application.Importing;

namespace RecordSift.Benchmarks
{
    internal sealed class BenchmarkDataset
    {
        private const string SpreadsheetNamespace =
            "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelationshipNamespace =
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        private const string PackageNamespace =
            "http://schemas.openxmlformats.org/package/2006/relationships";

        internal BenchmarkDataset(int count, int invalidPercent, string mode, string format)
        {
            Count = count;
            InvalidPercent = invalidPercent;
            var component = format == "none";
            var duplicate = mode == "duplicates";
            Values = new List<IReadOnlyDictionary<string, string>>();
            Rows = new List<ImportDataRow>();
            Customers = new List<BenchmarkCustomer>();
            var seen = new HashSet<int>();
            for (var i = 0; i < count; i++)
            {
                var invalid = IsInvalid(i, invalidPercent);
                if (invalid) InvalidCount++;
                if (!component) continue;

                var name = Name(i, invalid);
                var id = Id(i, invalid);
                var values = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    { "Name", name }, { "Id", id }
                };
                Values.Add(values);
                if (mode == "pipeline")
                    Rows.Add(new ImportDataRow(i + 1, new[] { name, id }));
                if (mode == "rules" || (duplicate && !invalid))
                {
                    var customer = new BenchmarkCustomer
                    {
                        Name = name, Id = duplicate ? i / 2 + 1 : i + 1
                    };
                    Customers.Add(customer);
                    if (!seen.Add(customer.Id)) DuplicateCount++;
                }
            }

            if (format == "csv") Csv = CreateCsv(count, invalidPercent);
            if (format == "xlsx") Workbook = CreateWorkbook(count, invalidPercent);
        }

        internal int Count { get; private set; }
        internal int InvalidPercent { get; private set; }
        internal int InvalidCount { get; private set; }
        internal int DuplicateCount { get; private set; }
        internal string Csv { get; private set; }
        internal byte[] Workbook { get; private set; }
        internal List<IReadOnlyDictionary<string, string>> Values { get; private set; }
        internal List<ImportDataRow> Rows { get; private set; }
        internal List<BenchmarkCustomer> Customers { get; private set; }

        internal static bool IsInvalid(int index, int percent)
        {
            return (index * 37) % 100 < percent;
        }

        private static string Name(int index, bool invalid)
        {
            return invalid ? string.Empty : "Customer & " + index.ToString(CultureInfo.InvariantCulture);
        }

        private static string Id(int index, bool invalid)
        {
            return invalid ? "invalid" : (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        private static string CreateCsv(int count, int percent)
        {
            var text = new StringBuilder("Name,Id\r\n");
            for (var i = 0; i < count; i++)
            {
                var invalid = IsInvalid(i, percent);
                text.Append('"').Append(Name(i, invalid)).Append("\",")
                    .Append(Id(i, invalid)).Append("\r\n");
            }
            return text.ToString();
        }

        private static byte[] CreateWorkbook(int count, int percent)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(archive, "[Content_Types].xml", writer => writer.Write(
                        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                        "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                        "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                        "</Types>"));
                    WriteEntry(archive, "_rels/.rels", writer => writer.Write(
                        "<Relationships xmlns=\"" + PackageNamespace + "\"><Relationship Id=\"rId1\" Type=\"" +
                        RelationshipNamespace + "officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"));
                    WriteEntry(archive, "xl/workbook.xml", writer => writer.Write(
                        "<workbook xmlns=\"" + SpreadsheetNamespace + "\" xmlns:r=\"" +
                        RelationshipNamespace.TrimEnd('/') + "\"><sheets><sheet name=\"Customers\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"));
                    WriteEntry(archive, "xl/_rels/workbook.xml.rels", writer => writer.Write(
                        "<Relationships xmlns=\"" + PackageNamespace + "\"><Relationship Id=\"rId1\" Type=\"" +
                        RelationshipNamespace + "worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>"));
                    WriteEntry(archive, "xl/worksheets/sheet1.xml", writer =>
                    {
                        writer.Write("<worksheet xmlns=\"" + SpreadsheetNamespace + "\"><sheetData>");
                        writer.Write("<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Name</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Id</t></is></c></row>");
                        for (var i = 0; i < count; i++)
                        {
                            var invalid = IsInvalid(i, percent);
                            var row = (i + 2).ToString(CultureInfo.InvariantCulture);
                            writer.Write("<row r=\"" + row + "\"><c r=\"A" + row +
                                "\" t=\"inlineStr\"><is><t>" + Name(i, invalid).Replace("&", "&amp;") +
                                "</t></is></c><c r=\"B" + row + "\" t=\"inlineStr\"><is><t>" +
                                Id(i, invalid) + "</t></is></c></row>");
                        }
                        writer.Write("</sheetData></worksheet>");
                    });
                }
                return output.ToArray();
            }
        }

        private static void WriteEntry(ZipArchive archive, string name, Action<StreamWriter> write)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                write(writer);
        }
    }
}
