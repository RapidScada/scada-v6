using Scada.Data.Models;
using Scada.Server.Modules.ModArcIotDb.Logic;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbWriteQueueTests
    {
        private sealed class FakeClient : IIotDbClient
        {
            public IotDbTimestampPrecision TimestampPrecision { get; set; } =
                IotDbTimestampPrecision.Millisecond;

            public ManualResetEventSlim Written { get; } = new(false);

            public List<IotDbTabletRequest> Tablets { get; } = [];

            public void DetectTimestampPrecision()
            {
            }

            public IotDbQueryResult Query(string database, string sql, int? rowLimit = null)
            {
                return IotDbQueryResult.Empty;
            }

            public void NonQuery(string database, string sql)
            {
            }

            public void InsertTablet(IotDbTabletRequest tablet)
            {
                lock (Tablets)
                {
                    Tablets.Add(tablet);
                }

                Written.Set();
            }

            public void Dispose()
            {
                Written.Dispose();
            }
        }

        [TestMethod]
        public void WritesQueuedItemsAsBatch()
        {
            FakeClient client = new();
            IotDbWriteQueue queue = new(client, "scada", "Archive", 2, 10, 100, null, null);

            try
            {
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                int added = queue.Enqueue(
                new List<IotDbWriteItem>
                {
                    new IotDbWriteItem(timestamp, 1, new CnlData(1.5, 0), false),
                    new IotDbWriteItem(timestamp, 2, new CnlData(2.5, 1), false)
                }, out int lost);

                Assert.AreEqual(2, added);
                Assert.AreEqual(0, lost);
                Assert.IsTrue(client.Written.Wait(5000), "A tablet was not written in time.");

                lock (client.Tablets)
                {
                    Assert.AreEqual(1, client.Tablets.Count);
                    Assert.AreEqual(2, client.Tablets[0].Timestamps.Length);
                    Assert.AreEqual("scada", client.Tablets[0].Database);
                }

                Assert.AreNotEqual(DateTime.MinValue, queue.LastCommitTime);
            }
            finally
            {
                queue.Close(5);
                client.Dispose();
            }
        }
    }
}
