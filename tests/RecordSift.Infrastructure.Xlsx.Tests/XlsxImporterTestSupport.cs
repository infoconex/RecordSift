using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using RecordSift.Application.Importing.Xlsx;
using RecordSift.Application.Mapping;
using RecordSift.Application.Ports.Xlsx;
using RecordSift.Domain.Diagnostics;
using RecordSift.Domain.Results;
using RecordSift.Domain.Schema;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Infrastructure.Xlsx.Tests
{
    public abstract class XlsxImporterTestSupport
    {
        protected sealed class Customer
        {
            public string Name { get; set; }
            public int Id { get; set; }
        }

        // An actual, self-contained OpenXML workbook with sparse physical rows 1,3,4,6.
        // The fixture is base64 to retain binary fidelity through GitHub's text-only API.
        protected const string ValidWorkbook = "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";

        protected static XlsxImporter<Customer> CreateImporter()
        {
            return new XlsxImporter<Customer>(new XlsxWorksheetReaderAdapter(),
                values => new Customer {
                    Name = values["Name"],
                    Id = int.Parse(values["Id"], CultureInfo.InvariantCulture)
                });
        }

        protected static ImportSchema Schema()
        {
            return new ImportSchema(new[] {
                new ExpectedColumn("Name", true, true),
                new ExpectedColumn("Id", true, true)
            });
        }

        protected sealed class CulturalOrder
        {
            public int Id { get; set; }
            public decimal Amount { get; set; }
            public DateTime OrderDate { get; set; }
        }

        // A local OpenXML workbook with inline-string French decimal and date cells.
        protected const string CultureWorkbook = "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";

        protected static TypedImportResult<CulturalOrder> ImportCultureWorkbook()
        {
            var schema = new ImportSchema(new[] {
                new ExpectedColumn("Id", true, true),
                new ExpectedColumn("Amount", true, true),
                new ExpectedColumn("Order Date", true, true)
            });
            var properties = new PropertyMappingSchema(schema, new[] {
                new SourcePropertyMapping("Id", "Id"),
                new SourcePropertyMapping("Amount", "Amount"),
                new SourcePropertyMapping("Order Date", "OrderDate")
            });
            var mapper = new PrimitivePropertyMapper<CulturalOrder>(
                properties, CultureInfo.GetCultureInfo("fr-FR"));
            var importer = new XlsxImporter<CulturalOrder>(
                new XlsxWorksheetReaderAdapter(), mapper.Map);
            using (var stream = new MemoryStream(Convert.FromBase64String(CultureWorkbook)))
                return importer.Import(stream, 4096, schema, "locale-xlsx");
        }

        protected sealed class ThrowingAfterFirstReadStream : MemoryStream
        {
            private int _readCount;

            internal ThrowingAfterFirstReadStream(byte[] bytes) : base(bytes) { }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (++_readCount > 1)
                    throw new IOException("SYNTHETIC_TEST_SECRET");
                return base.Read(buffer, offset, Math.Min(count, 7));
            }
        }

        protected static byte[] WithAdditionalEntries(int targetCount)
        {
            using (var source = new MemoryStream())
            {
                var fixture = Convert.FromBase64String(ValidWorkbook);
                source.Write(fixture, 0, fixture.Length);
                source.Position = 0;
                using (var zip = new System.IO.Compression.ZipArchive(source,
                    System.IO.Compression.ZipArchiveMode.Update, true))
                {
                    var existing = zip.Entries.Count;
                    Assert.That(existing, Is.LessThan(targetCount));
                    for (var index = existing; index < targetCount; index++)
                    {
                        var entry = zip.CreateEntry("adversarial/extra-" +
                            index.ToString("D3", CultureInfo.InvariantCulture) + ".dat");
                        using (var output = entry.Open())
                            output.WriteByte(42);
                    }
                }
                return source.ToArray();
            }
        }

        protected static byte[] WithRelationshipXml(string xml)
        {
            using (var source = new MemoryStream())
            {
                var fixture = Convert.FromBase64String(ValidWorkbook);
                source.Write(fixture, 0, fixture.Length);
                source.Position = 0;
                using (var zip = new System.IO.Compression.ZipArchive(source,
                    System.IO.Compression.ZipArchiveMode.Update, true))
                {
                    var existing = zip.GetEntry("xl/_rels/workbook.xml.rels");
                    Assert.That(existing, Is.Not.Null);
                    existing.Delete();
                    var replacement = zip.CreateEntry("xl/_rels/workbook.xml.rels");
                    using (var writer = new StreamWriter(replacement.Open()))
                        writer.Write(xml);
                }
                return source.ToArray();
            }
        }

        protected static byte[] WithSharedStrings(string sharedStringsXml,
            string partName = "sharedStrings.xml", string relationshipKind = "sharedStrings",
            string relationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/")
        {
            var fixture = Convert.FromBase64String(ValidWorkbook);
            using (var input = new MemoryStream(fixture))
            using (var output = new MemoryStream())
            using (var sourceZip = new System.IO.Compression.ZipArchive(input,
                System.IO.Compression.ZipArchiveMode.Read, true))
            {
                using (var destinationZip = new System.IO.Compression.ZipArchive(output,
                    System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    var relationshipWritten = false;
                    foreach (var entry in sourceZip.Entries)
                    {
                        var newEntry = destinationZip.CreateEntry(entry.FullName);
                        using (var source = entry.Open())
                        using (var destination = newEntry.Open())
                        {
                            if (entry.FullName == "xl/_rels/workbook.xml.rels")
                            {
                                using (var reader = new StreamReader(source))
                                {
                                    var relationships = reader.ReadToEnd();
                                    Assert.That(relationships, Does.Contain("</Relationships>"));
                                    var sharedStringsRelationship =
                                        "<Relationship Id=\"sharedStringsGuardTest\" " +
                                        "Type=\"" + relationshipNamespace + relationshipKind + "\" " +
                                        "Target=\"" + partName + "\"/>";
                                    relationships = relationships.Replace("</Relationships>",
                                        sharedStringsRelationship + "</Relationships>");
                                    var encoded = System.Text.Encoding.UTF8.GetBytes(relationships);
                                    destination.Write(encoded, 0, encoded.Length);
                                    relationshipWritten = true;
                                }
                            }
                            else
                                source.CopyTo(destination);
                        }
                    }
                    Assert.That(relationshipWritten, Is.True);
                    var shared = destinationZip.CreateEntry("xl/" + partName);
                    using (var writer = new StreamWriter(shared.Open()))
                        writer.Write(sharedStringsXml);
                }
                return output.ToArray();
            }
        }

    }
}
