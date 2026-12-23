// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada;
using Scada.Data.Models;
using Scada.Lang;
using Scada.Log;
using Scada.Server.Archives;
using Scada.Server.Config;
using Scada.Server.Lang;
using Scada.Server.Modules.ModArcIotDb.Config;
using System.Diagnostics;
using System.Globalization;
using static Scada.Server.Archives.ArchiveUtils;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Implements the historical data archive logic.
    /// <para>Реализует логику архива исторических данных.</para>
    /// </summary>
    internal class IotDbHAL : HistoricalArchiveLogic
    {
        private const int MinQueueSize = 10000;
        // Some IoTDB 2.0.x versions reject a query result whose row count equals the requested limit.
        private const int RowLimitHeadroom = 1;

        private readonly ModuleConfig moduleConfig; // the module configuration
        private readonly IotDbHAO options;          // the archive options
        private readonly ILog appLog;               // the application log
        private readonly ILog arcLog;               // the archive log
        private readonly Func<ConnectionOptions, IIotDbClient> clientFactory; // creates the REST client
        private readonly int queueCapacity;         // the write queue capacity override
        private readonly CnlDataEqualsDelegate cnlDataEqualsFunc; // compares channel data
        private readonly object readingLock;        // synchronizes reading from the archive
        private readonly object writingLock;        // synchronizes writing to the archive

        private ConnectionOptions connOptions;      // the database connection options
        private IIotDbClient client;                // accesses the IoTDB REST API
        private IotDbWriteQueue writeQueue;         // queues data points to write
        private DateTime nextWriteTime;             // the next time to write data to the archive
        private int[] cnlIndexes;                   // the channel mapping indexes
        private CnlData[] prevCnlData;              // the previous channel data
        private bool[] prevCnlDataValid;            // indicates whether the previous channel data is valid


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbHAL(IArchiveContext archiveContext, ArchiveConfig archiveConfig, int[] cnlNums,
            ModuleConfig moduleConfig)
            : this(archiveContext, archiveConfig, cnlNums, moduleConfig, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the class with the specified client factory.
        /// </summary>
        internal IotDbHAL(IArchiveContext archiveContext, ArchiveConfig archiveConfig, int[] cnlNums,
            ModuleConfig moduleConfig, Func<ConnectionOptions, IIotDbClient> clientFactory,
            int queueCapacity = 0)
            : base(archiveContext, archiveConfig, cnlNums)
        {
            this.moduleConfig = moduleConfig ?? throw new ArgumentNullException(nameof(moduleConfig));
            options = new IotDbHAO(archiveConfig.CustomOptions);
            appLog = archiveContext.Log;
            arcLog = options.LogEnabled ? CreateLog(ModuleUtils.ModuleCode) : null;
            this.clientFactory = clientFactory ??
                (conn => new IotDbRestClient(conn.Url, conn.Username, conn.Password));
            this.queueCapacity = Math.Max(queueCapacity, 0);
            cnlDataEqualsFunc = SelectCnlDataEquals();
            readingLock = new object();
            writingLock = new object();

            connOptions = null;
            client = null;
            writeQueue = null;
            nextWriteTime = DateTime.MinValue;
            cnlIndexes = null;
            prevCnlData = null;
            prevCnlDataValid = null;
        }


        /// <summary>
        /// Gets the archive options.
        /// </summary>
        protected override HistoricalArchiveOptions ArchiveOptions => options;

        /// <summary>
        /// Gets the current archive status as text.
        /// </summary>
        public override string StatusText =>
            GetStatusText(IsReady, writeQueue?.Stats, writeQueue?.Count);


        /// <summary>
        /// Logs the number of lost data points.
        /// </summary>
        private void LogLostPoints(int lostCount)
        {
            if (lostCount > 0)
            {
                string message = string.Format(ServerPhrases.PointsLost, lostCount);
                appLog?.WriteWarning(ServerPhrases.ArchiveMessage, Code, message);
                arcLog?.WriteWarning(message);
            }
        }

        /// <summary>
        /// Initializes the array that tracks valid previous channel data.
        /// </summary>
        private void InitPrevCnlDataValid()
        {
            prevCnlDataValid = new bool[CnlNums.Length];
            Array.Fill(prevCnlDataValid, true);
        }

        /// <summary>
        /// Writes the current data after the writing period has elapsed.
        /// </summary>
        private void WriteWithPeriod(ICurrentData curData)
        {
            lock (writingLock)
            {
                DateTime writeTime = GetClosestWriteTime(curData.Timestamp, options);
                DateTime timestamp = options.UsePeriodStartTime ? writeTime.SubtractWritingPeriod(options) : writeTime;
                nextWriteTime = writeTime.AddWritingPeriod(options);

                Stopwatch stopwatch = Stopwatch.StartNew();
                InitCnlIndexes(curData, CnlNums, ref cnlIndexes);

                if (options.WriteOnChange)
                {
                    bool justInited = prevCnlData == null;
                    InitPrevCnlData(curData, CnlNums, cnlIndexes, ref prevCnlData);

                    if (justInited || prevCnlDataValid == null)
                        InitPrevCnlDataValid();
                }

                int addedCount = 0;
                int lostCount = 0;

                if (writeQueue != null)
                {
                    if (writeQueue.Enqueue(new IotDbWriteItem(timestamp, 0, CnlData.Empty, true)))
                        addedCount++;
                    else
                        lostCount++;
                }

                for (int i = 0; i < CnlNums.Length; i++)
                {
                    CnlData cnlData = curData.CnlData[cnlIndexes[i]];
                    bool queued = writeQueue != null && writeQueue.Enqueue(
                        new IotDbWriteItem(timestamp, CnlNums[i], cnlData, false));

                    if (queued)
                    {
                        addedCount++;

                        if (options.WriteOnChange)
                        {
                            prevCnlData[i] = cnlData;
                            prevCnlDataValid[i] = true;
                        }
                    }
                    else
                    {
                        lostCount++;

                        if (options.WriteOnChange)
                            prevCnlDataValid[i] = false;
                    }
                }

                stopwatch.Stop();

                if (addedCount > 0)
                {
                    arcLog?.WriteAction(ServerPhrases.QueueingPointsCompleted,
                        addedCount, stopwatch.ElapsedMilliseconds);
                }

                LogLostPoints(lostCount);
            }
        }

        /// <summary>
        /// Writes the current data on change.
        /// </summary>
        private void WriteOnChange(ICurrentData curData)
        {
            lock (writingLock)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                int changesCount = 0;
                int lostCount = 0;
                bool justInited = prevCnlData == null;
                InitCnlIndexes(curData, CnlNums, ref cnlIndexes);
                InitPrevCnlData(curData, CnlNums, cnlIndexes, ref prevCnlData);

                if (justInited || prevCnlDataValid == null)
                    InitPrevCnlDataValid();

                if (!justInited)
                {
                    for (int i = 0; i < CnlNums.Length; i++)
                    {
                        CnlData cnlData = curData.CnlData[cnlIndexes[i]];

                        if (!prevCnlDataValid[i] || !cnlDataEqualsFunc(prevCnlData[i], cnlData))
                        {
                            if (writeQueue != null && writeQueue.Enqueue(
                                new IotDbWriteItem(curData.Timestamp, CnlNums[i], cnlData, false)))
                            {
                                // Mark the value as written only after it has been queued.
                                // If the queue is full, the value is retried on the next update.
                                prevCnlData[i] = cnlData;
                                prevCnlDataValid[i] = true;
                                changesCount++;
                            }
                            else
                            {
                                lostCount++;
                            }
                        }
                    }
                }

                if (changesCount > 0)
                {
                    if (!writeQueue.Enqueue(new IotDbWriteItem(curData.Timestamp, 0, CnlData.Empty, true)))
                        lostCount++;
                }

                stopwatch.Stop();

                if (changesCount > 0)
                {
                    arcLog?.WriteAction(ServerPhrases.QueueingPointsCompleted,
                        changesCount, stopwatch.ElapsedMilliseconds);
                }

                LogLostPoints(lostCount);
            }
        }

        /// <summary>
        /// Queries one page of data and reduces the page size if the server row limit is reached.
        /// </summary>
        private IotDbQueryResult QueryPage(Func<int, string> sqlBuilder, ref int pageSize)
        {
            while (true)
            {
                try
                {
                    return client.Query(connOptions.Database, sqlBuilder(pageSize),
                        pageSize + RowLimitHeadroom);
                }
                catch (IotDbException ex) when (ex.Code == 708 && pageSize > IotDbSql.MinPageSize)
                {
                    pageSize = Math.Max(pageSize / 2, IotDbSql.MinPageSize);
                }
            }
        }

        /// <summary>
        /// Gets the index of a required column.
        /// </summary>
        private static int GetRequiredColumn(IotDbQueryResult result, string columnName)
        {
            int index = result.GetColumnIndex(columnName);

            if (index < 0)
            {
                throw new IotDbException(0, Locale.IsRussian ?
                    $"Столбец '{columnName}' отсутствует в результате запроса IoTDB." :
                    $"Column '{columnName}' is missing in the IoTDB query result.");
            }

            return index;
        }

        /// <summary>
        /// Gets a long value from the row.
        /// </summary>
        private static long GetLongValue(object[] row, int index)
        {
            return index < row.Length && row[index] != null
                ? Convert.ToInt64(row[index], CultureInfo.InvariantCulture)
                : 0L;
        }

        /// <summary>
        /// Gets a double value from the row.
        /// </summary>
        private static double GetDoubleValue(object[] row, int index)
        {
            return index < row.Length && row[index] != null
                ? Convert.ToDouble(row[index], CultureInfo.InvariantCulture)
                : 0.0;
        }

        /// <summary>
        /// Gets an integer value from the row.
        /// </summary>
        private static int GetIntValue(object[] row, int index)
        {
            return index < row.Length && row[index] != null
                ? Convert.ToInt32(row[index], CultureInfo.InvariantCulture)
                : 0;
        }

        /// <summary>
        /// Reads the trend data of the specified channel.
        /// </summary>
        private void QueryTrendData(TimeRange timeRange, int cnlNum, Action<DateTime, CnlData> processPoint)
        {
            if (client == null || connOptions == null || timeRange.StartTime > timeRange.EndTime)
                return;

            IotDbTimestampPrecision precision = client.TimestampPrecision;
            long queryStart = IotDbTime.FloorToUnit(timeRange.StartTime, precision);
            long queryEnd = IotDbTime.CeilToUnit(timeRange.EndTime, precision);
            int pageSize = IotDbSql.PageSize;
            long? afterTime = null;

            while (true)
            {
                IotDbQueryResult result = QueryPage(
                    limit => IotDbSql.BuildTrendQuery(Code, cnlNum, queryStart, queryEnd, afterTime, limit),
                    ref pageSize);

                if (result.RowCount == 0)
                    break;

                int timeIndex = GetRequiredColumn(result, "time");
                int valIndex = GetRequiredColumn(result, IotDbSql.ValColumn);
                int statIndex = GetRequiredColumn(result, IotDbSql.StatColumn);
                long lastTime = 0;
                bool hasLastTime = false;
                bool finished = false;

                foreach (object[] row in result.Rows)
                {
                    long rawTime = GetLongValue(row, timeIndex);
                    lastTime = rawTime;
                    hasLastTime = true;
                    DateTime timestamp = IotDbTime.FromIotDbTime(rawTime, precision);

                    if (timestamp < timeRange.StartTime)
                        continue;

                    if (timestamp < timeRange.EndTime ||
                        timestamp == timeRange.EndTime && timeRange.EndInclusive)
                    {
                        processPoint(timestamp, new CnlData(
                            GetDoubleValue(row, valIndex), GetIntValue(row, statIndex)));
                    }
                    else
                    {
                        finished = true;
                        break;
                    }
                }

                if (finished || result.RowCount < pageSize || !hasLastTime)
                    break;

                afterTime = lastTime;
            }
        }

        /// <summary>
        /// Reads the available timestamps.
        /// </summary>
        private void QueryTimestamps(TimeRange timeRange, Action<DateTime> processTimestamp)
        {
            if (client == null || connOptions == null || timeRange.StartTime > timeRange.EndTime)
                return;

            IotDbTimestampPrecision precision = client.TimestampPrecision;
            long queryStart = IotDbTime.FloorToUnit(timeRange.StartTime, precision);
            long queryEnd = IotDbTime.CeilToUnit(timeRange.EndTime, precision);
            int pageSize = IotDbSql.PageSize;
            long? afterTime = null;

            while (true)
            {
                IotDbQueryResult result = QueryPage(
                    limit => IotDbSql.BuildTimestampQuery(Code, queryStart, queryEnd, afterTime, limit),
                    ref pageSize);

                if (result.RowCount == 0)
                    break;

                int timeIndex = GetRequiredColumn(result, "time");
                long lastTime = 0;
                bool hasLastTime = false;
                bool finished = false;

                foreach (object[] row in result.Rows)
                {
                    long rawTime = GetLongValue(row, timeIndex);
                    lastTime = rawTime;
                    hasLastTime = true;
                    DateTime timestamp = IotDbTime.FromIotDbTime(rawTime, precision);

                    if (timestamp < timeRange.StartTime)
                        continue;

                    if (timestamp < timeRange.EndTime ||
                        timestamp == timeRange.EndTime && timeRange.EndInclusive)
                    {
                        processTimestamp(timestamp);
                    }
                    else
                    {
                        finished = true;
                        break;
                    }
                }

                if (finished || result.RowCount < pageSize || !hasLastTime)
                    break;

                afterTime = lastTime;
            }
        }

        /// <summary>
        /// Queries a portion of a slice and splits it if the server row limit is reached.
        /// </summary>
        private void QuerySliceRows(int[] cnlNums, int offset, int count, long unitTime,
            Dictionary<int, int> cnlIndexes, DateTime timestamp, Slice slice)
        {
            if (count <= 0)
                return;

            int[] chunk = new int[count];
            Array.Copy(cnlNums, offset, chunk, 0, count);

            try
            {
                IotDbQueryResult result = client.Query(connOptions.Database,
                    IotDbSql.BuildSliceQuery(Code, chunk, unitTime, unitTime), count + RowLimitHeadroom);

                if (result.RowCount == 0)
                    return;

                int timeIndex = GetRequiredColumn(result, "time");
                int cnlIndex = GetRequiredColumn(result, IotDbSql.CnlNumColumn);
                int valIndex = GetRequiredColumn(result, IotDbSql.ValColumn);
                int statIndex = GetRequiredColumn(result, IotDbSql.StatColumn);

                foreach (object[] row in result.Rows)
                {
                    DateTime rowTimestamp = IotDbTime.FromIotDbTime(
                        GetLongValue(row, timeIndex), client.TimestampPrecision);

                    if (rowTimestamp != timestamp)
                        continue;

                    int cnlNum = GetIntValue(row, cnlIndex);

                    if (cnlIndexes.TryGetValue(cnlNum, out int index))
                    {
                        slice.CnlData[index] = new CnlData(
                            GetDoubleValue(row, valIndex), GetIntValue(row, statIndex));
                    }
                }
            }
            catch (IotDbException ex) when (ex.Code == 708 && count > 1)
            {
                int half = count / 2;
                QuerySliceRows(cnlNums, offset, half, unitTime, cnlIndexes, timestamp, slice);
                QuerySliceRows(cnlNums, offset + half, count - half, unitTime, cnlIndexes, timestamp, slice);
            }
        }

        /// <summary>
        /// Gets the trend bundle of the first channel.
        /// </summary>
        private TrendBundle GetFirstTrend(TimeRange timeRange, int[] cnlNums)
        {
            Trend trend = GetTrend(timeRange, cnlNums[0]);
            TrendBundle trendBundle = new(cnlNums, trend.Points.Count);

            foreach (TrendPoint point in trend.Points)
            {
                trendBundle.Timestamps.Add(point.Timestamp);
                trendBundle.Trends[0].Add(new CnlData(point.Val, point.Stat));
            }

            return trendBundle;
        }


        /// <summary>
        /// Makes the archive ready for operating.
        /// </summary>
        public override void MakeReady()
        {
            if (!moduleConfig.Connections.TryGetValue(options.Connection, out connOptions))
                throw new ScadaException(CommonPhrases.ConnectionNotFound, options.Connection);

            IotDbSql.ValidateDatabaseName(connOptions.Database);
            client = clientFactory(connOptions);

            try
            {
                if (!options.ReadOnly)
                {
                    client.NonQuery("", IotDbSql.BuildCreateDatabaseQuery(connOptions.Database));
                    client.NonQuery(connOptions.Database, IotDbSql.BuildCreateTableQuery());
                }

                client.DetectTimestampPrecision();

                if (!options.ReadOnly)
                {
                    if (options.WriteWithPeriod)
                        nextWriteTime = GetNextWriteTime(DateTime.UtcNow, options);

                    if (options.WriteOnChange)
                    {
                        appLog?.WriteWarning(ServerPhrases.ArchiveMessage,
                            Code, ServerPhrases.WritingOnChangeIsSlow);
                    }

                    int maxQueueSize = queueCapacity > 0 ?
                        queueCapacity :
                        Math.Max(MinQueueSize, CnlNums.Length * 2);
                    writeQueue = new IotDbWriteQueue(client, connOptions.Database, Code,
                        options.BatchSize, options.FlushInterval, maxQueueSize, appLog, arcLog);
                }
            }
            catch
            {
                client?.Dispose();
                client = null;
                throw;
            }
        }

        /// <summary>
        /// Closes the archive.
        /// </summary>
        public override void Close()
        {
            lock (writingLock)
            {
                bool queueStopped = true;

                if (writeQueue != null)
                {
                    queueStopped = writeQueue.Close(ArchiveContext.AppConfig.GeneralOptions.StopWait);

                    if (queueStopped)
                        writeQueue = null;
                }

                // The client may still be used by a write thread that did not stop within the wait time.
                if (queueStopped)
                {
                    client?.Dispose();
                    client = null;
                }
            }
        }

        /// <summary>
        /// Deletes the outdated data from the archive.
        /// </summary>
        public override void DeleteOutdatedData()
        {
            if (options.ReadOnly || client == null || connOptions == null)
                return;

            DateTime minDT = DateTime.UtcNow.AddDays(-options.Retention);
            appLog?.WriteAction(ServerPhrases.DeleteOutdatedData, Code, minDT.ToLocalizedDateString());
            client.NonQuery(connOptions.Database, IotDbSql.BuildDeleteOutdatedQuery(
                Code, IotDbTime.CeilToUnit(minDT, client.TimestampPrecision)));
        }

        /// <summary>
        /// Gets the time (UTC) when the archive was last written to.
        /// </summary>
        public override DateTime GetLastWriteTime()
        {
            if (!options.ReadOnly)
                return writeQueue?.LastCommitTime ?? LastWriteTime;

            if (client == null || connOptions == null)
                return LastWriteTime;

            lock (readingLock)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                DateTime timestamp = DateTime.MinValue;
                IotDbQueryResult result = client.Query(connOptions.Database,
                    IotDbSql.BuildLastTimeQuery(Code), 1 + RowLimitHeadroom);

                if (result.RowCount > 0)
                {
                    int timeIndex = GetRequiredColumn(result, "time");
                    object value = result.Rows[0][timeIndex];

                    if (value != null)
                    {
                        timestamp = IotDbTime.FromIotDbTime(
                            Convert.ToInt64(value, CultureInfo.InvariantCulture), client.TimestampPrecision);
                    }
                }

                stopwatch.Stop();
                arcLog?.WriteAction(ServerPhrases.ReadingWriteTimeCompleted, stopwatch.ElapsedMilliseconds);
                return timestamp;
            }
        }

        /// <summary>
        /// Gets the trends of the specified channels.
        /// </summary>
        public override TrendBundle GetTrends(TimeRange timeRange, int[] cnlNums)
        {
            return cnlNums.Length == 1
                ? GetFirstTrend(timeRange, cnlNums)
                : MergeTrends(timeRange, cnlNums);
        }

        /// <summary>
        /// Gets the trend of the specified channel.
        /// </summary>
        public override Trend GetTrend(TimeRange timeRange, int cnlNum)
        {
            lock (readingLock)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                Trend trend = new(cnlNum, 0);

                QueryTrendData(timeRange, cnlNum, (timestamp, cnlData) =>
                {
                    trend.Points.Add(new TrendPoint(timestamp, cnlData.Val, cnlData.Stat));
                });

                stopwatch.Stop();
                arcLog?.WriteAction(ServerPhrases.ReadingTrendCompleted,
                    trend.Points.Count, stopwatch.ElapsedMilliseconds);
                return trend;
            }
        }

        /// <summary>
        /// Gets the available timestamps.
        /// </summary>
        public override List<DateTime> GetTimestamps(TimeRange timeRange)
        {
            lock (readingLock)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                List<DateTime> timestamps = [];
                QueryTimestamps(timeRange, timestamps.Add);
                stopwatch.Stop();
                arcLog?.WriteAction(ServerPhrases.ReadingTimestampsCompleted,
                    timestamps.Count, stopwatch.ElapsedMilliseconds);
                return timestamps;
            }
        }

        /// <summary>
        /// Gets the slice of the specified channels at the timestamp.
        /// </summary>
        public override Slice GetSlice(DateTime timestamp, int[] cnlNums)
        {
            lock (readingLock)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                Slice slice = new(timestamp, cnlNums);

                if (client != null && connOptions != null && cnlNums.Length > 0)
                {
                    long unitTime = IotDbTime.ToIotDbTime(timestamp, client.TimestampPrecision);
                    Dictionary<int, int> cnlIndexes = GetCnlIndexes(cnlNums);
                    QuerySliceRows(cnlNums, 0, cnlNums.Length, unitTime, cnlIndexes, timestamp, slice);
                }

                stopwatch.Stop();
                arcLog?.WriteAction(ServerPhrases.ReadingSliceCompleted,
                    cnlNums.Length, stopwatch.ElapsedMilliseconds);
                return slice;
            }
        }

        /// <summary>
        /// Gets the channel data.
        /// </summary>
        public override CnlData GetCnlData(DateTime timestamp, int cnlNum)
        {
            if (CurrentUpdateContext != null &&
                CurrentUpdateContext.TryGetCnlData(writingLock, timestamp, cnlNum, out CnlData cnlData))
            {
                return cnlData;
            }

            if (client == null || connOptions == null)
                return CnlData.Empty;

            lock (readingLock)
            {
                long unitTime = IotDbTime.ToIotDbTime(timestamp, client.TimestampPrecision);
                IotDbQueryResult result = client.Query(connOptions.Database,
                    IotDbSql.BuildTrendQuery(Code, cnlNum, unitTime, unitTime, null, 1),
                    1 + RowLimitHeadroom);

                if (result.RowCount == 0)
                    return CnlData.Empty;

                int timeIndex = GetRequiredColumn(result, "time");
                int valIndex = GetRequiredColumn(result, IotDbSql.ValColumn);
                int statIndex = GetRequiredColumn(result, IotDbSql.StatColumn);
                object[] row = result.Rows[0];
                DateTime rowTimestamp = IotDbTime.FromIotDbTime(
                    GetLongValue(row, timeIndex), client.TimestampPrecision);

                return rowTimestamp == timestamp
                    ? new CnlData(GetDoubleValue(row, valIndex), GetIntValue(row, statIndex))
                    : CnlData.Empty;
            }
        }

        /// <summary>
        /// Processes new data.
        /// </summary>
        public override void ProcessData(ICurrentData curData)
        {
            if (!options.ReadOnly && writeQueue != null)
            {
                if (options.WriteWithPeriod && nextWriteTime <= curData.Timestamp)
                    WriteWithPeriod(curData);
                else if (options.WriteOnChange)
                    WriteOnChange(curData);
            }
        }

        /// <summary>
        /// Accepts or rejects data with the specified timestamp.
        /// </summary>
        public override bool AcceptData(ref DateTime timestamp)
        {
            if (options.ReadOnly)
            {
                return false;
            }
            else if (options.IsPeriodic)
            {
                return options.PullToPeriod > 0
                    ? PullTimeToPeriod(ref timestamp, options)
                    : TimeIsMultipleOfPeriod(timestamp, options);
            }
            else
            {
                return true;
            }
        }

        /// <summary>
        /// Maintains performance when data is written one at a time.
        /// </summary>
        public override void BeginUpdate(UpdateContext updateContext)
        {
            Monitor.Enter(writingLock);

            if (!options.ReadOnly && writeQueue != null &&
                !writeQueue.Enqueue(new IotDbWriteItem(updateContext.Timestamp, 0, CnlData.Empty, true)))
            {
                updateContext.LostCount++;
            }
        }

        /// <summary>
        /// Updates the channel data.
        /// </summary>
        public override void UpdateData(UpdateContext updateContext, int cnlNum, CnlData cnlData)
        {
            if (!options.ReadOnly)
            {
                updateContext.UpdatedData[cnlNum] = cnlData;

                if (writeQueue != null &&
                    writeQueue.Enqueue(new IotDbWriteItem(updateContext.Timestamp, cnlNum, cnlData, false)))
                {
                    updateContext.UpdatedCount++;
                }
                else
                {
                    updateContext.LostCount++;
                }
            }
        }

        /// <summary>
        /// Completes the update operation.
        /// </summary>
        public override void EndUpdate(UpdateContext updateContext)
        {
            if (updateContext.UpdatedCount > 0)
            {
                arcLog?.WriteAction(ServerPhrases.QueueingPointsCompleted,
                    updateContext.UpdatedCount, updateContext.Stopwatch.ElapsedMilliseconds);
            }

            LogLostPoints(updateContext.LostCount);
            Monitor.Exit(writingLock);
        }
    }
}
