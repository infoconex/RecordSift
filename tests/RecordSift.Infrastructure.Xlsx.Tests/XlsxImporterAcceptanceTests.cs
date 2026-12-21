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
    public sealed class XlsxImporterAcceptanceTests : XlsxImporterTestSupport
    {
        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-002")]
        [Property("Scenario", "FR-002-SC01")]
        public void FR_002_SC01_ImportsOrderedTypedWorksheetRowsWithPhysicalProvenance()
        {
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = CreateImporter().Import(stream, 4096, Schema(), "customers");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                Assert.That(result.AcceptedRecords[0].Id, Is.EqualTo(1));
                Assert.That(result.AcceptedRecords[1].Name, Is.EqualTo("Bob"));
                Assert.That(result.AcceptedRecords[1].Id, Is.EqualTo(2));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
                Assert.That(result.Diagnostics[0].Row, Is.EqualTo(2));
                Assert.That(result.Diagnostics[0].Worksheet, Is.EqualTo("Customers"));
                Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(4));
                Assert.That(result.Diagnostics[0].PhysicalLine, Is.Null);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-002")]
        [Property("Scenario", "FR-002-SC02")]
        public void FR_002_SC02_InvalidXlsxReturnsAtomicSourceFailure()
        {
            using (var stream = new MemoryStream(new byte[] { 0, 4, 255, 6 }))
            {
                var result = CreateImporter().Import(stream, 4096, Schema(), "unsafe-source");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Summary.ProcessedCount, Is.Zero);
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Scope, Is.EqualTo(DiagnosticScope.Source));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Diagnostics[0].Message, Does.Not.Contain("unsafe-source"));
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-004")]
        [Property("Scenario", "NFR-004-SC01")]
        public void NFR_004_SC01_RepeatedXlsxImportsPreserveOrderedRecordsAndDiagnostics()
        {
            for (var repetition = 0; repetition < 8; repetition++)
            {
                using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
                {
                    var result = CreateImporter().Import(stream, 4096, Schema(), "repeat-xlsx");
                    Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                    Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                    Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                    Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                    Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                    Assert.That(result.AcceptedRecords[0].Id, Is.EqualTo(1));
                    Assert.That(result.AcceptedRecords[1].Name, Is.EqualTo("Bob"));
                    Assert.That(result.AcceptedRecords[1].Id, Is.EqualTo(2));
                    Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                    Assert.That(result.Diagnostics[0].Code,
                        Is.EqualTo(DiagnosticCodes.ConversionFailed));
                    Assert.That(result.Diagnostics[0].Worksheet, Is.EqualTo("Customers"));
                    Assert.That(result.Diagnostics[0].Row, Is.EqualTo(2));
                    Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(4));
                }
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-023")]
        [Property("Scenario", "FR-023-SC01")]
        public void FR_023_SC01_RealXlsxPatternRejectionRetainsWorksheetAndPhysicalRow()
        {
            var schema = new ImportSchema(new[] {
                new ExpectedColumn("Name", true, true),
                new ExpectedColumn("Id", true, true)
            }, new[] { new FieldPatternRule("Name", "^Alice$") });

            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = CreateImporter().Import(stream, 4096, schema, "xlsx-pattern");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(1));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(2));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                var lastDiagnostic = result.Diagnostics[result.Diagnostics.Count - 1];
                Assert.That(lastDiagnostic.Code, Is.EqualTo(DiagnosticCodes.ValidationFailed));
                Assert.That(lastDiagnostic.Field, Is.EqualTo("Name"));
                Assert.That(lastDiagnostic.Row, Is.EqualTo(3));
                Assert.That(lastDiagnostic.Worksheet, Is.EqualTo("Customers"));
                Assert.That(lastDiagnostic.PhysicalRow, Is.EqualTo(6));
                Assert.That(lastDiagnostic.PhysicalLine, Is.Null);
                Assert.That(lastDiagnostic.Message, Does.Not.Contain("Bob"));
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-024")]
        [Property("Scenario", "FR-024-SC01")]
        public void FR_024_SC01_RealXlsxCrossFieldRulePreservesWorksheetRowAndSkipsConversionFailure()
        {
            var importer = new XlsxImporter<Customer>(new XlsxWorksheetReaderAdapter(),
                values => new Customer {
                    Name = values["Name"],
                    Id = int.Parse(values["Id"], CultureInfo.InvariantCulture)
                }, customRules: new[] {
                    new RecordValidationRule<Customer>(null,
                        value => value.Name != "Bob" || value.Id == 1)
                });
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = importer.Import(stream, 4096, Schema(), "range-xlsx");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(1));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(2));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                Assert.That(result.Diagnostics, Has.Count.EqualTo(2));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
                Assert.That(result.Diagnostics[1].Code, Is.EqualTo(DiagnosticCodes.ValidationFailed));
                Assert.That(result.Diagnostics[1].Field, Is.Null);
                Assert.That(result.Diagnostics[1].Row, Is.EqualTo(3));
                Assert.That(result.Diagnostics[1].Worksheet, Is.EqualTo("Customers"));
                Assert.That(result.Diagnostics[1].PhysicalRow, Is.EqualTo(6));
                Assert.That(result.Diagnostics[1].PhysicalLine, Is.Null);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-024")]
        [Property("Scenario", "FR-024-SC02")]
        public void FR_024_SC02_RealXlsxConsistentTypedCrossFieldRuleAddsNoValidationErrors()
        {
            var importer = new XlsxImporter<Customer>(new XlsxWorksheetReaderAdapter(),
                values => new Customer {
                    Name = values["Name"],
                    Id = int.Parse(values["Id"], CultureInfo.InvariantCulture)
                }, customRules: new[] {
                    new RecordValidationRule<Customer>(null,
                        value => (value.Name == "Alice" && value.Id == 1) ||
                            (value.Name == "Bob" && value.Id == 2))
                });
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = importer.Import(stream, 4096, Schema(), "range-xlsx");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                Assert.That(result.AcceptedRecords[1].Name, Is.EqualTo("Bob"));
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-031")]
        [Property("Scenario", "FR-031-SC01")]
        public void FR_031_SC01_RealXlsxStopsAtConversionFailureAndExcludesLaterValidRecord()
        {
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = CreateImporter().Import(stream, 4096, Schema(),
                    "fr031-xlsx", null, null, true);
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Stopped));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(2));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(1));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                Assert.That(result.AcceptedRecords[0].Name, Is.EqualTo("Alice"));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.ConversionFailed));
                Assert.That(result.Diagnostics[0].Worksheet, Is.EqualTo("Customers"));
                Assert.That(result.Diagnostics[0].PhysicalRow, Is.EqualTo(4));
                Assert.That(stream.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "FR-031")]
        [Property("Scenario", "FR-031-SC02")]
        public void FR_031_SC02_RealXlsxWithoutValidationFailureCompletesNormally()
        {
            var schema = new ImportSchema(new[] {
                new ExpectedColumn("Name", true, true)
            });
            var importer = new XlsxImporter<Customer>(new XlsxWorksheetReaderAdapter(),
                values => new Customer { Name = values["Name"] });
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = importer.Import(stream, 4096, schema,
                    "fr031-all-valid", null, null, true);
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(3));
                Assert.That(result.Diagnostics, Is.Empty);
            }
        }
    }
}
