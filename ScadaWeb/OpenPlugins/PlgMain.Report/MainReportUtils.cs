// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada.Lang;

namespace Scada.Web.Plugins.PlgMain.Report
{
    /// <summary>
    /// The class contains utility methods for the plugin reports.
    /// <para>Класс, содержащий вспомогательные методы для отчётов плагина.</para>
    /// </summary>
    public static class MainReportUtils
    {
        /// <summary>
        /// Creates a new FormatException for the specified parameter.
        /// </summary>
        private static FormatException NewFormatException(string paramName)
        {
            return new FormatException(string.Format(CommonPhrases.InvalidParamVal, paramName));
        }

        /// <summary>
        /// Gets the value associated with the specified key as a nullable boolean.
        /// </summary>
        public static bool? GetValueAsBoolOrNull(this IDictionary<string, string> dictionary, string key)
        {
            try
            {
                return dictionary.TryGetValue(key, out string valStr) && !string.IsNullOrEmpty(valStr)
                    ? bool.Parse(valStr) 
                    : null;
            }
            catch (FormatException)
            {
                throw NewFormatException(key);
            }
        }

        /// <summary>
        /// Gets the value associated with the specified key as a nullable integer.
        /// </summary>
        public static int? GetValueAsIntOrNull(this IDictionary<string, string> dictionary, string key)
        {
            try
            {
                return dictionary.TryGetValue(key, out string valStr) && !string.IsNullOrEmpty(valStr)
                    ? int.Parse(valStr) 
                    : null;
            }
            catch (FormatException)
            {
                throw NewFormatException(key);
            }
        }
    }
}
