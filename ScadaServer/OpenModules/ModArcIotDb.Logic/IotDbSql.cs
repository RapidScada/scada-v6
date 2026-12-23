// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada.Lang;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Builds SQL queries for the IoTDB table model.
    /// </summary>
    internal static class IotDbSql
    {
        /// <summary>
        /// The archive code column name.
        /// </summary>
        public const string ArchiveCodeColumn = "archive_code";
        /// <summary>
        /// The channel number column name.
        /// </summary>
        public const string CnlNumColumn = "cnl_num";
        /// <summary>
        /// The channel value column name.
        /// </summary>
        public const string ValColumn = "val";
        /// <summary>
        /// The channel status column name.
        /// </summary>
        public const string StatColumn = "stat";
        /// <summary>
        /// The data availability column name.
        /// </summary>
        public const string AvailColumn = "avail";
        /// <summary>
        /// The channel number used for data availability records.
        /// </summary>
        public const string AvailabilityCnlNum = "-1";
        /// <summary>
        /// The maximum number of rows returned by one query page.
        /// </summary>
        public const int PageSize = 10000;
        /// <summary>
        /// The minimum number of rows returned by one query page.
        /// </summary>
        public const int MinPageSize = 100;

        private static readonly Regex IdentifierRegex = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);


        /// <summary>
        /// Validates the database name.
        /// </summary>
        public static string ValidateDatabaseName(string database)
        {
            if (string.IsNullOrWhiteSpace(database) || !IdentifierRegex.IsMatch(database))
            {
                throw new IotDbException(0, string.Format(Locale.IsRussian ?
                    "Недопустимое имя базы данных IoTDB '{0}'." :
                    "Invalid IoTDB database name '{0}'.", database));
            }

            return database;
        }

        /// <summary>
        /// Escapes a string literal.
        /// </summary>
        public static string EscapeString(string value)
        {
            return (value ?? "").Replace("'", "''");
        }

        /// <summary>
        /// Builds a query to create a database.
        /// </summary>
        public static string BuildCreateDatabaseQuery(string database)
        {
            return "CREATE DATABASE IF NOT EXISTS " + ValidateDatabaseName(database);
        }

        /// <summary>
        /// Builds a query to create the data table.
        /// </summary>
        public static string BuildCreateTableQuery()
        {
            return
                $"CREATE TABLE IF NOT EXISTS {ModuleUtils.DataTable} (" +
                $"{ArchiveCodeColumn} STRING TAG, " +
                $"{CnlNumColumn} STRING TAG, " +
                $"{ValColumn} DOUBLE FIELD, " +
                $"{StatColumn} INT32 FIELD, " +
                $"{AvailColumn} BOOLEAN FIELD)";
        }

        /// <summary>
        /// Builds a query to read the specified page of channel data.
        /// </summary>
        public static string BuildTrendQuery(string archiveCode, int cnlNum, long startTime, long endTime,
            long? afterTime, int limit)
        {
            StringBuilder sb = new();
            sb.Append("SELECT time, ").Append(ValColumn).Append(", ").Append(StatColumn)
                .Append(" FROM ").Append(ModuleUtils.DataTable)
                .Append(" WHERE ").Append(ArchiveCodeColumn).Append(" = '")
                .Append(EscapeString(archiveCode)).Append("' AND ")
                .Append(CnlNumColumn).Append(" = '")
                .Append(cnlNum.ToString(CultureInfo.InvariantCulture)).Append("' AND time >= ")
                .Append(startTime.ToString(CultureInfo.InvariantCulture))
                .Append(" AND time <= ").Append(endTime.ToString(CultureInfo.InvariantCulture));

            if (afterTime.HasValue)
                sb.Append(" AND time > ").Append(afterTime.Value.ToString(CultureInfo.InvariantCulture));

            sb.Append(" ORDER BY time LIMIT ").Append(limit.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>
        /// Builds a query to read the specified page of available timestamps.
        /// </summary>
        public static string BuildTimestampQuery(string archiveCode, long startTime, long endTime,
            long? afterTime, int limit)
        {
            StringBuilder sb = new();
            sb.Append("SELECT time FROM ").Append(ModuleUtils.DataTable)
                .Append(" WHERE ").Append(ArchiveCodeColumn).Append(" = '")
                .Append(EscapeString(archiveCode)).Append("' AND ")
                .Append(CnlNumColumn).Append(" = '").Append(AvailabilityCnlNum)
                .Append("' AND ").Append(AvailColumn).Append(" = true AND time >= ")
                .Append(startTime.ToString(CultureInfo.InvariantCulture))
                .Append(" AND time <= ").Append(endTime.ToString(CultureInfo.InvariantCulture));

            if (afterTime.HasValue)
                sb.Append(" AND time > ").Append(afterTime.Value.ToString(CultureInfo.InvariantCulture));

            sb.Append(" ORDER BY time LIMIT ").Append(limit.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>
        /// Builds a query to read the slice of the specified channels at one timestamp.
        /// </summary>
        public static string BuildSliceQuery(string archiveCode, int[] cnlNums, long startTime, long endTime)
        {
            StringBuilder sb = new();
            sb.Append("SELECT time, ").Append(CnlNumColumn).Append(", ").Append(ValColumn).Append(", ")
                .Append(StatColumn).Append(" FROM ").Append(ModuleUtils.DataTable)
                .Append(" WHERE ").Append(ArchiveCodeColumn).Append(" = '")
                .Append(EscapeString(archiveCode)).Append("' AND ").Append(CnlNumColumn).Append(" IN (");

            for (int i = 0; i < cnlNums.Length; i++)
            {
                if (i > 0)
                    sb.Append(", ");

                sb.Append('\'').Append(cnlNums[i].ToString(CultureInfo.InvariantCulture)).Append('\'');
            }

            sb.Append(") AND time >= ").Append(startTime.ToString(CultureInfo.InvariantCulture))
                .Append(" AND time <= ").Append(endTime.ToString(CultureInfo.InvariantCulture))
                .Append(" ORDER BY time");
            return sb.ToString();
        }

        /// <summary>
        /// Builds a query to read the latest available timestamp.
        /// </summary>
        public static string BuildLastTimeQuery(string archiveCode)
        {
            return
                $"SELECT time FROM {ModuleUtils.DataTable} WHERE {ArchiveCodeColumn} = '{EscapeString(archiveCode)}' " +
                $"AND {CnlNumColumn} = '{AvailabilityCnlNum}' AND {AvailColumn} = true " +
                "ORDER BY time DESC LIMIT 1";
        }

        /// <summary>
        /// Builds a query to delete outdated data of the specified archive.
        /// </summary>
        public static string BuildDeleteOutdatedQuery(string archiveCode, long minTime)
        {
            return
                $"DELETE FROM {ModuleUtils.DataTable} WHERE {ArchiveCodeColumn} = '{EscapeString(archiveCode)}' " +
                $"AND time < {minTime.ToString(CultureInfo.InvariantCulture)}";
        }
    }
}
