// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Web.Plugins.PlgMain.Code
{
    /// <summary>
    /// The class provides helper methods for working with a cache.
    /// <para>Класс, предоставляющий вспомогательные методы для использования кэша.</para>
    /// </summary>
    internal static class PluginCache
    {
        /// <summary>
        /// Gets the cache key for the plugin.
        /// </summary>
        public static string GetKey(string subprefix, object objectID)
        {
            return WebUtils.GetCacheKey(PluginInfo.PluginCode, subprefix, objectID);
        }

        /// <summary>
        /// Gets the cache key for the plugin.
        /// </summary>
        public static string GetKey(string subprefix, params object[] args)
        {
            return WebUtils.GetCacheKey(PluginInfo.PluginCode, subprefix, args);
        }
    }
}
