// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada;
using Scada.Data.Queues;
using Scada.Log;
using Scada.Server.Lang;
using System.Diagnostics;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Queues data points and writes them to IoTDB in batches.
    /// </summary>
    internal sealed class IotDbWriteQueue
    {
        private readonly object syncRoot = new();
        private readonly List<IotDbWriteItem> queue = [];
        private readonly IIotDbClient client;
        private readonly string database;
        private readonly string archiveCode;
        private readonly ILog appLog;
        private readonly ILog arcLog;
        private readonly int batchSize;
        private readonly int flushInterval;
        private readonly int maxQueueSize;
        private readonly ManualResetEventSlim stopEvent;
        private Thread thread;
        private volatile bool terminated;
        private bool closed;
        private long lastCommitTicks;


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbWriteQueue(IIotDbClient client, string database, string archiveCode,
            int batchSize, int flushInterval, int maxQueueSize, ILog appLog, ILog arcLog)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            this.database = database ?? "";
            this.archiveCode = archiveCode ?? "";
            this.appLog = appLog;
            this.arcLog = arcLog;
            this.batchSize = Math.Max(batchSize, 1);
            this.flushInterval = Math.Max(flushInterval, 0);
            this.maxQueueSize = Math.Max(maxQueueSize, 1000);
            stopEvent = new ManualResetEventSlim(false);
            terminated = false;
            closed = false;
            lastCommitTicks = DateTime.MinValue.Ticks;

            Stats = new QueueStats
            {
                Enabled = true,
                MaxQueueSize = this.maxQueueSize
            };

            thread = new Thread(Execute)
            {
                IsBackground = true,
                Name = ModuleUtils.ModuleCode
            };
            thread.Start();
        }


        /// <summary>
        /// Gets the queue statistics.
        /// </summary>
        public QueueStats Stats { get; }

        /// <summary>
        /// Gets the number of queued items.
        /// </summary>
        public int Count
        {
            get
            {
                lock (syncRoot)
                {
                    return queue.Count;
                }
            }
        }

        /// <summary>
        /// Gets the time (UTC) of the last successful write.
        /// </summary>
        public DateTime LastCommitTime
        {
            get
            {
                return new DateTime(Interlocked.Read(ref lastCommitTicks), DateTimeKind.Utc);
            }
        }


        /// <summary>
        /// Enqueues an item.
        /// </summary>
        public bool Enqueue(IotDbWriteItem item)
        {
            lock (syncRoot)
            {
                if (queue.Count >= maxQueueSize)
                {
                    Stats.SkippedItems++;
                    return false;
                }

                queue.Add(item);
                return true;
            }
        }

        /// <summary>
        /// Enqueues items and returns the number of queued items.
        /// </summary>
        public int Enqueue(IReadOnlyList<IotDbWriteItem> items, out int lostCount)
        {
            lostCount = 0;

            if (items == null)
                return 0;

            int addedCount = 0;

            lock (syncRoot)
            {
                foreach (IotDbWriteItem item in items)
                {
                    if (queue.Count >= maxQueueSize)
                    {
                        Stats.SkippedItems++;
                        lostCount++;
                    }
                    else
                    {
                        queue.Add(item);
                        addedCount++;
                    }
                }
            }

            return addedCount;
        }

        /// <summary>
        /// Removes and returns the next batch of items.
        /// </summary>
        private List<IotDbWriteItem> DequeueBatch()
        {
            lock (syncRoot)
            {
                if (queue.Count == 0)
                    return null;

                int count = Math.Min(batchSize, queue.Count);
                List<IotDbWriteItem> batch = queue.GetRange(0, count);
                queue.RemoveRange(0, count);
                return batch;
            }
        }

        /// <summary>
        /// Writes the specified batch. Returns false if the write failed.
        /// </summary>
        private bool TryWriteBatch(List<IotDbWriteItem> batch)
        {
            try
            {
                IotDbTabletRequest tablet = IotDbTabletBuilder.Build(database, archiveCode, batch,
                    client.TimestampPrecision);

                if (tablet != null)
                {
                    Stopwatch stopwatch = Stopwatch.StartNew();
                    client.InsertTablet(tablet);
                    stopwatch.Stop();

                    Interlocked.Exchange(ref lastCommitTicks, DateTime.UtcNow.Ticks);
                    Stats.HasError = false;
                    Stats.ExportedItems += batch.Count;
                    arcLog?.WriteAction(ServerPhrases.WritingPointsCompleted,
                        batch.Count, stopwatch.ElapsedMilliseconds);
                }

                return true;
            }
            catch (Exception ex)
            {
                Stats.HasError = true;
                appLog?.WriteError(ex, ServerPhrases.ArchiveMessage, archiveCode, ServerPhrases.WriteDbError);
                arcLog?.WriteError(ex, ServerPhrases.WriteDbError);
                return false;
            }
        }

        /// <summary>
        /// Writes data while the queue is running.
        /// </summary>
        private void Execute()
        {
            while (!terminated)
            {
                int count;

                lock (syncRoot)
                {
                    count = queue.Count;
                }

                if (count == 0)
                {
                    stopEvent.Wait(ScadaUtils.ThreadDelay);
                    continue;
                }

                if (count < batchSize && stopEvent.Wait(flushInterval))
                    break;

                if (terminated)
                    break;

                List<IotDbWriteItem> batch = DequeueBatch();

                if (batch != null && !TryWriteBatch(batch))
                {
                    lock (syncRoot)
                    {
                        queue.InsertRange(0, batch);
                    }

                    if (stopEvent.Wait(ScadaUtils.ErrorDelay))
                        break;
                }
            }
        }

        /// <summary>
        /// Writes the remaining items while the archive is closing.
        /// </summary>
        private void FlushRemaining(int stopWaitSeconds)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(Math.Max(stopWaitSeconds, 0));

            while (DateTime.UtcNow < deadline)
            {
                List<IotDbWriteItem> batch = DequeueBatch();

                if (batch == null)
                    break;

                if (!TryWriteBatch(batch))
                {
                    lock (syncRoot)
                    {
                        queue.InsertRange(0, batch);
                    }

                    break;
                }
            }

            lock (syncRoot)
            {
                if (queue.Count > 0)
                {
                    int lostCount = queue.Count;
                    queue.Clear();
                    Stats.SkippedItems += lostCount;
                    string lostMsg = string.Format(ServerPhrases.PointsLost, lostCount);
                    appLog?.WriteWarning(ServerPhrases.ArchiveMessage, archiveCode, lostMsg);
                    arcLog?.WriteWarning(lostMsg);
                }
            }
        }

        /// <summary>
        /// Stops the queue and writes remaining items.
        /// </summary>
        public void Close(int stopWaitSeconds)
        {
            if (closed)
                return;

            closed = true;
            terminated = true;
            stopEvent.Set();
            thread?.Join();
            thread = null;

            FlushRemaining(stopWaitSeconds);
            stopEvent.Dispose();
        }
    }
}
