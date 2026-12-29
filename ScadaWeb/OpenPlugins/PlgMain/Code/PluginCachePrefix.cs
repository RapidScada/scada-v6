// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Web.Plugins.PlgMain.Code
{
    /// <summary>
    /// Specifies some prefixes for generating cache keys.
    /// <para>Задаёт некоторые префиксы для формирования ключей кэша.</para>
    /// </summary>
    internal static class PluginCachePrefix
    {
        public const string ArcWriteTime = nameof(ArcWriteTime);
        public const string CnlList = nameof(CnlList);
        public const string CurData = nameof(CurData);
        public const string EventIdList = nameof(EventIdList);
        public const string EventLog = nameof(EventLog);
        public const string Events = nameof(Events);
        public const string HistDataByView = nameof(HistDataByView);
        public const string LastAvailableEvents = nameof(LastAvailableEvents);
        public const string LastEvents = nameof(LastEvents);
        public const string LastEventsByView = nameof(LastEventsByView);
    }
}
