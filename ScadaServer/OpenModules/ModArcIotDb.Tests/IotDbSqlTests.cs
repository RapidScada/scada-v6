using Scada.Server.Modules.ModArcIotDb.Logic;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class IotDbSqlTests
    {
        [TestMethod]
        public void ValidateDatabaseName()
        {
            Assert.AreEqual("scada_db1", IotDbSql.ValidateDatabaseName("scada_db1"));
            Assert.ThrowsExactly<IotDbException>(() => IotDbSql.ValidateDatabaseName(""));
            Assert.ThrowsExactly<IotDbException>(() => IotDbSql.ValidateDatabaseName("scada-db"));
            Assert.ThrowsExactly<IotDbException>(() => IotDbSql.ValidateDatabaseName("1scada"));
        }

        [TestMethod]
        public void EscapeString()
        {
            Assert.AreEqual("a''b", IotDbSql.EscapeString("a'b"));
            Assert.AreEqual("", IotDbSql.EscapeString(null));
        }

        [TestMethod]
        public void BuildCreateQueries()
        {
            Assert.AreEqual("CREATE DATABASE IF NOT EXISTS scada",
                IotDbSql.BuildCreateDatabaseQuery("scada"));
            Assert.AreEqual(
                "CREATE TABLE IF NOT EXISTS scada_arc_iotdb " +
                "(archive_code STRING TAG, cnl_num STRING TAG, val DOUBLE FIELD, " +
                "stat INT32 FIELD, avail BOOLEAN FIELD)",
                IotDbSql.BuildCreateTableQuery());
        }

        [TestMethod]
        public void BuildTrendQuery()
        {
            string sql = IotDbSql.BuildTrendQuery("Arch'1", 5, 100, 200, 150, 1000);

            StringAssert.Contains(sql, "SELECT time, val, stat FROM scada_arc_iotdb");
            StringAssert.Contains(sql, "archive_code = 'Arch''1'");
            StringAssert.Contains(sql, "cnl_num = '5'");
            StringAssert.Contains(sql, "time >= 100");
            StringAssert.Contains(sql, "time <= 200");
            StringAssert.Contains(sql, "time > 150");
            StringAssert.Contains(sql, "ORDER BY time LIMIT 1000");
        }

        [TestMethod]
        public void BuildTimestampQuery()
        {
            string sql = IotDbSql.BuildTimestampQuery("Archive", 100, 200, null, 500);

            StringAssert.Contains(sql, "SELECT time FROM scada_arc_iotdb");
            StringAssert.Contains(sql, "archive_code = 'Archive'");
            StringAssert.Contains(sql, "cnl_num = '-1'");
            StringAssert.Contains(sql, "avail = true");
            StringAssert.Contains(sql, "ORDER BY time LIMIT 500");
        }

        [TestMethod]
        public void BuildSliceQuery()
        {
            string sql = IotDbSql.BuildSliceQuery("Archive", [1, 2], 100, 100);

            StringAssert.Contains(sql, "SELECT time, cnl_num, val, stat FROM scada_arc_iotdb");
            StringAssert.Contains(sql, "cnl_num IN ('1', '2')");
            StringAssert.Contains(sql, "time >= 100");
            StringAssert.Contains(sql, "time <= 100");
        }

        [TestMethod]
        public void BuildLastTimeQuery()
        {
            string sql = IotDbSql.BuildLastTimeQuery("Archive");

            StringAssert.Contains(sql, "archive_code = 'Archive'");
            StringAssert.Contains(sql, "cnl_num = '-1'");
            StringAssert.Contains(sql, "avail = true");
            StringAssert.EndsWith(sql, "ORDER BY time DESC LIMIT 1");
        }

        [TestMethod]
        public void BuildDeleteOutdatedQuery()
        {
            string sql = IotDbSql.BuildDeleteOutdatedQuery("Arch'1", 123);

            StringAssert.Contains(sql, "DELETE FROM scada_arc_iotdb");
            StringAssert.Contains(sql, "archive_code = 'Arch''1'");
            StringAssert.EndsWith(sql, "time < 123");
        }
    }
}
