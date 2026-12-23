using Scada.Server.Modules.ModArcIotDb.Logic;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbTimeTests
    {
        [TestMethod]
        public void KnownEpochValues()
        {
            DateTime timestamp = new(1970, 1, 1, 0, 0, 1, DateTimeKind.Utc);

            Assert.AreEqual(1000L, IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Millisecond));
            Assert.AreEqual(1000000L, IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Microsecond));
            Assert.AreEqual(1000000000L, IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Nanosecond));
        }

        [TestMethod]
        public void RoundTripForEachPrecision()
        {
            DateTime timestamp = new DateTime(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc)
                .AddTicks(910);

            DateTime msTimestamp = IotDbTime.FromIotDbTime(
                IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Millisecond),
                IotDbTimestampPrecision.Millisecond);
            DateTime usTimestamp = IotDbTime.FromIotDbTime(
                IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Microsecond),
                IotDbTimestampPrecision.Microsecond);
            DateTime nsTimestamp = IotDbTime.FromIotDbTime(
                IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Nanosecond),
                IotDbTimestampPrecision.Nanosecond);

            Assert.AreEqual(new DateTime(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc), msTimestamp);
            Assert.AreEqual(timestamp.Date.AddHours(3).AddMinutes(4).AddSeconds(5).AddMilliseconds(678).AddTicks(910), usTimestamp);
            Assert.AreEqual(timestamp, nsTimestamp);
        }

        [TestMethod]
        public void NanosecondPrecisionUsesHundredNanosecondTicks()
        {
            DateTime timestamp = DateTime.UnixEpoch.AddTicks(1);

            Assert.AreEqual(100L, IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Nanosecond));
            Assert.AreEqual(DateTime.UnixEpoch.AddTicks(1),
                IotDbTime.FromIotDbTime(100L, IotDbTimestampPrecision.Nanosecond));
        }

        [TestMethod]
        public void FloorAndCeilBounds()
        {
            DateTime timestamp = new DateTime(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc)
                .AddTicks(910);
            DateTime floor = IotDbTime.FromIotDbTime(
                IotDbTime.FloorToUnit(timestamp, IotDbTimestampPrecision.Millisecond),
                IotDbTimestampPrecision.Millisecond);
            DateTime ceil = IotDbTime.FromIotDbTime(
                IotDbTime.CeilToUnit(timestamp, IotDbTimestampPrecision.Millisecond),
                IotDbTimestampPrecision.Millisecond);

            Assert.IsTrue(floor <= timestamp);
            Assert.IsTrue(ceil >= timestamp);
            Assert.AreEqual(TimeSpan.FromMilliseconds(1), ceil - floor);
        }

        [TestMethod]
        public void UnspecifiedKindIsTreatedAsUtc()
        {
            DateTime utc = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
            DateTime unspecified = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Unspecified);

            Assert.AreEqual(IotDbTime.ToIotDbTime(utc, IotDbTimestampPrecision.Millisecond),
                IotDbTime.ToIotDbTime(unspecified, IotDbTimestampPrecision.Millisecond));
        }
    }
}
