using Scada.Server.Modules.ModArcIotDb.Logic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbRestClientTests
    {
        private sealed class CapturedRequest
        {
            public HttpMethod Method { get; set; }
            public Uri Uri { get; set; }
            public string Body { get; set; }
            public string Authorization { get; set; }
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<string, string, HttpResponseMessage> respond;

            public FakeHandler(Func<string, string, HttpResponseMessage> respond)
            {
                this.respond = respond;
            }

            public List<CapturedRequest> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                string body = request.Content == null
                    ? ""
                    : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();

                Requests.Add(new CapturedRequest
                {
                    Method = request.Method,
                    Uri = request.RequestUri,
                    Body = body,
                    Authorization = request.Headers.Authorization?.ToString()
                });

                return Task.FromResult(respond(request.RequestUri.AbsolutePath, body));
            }
        }

        private sealed class CancellingHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage();
            }
        }

        private static HttpResponseMessage JsonResponse(string json,
            HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private static IotDbRestClient CreateClient(FakeHandler handler)
        {
            return new IotDbRestClient("localhost:18080/rest/", "root", "root", handler);
        }

        [TestMethod]
        public void QueryParsesRowsAndSendsRequest()
        {
            const string response = """
                {
                  "column_names": ["time", "val", "stat"],
                  "data_types": ["TIMESTAMP", "DOUBLE", "INT32"],
                  "values": [[1700000000000, 1.5, 1], [1700000001000, null, 0]]
                }
                """;
            FakeHandler handler = new((_, _) => JsonResponse(response));
            IotDbRestClient client = CreateClient(handler);

            IotDbQueryResult result = client.Query("scada", "SELECT time, val, stat FROM t", 100);

            Assert.AreEqual(2, result.RowCount);
            Assert.AreEqual(1700000000000L, result.Rows[0][0]);
            Assert.AreEqual(1.5, result.Rows[0][1]);
            Assert.AreEqual(1, result.Rows[0][2]);
            Assert.IsNull(result.Rows[1][1]);

            CapturedRequest request = handler.Requests[0];
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/rest/table/v1/query", request.Uri.AbsolutePath);
            Assert.AreEqual("Basic cm9vdDpyb290", request.Authorization);

            using JsonDocument doc = JsonDocument.Parse(request.Body);
            Assert.AreEqual("scada", doc.RootElement.GetProperty("database").GetString());
            Assert.AreEqual("SELECT time, val, stat FROM t", doc.RootElement.GetProperty("sql").GetString());
            Assert.AreEqual(100, doc.RootElement.GetProperty("row_limit").GetInt32());
        }

        [TestMethod]
        public void QueryThrowsWhenServerReturnsErrorCode()
        {
            FakeHandler handler = new((_, _) =>
                JsonResponse("""{"code":701,"message":"permission denied"}"""));
            IotDbRestClient client = CreateClient(handler);

            IotDbException ex = Assert.ThrowsExactly<IotDbException>(
                () => client.Query("scada", "SELECT 1"));

            Assert.AreEqual(701, ex.Code);
            StringAssert.Contains(ex.Message, "permission denied");
        }

        [TestMethod]
        public void NonQueryThrowsOnHttpError()
        {
            FakeHandler handler = new((_, _) =>
                JsonResponse("""{"code":500,"message":"boom"}""", HttpStatusCode.InternalServerError));
            IotDbRestClient client = CreateClient(handler);

            IotDbException ex = Assert.ThrowsExactly<IotDbException>(
                () => client.NonQuery("scada", "CREATE TABLE t"));

            Assert.AreEqual(500, ex.Code);
            StringAssert.Contains(ex.Message, "HTTP 500");
            StringAssert.Contains(ex.Message, "boom");
        }

        [TestMethod]
        public void InsertTabletSendsNullsAndTableName()
        {
            FakeHandler handler = new((_, _) =>
                JsonResponse("""{"code":200,"message":"SUCCESS_STATUS"}"""));
            IotDbRestClient client = CreateClient(handler);
            IotDbTabletRequest tablet = new()
            {
                Database = "scada",
                Table = "scada_arc_iotdb",
                Timestamps = [1L],
                ColumnNames = ["archive_code", "cnl_num", "val", "stat", "avail"],
                ColumnCategories = ["TAG", "TAG", "FIELD", "FIELD", "FIELD"],
                DataTypes = ["STRING", "STRING", "DOUBLE", "INT32", "BOOLEAN"],
                Values = [["Archive", "-1", null, null, true]]
            };

            client.InsertTablet(tablet);

            CapturedRequest request = handler.Requests[0];
            Assert.AreEqual("/rest/table/v1/insertTablet", request.Uri.AbsolutePath);

            using JsonDocument doc = JsonDocument.Parse(request.Body);
            Assert.AreEqual("scada_arc_iotdb", doc.RootElement.GetProperty("table").GetString());
            Assert.AreEqual(1, doc.RootElement.GetProperty("timestamps")[0].GetInt64());
            Assert.AreEqual(JsonValueKind.Null, doc.RootElement.GetProperty("values")[0][2].ValueKind);
            Assert.AreEqual(true, doc.RootElement.GetProperty("values")[0][4].GetBoolean());
        }

        [TestMethod]
        public void DetectTimestampPrecision()
        {
            const string response = """
                {
                  "column_names": ["Variable", "Value"],
                  "data_types": ["TEXT", "TEXT"],
                  "values": [["TimestampPrecision", "us"]]
                }
                """;
            FakeHandler handler = new((_, _) => JsonResponse(response));
            IotDbRestClient client = CreateClient(handler);

            client.DetectTimestampPrecision();

            Assert.AreEqual(IotDbTimestampPrecision.Microsecond, client.TimestampPrecision);
        }

        [TestMethod]
        public void DetectTimestampPrecisionFailsForUnknownValue()
        {
            const string response = """
                {
                  "column_names": ["Variable", "Value"],
                  "data_types": ["TEXT", "TEXT"],
                  "values": [["TimestampPrecision", "ps"]]
                }
                """;
            FakeHandler handler = new((_, _) => JsonResponse(response));
            IotDbRestClient client = CreateClient(handler);

            Assert.ThrowsExactly<IotDbException>(() => client.DetectTimestampPrecision());
        }

        [TestMethod]
        public void InvalidUrlIsRejected()
        {
            Assert.ThrowsExactly<IotDbException>(() =>
                new IotDbRestClient("", "root", "root", new FakeHandler((_, _) => JsonResponse("{}"))));
            Assert.ThrowsExactly<IotDbException>(() =>
                new IotDbRestClient("ftp://localhost:18080", "root", "root",
                    new FakeHandler((_, _) => JsonResponse("{}"))));
        }

        [TestMethod]
        public void InsertTabletHonorsCancellationToken()
        {
            using CancellationTokenSource cancellationSource = new();
            using IotDbRestClient client = new("http://localhost:18080", "root", "root",
                new CancellingHandler());
            Task cancelTask = Task.Run(async () =>
            {
                await Task.Delay(100);
                cancellationSource.Cancel();
            });

            Assert.Throws<OperationCanceledException>(() =>
                client.InsertTablet(new IotDbTabletRequest(), cancellationSource.Token));

            cancelTask.Wait();
        }
    }
}
