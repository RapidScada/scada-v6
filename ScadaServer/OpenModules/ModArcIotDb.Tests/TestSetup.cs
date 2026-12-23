using Scada.Lang;
using Scada.Server.Lang;

namespace Scada.Server.Modules.ModArcIotDb.Tests
{
    [TestClass]
    public class TestSetup
    {
        [AssemblyInitialize]
        public static void Initialize(TestContext context)
        {
            Locale.SetCultureToEnglish();
            ServerPhrases.Init();
        }
    }
}
