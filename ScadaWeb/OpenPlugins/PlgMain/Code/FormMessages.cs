// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Web.Plugins.PlgMain.Code
{
    /// <summary>
    /// Represents form messages to display to the user.
    /// <para>Представляет сообщения формы, отображаемые пользователю.</para>
    /// </summary>
    public class FormMessages
    {
        public string Error { get; set; } = "";
        public string Warning { get; set; } = "";
        public string Primary { get; set; } = "";
        public string Success { get; set; } = "";

        public bool HasError => !string.IsNullOrEmpty(Error);
        public bool HasWarning => !string.IsNullOrEmpty(Warning);
        public bool HasPrimary => !string.IsNullOrEmpty(Primary);
        public bool HasSuccess => !string.IsNullOrEmpty(Success);
    }
}
