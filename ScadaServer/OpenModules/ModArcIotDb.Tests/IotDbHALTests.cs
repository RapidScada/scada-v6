using Scada.Config;
using Scada.Data.Models;
using Scada.Log;
using Scada.Server.Archives;
using Scada.Server.Config;
using Scada.Server.Modules.ModArcIotDb.Config;
using Scada.Server.Modules.ModArcIotDb.Logic;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbHALTests
    {
        private sealed class FakeContext : IArchiveContext
        {
            public InstanceConfig InstanceConfig => null;

            public ServerConfig AppConfig { get; } = new();

            public ServerDirs AppDirs => null;

            public ILog Log => null;

            public ConfigDatabase ConfigDatabase => null;

            public IDictionary<string, object> SharedData => null;
        }

        private sealed class FakeClient : IIotDbClient
        {
            public IotDbTimestampPrecision TimestampPrecision { get; set; } =
                IotDbTimestampPrecision.Millisecond;

            public Func<string, IotDbQueryResult> QueryFunc { get; set; }

            public bool ThrowRowLimitOnce { get; set; }

            public bool BlockFirstWrite { get; set; }

            public ManualResetEventSlim WriteEntered { get; } = new(false);

            public ManualResetEventSlim ReleaseWrite { get; } = new(false);

            public ManualResetEventSlim Written { get; } = new(false);

            public List<string> Queries { get; } = [];

            public List<string> NonQueries { get; } = [];

            public List<IotDbTabletRequest> Tablets { get; } = [];

            public void DetectTimestampPrecision()
            {
            }

            public IotDbQueryResult Query(string database, string sql, int? rowLimit = null)
            {
                Queries.Add(sql);

                if (ThrowRowLimitOnce)
                {
                    ThrowRowLimitOnce = false;
                    throw new IotDbException(708, "Dataset row size exceeded the given max row size.");
                }

                return QueryFunc?.Invoke(sql) ?? IotDbQueryResult.Empty;
            }

            public void NonQuery(string database, string sql)
            {
                NonQueries.Add(sql);
            }

            public void InsertTablet(IotDbTabletRequest tablet, CancellationToken cancellationToken = default)
            {
                if (BlockFirstWrite)
                {
                    BlockFirstWrite = false;
                    WriteEntered.Set();
                    ReleaseWrite.Wait();
                }

                lock (Tablets)
                {
                    Tablets.Add(tablet);
                }

                Written.Set();
            }

            public void Dispose()
            {
            }
        }

        private sealed class FakeCurrentData : ICurrentData
        {
            public DateTime Timestamp { get; set; }

            public CnlData[] CnlData { get; set; } = [];

            public CnlData[] PrevCnlData { get; set; } = [];

            public DateTime[] Timestamps { get; set; } = [];

            public DateTime[] PrevTimestamps { get; set; } = [];

            public int GetCnlIndex(int cnlNum)
            {
                return cnlNum switch
                {
                    1 => 0,
                    2 => 1,
                    _ => -1
                };
            }
        }

        private static IotDbHAL CreateHal(FakeClient client, bool readOnly, bool writeOnChange = false,
            bool writeWithPeriod = false, int batchSize = 10, int flushInterval = 100000,
            int queueCapacity = 0)
        {
            ModuleConfig moduleConfig = new();
            moduleConfig.Connections["conn"] = new ConnectionOptions
            {
                Name = "conn",
                Url = "http://localhost:18080",
                Username = "root",
                Password = "root",
                Database = "scada"
            };

            ArchiveConfig archiveConfig = new()
            {
                Active = true,
                Code = "Archive",
                Name = "Archive",
                Kind = ArchiveKind.Historical,
                Module = ModuleUtils.ModuleCode
            };
            archiveConfig.CustomOptions["Connection"] = "conn";
            archiveConfig.CustomOptions["ReadOnly"] = readOnly ? "true" : "false";
            archiveConfig.CustomOptions["BatchSize"] = batchSize.ToString();
            archiveConfig.CustomOptions["FlushInterval"] = flushInterval.ToString();
            archiveConfig.CustomOptions["IsPeriodic"] = "false";
            archiveConfig.CustomOptions["WriteWithPeriod"] = writeWithPeriod ? "true" : "false";
            archiveConfig.CustomOptions["WriteOnChange"] = writeOnChange ? "true" : "false";

            IotDbHAL hal = new(new FakeContext(), archiveConfig, [1, 2], moduleConfig, _ => client,
                queueCapacity);
            hal.MakeReady();
            hal.IsReady = true;
            return hal;
        }

        private static IotDbQueryResult QueryResult(string[] columns, string[] types, params object[][] rows)
        {
            return new IotDbQueryResult(columns, types, rows.ToList());
        }

        [TestMethod]
        public void ReadTrendFiltersOutOfRangeRows()
        {
            DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            FakeClient client = new()
            {
                QueryFunc = _ => QueryResult(
                    ["time", "val", "stat"],
                    ["TIMESTAMP", "DOUBLE", "INT32"],
                    Row(TimeValue(timestamp.AddSeconds(-1)), 1.0, 0),
                    Row(TimeValue(timestamp), 2.0, 1),
                    Row(TimeValue(timestamp.AddSeconds(5)), 3.0, 2),
                    Row(TimeValue(timestamp.AddSeconds(10)), 4.0, 3))
            };

            IotDbHAL hal = CreateHal(client, true);

            try
            {
                Trend trend = hal.GetTrend(new TimeRange(timestamp, timestamp.AddSeconds(10), false), 1);

                Assert.AreEqual(2, trend.Points.Count);
                Assert.AreEqual(timestamp, trend.Points[0].Timestamp);
                Assert.AreEqual(2.0, trend.Points[0].Val);
                Assert.AreEqual(timestamp.AddSeconds(5), trend.Points[1].Timestamp);
                StringAssert.Contains(client.Queries[0], "cnl_num = '1'");
            }
            finally
            {
                hal.Close();
            }
        }

        [TestMethod]
        public void ReadTimestampsSliceAndPoint()
        {
            DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            FakeClient client = new()
            {
                QueryFunc = sql =>
                {
                    if (sql.Contains("SELECT time FROM"))
                    {
                        return QueryResult(
                            ["time"],
                            ["TIMESTAMP"],
                            Row(TimeValue(timestamp)),
                            Row(TimeValue(timestamp.AddSeconds(1))));
                    }

                    if (sql.Contains("cnl_num IN"))
                    {
                        return QueryResult(
                            ["time", "cnl_num", "val", "stat"],
                            ["TIMESTAMP", "STRING", "DOUBLE", "INT32"],
                            Row(TimeValue(timestamp), "1", 1.5, 0));
                    }

                    return QueryResult(
                        ["time", "val", "stat"],
                        ["TIMESTAMP", "DOUBLE", "INT32"],
                        Row(TimeValue(timestamp), 1.5, 0));
                }
            };

            IotDbHAL hal = CreateHal(client, true);

            try
            {
                List<DateTime> timestamps = hal.GetTimestamps(
                    new TimeRange(timestamp, timestamp.AddSeconds(10), false));
                Slice slice = hal.GetSlice(timestamp, [1, 2]);
                CnlData cnlData = hal.GetCnlData(timestamp, 1);

                CollectionAssert.AreEqual(
                    new[] { timestamp, timestamp.AddSeconds(1) }, timestamps);
                Assert.AreEqual(1.5, slice.CnlData[0].Val);
                Assert.AreEqual(CnlData.Empty, slice.CnlData[1]);
                Assert.AreEqual(1.5, cnlData.Val);
                StringAssert.Contains(client.Queries[0], "cnl_num = '-1'");
            }
            finally
            {
                hal.Close();
            }
        }

        [TestMethod]
        public void QueryReducesPageSizeAfterRowLimitError()
        {
            DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            FakeClient client = new()
            {
                ThrowRowLimitOnce = true,
                QueryFunc = _ => QueryResult(
                    ["time", "val", "stat"],
                    ["TIMESTAMP", "DOUBLE", "INT32"],
                    Row(TimeValue(timestamp), 1.0, 0))
            };

            IotDbHAL hal = CreateHal(client, true);

            try
            {
                Trend trend = hal.GetTrend(new TimeRange(timestamp, timestamp.AddSeconds(1), false), 1);

                Assert.AreEqual(1, trend.Points.Count);
                Assert.AreEqual(2, client.Queries.Count);
                StringAssert.Contains(client.Queries[0], "LIMIT 10000");
                StringAssert.Contains(client.Queries[1], "LIMIT 5000");
            }
            finally
            {
                hal.Close();
            }
        }

        [TestMethod]
        public void UpdateWritesDataAndAvailabilityToQueue()
        {
            FakeClient client = new();
            IotDbHAL hal = CreateHal(client, false);

            try
            {
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                UpdateContext updateContext = new(timestamp, 0);
                hal.BeginUpdate(updateContext);
                hal.UpdateData(updateContext, 1, new CnlData(1.5, 0));
                hal.EndUpdate(updateContext);
                hal.Close();

                Assert.AreEqual(1, updateContext.UpdatedCount);
                Assert.AreEqual(1, client.Tablets.Count);
                Assert.AreEqual(2, client.Tablets[0].Timestamps.Length);
                Assert.AreEqual(2, client.NonQueries.Count);
            }
            finally
            {
                if (hal != null)
                    hal.Close();
            }
        }

        [TestMethod]
        public void CloseWaitsForActiveUpdate()
        {
            FakeClient client = new();
            IotDbHAL hal = CreateHal(client, false);

            try
            {
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                UpdateContext updateContext = new(timestamp, 0);
                hal.BeginUpdate(updateContext);

                using ManualResetEventSlim closeStarted = new(false);
                Task closeTask = Task.Run(() =>
                {
                    closeStarted.Set();
                    hal.Close();
                });

                Assert.IsTrue(closeStarted.Wait(2000));
                Assert.IsFalse(closeTask.Wait(200), "Close should wait for the active update.");

                hal.EndUpdate(updateContext);
                Assert.IsTrue(closeTask.Wait(5000), "Close did not finish after the update ended.");
            }
            finally
            {
                hal.Close();
            }
        }

        [TestMethod]
        public void WriteOnChangeQueuesOnlyChangedChannels()
        {
            FakeClient client = new();
            IotDbHAL hal = CreateHal(client, false, true);

            try
            {
                DateTime timestamp = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                FakeCurrentData curData = new()
                {
                    Timestamp = timestamp,
                    CnlData = [new CnlData(1.0, 0), new CnlData(2.0, 0)]
                };

                hal.ProcessData(curData);
                curData.Timestamp = timestamp.AddSeconds(1);
                curData.CnlData = [new CnlData(1.5, 0), new CnlData(2.0, 0)];
                hal.ProcessData(curData);
                hal.Close();

                Assert.AreEqual(1, client.Tablets.Count);
                Assert.AreEqual(2, client.Tablets[0].Timestamps.Length);
                Assert.AreEqual("-1", client.Tablets[0].Values[0][1]);
                Assert.AreEqual("1", client.Tablets[0].Values[1][1]);
                Assert.AreEqual(1.5, client.Tablets[0].Values[1][2]);
            }
            finally
            {
                hal.Close();
            }
        }

        [TestMethod]
        public void PeriodicWriteRetriesRejectedSamplesOnChange()
        {
            FakeClient client = new()
            {
                BlockFirstWrite = true
            };
            IotDbHAL hal = CreateHal(client, false, writeOnChange: true, writeWithPeriod: true,
                batchSize: 1, flushInterval: 0, queueCapacity: 1);

            try
            {
                DateTime timestamp = DateTime.UtcNow.AddDays(1);
                FakeCurrentData curData = new()
                {
                    Timestamp = timestamp,
                    CnlData = [new CnlData(1.5, 0), new CnlData(2.5, 0)]
                };

                hal.ProcessData(curData);
                Assert.IsTrue(client.WriteEntered.Wait(5000), "The periodic write did not start.");

                client.ReleaseWrite.Set();
                Assert.IsTrue(WaitForQueueEmpty(hal, 5000),
                    $"The periodic flag was not written. Status: {hal.StatusText}");

                hal.ProcessData(curData);
                hal.Close();

                Assert.IsTrue(client.Tablets.Any(tablet => tablet.Values.Any(row =>
                    row[1] is string cnlNum && cnlNum == "1" &&
                    row[2] is double val && val == 1.5)));
            }
            finally
            {
                client.ReleaseWrite.Set();
                hal.Close();
            }
        }

        private static bool WaitForQueueEmpty(IotDbHAL hal, int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                if (hal.StatusText.Contains("queue 0 of", StringComparison.Ordinal))
                    return true;

                Thread.Sleep(10);
            }

            return hal.StatusText.Contains("queue 0 of", StringComparison.Ordinal);
        }

        private static object[] Row(params object[] values)
        {
            return values;
        }

        private static long TimeValue(DateTime timestamp)
        {
            return IotDbTime.ToIotDbTime(timestamp, IotDbTimestampPrecision.Millisecond);
        }
    }
}
