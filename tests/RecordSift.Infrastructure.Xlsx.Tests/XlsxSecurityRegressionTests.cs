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
    [TestFixture]
    [Category("Integration")]
    public sealed class XlsxSecurityRegressionTests : XlsxImporterTestSupport
    {
        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-007")]
        [Property("Scenario", "NFR-007-SC01")]
        public void NFR_007_SC01_ZipExpansionGuardRejectsSmallHighlyCompressiblePackage()
        {
            byte[] bytes;
            using (var output = new MemoryStream())
            {
                using (var zip = new System.IO.Compression.ZipArchive(
                    output, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    var entry = zip.CreateEntry("xl/workbook.xml",
                        System.IO.Compression.CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(entry.Open()))
                        writer.Write(new string('A', 131072));
                }
                bytes = output.ToArray();
            }
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, bytes.Length,
                    Schema(), "small-zip-expansion");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics[0].Scope, Is.EqualTo(DiagnosticScope.Source));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Requirement", "NFR-007")]
        public void MisreportedZipExpansionIsRejectedAgainstActuallyDecodedBytes()
        {
            // The ZIP central directory is attacker-controlled. Its uncompressed
            // size is changed from 131072 bytes to zero without changing deflate
            // data. Declared-size-only preflight cannot identify this overrun.
            byte[] archiveBytes;
            using (var output = new MemoryStream())
            {
                using (var archive = new System.IO.Compression.ZipArchive(output,
                    System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    var workbook = archive.CreateEntry("xl/workbook.xml",
                        System.IO.Compression.CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(workbook.Open()))
                        writer.Write(new string('A', 131072));
                }
                archiveBytes = output.ToArray();
            }

            var changed = false;
            for (var offset = 0; offset <= archiveBytes.Length - 46; offset++)
            {
                if (archiveBytes[offset] != 0x50 || archiveBytes[offset + 1] != 0x4B ||
                    archiveBytes[offset + 2] != 0x01 || archiveBytes[offset + 3] != 0x02)
                    continue;
                // Central-directory uncompressed-size field, little-endian.
                for (var index = 24; index < 28; index++)
                    archiveBytes[offset + index] = 0;
                changed = true;
                break;
            }
            Assert.That(changed, Is.True, "The test must alter the ZIP central directory.");

            using (var source = new MemoryStream(archiveBytes))
            {
                var result = CreateImporter().Import(source, archiveBytes.Length,
                    Schema(), "forged-zip-length");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                Assert.That(result.Diagnostics[0].Message,
                    Does.Not.Contain("forged-zip-length"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [TestCase("1000001", "sharedStrings.xml")]
        [TestCase("2147483647", "custom-metadata.xml")]
        [Property("Requirement", "NFR-007")]
        public void SharedStringCapacityHintCannotForceExcessiveAllocation(string advertisedCount,
            string partName)
        {
            var bytes = WithSharedStrings("<sst xmlns=\"http://schemas.openxmlformats.org/" +
                "spreadsheetml/2006/main\" uniqueCount=\"" + advertisedCount +
                "\"><si><t>ignored</t></si></sst>", partName);
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, bytes.Length,
                    Schema(), "forged-shared-string-count");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                Assert.That(result.Diagnostics[0].Message,
                    Does.Not.Contain(advertisedCount));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Requirement", "NFR-007")]
        public void ValidWorkbookWithSharedStringMetadataRemainsImportable()
        {
            var bytes = WithSharedStrings("<sst xmlns=\"http://schemas.openxmlformats.org/" +
                "spreadsheetml/2006/main\" uniqueCount=\"1\">" +
                "<si><t>ordinary</t></si></sst>");
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, bytes.Length, Schema(),
                    "legitimate-shared-strings");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Requirement", "NFR-008")]
        public void SharedStringXmlDtdIsRejectedWithoutResolvingExternalEntities()
        {
            var bytes = WithSharedStrings("<!DOCTYPE sst [<!ENTITY secret SYSTEM " +
                "'file:///RecordSift-security-test-never-open'>]>" +
                "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                "uniqueCount=\"1\"><si><t>&secret;</t></si></sst>");
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, bytes.Length,
                    Schema(), "untrusted-xml");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Diagnostics[0].Message, Does.Not.Contain("secret"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        // SEC-XLSX-003: the XLSX-only reader must reject binary spreadsheet
        // relationships even when their small payload would parse harmlessly.
        // Do not exercise huge untrusted BIFF allocation hints in Windows CI.
        [TestCase("sharedStrings")]
        [TestCase("styles")]
        [TestCase("worksheet")]
        [Property("Requirement", "NFR-007")]
        public void BinarySpreadsheetRelationshipFailsBeforeVendorBinaryParsing(
            string relationshipKind)
        {
            var bytes = WithSharedStrings(string.Empty, "small-part.bin",
                relationshipKind);
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, bytes.Length,
                    Schema(), "hybrid-binary");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Diagnostics[0].Message,
                    Does.Not.Contain("hybrid-binary"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Requirement", "NFR-007")]
        public void UnrelatedBinaryAttachmentDoesNotInvalidateValidXlsx()
        {
            using (var source = new MemoryStream())
            {
                var valid = Convert.FromBase64String(ValidWorkbook);
                source.Write(valid, 0, valid.Length);
                source.Position = 0;
                using (var archive = new System.IO.Compression.ZipArchive(source,
                    System.IO.Compression.ZipArchiveMode.Update, true))
                {
                    var entry = archive.CreateEntry("xl/media/unrelated.bin");
                    using (var content = entry.Open())
                        content.WriteByte(42);
                }

                source.Position = 0;
                var result = CreateImporter().Import(source, (int)source.Length,
                    Schema(), "unrelated-binary");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(source.CanRead, Is.True);
            }
        }

        // Deterministic adversarial regression: do not run unbounded ZIP bombs.
        [TestCase(512, true)]
        [TestCase(513, false)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void XlsxEntryCountBoundaryIsEnforcedBeforeVendorParsing(
            int entryCount, bool expectedSuccess)
        {
            var bytes = WithAdditionalEntries(entryCount);
            using (var source = new MemoryStream(bytes))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(source, bytes.Length,
                    10, 10, 32767);

                Assert.That(result.IsSuccessful, Is.EqualTo(expectedSuccess));
                if (expectedSuccess)
                {
                    Assert.That(result.Records, Is.Not.Empty);
                    Assert.That(result.Error, Is.Null);
                }
                else
                {
                    Assert.That(result.Records, Is.Empty);
                    Assert.That(result.Worksheet, Is.Null);
                    Assert.That(result.Error.Code,
                        Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                    Assert.That(result.Error.Message,
                        Does.Not.Contain("extra-"));
                }
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-008")]
        [Property("Scenario", "NFR-008-SC01")]
        public void NFR_008_SC01_MacroPartIsRejectedWithoutOpeningExecutableContent()
        {
            var bytes = Convert.FromBase64String(ValidWorkbook);
            using (var source = new MemoryStream())
            {
                source.Write(bytes, 0, bytes.Length);
                source.Position = 0;
                using (var archive = new System.IO.Compression.ZipArchive(source,
                    System.IO.Compression.ZipArchiveMode.Update, true))
                {
                    var entry = archive.CreateEntry("xl/vbaProject.bin");
                    using (var writer = new StreamWriter(entry.Open()))
                        writer.Write("harmless-marker-not-a-real-macro");
                }
                source.Position = 0;
                var result = CreateImporter().Import(source, (int)source.Length,
                    Schema(), "macro-bearing");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.Summary.AcceptedCount, Is.Zero);
                Assert.That(result.Summary.RejectedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Scope, Is.EqualTo(DiagnosticScope.Source));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Diagnostics[0].Message,
                    Does.Not.Contain("harmless-marker"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-008")]
        [Property("Scenario", "NFR-008-SC01")]
        public void NFR_008_SC01_FormulaCellUsesCachedValueRatherThanEvaluatingExpression()
        {
            var original = Convert.FromBase64String(ValidWorkbook);
            using (var source = new MemoryStream(original))
            using (var rewritten = new MemoryStream())
            {
                using (var inputPackage = new System.IO.Compression.ZipArchive(
                    source, System.IO.Compression.ZipArchiveMode.Read, true))
                using (var outputPackage = new System.IO.Compression.ZipArchive(
                    rewritten, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    foreach (var inputEntry in inputPackage.Entries)
                    {
                        var outputEntry = outputPackage.CreateEntry(inputEntry.FullName);
                        using (var input = inputEntry.Open())
                        using (var output = outputEntry.Open())
                        {
                            if (inputEntry.FullName == "xl/worksheets/sheet1.xml")
                            {
                                var xml = new System.Xml.XmlDocument();
                                xml.Load(input);
                                var cell = xml.SelectSingleNode(
                                    "//*[local-name()='row' and @r='3']/*[local-name()='c'][last()]")
                                    as System.Xml.XmlElement;
                                Assert.That(cell, Is.Not.Null);
                                var coordinate = cell.GetAttribute("r");
                                Assert.That(coordinate, Is.Not.Empty);
                                cell.RemoveAll();
                                cell.SetAttribute("r", coordinate);
                                var formula = xml.CreateElement("f", cell.NamespaceURI);
                                formula.InnerText = "1+1";
                                cell.AppendChild(formula);
                                var cached = xml.CreateElement("v", cell.NamespaceURI);
                                cached.InnerText = "777";
                                cell.AppendChild(cached);
                                xml.Save(output);
                            }
                            else
                            {
                                input.CopyTo(output);
                            }
                        }
                    }
                }
                rewritten.Position = 0;
                var result = CreateImporter().Import(rewritten, (int)rewritten.Length,
                    Schema(), "formula-cache");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                Assert.That(result.AcceptedRecords[0].Id, Is.EqualTo(777),
                    "The stored value must be read, not the 1+1 formula evaluated.");
                Assert.That(rewritten.CanRead, Is.True);
            }
        }
    }
}
