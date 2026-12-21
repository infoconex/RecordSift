using System;
using System.IO;
using NUnit.Framework;
using RecordSift.Infrastructure.Csv;

namespace RecordSift.Infrastructure.Csv.Tests
{
    [TestFixture]
    [Category("Unit")]
    public sealed class CharacterLimitedTextReaderTests
    {
        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void ExactBudgetAllowsEndOfStreamAndDoesNotDisposeCallerReader()
        {
            using (var source = new StringReader("abc"))
            {
                using (var reader = new CharacterLimitedTextReader(source, 3))
                {
                    Assert.That(reader.Read(), Is.EqualTo((int)'a'));
                    var buffer = new char[4];
                    Assert.That(reader.Read(buffer, 0, buffer.Length), Is.EqualTo(2));
                    Assert.That(new string(buffer, 0, 2), Is.EqualTo("bc"));
                    Assert.That(reader.Read(), Is.EqualTo(-1));
                    Assert.That(reader.Read(buffer, 0, buffer.Length), Is.EqualTo(0));
                }

                Assert.That(source.Read(), Is.EqualTo(-1));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void OneExtraCharacterIsRejectedByBothReadPaths(bool bulk)
        {
            using (var source = new StringReader("abcd"))
            using (var reader = new CharacterLimitedTextReader(source, 3))
            {
                var buffer = new char[4];
                Assert.That(reader.Read(buffer, 0, 3), Is.EqualTo(3));
                if (bulk)
                    Assert.Throws<CharacterLimitExceededException>(() => reader.Read(buffer, 0, 1));
                else
                    Assert.Throws<CharacterLimitExceededException>(() => reader.Read());
            }
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void ZeroCountReadDoesNotConsumeTheSource()
        {
            using (var source = new StringReader("x"))
            using (var reader = new CharacterLimitedTextReader(source, 1))
            {
                Assert.That(reader.Read(new char[1], 0, 0), Is.EqualTo(0));
                Assert.That(reader.Read(), Is.EqualTo((int)'x'));
            }
        }
    }
}
