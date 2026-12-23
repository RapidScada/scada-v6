// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Scada;
using System.Xml;

namespace Scada.Server.Modules.ModArcIotDb.Config
{
    /// <summary>
    /// Represents options for connecting to an IoTDB server.
    /// <para>Представляет параметры соединения с сервером IoTDB.</para>
    /// </summary>
    internal class ConnectionOptions
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public ConnectionOptions()
        {
            Name = "";
            Url = "";
            Username = "";
            Password = "";
            Database = "";
        }


        /// <summary>
        /// Gets or sets the connection name.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// Gets or sets the REST API URL.
        /// </summary>
        public string Url { get; set; }

        /// <summary>
        /// Gets or sets the database username.
        /// </summary>
        public string Username { get; set; }

        /// <summary>
        /// Gets or sets the database password.
        /// </summary>
        public string Password { get; set; }

        /// <summary>
        /// Gets or sets the database name.
        /// </summary>
        public string Database { get; set; }


        /// <summary>
        /// Loads the options from the XML node.
        /// </summary>
        public void LoadFromXml(XmlNode xmlNode)
        {
            ArgumentNullException.ThrowIfNull(xmlNode, nameof(xmlNode));
            Name = xmlNode.GetChildAsString("Name");
            Url = xmlNode.GetChildAsString("Url");
            Username = xmlNode.GetChildAsString("Username");
            Password = ScadaUtils.Decrypt(xmlNode.GetChildAsString("Password"));
            Database = xmlNode.GetChildAsString("Database");
        }

        /// <summary>
        /// Saves the options into the XML node.
        /// </summary>
        public void SaveToXml(XmlElement xmlElem)
        {
            ArgumentNullException.ThrowIfNull(xmlElem, nameof(xmlElem));

            xmlElem.AppendElem("Name", Name);
            xmlElem.AppendElem("Url", Url);
            xmlElem.AppendElem("Username", Username);
            xmlElem.AppendElem("Password", ScadaUtils.Encrypt(Password));
            xmlElem.AppendElem("Database", Database);
        }
    }
}
