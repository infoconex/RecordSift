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
    public sealed class XlsxResourceLimitTests : XlsxImporterTestSupport
    {
        [Test]
        [Property("Requirement", "FR-002")]
        public void ExceedingConfiguredWorkbookByteBudgetFailsWithoutPartialResults()
        {
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = CreateImporter().Import(stream, 64, Schema(), "bounded");
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                Assert.That(result.AcceptedRecords, Is.Empty);
                Assert.That(stream.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Requirement", "FR-002")]
        public void ExceedingConfiguredPhysicalRowBudgetFailsAtomically()
        {
            using (var stream = new MemoryStream(Convert.FromBase64String(ValidWorkbook)))
            {
                var result = CreateImporter().Import(stream, 4096, Schema(), "bounded",
                    new RecordSift.Application.Ports.Xlsx.XlsxReadLimits(3, 16, 1024));
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                Assert.That(result.Diagnostics[0].Code, Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                Assert.That(result.AcceptedRecords, Is.Empty);
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-007")]
        [Property("Scenario", "NFR-007-SC01")]
        public void NFR_007_SC01_XlsxByteColumnAndCellLimitsFailWithoutPartialRows()
        {
            var data = Convert.FromBase64String(ValidWorkbook);
            var limits = new[] {
                new { Bytes = data.Length - 1, Limits = new XlsxReadLimits(10, 2, 32767) },
                new { Bytes = data.Length, Limits = new XlsxReadLimits(10, 1, 32767) },
                new { Bytes = data.Length, Limits = new XlsxReadLimits(10, 2, 1) }
            };
            foreach (var configuration in limits)
            {
                using (var source = new MemoryStream(data))
                {
                    var result = CreateImporter().Import(source, configuration.Bytes,
                        Schema(), "bounded-xlsx", configuration.Limits);
                    Assert.That(result.Status, Is.EqualTo(ImportStatus.Failed));
                    Assert.That(result.Summary.ProcessedCount, Is.Zero);
                    Assert.That(result.Summary.AcceptedCount, Is.Zero);
                    Assert.That(result.Summary.RejectedCount, Is.Zero);
                    Assert.That(result.AcceptedRecords, Is.Empty);
                    Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
                    Assert.That(result.Diagnostics[0].Scope, Is.EqualTo(DiagnosticScope.Source));
                    Assert.That(result.Diagnostics[0].Code,
                        Is.EqualTo(DiagnosticCodes.SourceLimitExceeded));
                    Assert.That(source.CanRead, Is.True);
                }
            }
        }

        [Test]
        [Property("Verification", "Acceptance")]
        [Property("Requirement", "NFR-007")]
        [Property("Scenario", "NFR-007-SC02")]
        public void NFR_007_SC02_XlsxAcceptsExactCompressedByteAndColumnLimits()
        {
            var data = Convert.FromBase64String(ValidWorkbook);
            using (var source = new MemoryStream(data))
            {
                var result = CreateImporter().Import(source, data.Length,
                    Schema(), "exact-limit", new XlsxReadLimits(10, 2, 32767));
                Assert.That(result.Status, Is.EqualTo(ImportStatus.Completed));
                Assert.That(result.Summary.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Summary.AcceptedCount, Is.EqualTo(2));
                Assert.That(result.Summary.RejectedCount, Is.EqualTo(1));
                Assert.That(result.Diagnostics[0].Code,
                    Is.EqualTo(DiagnosticCodes.ConversionFailed));
                Assert.That(source.CanRead, Is.True);
            }
        }
    }
}
