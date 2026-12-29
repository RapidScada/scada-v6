// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using Scada.Comm.Drivers.DrvOpcUa.Config;
using Scada.Lang;
using Scada.Log;
using System.Reflection;
using System.Text;

namespace Scada.Comm.Drivers.DrvOpcUa
{
    /// <summary>
    /// Provides a base class for using an OPC client.
    /// <para>Предоставляет базовый класс для использования OPC-клиента.</para>
    /// </summary>
    public abstract class OpcClientHelperBase
    {
        /// <summary>
        /// The ceritficate life time in months.
        /// </summary>
        private const ushort CertificateLifeTime = 120;

        protected readonly OpcConnectionOptions connectionOptions; // the connection options
        protected readonly ILog log;                               // implements logging
        protected readonly long helperID;                          // the random ID
        protected readonly ISessionFactory sessionFactory;         // creates sessions


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public OpcClientHelperBase(OpcConnectionOptions connectionOptions, ILog log)
        {
            this.connectionOptions = connectionOptions ?? throw new ArgumentNullException(nameof(connectionOptions));
            this.log = log ?? throw new ArgumentNullException(nameof(log));
            helperID = ScadaUtils.GenerateUniqueID();
            sessionFactory = new DefaultSessionFactory(null);

            AutoAccept = false;
            OpcSession = null;
        }


        /// <summary>
        /// Gets or sets a value indicating whether to automatically accept server certificates.
        /// </summary>
        public bool AutoAccept { get; set; }

        /// <summary>
        /// Gets the OPC session
        /// </summary>
        public ISession OpcSession { get; protected set; }

        /// <summary>
        /// Gets a value indicating whether a connection the OPC server is established.
        /// </summary>
        public bool IsConnected => OpcSession != null && OpcSession.Connected;


        /// <summary>
        /// Gets the OPC application name.
        /// </summary>
        private string GetAppName()
        {
            return $"{DriverUtils.DriverCode}_{helperID} Application";
        }

        /// <summary>
        /// Gets the OPC session name.
        /// </summary>
        private string GetSessionName()
        {
            return $"{DriverUtils.DriverCode}_{helperID} Session";
        }

        /// <summary>
        /// Selects an OPC endpoint according to the connection options.
        /// </summary>
        private async Task<EndpointDescription> SelectEndpointAsync()
        {
            // see CoreClientUtils.SelectEndpoint method
            // https://github.com/OPCFoundation/UA-.NETStandard/blob/master/Libraries/Opc.Ua.Client/CoreClientUtils.cs

            Uri discoveryUrl = CoreClientUtils.GetDiscoveryUrl(connectionOptions.ServerUrl);
            EndpointConfiguration endpointConfiguration = EndpointConfiguration.Create();
            endpointConfiguration.OperationTimeout = CoreClientUtils.DefaultDiscoverTimeout;

            // connect to the server's discovery endpoint and find the available configuration
            using DiscoveryClient client = await DiscoveryClient.CreateAsync(
                discoveryUrl, endpointConfiguration, (ITelemetryContext)null);
            string securityPolicy = connectionOptions.GetSecurityPolicy();
            EndpointDescriptionCollection endpoints = await client.GetEndpointsAsync(null);

            foreach (EndpointDescription endpoint in endpoints)
            {
                if (endpoint.EndpointUrl.StartsWith(discoveryUrl.Scheme) &&
                    endpoint.SecurityMode == connectionOptions.SecurityMode &&
                    endpoint.SecurityPolicyUri == securityPolicy)
                {
                    return endpoint;
                }
            }

            throw new ScadaException(Locale.IsRussian ?
                "Конечная точка с указанными параметрами безопасности не найдена." :
                "Endpoint with the specified security options not found.");
        }

