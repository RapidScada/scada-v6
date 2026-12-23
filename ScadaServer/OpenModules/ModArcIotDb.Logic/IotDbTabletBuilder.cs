// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada.Data.Models;
using System.Globalization;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Represents a data point or availability record to be written to IoTDB.
    /// </summary>
    internal readonly struct IotDbWriteItem
    {
        /// <summary>
        /// Initializes a new instance of the structure.
        /// </summary>
        public IotDbWriteItem(DateTime timestamp, int cnlNum, CnlData cnlData, bool isAvailability)
        {
            Timestamp = timestamp;
            CnlNum = cnlNum;
            CnlData = cnlData;
            IsAvailability = isAvailability;
        }


        /// <summary>
        /// Gets the timestamp.
        /// </summary>
        public DateTime Timestamp { get; }

        /// <summary>
        /// Gets the channel number.
        /// </summary>
        public int CnlNum { get; }

        /// <summary>
        /// Gets the channel data.
        /// </summary>
        public CnlData CnlData { get; }

        /// <summary>
        /// Gets a value indicating whether the item is an availability record.
        /// </summary>
        public bool IsAvailability { get; }
    }

    /// <summary>
    /// Builds IoTDB tablet requests.
    /// </summary>
    internal static class IotDbTabletBuilder
    {
        /// <summary>
        /// Builds a tablet request from the specified items.
        /// </summary>
        public static IotDbTabletRequest Build(string database, string archiveCode,
            IReadOnlyList<IotDbWriteItem> items, IotDbTimestampPrecision precision)
        {
            if (items == null || items.Count == 0)
                return null;

            Dictionary<(long Time, string CnlNum), object[]> rows = new(items.Count);

            foreach (IotDbWriteItem item in items)
            {
                long time = IotDbTime.ToIotDbTime(item.Timestamp, precision);
                string cnlNum = item.IsAvailability
                    ? IotDbSql.AvailabilityCnlNum
                    : item.CnlNum.ToString(CultureInfo.InvariantCulture);

                rows[(time, cnlNum)] = item.IsAvailability
                    ? [archiveCode, cnlNum, null, null, true]
                    : [archiveCode, cnlNum, item.CnlData.Val, item.CnlData.Stat, null];
            }

            List<KeyValuePair<(long Time, string CnlNum), object[]>> orderedRows = rows
                .OrderBy(pair => pair.Key.Time)
                .ThenBy(pair => pair.Key.CnlNum, StringComparer.Ordinal)
                .ToList();

            return new IotDbTabletRequest
            {
                Database = database,
                Table = ModuleUtils.DataTable,
                Timestamps = orderedRows.Select(pair => pair.Key.Time).ToArray(),
                ColumnNames =
                [
                    IotDbSql.ArchiveCodeColumn, IotDbSql.CnlNumColumn, IotDbSql.ValColumn,
                    IotDbSql.StatColumn, IotDbSql.AvailColumn
                ],
                ColumnCategories = ["TAG", "TAG", "FIELD", "FIELD", "FIELD"],
                DataTypes = ["STRING", "STRING", "DOUBLE", "INT32", "BOOLEAN"],
                Values = orderedRows.Select(pair => pair.Value).ToArray()
            };
        }
    }
}
