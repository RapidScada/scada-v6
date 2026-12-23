// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using System.Text.Json.Serialization;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Specifies the IoTDB timestamp precision.
    /// </summary>
    internal enum IotDbTimestampPrecision
    {
        Millisecond,
        Microsecond,
        Nanosecond
    }

    /// <summary>
    /// Represents an error returned by or raised while accessing the IoTDB REST API.
    /// </summary>
    internal sealed class IotDbException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbException(int code, string message)
            : base(message)
        {
            Code = code;
        }

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbException(int code, string message, Exception innerException)
            : base(message, innerException)
        {
            Code = code;
        }


        /// <summary>
        /// Gets the IoTDB status code, or zero if the error was raised on the client side.
        /// </summary>
        public int Code { get; }
    }

    /// <summary>
    /// Defines operations of the IoTDB REST client.
    /// </summary>
    internal interface IIotDbClient : IDisposable
    {
        /// <summary>
        /// Gets the timestamp precision of the IoTDB server.
        /// </summary>
        IotDbTimestampPrecision TimestampPrecision { get; }

        /// <summary>
        /// Reads the timestamp precision from the IoTDB server.
        /// </summary>
        void DetectTimestampPrecision();

        /// <summary>
        /// Executes a query and returns its result.
        /// </summary>
        IotDbQueryResult Query(string database, string sql, int? rowLimit = null);

        /// <summary>
        /// Executes a statement that does not return data.
        /// </summary>
        void NonQuery(string database, string sql);

        /// <summary>
        /// Inserts a tablet.
        /// </summary>
        void InsertTablet(IotDbTabletRequest tablet, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Represents the result of a query.
    /// </summary>
    internal sealed class IotDbQueryResult
    {
        /// <summary>
        /// The empty query result.
        /// </summary>
        public static readonly IotDbQueryResult Empty = new([], [], []);

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbQueryResult(string[] columnNames, string[] dataTypes, List<object[]> rows)
        {
            ColumnNames = columnNames ?? [];
            DataTypes = dataTypes ?? [];
            Rows = rows ?? [];
        }


        /// <summary>
        /// Gets the column names.
        /// </summary>
        public string[] ColumnNames { get; }

        /// <summary>
        /// Gets the column data types.
        /// </summary>
        public string[] DataTypes { get; }

        /// <summary>
        /// Gets the rows.
        /// </summary>
        public List<object[]> Rows { get; }

        /// <summary>
        /// Gets the number of rows.
        /// </summary>
        public int RowCount => Rows.Count;


        /// <summary>
        /// Gets the column index by name, or -1 if the column is not found.
        /// </summary>
        public int GetColumnIndex(string columnName)
        {
            for (int i = 0; i < ColumnNames.Length; i++)
            {
                if (string.Equals(ColumnNames[i], columnName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }
    }

    /// <summary>
    /// Represents a request to insert a tablet.
    /// </summary>
    internal sealed class IotDbTabletRequest
    {
        [JsonPropertyName("database")]
        public string Database { get; set; }

        [JsonPropertyName("table")]
        public string Table { get; set; }

        [JsonPropertyName("timestamps")]
        public long[] Timestamps { get; set; }

        [JsonPropertyName("column_names")]
        public string[] ColumnNames { get; set; }

        [JsonPropertyName("column_categories")]
        public string[] ColumnCategories { get; set; }

        [JsonPropertyName("data_types")]
        public string[] DataTypes { get; set; }

        [JsonPropertyName("values")]
        public object[][] Values { get; set; }
    }

    /// <summary>
    /// Represents a SQL request.
    /// </summary>
    internal sealed class IotDbSqlRequest
    {
        [JsonPropertyName("database")]
        public string Database { get; set; }

        [JsonPropertyName("sql")]
        public string Sql { get; set; }

        [JsonPropertyName("row_limit")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? RowLimit { get; set; }
    }
}
