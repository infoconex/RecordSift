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
    public sealed class XlsxMalformedWorkbookTests : XlsxImporterTestSupport
    {
        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-006")]
        [Property("Scenario", "NFR-006-SC01")]
        [Property("Scenario", "NFR-006-SC02")]
        public void NFR_006_SC01_SC02_CorruptXlsxReportsAtomicSanitizedSourceDiagnostic()
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(
                "Not a ZIP package: /private/secret-workbook.xlsx");
            using (var source = new MemoryStream(bytes))
            {
                var result = CreateImporter().Import(source, 4096, Schema(), "corrupt-source");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.Summary.AcceptedCount, Is.Zero);
                Assert.That(result.Summary.RejectedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Scope, Is.EqualTo(DiagnosticScope.Source));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Diagnostics[0].Row, Is.Null);
                Assert.That(result.Diagnostics[0].PhysicalLine, Is.Null);
                Assert.That(result.Diagnostics[0].PhysicalRow, Is.Null);
                Assert.That(result.Diagnostics[0].Message, Does.Not.Contain("secret-workbook"));
                Assert.That(result.Message, Does.Not.Contain("secret-workbook"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-008")]
        public void TruncatedZipCentralDirectoryFailsAtomically()
        {
            var bytes = Convert.FromBase64String(ValidWorkbook);
            // Remove part of the end-of-central-directory record; the
            // small fixture cannot be treated as a complete ZIP package.
            using (var source = new MemoryStream(bytes, 0, bytes.Length - 8, false))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(source, bytes.Length,
                    10, 10, 32767);
                Assert.That(result.IsSuccessful, Is.False);
                Assert.That(result.Error.Code,
                    Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Error.Scope, Is.EqualTo(DiagnosticScope.Source));
                Assert.That(result.Records, Is.Empty);
                Assert.That(result.Worksheet, Is.Null);
                Assert.That(source.CanRead, Is.True);
            }
        }

        [TestCase("<Relationships><Relationship Target='SYNTHETIC_TEST_SECRET'>")]
        [TestCase("<!DOCTYPE Relationships [<!ENTITY injected SYSTEM " +
            "'file:///SYNTHETIC_TEST_SECRET'>]><Relationships/>")]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-008")]
        public void MalformedOrDtdRelationshipXmlIsRejectedWithoutDisclosure(
            string relationshipXml)
        {
            var bytes = WithRelationshipXml(relationshipXml);
            using (var source = new MemoryStream(bytes))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(source, bytes.Length,
                    10, 10, 32767);
                Assert.That(result.IsSuccessful, Is.False);
                Assert.That(result.Records, Is.Empty);
                Assert.That(result.Worksheet, Is.Null);
                Assert.That(result.Error.Code,
                    Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Error.Message,
                    Does.Not.Contain("SYNTHETIC_TEST_SECRET"));
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void PartialStreamReadThenIoFailureReturnsAtomicSanitizedDiagnostic()
        {
            using (var source = new ThrowingAfterFirstReadStream(
                Convert.FromBase64String(ValidWorkbook)))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(
                    source, (int)source.Length, 10, 10, 32767);
                Assert.That(result.IsSuccessful, Is.False);
                Assert.That(result.Error.Code,
                    Is.EqualTo(DiagnosticCodes.SourceUnreadable));
                Assert.That(result.Error.Message,
                    Does.Not.Contain("SYNTHETIC_TEST_SECRET"));
                Assert.That(result.Records, Is.Empty);
                Assert.That(result.Worksheet, Is.Null);
                Assert.That(source.CanRead, Is.True);
            }
        }
    }
}
