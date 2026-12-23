// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada.Lang;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Provides access to the IoTDB table model REST API.
    /// </summary>
    internal sealed class IotDbRestClient : IIotDbClient
    {
        private readonly HttpClient httpClient; // sends REST API requests
        private readonly string baseUrl;        // the IoTDB REST API base URL
        private IotDbTimestampPrecision timestampPrecision; // the server timestamp precision
        private bool disposed;                  // indicates that the client is disposed


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public IotDbRestClient(string url, string username, string password, HttpMessageHandler handler = null)
        {
            baseUrl = NormalizeBaseUrl(url);
            httpClient = handler == null ? new HttpClient() : new HttpClient(handler);
            string credentials = Convert.ToBase64String(
                Encoding.UTF8.GetBytes((username ?? "") + ":" + (password ?? "")));
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", credentials);
            httpClient.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
            timestampPrecision = IotDbTimestampPrecision.Millisecond;
            disposed = false;
        }


        /// <summary>
        /// Gets the timestamp precision of the IoTDB server.
        /// </summary>
        public IotDbTimestampPrecision TimestampPrecision => timestampPrecision;


        /// <summary>
        /// Normalizes and validates the REST API base URL.
        /// </summary>
        private static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new IotDbException(0, Locale.IsRussian ?
                    "Не задан URL REST API IoTDB." :
                    "IoTDB REST API URL is not specified.");
            }

            string value = url.Trim();
            if (!value.Contains("://", StringComparison.Ordinal))
                value = "http://" + value;

            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new IotDbException(0, string.Format(Locale.IsRussian ?
                    "Недопустимый URL IoTDB '{0}'." :
                    "Invalid IoTDB URL '{0}'.", url));
            }

            value = value.TrimEnd('/');
            if (value.EndsWith("/rest", StringComparison.OrdinalIgnoreCase))
                value = value[..^5];

            return value;
        }

        /// <summary>
        /// Sends a JSON POST request and returns the response body.
        /// </summary>
        private string Post(string path, string json, CancellationToken cancellationToken = default)
        {
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Post, baseUrl + path)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };

                using HttpResponseMessage response = httpClient
                    .SendAsync(request, cancellationToken)
                    .GetAwaiter()
                    .GetResult();
                string responseText = response.Content == null
                    ? ""
                    : response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                if (!response.IsSuccessStatusCode)
                {
                    TryReadError(responseText, out int code, out string message);

                    if (string.IsNullOrEmpty(message))
                        message = response.ReasonPhrase ?? "";

                    throw new IotDbException(code, string.Format(Locale.IsRussian ?
                        "Ошибка REST API IoTDB (HTTP {0}): {1}" :
                        "IoTDB REST API error (HTTP {0}): {1}", (int)response.StatusCode, message));
                }

                return responseText;
            }
            catch (IotDbException)
            {
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new IotDbException(0, string.Format(Locale.IsRussian ?
                    "Ошибка обращения к REST API IoTDB: {0}" :
                    "Error accessing the IoTDB REST API: {0}", ex.Message), ex);
            }
        }

        /// <summary>
        /// Tries to read the IoTDB error code and message from a response body.
        /// </summary>
        private static void TryReadError(string responseText, out int code, out string message)
        {
            code = 0;
            message = "";

            if (string.IsNullOrWhiteSpace(responseText))
                return;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(responseText);
                JsonElement root = doc.RootElement;

                if (root.TryGetProperty("code", out JsonElement codeElem) &&
                    codeElem.TryGetInt32(out int value))
                {
                    code = value;
                }

                if (root.TryGetProperty("message", out JsonElement messageElem) &&
                    messageElem.ValueKind == JsonValueKind.String)
                {
                    message = messageElem.GetString() ?? "";
                }
            }
            catch (JsonException)
            {
                message = responseText.Length > 1000
                    ? responseText[..1000]
                    : responseText;
            }
        }

        /// <summary>
        /// Parses the execution status from the response body.
        /// </summary>
        private static void CheckStatus(string responseText)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(responseText);
                JsonElement root = doc.RootElement;

                if (root.TryGetProperty("code", out JsonElement codeElem) &&
                    codeElem.TryGetInt32(out int code))
                {
                    if (code != 200)
                    {
                        string message = root.TryGetProperty("message", out JsonElement messageElem) &&
                            messageElem.ValueKind == JsonValueKind.String
                            ? messageElem.GetString()
                            : "";
                        throw new IotDbException(code, message ?? "");
                    }

                    return;
                }

                throw new IotDbException(0, Locale.IsRussian ?
                    "Неожиданный ответ REST API IoTDB." :
                    "Unexpected IoTDB REST API response.");
            }
            catch (JsonException ex)
            {
                throw new IotDbException(0, Locale.IsRussian ?
                    "Неожиданный ответ REST API IoTDB." :
                    "Unexpected IoTDB REST API response.", ex);
            }
        }

        /// <summary>
        /// Parses an array of strings.
        /// </summary>
        private static string[] ParseStringArray(JsonElement arrayElem)
        {
            if (arrayElem.ValueKind != JsonValueKind.Array)
                return [];

            string[] values = new string[arrayElem.GetArrayLength()];
            int index = 0;

            foreach (JsonElement item in arrayElem.EnumerateArray())
            {
                values[index++] = item.ValueKind == JsonValueKind.String
                    ? item.GetString()
                    : item.ToString();
            }

            return values;
        }

        /// <summary>
        /// Parses a cell value according to its data type.
        /// </summary>
        private static object ParseValue(JsonElement cell, string dataType)
        {
            if (cell.ValueKind == JsonValueKind.Null || cell.ValueKind == JsonValueKind.Undefined)
                return null;

            switch (dataType?.ToUpperInvariant())
            {
                case "TIMESTAMP":
                case "INT64":
                    if (cell.ValueKind != JsonValueKind.Number)
                        return null;
                    if (cell.TryGetInt64(out long longValue))
                        return longValue;
                    return (long)cell.GetDouble();

                case "INT32":
                    if (cell.ValueKind != JsonValueKind.Number)
                        return null;
                    if (cell.TryGetInt32(out int intValue))
                        return intValue;
                    return (int)cell.GetDouble();

                case "FLOAT":
                case "DOUBLE":
                    return cell.ValueKind == JsonValueKind.Number ? cell.GetDouble() : null;

                case "BOOLEAN":
                    return cell.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? cell.GetBoolean()
                        : null;

                case "STRING":
                case "TEXT":
                    return cell.ValueKind == JsonValueKind.String ? cell.GetString() : cell.ToString();

                default:
                    return cell.ValueKind switch
                    {
                        JsonValueKind.String => cell.GetString(),
                        JsonValueKind.Number => cell.TryGetInt64(out long value) ? value : cell.GetDouble(),
                        JsonValueKind.True or JsonValueKind.False => cell.GetBoolean(),
                        _ => cell.ToString()
                    };
            }
        }

        /// <summary>
        /// Parses a query result.
        /// </summary>
        private static IotDbQueryResult ParseQueryResult(string responseText)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(responseText);
                JsonElement root = doc.RootElement;

                if (root.TryGetProperty("column_names", out JsonElement columnsElem))
                {
                    string[] columnNames = ParseStringArray(columnsElem);
                    string[] dataTypes = root.TryGetProperty("data_types", out JsonElement typesElem)
                        ? ParseStringArray(typesElem)
                        : [];
                    List<object[]> rows = [];

                    if (root.TryGetProperty("values", out JsonElement valuesElem) &&
                        valuesElem.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement rowElem in valuesElem.EnumerateArray())
                        {
                            if (rowElem.ValueKind != JsonValueKind.Array)
                                continue;

                            object[] row = new object[columnNames.Length];
                            int index = 0;

                            foreach (JsonElement cell in rowElem.EnumerateArray())
                            {
                                if (index >= row.Length)
                                    break;

                                row[index] = ParseValue(cell, index < dataTypes.Length ? dataTypes[index] : null);
                                index++;
                            }

                            rows.Add(row);
                        }
                    }

                    return new IotDbQueryResult(columnNames, dataTypes, rows);
                }

                if (root.TryGetProperty("code", out JsonElement codeElem) &&
                    codeElem.TryGetInt32(out int code))
                {
                    if (code != 200)
                    {
                        string message = root.TryGetProperty("message", out JsonElement messageElem) &&
                            messageElem.ValueKind == JsonValueKind.String
                            ? messageElem.GetString()
                            : "";
                        throw new IotDbException(code, message ?? "");
                    }

                    return IotDbQueryResult.Empty;
                }

                throw new IotDbException(0, Locale.IsRussian ?
                    "Неожиданный ответ REST API IoTDB." :
                    "Unexpected IoTDB REST API response.");
            }
            catch (JsonException ex)
            {
                throw new IotDbException(0, Locale.IsRussian ?
                    "Неожиданный ответ REST API IoTDB." :
                    "Unexpected IoTDB REST API response.", ex);
            }
        }

        /// <summary>
        /// Serializes the specified request.
        /// </summary>
        private static string Serialize(object request)
        {
            return JsonSerializer.Serialize(request);
        }


        /// <summary>
        /// Reads the timestamp precision from the IoTDB server.
        /// </summary>
        public void DetectTimestampPrecision()
        {
            IotDbQueryResult result = Query("", "SHOW VARIABLES");
            int nameIndex = result.GetColumnIndex("Variable");
            int valueIndex = result.GetColumnIndex("Value");

            if (nameIndex < 0 || valueIndex < 0)
            {
                throw new IotDbException(0, Locale.IsRussian ?
                    "Переменная TimestampPrecision IoTDB не найдена." :
                    "The IoTDB TimestampPrecision variable was not found.");
            }

            foreach (object[] row in result.Rows)
            {
                if (nameIndex >= row.Length || valueIndex >= row.Length)
                    continue;

                string name = Convert.ToString(row[nameIndex], CultureInfo.InvariantCulture);
                string value = Convert.ToString(row[valueIndex], CultureInfo.InvariantCulture);

                if (string.Equals(name, "TimestampPrecision", StringComparison.OrdinalIgnoreCase))
                {
                    timestampPrecision = (value ?? "").ToLowerInvariant() switch
                    {
                        "ms" => IotDbTimestampPrecision.Millisecond,
                        "us" => IotDbTimestampPrecision.Microsecond,
                        "ns" => IotDbTimestampPrecision.Nanosecond,
                        _ => throw new IotDbException(0, string.Format(Locale.IsRussian ?
                            "Неподдерживаемая точность времени IoTDB '{0}'." :
                            "Unsupported IoTDB timestamp precision '{0}'.", value))
                    };
                    return;
                }
            }

            throw new IotDbException(0, Locale.IsRussian ?
                "Переменная TimestampPrecision IoTDB не найдена." :
                "The IoTDB TimestampPrecision variable was not found.");
        }

        /// <summary>
        /// Executes a query and returns its result.
        /// </summary>
        public IotDbQueryResult Query(string database, string sql, int? rowLimit = null)
        {
            IotDbSqlRequest request = new()
            {
                Database = database ?? "",
                Sql = sql,
                RowLimit = rowLimit
            };

            string responseText = Post("/rest/table/v1/query", Serialize(request));
            return ParseQueryResult(responseText);
        }

        /// <summary>
        /// Executes a statement that does not return data.
        /// </summary>
        public void NonQuery(string database, string sql)
        {
            IotDbSqlRequest request = new()
            {
                Database = database ?? "",
                Sql = sql
            };

            string responseText = Post("/rest/table/v1/nonQuery", Serialize(request));
            CheckStatus(responseText);
        }

        /// <summary>
        /// Inserts a tablet.
        /// </summary>
        public void InsertTablet(IotDbTabletRequest tablet, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(tablet, nameof(tablet));
            string responseText = Post("/rest/table/v1/insertTablet", Serialize(tablet), cancellationToken);
            CheckStatus(responseText);
        }

        /// <summary>
        /// Releases resources.
        /// </summary>
        public void Dispose()
        {
            if (!disposed)
            {
                httpClient.Dispose();
                disposed = true;
            }
        }
    }
}
