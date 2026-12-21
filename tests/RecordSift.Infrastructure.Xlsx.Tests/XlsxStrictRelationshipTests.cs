using System;
using System.IO;
using NUnit.Framework;
using RecordSift.Domain.Diagnostics;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Infrastructure.Xlsx.Tests
{
    [TestFixture]
    [Category("Integration")]
    public sealed class XlsxStrictRelationshipTests : XlsxImporterTestSupport
    {
        [TestCase("officeDocument")]
        [TestCase("worksheet")]
        [TestCase("styles")]
        [TestCase("sharedStrings")]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-008")]
        public void StrictBinarySpreadsheetPartsFailBeforeWorkbookParsing(string kind)
        {
            const string StrictNamespace =
                "http://purl.oclc.org/ooxml/officeDocument/relationships/";
            var bytes = WithSharedStrings("SYNTHETIC_TEST_SECRET", "part.bin",
                kind, StrictNamespace);
            using (var source = new MemoryStream(bytes))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(source, bytes.Length, 10, 10, 100);
                Assert.That(result.IsSuccessful, Is.False);
                Assert.That(result.Error.Code, Is.EqualTo(DiagnosticCodes.MalformedSource));
                Assert.That(result.Error.Message, Does.Not.Contain("SYNTHETIC_TEST_SECRET"));
                Assert.That(result.Records, Is.Empty);
                Assert.That(result.Worksheet, Is.Null);
                Assert.That(source.CanRead, Is.True);
            }
        }
    }
}
