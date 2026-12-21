using System;
using NUnit.Framework;
using RecordSift.Domain.Diagnostics;
using RecordSift.Domain.Results;
using RecordSift.Infrastructure.Reporting;

namespace RecordSift.Infrastructure.Reporting.Tests
{
    [TestFixture]
    [Category("Component")]
    public sealed class ReadableReportStatusTests
    {
        [TestCase(ImportStatus.Canceled, 1)]
        [TestCase(ImportStatus.Canceled, 2)]
        [TestCase(ImportStatus.Stopped, 2)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-037")]
        public void PartialOutcomesPreserveStatusCountsAndRecordDiagnosticOrder(
            ImportStatus status, int errorCount)
        {
            var errors = errorCount == 1
                ? new[] { ImportDiagnostic.ForRecord(2, null, DiagnosticCodes.ConversionFailed) }
                : new[] {
                    ImportDiagnostic.ForRecord(2, null, DiagnosticCodes.ConversionFailed),
                    ImportDiagnostic.ForRecord(2, "Id", DiagnosticCodes.ValidationFailed)
                };
            var outcome = status == ImportStatus.Canceled
                ? ImportResult.Canceled(2, errors) : ImportResult.Stopped(2, errors);
            var result = new TypedImportResult<string>("source", outcome,
                new[] { "private-record" }, "private-message");
            var text = new ReadableImportResultFormatterAdapter().Format(result);

            string label = status == ImportStatus.Canceled ? "canceled" : "stopped";
            string count = errorCount == 1 ? "1 error." : "2 errors.";
            Assert.That(text, Does.StartWith("Import " + label +
                ": 2 processed, 1 accepted, 1 rejected, " + count));
            Assert.That(text, Does.Contain("Record 2: [" + DiagnosticCodes.ConversionFailed + "]"));
            if (errorCount == 2)
            {
                Assert.That(text, Does.Contain("Record 2, field Id: [" +
                    DiagnosticCodes.ValidationFailed + "]"));
                Assert.That(text.IndexOf(DiagnosticCodes.ConversionFailed, StringComparison.Ordinal),
                    Is.LessThan(text.IndexOf(DiagnosticCodes.ValidationFailed, StringComparison.Ordinal)));
            }
            Assert.That(text, Does.Not.Contain("private-record"));
            Assert.That(text, Does.Not.Contain("private-message"));
        }

        [TestCase(false)]
        [TestCase(true)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "FR-037")]
        public void SourceFailuresReportFieldMetadataAndCorrectPlurality(bool multiple)
        {
            var fieldError = ImportDiagnostic.ForSource("Id", DiagnosticCodes.RequiredHeaderMissing);
            var errors = multiple
                ? new[] { fieldError, ImportDiagnostic.ForSource(null, DiagnosticCodes.MalformedSource) }
                : new[] { fieldError };
            var result = new TypedImportResult<string>("source", ImportResult.Failed(0, errors),
                new string[0], "private-message");
            var text = new ReadableImportResultFormatterAdapter().Format(result);

            Assert.That(text, Does.StartWith("Import failed: 0 processed, 0 accepted, 0 rejected, " +
                (multiple ? "2 errors." : "1 error.")));
            Assert.That(text, Does.Contain("Source, field Id: [" + fieldError.Code + "] " + fieldError.Message));
            if (multiple)
            {
                Assert.That(text, Does.Contain("Source: [" + DiagnosticCodes.MalformedSource + "]"));
                Assert.That(text.IndexOf(fieldError.Code, StringComparison.Ordinal),
                    Is.LessThan(text.IndexOf(DiagnosticCodes.MalformedSource, StringComparison.Ordinal)));
            }
            Assert.That(text, Does.Not.Contain("private-message"));
        }
    }
}
