using Scada.Server.Lang;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class TestSetup
    {
        [AssemblyInitialize]
        public static void Initialize(TestContext context)
        {
            ServerPhrases.Init();
        }
    }
}
