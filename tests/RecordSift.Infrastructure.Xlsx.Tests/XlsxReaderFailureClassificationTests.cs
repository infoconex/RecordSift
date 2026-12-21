using System;
using System.IO;
using NUnit.Framework;
using RecordSift.Domain.Diagnostics;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Infrastructure.Xlsx.Tests
{
    [TestFixture]
    [Category("Integration")]
    public sealed class XlsxReaderFailureClassificationTests
    {
        [TestCase(typeof(IOException), true)]
        [TestCase(typeof(UnauthorizedAccessException), true)]
        [TestCase(typeof(InvalidOperationException), false)]
        [TestCase(typeof(InvalidDataException), false)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-006")]
        public void PartialSourceFailuresAreSanitizedAndLeaveTheStreamOpen(
            Type exceptionType, bool unreadable)
        {
            var error = (Exception)Activator.CreateInstance(exceptionType, "SYNTHETIC_TEST_SECRET");
            using (var source = new FailingSource(error))
            {
                var result = new XlsxWorksheetReaderAdapter().Read(source, 1024, 10, 10, 100);
                Assert.That(result.IsSuccessful, Is.False);
                Assert.That(result.Error.Code, Is.EqualTo(unreadable
                    ? DiagnosticCodes.SourceUnreadable : DiagnosticCodes.MalformedSource));
                Assert.That(result.Error.Message, Does.Not.Contain("SYNTHETIC_TEST_SECRET"));
                Assert.That(result.Records, Is.Empty);
                Assert.That(result.Worksheet, Is.Null);
                Assert.That(source.CanRead, Is.True);
            }
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-006")]
        public void FatalSourceFailureIsNotClassifiedAsMalformedInput()
        {
            var error = new OutOfMemoryException("Synthetic failure");
            using (var source = new FailingSource(error))
            {
                var actual = Assert.Throws<OutOfMemoryException>(() =>
                    new XlsxWorksheetReaderAdapter().Read(source, 1024, 10, 10, 100));
                Assert.That(actual, Is.SameAs(error));
                Assert.That(source.CanRead, Is.True);
            }
        }

        private sealed class FailingSource : MemoryStream
        {
            private readonly Exception _error;
            private bool _read;

            internal FailingSource(Exception error) : base(new byte[] { 1, 2, 3 })
            {
                _error = error;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_read)
                    throw _error;
                _read = true;
                return base.Read(buffer, offset, Math.Min(count, 1));
            }
        }
    }
}
