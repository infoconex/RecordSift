using NUnit.Framework;
using RecordSift.Infrastructure.Xlsx;

namespace RecordSift.Infrastructure.Xlsx.Tests
{
    [TestFixture]
    [Category("Unit")]
    public sealed class XlsxCellAccountingTests
    {
        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void TryAddCells_AcceptsInt32BoundaryAndRejectsNextCell()
        {
            long totalCells = int.MaxValue - 1L;

            Assert.That(XlsxWorksheetReaderAdapter.TryAddCells(ref totalCells, 2, 1073741824, 2), Is.True);
            Assert.That(totalCells, Is.EqualTo(2147483648L));
            Assert.That(XlsxWorksheetReaderAdapter.TryAddCells(ref totalCells, 1, 1073741824, 2), Is.False);
            Assert.That(totalCells, Is.EqualTo(2147483648L));
        }

        [Test]
        [Property("Verification", "Regression")]
        [Property("Requirement", "NFR-007")]
        public void TryAddCells_AcceptsMaximumConfiguredBudgetWithoutOverflow()
        {
            long maximumCells = (long)int.MaxValue * int.MaxValue;
            long totalCells = maximumCells - 1;

            Assert.That(XlsxWorksheetReaderAdapter.TryAddCells(ref totalCells, 1, int.MaxValue, int.MaxValue), Is.True);
            Assert.That(totalCells, Is.EqualTo(maximumCells));
            Assert.That(XlsxWorksheetReaderAdapter.TryAddCells(ref totalCells, 1, int.MaxValue, int.MaxValue), Is.False);
            Assert.That(totalCells, Is.EqualTo(maximumCells));
        }
    }
}
