using Scada.Data.Models;
using Scada.Server.Modules.ModArcIotDb.Logic;
using System.Diagnostics;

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

            public ManualResetEventSlim WriteEntered { get; } = new(false);

            public ManualResetEventSlim ReleaseWrite { get; } = new(false);

            public bool BlockFirstWrite { get; set; }

            public bool FailWrites { get; set; }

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

            public void InsertTablet(IotDbTabletRequest tablet, CancellationToken cancellationToken = default)
            {
                if (BlockFirstWrite)
                {
                    BlockFirstWrite = false;
                    WriteEntered.Set();
                    ReleaseWrite.Wait();
                }

                if (FailWrites)
                    throw new InvalidOperationException("Simulated write failure.");

                lock (Tablets)
                {
                    Tablets.Add(tablet);
                }

                Written.Set();
            }

            public void Dispose()
            {
                Written.Dispose();
                WriteEntered.Dispose();
                ReleaseWrite.Dispose();
            }
        }

        private static IotDbWriteItem CreateItem(DateTime timestamp, int cnlNum)
        {
            return new IotDbWriteItem(timestamp, cnlNum, new CnlData(cnlNum, 0), false);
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

        [TestMethod]
        public void QueueCapacityIsNotExceededWhileWriteIsInFlight()
        {
            FakeClient client = new()
            {
                BlockFirstWrite = true,
                FailWrites = true
            };
            IotDbWriteQueue queue = new(client, "scada", "Archive", 10, 0, 1000, null, null);

            try
            {
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

                for (int i = 0; i < 10; i++)
                    queue.Enqueue(CreateItem(timestamp, i));

                Assert.IsTrue(client.WriteEntered.Wait(5000), "The write did not start in time.");

                int accepted = 0;

                for (int i = 0; i < 1000; i++)
                {
                    if (queue.Enqueue(CreateItem(timestamp, i)))
                        accepted++;
                }

                Assert.AreEqual(990, accepted);
                Assert.AreEqual(1000, queue.Count);
            }
            finally
            {
                client.ReleaseWrite.Set();
                queue.Close(5);
                client.Dispose();
            }
        }

        [TestMethod]
        public void CloseReturnsFalseWhenWriteThreadDoesNotStop()
        {
            FakeClient client = new()
            {
                BlockFirstWrite = true,
                FailWrites = true
            };
            IotDbWriteQueue queue = new(client, "scada", "Archive", 1, 0, 1000, null, null);

            try
            {
                queue.Enqueue(CreateItem(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), 1));
                Assert.IsTrue(client.WriteEntered.Wait(5000), "The write did not start in time.");

                Stopwatch stopwatch = Stopwatch.StartNew();
                bool stopped = queue.Close(0);
                stopwatch.Stop();

                Assert.IsFalse(stopped);
                Assert.IsTrue(stopwatch.ElapsedMilliseconds < 2000);

                client.ReleaseWrite.Set();
                Assert.IsTrue(queue.Close(5));
            }
            finally
            {
                client.ReleaseWrite.Set();
                queue.Close(5);
                client.Dispose();
            }
        }

        [TestMethod]
        public void EnqueueAfterCloseIsRejected()
        {
            FakeClient client = new();
            IotDbWriteQueue queue = new(client, "scada", "Archive", 10, 0, 1000, null, null);

            try
            {
                Assert.IsTrue(queue.Close(5));
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                int skippedBefore = queue.Stats.SkippedItems;

                Assert.IsFalse(queue.Enqueue(CreateItem(timestamp, 1)));
                Assert.AreEqual(skippedBefore + 1, queue.Stats.SkippedItems);

                int added = queue.Enqueue(
                new List<IotDbWriteItem>
                {
                    CreateItem(timestamp, 1),
                    CreateItem(timestamp, 2)
                }, out int lost);

                Assert.AreEqual(0, added);
                Assert.AreEqual(2, lost);
                Assert.AreEqual(skippedBefore + 3, queue.Stats.SkippedItems);
                Assert.AreEqual(0, queue.Count);
            }
            finally
            {
                queue.Close(5);
                client.Dispose();
            }
        }
    }
}
