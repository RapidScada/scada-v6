// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information

using Scada.Forms;
using Scada.Server.Config;
using Scada.Server.Modules.ModArcIotDb.Config;

namespace Scada.Server.Modules.ModArcIotDb.View.Forms
{
    /// <summary>
    /// Represents a form for editing historical archive options.
    /// <para>Представляет форму для редактирования параметров архива исторических данных.</para>
    /// </summary>
    public partial class FrmIotDbHAO : Form
    {
        private readonly AppDirs appDirs;             // the application directories
        private readonly ArchiveConfig archiveConfig; // the archive configuration
        private readonly IotDbHAO options;            // the archive options


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        private FrmIotDbHAO()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public FrmIotDbHAO(AppDirs appDirs, ArchiveConfig archiveConfig)
            : this()
        {
            this.appDirs = appDirs ?? throw new ArgumentNullException(nameof(appDirs));
            this.archiveConfig = archiveConfig ?? throw new ArgumentNullException(nameof(archiveConfig));
            options = new IotDbHAO(archiveConfig.CustomOptions);
        }


        /// <summary>
        /// Fills the connection combo box from a configuration file.
        /// </summary>
        private static void FillConnections(ComboBox comboBox, string configDir)
        {
            string configFileName = Path.Combine(configDir, ModuleConfig.DefaultFileName);

            if (File.Exists(configFileName))
            {
                ModuleConfig moduleConfig = new();

                if (moduleConfig.Load(configFileName, out string errMsg))
                {
                    comboBox.Items.Clear();
                    comboBox.Items.AddRange([.. moduleConfig.Connections.Keys]);
                }
                else
                {
                    ScadaUiUtils.ShowError(errMsg);
                }
            }
        }

        /// <summary>
        /// Sets the controls according to the options.
        /// </summary>
        private void OptionsToControls()
        {
            // general options
            ctrlHistoricalArchiveOptions.ArchiveOptions = options;

            // database options
            cbConnection.Text = options.Connection;
            numBatchSize.SetValue(options.BatchSize);
            numFlushInterval.SetValue(options.FlushInterval);
        }

        /// <summary>
        /// Sets the options according to the controls.
        /// </summary>
        private void ControlsToOptions()
        {
            // general options
            ctrlHistoricalArchiveOptions.ControlsToOptions();

            // database options
            options.Connection = cbConnection.Text;
            options.BatchSize = Convert.ToInt32(numBatchSize.Value);
            options.FlushInterval = Convert.ToInt32(numFlushInterval.Value);
            options.AddToOptionList(archiveConfig.CustomOptions);
        }


        private void FrmIotDbHAO_Load(object sender, EventArgs e)
        {
            FormTranslator.Translate(this, GetType().FullName);
            FormTranslator.Translate(ctrlHistoricalArchiveOptions, ctrlHistoricalArchiveOptions.GetType().FullName);

            FillConnections(cbConnection, appDirs.ConfigDir);
            OptionsToControls();
        }

        private void btnManageConn_Click(object sender, EventArgs e)
        {
            FrmConnManager frmConnManager = new(appDirs.ConfigDir);

            if (frmConnManager.ShowDialog() == DialogResult.OK)
            {
                cbConnection.Items.Clear();
                cbConnection.Items.AddRange(frmConnManager.ConnectionNames);
            }
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            ControlsToOptions();
            DialogResult = DialogResult.OK;
        }
    }
}
