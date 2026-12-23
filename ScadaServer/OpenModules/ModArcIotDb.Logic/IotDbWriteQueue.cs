// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada;
using Scada.Data.Queues;
using Scada.Lang;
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
        private readonly CancellationTokenSource cancellationSource;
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
            this.maxQueueSize = Math.Max(maxQueueSize, 1);
            stopEvent = new ManualResetEventSlim(false);
            cancellationSource = new CancellationTokenSource();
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
        /// Gets the number of queued items, including items being written.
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
                if (closed || queue.Count >= maxQueueSize)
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
                if (closed)
                {
                    foreach (IotDbWriteItem item in items)
                    {
                        Stats.SkippedItems++;
                        lostCount++;
                    }

                    return 0;
                }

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
        /// Returns a copy of the next batch without removing it from the queue.
        /// The items remain counted toward the queue limit until the write succeeds.
        /// </summary>
        private List<IotDbWriteItem> GetBatch()
        {
            lock (syncRoot)
            {
                if (queue.Count == 0)
                    return null;

                int count = Math.Min(batchSize, queue.Count);
                return queue.GetRange(0, count);
            }
        }

        /// <summary>
        /// Removes the written items from the beginning of the queue.
        /// </summary>
        private void RemoveBatch(int count)
        {
            lock (syncRoot)
            {
                count = Math.Min(count, queue.Count);

                if (count > 0)
                    queue.RemoveRange(0, count);
            }
        }

        /// <summary>
        /// Writes the specified batch. Returns false if the write failed or was cancelled.
        /// </summary>
        private bool TryWriteBatch(List<IotDbWriteItem> batch, CancellationToken cancellationToken)
        {
            try
            {
                IotDbTabletRequest tablet = IotDbTabletBuilder.Build(database, archiveCode, batch,
                    client.TimestampPrecision);

                if (tablet != null)
                {
                    Stopwatch stopwatch = Stopwatch.StartNew();
                    client.InsertTablet(tablet, cancellationToken);
                    stopwatch.Stop();

                    Interlocked.Exchange(ref lastCommitTicks, DateTime.UtcNow.Ticks);
                    Stats.HasError = false;
                    Stats.ExportedItems += batch.Count;
                    arcLog?.WriteAction(ServerPhrases.WritingPointsCompleted,
                        batch.Count, stopwatch.ElapsedMilliseconds);
                }

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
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

                List<IotDbWriteItem> batch = GetBatch();

                if (batch == null)
                    continue;

                if (TryWriteBatch(batch, cancellationSource.Token))
                {
                    RemoveBatch(batch.Count);
                }
                else
                {
                    if (terminated || stopEvent.Wait(ScadaUtils.ErrorDelay))
                        break;
                }
            }
        }

        /// <summary>
        /// Drops the remaining items and logs the loss.
        /// </summary>
        private void DropRemaining()
        {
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
        /// Writes the remaining items while the archive is closing.
        /// </summary>
        private void FlushRemaining(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                List<IotDbWriteItem> batch = GetBatch();

                if (batch == null)
                    break;

                if (!TryWriteBatch(batch, cancellationToken))
                    break;

                RemoveBatch(batch.Count);
            }

            DropRemaining();
        }

        /// <summary>
        /// Stops the queue and writes remaining items within the specified wait time.
        /// Returns false if the write thread did not stop in time.
        /// </summary>
        public bool Close(int stopWaitSeconds)
        {
            bool alreadyClosed;

            lock (syncRoot)
            {
                alreadyClosed = closed;

                if (!closed)
                {
                    closed = true;
                    terminated = true;
                }
            }

            if (alreadyClosed && thread == null)
                return true;

            if (!alreadyClosed)
            {
                cancellationSource.Cancel();
                stopEvent.Set();
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(Math.Max(stopWaitSeconds, 0));
            Thread workerThread = thread;

            if (workerThread != null)
            {
                TimeSpan timeout = deadline - DateTime.UtcNow;

                if (timeout < TimeSpan.Zero)
                    timeout = TimeSpan.Zero;

                if (!workerThread.Join(timeout))
                {
                    Stats.HasError = true;
                    string message = Locale.IsRussian ?
                        "Поток записи IoTDB не остановился за отведенное время; данные в очереди могут быть потеряны." :
                        "The IoTDB write thread did not stop within the allowed time; queued data may be lost.";
                    appLog?.WriteWarning(ServerPhrases.ArchiveMessage, archiveCode, message);
                    arcLog?.WriteWarning(message);
                    return false;
                }

                thread = null;
            }

            using (CancellationTokenSource flushSource = new())
            {
                TimeSpan remaining = deadline - DateTime.UtcNow;

                if (remaining <= TimeSpan.Zero)
                    flushSource.Cancel();
                else
                    flushSource.CancelAfter(remaining);

                FlushRemaining(flushSource.Token);
            }

            stopEvent.Dispose();
            cancellationSource.Dispose();
            return true;
        }
    }
}
