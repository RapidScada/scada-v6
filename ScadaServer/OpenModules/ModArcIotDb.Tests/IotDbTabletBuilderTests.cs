using Scada.Data.Models;
using Scada.Server.Modules.ModArcIotDb.Logic;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbTabletBuilderTests
    {
        [TestMethod]
        public void EmptyItemsReturnNull()
        {
            Assert.IsNull(IotDbTabletBuilder.Build("scada", "Archive", Array.Empty<IotDbWriteItem>(),
                IotDbTimestampPrecision.Millisecond));
        }

        [TestMethod]
        public void BuildSortedAndDeduplicatedTablet()
        {
            DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            DateTime nextTimestamp = timestamp.AddSeconds(1);
            List<IotDbWriteItem> items =
            [
                new IotDbWriteItem(nextTimestamp, 2, new CnlData(2.5, 1), false),
                new IotDbWriteItem(timestamp, 1, new CnlData(1.5, 0), false),
                new IotDbWriteItem(timestamp, 0, CnlData.Empty, true),
                new IotDbWriteItem(timestamp, 1, new CnlData(1.6, 2), false)
            ];

            IotDbTabletRequest tablet = IotDbTabletBuilder.Build(
                "scada", "Archive", items, IotDbTimestampPrecision.Millisecond);

            Assert.IsNotNull(tablet);
            Assert.AreEqual("scada", tablet.Database);
            Assert.AreEqual("scada_arc_iotdb", tablet.Table);
            CollectionAssert.AreEqual(new[]
            {
                "archive_code", "cnl_num", "val", "stat", "avail"
            }, tablet.ColumnNames);
            CollectionAssert.AreEqual(new[]
            {
                "TAG", "TAG", "FIELD", "FIELD", "FIELD"
            }, tablet.ColumnCategories);
            CollectionAssert.AreEqual(new[]
            {
                "STRING", "STRING", "DOUBLE", "INT32", "BOOLEAN"
            }, tablet.DataTypes);

            long time = IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Millisecond);
            long nextTime = IotDbTime.ToIotDbTime(nextTimestamp, IotDbTimestampPrecision.Millisecond);
            CollectionAssert.AreEqual(new[] { time, time, nextTime }, tablet.Timestamps);
            Assert.AreEqual(3, tablet.Values.Length);

            object[] availability = tablet.Values[0];
            Assert.AreEqual("Archive", availability[0]);
            Assert.AreEqual("-1", availability[1]);
            Assert.IsNull(availability[2]);
            Assert.IsNull(availability[3]);
            Assert.AreEqual(true, availability[4]);

            object[] data = tablet.Values[1];
            Assert.AreEqual("Archive", data[0]);
            Assert.AreEqual("1", data[1]);
            Assert.AreEqual(1.6, data[2]);
            Assert.AreEqual(2, data[3]);
            Assert.IsNull(data[4]);

            object[] nextData = tablet.Values[2];
            Assert.AreEqual("2", nextData[1]);
            Assert.AreEqual(2.5, nextData[2]);
            Assert.AreEqual(1, nextData[3]);
        }

        [TestMethod]
        public void BuildWithMicrosecondPrecision()
        {
            DateTime timestamp = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(1234560);
            IotDbTabletRequest tablet = IotDbTabletBuilder.Build(
                "scada", "Archive",
                new List<IotDbWriteItem> { new(timestamp, 1, new CnlData(1.0, 0), false) },
                IotDbTimestampPrecision.Microsecond);

            Assert.AreEqual(IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Microsecond),
                tablet.Timestamps[0]);
        }
    }
}
