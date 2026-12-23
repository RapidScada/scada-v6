using Scada.Config;
using Scada.Server.Modules.ModArcIotDb.Config;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class ModuleConfigTests
    {
        [TestMethod]
        public void SaveAndLoadConnections()
        {
            string fileName = Path.Combine(Path.GetTempPath(), $"ModArcIotDb_{Guid.NewGuid():N}.xml");

            try
            {
                ModuleConfig config = new();
                config.Connections["IotDbConn"] = new ConnectionOptions
                {
                    Name = "IotDbConn",
                    Url = "http://localhost:18080",
                    Username = "root",
                    Password = "secret",
                    Database = "scada"
                };

                Assert.IsTrue(config.Save(fileName, out string errMsg), errMsg);
                string xml = File.ReadAllText(fileName);
                Assert.IsFalse(xml.Contains("secret", StringComparison.Ordinal));

                ModuleConfig loaded = new();
                Assert.IsTrue(loaded.Load(fileName, out errMsg), errMsg);
                Assert.IsTrue(loaded.Connections.TryGetValue("IotDbConn", out ConnectionOptions options));
                Assert.AreEqual("http://localhost:18080", options.Url);
                Assert.AreEqual("root", options.Username);
                Assert.AreEqual("secret", options.Password);
                Assert.AreEqual("scada", options.Database);
            }
            finally
            {
                if (File.Exists(fileName))
                    File.Delete(fileName);
            }
        }

        [TestMethod]
        public void ArchiveOptionsRoundTrip()
        {
            OptionList options = new()
            {
                ["Connection"] = "IotDbConn",
                ["BatchSize"] = "500",
                ["FlushInterval"] = "250",
                ["ReadOnly"] = "false",
                ["IsPeriodic"] = "false",
                ["WriteWithPeriod"] = "false",
                ["WriteOnChange"] = "true"
            };

            IotDbHAO hao = new(options);
            Assert.AreEqual("IotDbConn", hao.Connection);
            Assert.AreEqual(500, hao.BatchSize);
            Assert.AreEqual(250, hao.FlushInterval);
            Assert.IsTrue(hao.WriteOnChange);

            OptionList saved = new();
            hao.AddToOptionList(saved);
            Assert.AreEqual("IotDbConn", saved["Connection"]);
            Assert.AreEqual("500", saved["BatchSize"]);
            Assert.AreEqual("250", saved["FlushInterval"]);
        }
    }
}
