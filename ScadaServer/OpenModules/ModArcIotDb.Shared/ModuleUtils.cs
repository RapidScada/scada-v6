// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Server.Modules.ModArcIotDb
{
    /// <summary>
    /// The class provides helper methods for the module.
    /// <para>Класс, предоставляющий вспомогательные методы для модуля.</para>
    /// </summary>
    internal static class ModuleUtils
    {
        /// <summary>
        /// The module code.
        /// </summary>
        public const string ModuleCode = "ModArcIotDb";

        /// <summary>
        /// The default batch size.
        /// </summary>
        public const int DefaultBatchSize = 1000;

        /// <summary>
        /// The default flush interval, ms.
        /// </summary>
        public const int DefaultFlushInterval = 1000;

        /// <summary>
        /// The table name used by the module.
        /// </summary>
        public const string DataTable = "scada_arc_iotdb";
    }
}