        /// <summary>
        /// Validates the certificate.
        /// </summary>
        private void CertificateValidator_CertificateValidation(CertificateValidator validator,
            CertificateValidationEventArgs e)
        {
            if (e.Error.StatusCode == StatusCodes.BadCertificateUntrusted)
            {
                e.Accept = AutoAccept;

                if (AutoAccept)
                {
                    log.WriteLine(Locale.IsRussian ?
                        "Принятый сертификат: {0}" :
                        "Accepted certificate: {0}", e.Certificate.Subject);
                }
                else
                {
                    log.WriteLine(Locale.IsRussian ?
                        "Отклоненный сертификат: {0}" :
                        "Rejected certificate: {0}", e.Certificate.Subject);
                }
            }
        }

        /// <summary>
        /// Reads the OPC configuration.
        /// </summary>
        protected abstract Stream ReadConfiguration();

        /// <summary>
        /// Gets the resource stream that contains the default OPC configuration.
        /// </summary>
        protected static Stream GetConfigResourceStream()
        {
            string resourceName = ScadaUtils.IsRunningOnWin ?
                "Scada.Comm.Drivers.DrvOpcUa.Config.DrvOpcUa.Win.xml" :
                "Scada.Comm.Drivers.DrvOpcUa.Config.DrvOpcUa.Linux.xml";
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName) ??
                throw new ScadaException(string.Format(Locale.IsRussian ?
                    "Ресурс {0} не найден." :
                    "Resource {0} not found.", resourceName));
        }

        /// <summary>
        /// Connects to the OPC server asynchronously.
        /// </summary>
        public async Task ConnectAsync()
        {
            // see client exmaple
            // https://github.com/OPCFoundation/UA-.NETStandard/blob/master/Applications/ConsoleReferenceClient/UAClient.cs

            ApplicationInstance application = new((ITelemetryContext)null)
            {
                ApplicationName = GetAppName(),
                ApplicationType = ApplicationType.Client,
                ConfigSectionName = "Scada.Comm.Drivers.DrvOpcUa"
            };

            // load application configuration
            ApplicationConfiguration config;

            using (Stream stream = ReadConfiguration())
            {
                config = await application.LoadApplicationConfigurationAsync(stream, false);
            }

            // check application certificate
            if (connectionOptions.SecurityMode != MessageSecurityMode.None)
            {
                bool haveAppCertificate = await application.CheckApplicationInstanceCertificatesAsync(
                    false, CertificateLifeTime);
    
                if (!haveAppCertificate)
                {
                    throw new ScadaException(Locale.IsRussian ?
                        "Сертификат экземпляра приложения недействителен." :
                        "Application instance certificate is invalid.");
                }

                IReadOnlyList<string> uris = X509Utils.GetApplicationUrisFromCertificate(
                    config.SecurityConfiguration.ApplicationCertificate.Certificate);

                if (uris.Count == 0)
                {
                    throw new ScadaException(Locale.IsRussian ?
                        "В сертификате экземпляра приложения отсутствует URI приложения." :
                        "Application instance certificate does not contain an application URI.");
                }

                if (!uris.Contains(config.ApplicationUri, StringComparer.Ordinal))
                    config.ApplicationUri = uris[0];
    
                if (config.SecurityConfiguration.AutoAcceptUntrustedCertificates)
                    AutoAccept = true;
    
                config.CertificateValidator.CertificateValidation += CertificateValidator_CertificateValidation;
            }

            // create session
            EndpointDescription selectedEndpoint = await SelectEndpointAsync();
            EndpointConfiguration endpointConfiguration = EndpointConfiguration.Create(config);
            ConfiguredEndpoint endpoint = new(null, selectedEndpoint, endpointConfiguration);
            UserIdentity userIdentity = connectionOptions.AuthenticationMode == AuthenticationMode.Username 
                ? new UserIdentity(connectionOptions.Username, Encoding.UTF8.GetBytes(connectionOptions.Password))
                : new UserIdentity(new AnonymousIdentityToken());

            OpcSession = await sessionFactory.CreateAsync(config, endpoint, false, GetSessionName(),
                (uint)config.ClientConfiguration.DefaultSessionTimeout, userIdentity, null, CancellationToken.None);

            log.WriteLine(Locale.IsRussian ?
                "OPC-сессия создана успешно" :
                "OPC session created successfully");
        }
    }
}
