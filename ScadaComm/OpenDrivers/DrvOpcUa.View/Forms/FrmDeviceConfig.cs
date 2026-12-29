// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Opc.Ua;
using Opc.Ua.Client;
using Scada.Comm.Drivers.DrvOpcUa.Config;
using Scada.Comm.Drivers.DrvOpcUa.View.Properties;
using Scada.Comm.Lang;
using Scada.Forms;
using Scada.Lang;
using Scada.Log;
using System.ComponentModel;

namespace Scada.Comm.Drivers.DrvOpcUa.View.Forms
{
    /// <summary>
    /// Represents a device configuration form.
    /// <para>Представляет форму конфигурации устройства.</para>
    /// </summary>
    public partial class FrmDeviceConfig : Form
    {
        /// <summary>
        /// Specifies the image keys.
        /// </summary>
        private static class ImageKey
        {
            public const string Command = "cmd.png";
            public const string Empty = "empty.png";
            public const string FolderClosed = "folder_closed.png";
            public const string FolderOpen = "folder_open.png";
            public const string Method = "method.png";
            public const string Object = "obj.png";
            public const string Variable = "variable.png";
        }

        /// <summary>
        /// Describes a data type of a node.
        /// </summary>
        private class DataTypeInfo
        {
            public string FullName { get; set; }
            public bool IsArray { get; set; }
        }

        private readonly AppDirs appDirs;              // the application directories
        private readonly int lineNum;                  // the communication line number
        private readonly int deviceNum;                // the device number
        private readonly OpcLineConfig lineConfig;     // the communication line configuration
        private readonly OpcDeviceConfig deviceConfig; // the device configuration

        private string lineConfigFileName;             // the line configuration file name
        private string deviceConfigFileName;           // the configuration file name
        private bool lineConfigModified;               // the line configuration has been modified
        private bool deviceConfigModified;             // the device configuration has been modified
        private bool changing;                         // controls are being changed programmatically
        private TreeNode subscriptionsNode;            // the tree node of the subscriptions
        private TreeNode commandsNode;                 // the tree node of the commands
        private ISession opcSession;                   // the OPC session


        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        private FrmDeviceConfig()
        {
            InitializeComponent();
            HideControls();
            ctrlEmptyItem.Visible = true;
            ctrlSubscription.Top = ctrlItem.Top = ctrlWriteItemCommand.Top =
                ctrlCallMethodCommand.Top = ctrlReadHistoryCommand.Top = ctrlEmptyItem.Top;
        }

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public FrmDeviceConfig(AppDirs appDirs, int lineNum, int deviceNum)
            : this()
        {
            this.appDirs = appDirs ?? throw new ArgumentNullException(nameof(appDirs));
            this.lineNum = lineNum;
            this.deviceNum = deviceNum;
            lineConfig = new OpcLineConfig();
            deviceConfig = new OpcDeviceConfig();

            lineConfigFileName = "";
            deviceConfigFileName = "";
            lineConfigModified = false;
            deviceConfigModified = false;
            changing = false;
            subscriptionsNode = null;
            commandsNode = null;
            opcSession = null;
        }


        /// <summary>
        /// Gets or sets a value indicating whether the line configuration has been modified.
        /// </summary>
        private bool LineConfigModified
        {
            get
            {
                return lineConfigModified;
            }
            set
            {
                lineConfigModified = value;
                btnSave.Enabled = Modified;
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether the device configuration has been modified.
        /// </summary>
        private bool DeviceConfigModified
        {
            get
            {
                return deviceConfigModified;
            }
            set
            {
                deviceConfigModified = value;
                btnSave.Enabled = Modified;
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether the configuration has been modified.
        /// </summary>
        private bool Modified => LineConfigModified || DeviceConfigModified;


        /// <summary>
        /// Translates the form.
        /// </summary>
        private void TranslateForm()
        {
            FormTranslator.Translate(this, GetType().FullName,
                new FormTranslatorOptions { ToolTip = toolTip, ContextMenus = [cmsServerFolder, cmsServerItem] });
            FormTranslator.Translate(ctrlEmptyItem, ctrlEmptyItem.GetType().FullName);
            FormTranslator.Translate(ctrlSubscription, ctrlSubscription.GetType().FullName);
            FormTranslator.Translate(ctrlItem, ctrlItem.GetType().FullName);
            FormTranslator.Translate(ctrlWriteItemCommand, ctrlWriteItemCommand.GetType().FullName);
            FormTranslator.Translate(ctrlCallMethodCommand, ctrlCallMethodCommand.GetType().FullName);
            FormTranslator.Translate(ctrlReadHistoryCommand, ctrlReadHistoryCommand.GetType().FullName);
            Text = string.Format(Text, deviceNum);
        }

        /// <summary>
        /// Hides the controls that display properties of the selected tree node.
        /// </summary>
        private void HideControls()
        {
            ctrlEmptyItem.Visible = ctrlSubscription.Visible = ctrlItem.Visible = ctrlWriteItemCommand.Visible =
                ctrlCallMethodCommand.Visible = ctrlReadHistoryCommand.Visible = false;
        }

        /// <summary>
        /// Takes the tree view images and loads them into an image list.
        /// </summary>
        private void TakeTreeViewImages()
        {
            // loading images from resources instead of storing in image list prevents them from corruption
            ilTree.Images.Add(ImageKey.Command, Resources.cmd);
            ilTree.Images.Add(ImageKey.Empty, Resources.empty);
            ilTree.Images.Add(ImageKey.FolderClosed, Resources.folder_closed);
            ilTree.Images.Add(ImageKey.FolderOpen, Resources.folder_open);
            ilTree.Images.Add(ImageKey.Method, Resources.method);
            ilTree.Images.Add(ImageKey.Object, Resources.obj);
            ilTree.Images.Add(ImageKey.Variable, Resources.variable);
        }

        /// <summary>
        /// Sets the controls according to the configuration.
        /// </summary>
        private void ConfigToControls()
        {
            changing = true;
            ShowLineConfig();
            FillDeviceTree();
            changing = false;
        }

        /// <summary>
        /// Shows the communication line configuration.
        /// </summary>
        private void ShowLineConfig()
        {
            // connection options
            OpcConnectionOptions connectionOptions = lineConfig.ConnectionOptions;
            txtServerUrl.Text = connectionOptions.ServerUrl;
            numReconnectIfIdle.SetValue(connectionOptions.ReconnectIfIdle);

            // subscription options
            LineSubscriptionOptions subscriptionOptions = lineConfig.SubscriptionOptions;
            cbCreationMode.SelectedIndex = (int)subscriptionOptions.CreationMode;
            txtNodeIdFormat.Text = subscriptionOptions.NodeIdFormat;
            numMaxItemCount.SetValue(subscriptionOptions.MaxItemCount);
            cbTagNamingMode.SelectedIndex = (int)subscriptionOptions.TagNamingMode;
        }

        /// <summary>
        /// Fills the device tree.
        /// </summary>
        private void FillDeviceTree()
        {
            try
            {
                tvDevice.BeginUpdate();
                tvDevice.Nodes.Clear();

                subscriptionsNode = TreeViewExtensions.CreateNode(DriverPhrases.SubscriptionsNode, ImageKey.FolderClosed);
                commandsNode = TreeViewExtensions.CreateNode(DriverPhrases.CommandsNode, ImageKey.FolderClosed);
                int tagNum = 1;

                foreach (SubscriptionConfig subscriptionConfig in deviceConfig.Subscriptions)
                {
                    TreeNode subscriptionNode = CreateSubscriptionNode(subscriptionConfig);
                    subscriptionsNode.Nodes.Add(subscriptionNode);

                    foreach (ItemConfig itemConfig in subscriptionConfig.Items)
                    {
                        subscriptionNode.Nodes.Add(CreateItemNode(itemConfig));
                        itemConfig.Tag = new ItemConfigTag(tagNum);
                        tagNum++;
                    }
                }

                foreach (CommandConfig commandConfig in deviceConfig.Commands)
                {
                    commandsNode.Nodes.Add(CreateCommandNode(commandConfig));
                }

                tvDevice.Nodes.Add(subscriptionsNode);
                tvDevice.Nodes.Add(commandsNode);
                subscriptionsNode.Expand();
                commandsNode.Expand();
            }
            finally
            {
                tvDevice.EndUpdate();
            }
        }

        /// <summary>
        /// Creates a new subscription node according to the subscription configuration.
        /// </summary>
        private static TreeNode CreateSubscriptionNode(SubscriptionConfig subscriptionConfig)
        {
            return TreeViewExtensions.CreateNode(
                GetDisplayName(subscriptionConfig.DisplayName, DriverPhrases.UnnamedSubscription),
                ImageKey.FolderClosed,
                subscriptionConfig);
        }

        /// <summary>
        /// Creates a new monitored item node according to the item configuration.
        /// </summary>
        private static TreeNode CreateItemNode(ItemConfig itemConfig)
        {
            return TreeViewExtensions.CreateNode(
                GetDisplayName(itemConfig.DisplayName, DriverPhrases.UnnamedItem),
                ImageKey.Variable,
                itemConfig);
        }

        /// <summary>
        /// Creates a new command node according to the command configuration.
        /// </summary>
        private static TreeNode CreateCommandNode(CommandConfig commandConfig)
        {
            return TreeViewExtensions.CreateNode(
                GetDisplayName(commandConfig.DisplayName, DriverPhrases.UnnamedCommand),
                ImageKey.Command,
                commandConfig);
        }

        /// <summary>
        /// Returns the specified display name or the default name.
        /// </summary>
        private static string GetDisplayName(string displayName, string defaultName)
        {
            return string.IsNullOrEmpty(displayName) ? defaultName : displayName;
        }

        /// <summary>
        /// Selects an image key depending on the node class.
        /// </summary>
        private static string SelectImageKey(NodeClass nodeClass)
        {
            if (nodeClass.HasFlag(NodeClass.Object))
                return ImageKey.Object;
            else if (nodeClass.HasFlag(NodeClass.Method))
                return ImageKey.Method;
            else
                return ImageKey.Variable;
        }

        /// <summary>
        /// Sets the node image as open or closed folder.
        /// </summary>
        private static void SetFolderImage(TreeNode treeNode)
        {
            if (treeNode.ImageKey.StartsWith("folder_"))
                treeNode.SetImageKey(treeNode.IsExpanded ? ImageKey.FolderOpen : ImageKey.FolderClosed);
        }

        /// <summary>
        /// Selects a context menu depending on the node class.
        /// </summary>
        private ContextMenuStrip SelectContextMenu(NodeClass nodeClass)
        {
            if (nodeClass.HasFlag(NodeClass.Object))
                return cmsServerFolder;
            else if (nodeClass.HasFlag(NodeClass.Variable) || nodeClass.HasFlag(NodeClass.Method))
                return cmsServerItem;
            else
                return null;
        }

        /// <summary>
        /// Sets the enabled property of the server browsing buttons.
        /// </summary>
        private void SetServerButtonsEnabled()
        {
            if (opcSession == null)
            {
                btnConnect.Enabled = true;
                btnDisconnect.Enabled = false;
                btnViewAttrs.Enabled = false;
            }
            else
            {
                btnConnect.Enabled = false;
                btnDisconnect.Enabled = true;
                btnViewAttrs.Enabled = tvServer.SelectedNode != null;
            }
        }

        /// <summary>
        /// Sets the enabled property of the buttons that manipulate the device tree.
        /// </summary>
        private void SetDeviceButtonsEnabled()
        {
            btnAddItem.Enabled = tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag &&
                (serverNodeTag.ClassIs(NodeClass.Variable) || serverNodeTag.ClassIs(NodeClass.Method) &&
                TreeViewExtensions.GetTopParentNode(tvDevice.SelectedNode) == commandsNode);

            bool deviceNodeTagDefined = tvDevice.SelectedNode?.Tag != null;
            btnMoveUpItem.Enabled = deviceNodeTagDefined && tvDevice.SelectedNode.PrevNode != null;
            btnMoveDownItem.Enabled = deviceNodeTagDefined && tvDevice.SelectedNode.NextNode != null;
            btnDeleteItem.Enabled = deviceNodeTagDefined;
        }

        /// <summary>
        /// Update signals if 2 elements are reversed.
        /// </summary>
        private void SwapSignals(TreeNode treeNode1, TreeNode treeNode2)
        {
            if (treeNode1?.Tag is ItemConfig itemConfig1 &&
                treeNode2?.Tag is ItemConfig itemConfig2 &&
                itemConfig1.Tag is ItemConfigTag itemConfigTag1 &&
                itemConfig2.Tag is ItemConfigTag itemConfigTag2)
            {
                (itemConfigTag1.TagNum, itemConfigTag2.TagNum) = (itemConfigTag2.TagNum, itemConfigTag1.TagNum);
                ctrlItem.RefreshTagNum();
            }
        }

        /// <summary>
        /// Update tag numbers starting from the specified node.
        /// </summary>
        private void UpdateTagNums(TreeNode startNode)
        {
            TreeNode startSubscrNode = startNode?.FindClosest(typeof(SubscriptionConfig));

            if (startSubscrNode != null)
            {
                // define initial tag number
                int tagNum = 1;
                TreeNode subscrNode = startSubscrNode.PrevNode;

                while (subscrNode != null)
                {
                    if (subscrNode.LastNode?.Tag is ItemConfig itemConfig &&
                        itemConfig.Tag is ItemConfigTag tag)
                    {
                        tagNum = tag.TagNum + 1;
                        break;
                    }

                    subscrNode = subscrNode.PrevNode;
                }

                // recalculate tag numbers
                subscrNode = startSubscrNode;

                while (subscrNode != null)
                {
                    foreach (TreeNode itemNode in subscrNode.Nodes)
                    {
                        if (itemNode.Tag is ItemConfig itemConfig &&
                            itemConfig.Tag is ItemConfigTag tag)
                        {
                            tag.TagNum = tagNum;
                            tagNum++;
                        }
                    }

                    subscrNode = subscrNode.NextNode;
                }

                ctrlItem.RefreshTagNum();
            }
        }

        /// <summary>
        /// Connects to the OPC server.
        /// </summary>
        private async Task<bool> ConnectToOpcServerAsync()
        {
            try
            {
                OpcClientHelperView helper = new(lineConfig.ConnectionOptions, LogStub.Instance, appDirs)
                {
                    AutoAccept = true
                };

                await helper.ConnectAsync();
                opcSession = helper.OpcSession;
                return true;
            }
            catch (Exception ex)
            {
                ScadaUiUtils.ShowError(ex.BuildErrorMessage(DriverPhrases.ConnectServerError));
                opcSession = null;
                return false;
            }
            finally
            {
                SetServerButtonsEnabled();
            }
        }

        /// <summary>
        /// Disconnects from the OPC server.
        /// </summary>
        private async Task DisconnectFromOpcServerAsync()
        {
            try
            {
                if (opcSession != null)
                {
                    await opcSession.CloseAsync();
                    opcSession = null;
                }
            }
            catch (Exception ex)
            {
                ScadaUiUtils.ShowError(ex.BuildErrorMessage(DriverPhrases.DisconnectServerError));
            }
            finally
            {
                tvServer.Nodes.Clear();
                SetServerButtonsEnabled();
                SetDeviceButtonsEnabled();
            }
        }

        /// <summary>
        /// Browses the server node.
        /// </summary>
        private async Task<bool> BrowseServerNodeAsync(TreeNode treeNode)
        {
            try
            {
                tvServer.BeginUpdate();
                bool fillNodeRequired = false;
                TreeNodeCollection nodeCollection = null;
                ServerNodeTag serverNodeTag = null;
                NodeId nodeId = null;

                if (treeNode == null)
                {
                    fillNodeRequired = true;
                    nodeCollection = tvServer.Nodes;
                    serverNodeTag = null;
                    nodeId = ObjectIds.ObjectsFolder;
                }
                else if (treeNode.Tag is ServerNodeTag tag)
                {
                    fillNodeRequired = !tag.IsFilled;
                    nodeCollection = treeNode.Nodes;
                    serverNodeTag = tag;
                    nodeId = tag.NodeId;
                }

                if (fillNodeRequired && nodeId != null && opcSession != null)
                {
                    Browser browser = new(opcSession)
                    {
                        BrowseDirection = BrowseDirection.Forward,
                        NodeClassMask = (int)NodeClass.Variable | (int)NodeClass.Object | (int)NodeClass.Method,
                        ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences
                    };

                    ReferenceDescriptionCollection browseResults = await browser.BrowseAsync(nodeId);
                    HashSet<NodeId> addedNodeIds = [];
                    nodeCollection.Clear();

                    foreach (ReferenceDescription rd in browseResults)
                    {
                        // nodes may have multiple references (e.g. Organizes, HasComponent)
                        // ancestor back-references cause infinite trees
                        NodeId childNodeId = ExpandedNodeId.ToNodeId(rd.NodeId, opcSession.NamespaceUris);

                        if (childNodeId != null && 
                            (!addedNodeIds.Add(childNodeId) || IsAncestorNode(treeNode, childNodeId)))
                        {
                            continue;
                        }

                        // create child node
                        TreeNode childNode = TreeViewExtensions.CreateNode(rd.DisplayName, SelectImageKey(rd.NodeClass));
                        childNode.Tag = new ServerNodeTag(rd, opcSession.NamespaceUris);
                        childNode.ContextMenuStrip = SelectContextMenu(rd.NodeClass);

                        // allow to expand any node
                        TreeNode emptyNode = TreeViewExtensions.CreateNode(DriverPhrases.EmptyNode, ImageKey.Empty);
                        childNode.Nodes.Add(emptyNode);

                        nodeCollection.Add(childNode);
                    }

                    serverNodeTag?.IsFilled = true;
                }

                return true;
            }
            catch (Exception ex)
            {
                ScadaUiUtils.ShowError(ex.BuildErrorMessage(DriverPhrases.BrowseServerError));
                return false;
            }
            finally
            {
                tvServer.EndUpdate();
            }
        }

        /// <summary>
        /// Checks whether the node ID belongs to the specified tree node or one of its ancestors.
        /// </summary>
        private static bool IsAncestorNode(TreeNode treeNode, NodeId nodeId)
        {
            for (TreeNode node = treeNode; node != null; node = node.Parent)
            {
                if (node.Tag is ServerNodeTag tag && tag.NodeId == nodeId)
                    return true;
            }

            return nodeId == ObjectIds.ObjectsFolder;
        }

        /// <summary>
        /// Adds a new subscription item or command to the configuration.
        /// </summary>
        private async Task<bool> AddItemAsync(TreeNode serverNode)
        {
            if (serverNode?.Tag is ServerNodeTag serverNodeTag)
            {
                if (TreeViewExtensions.GetTopParentNode(tvDevice.SelectedNode) == commandsNode)
                {
                    if (serverNodeTag.ClassIs(NodeClass.Method))
                    {
                        AddCallMethodCommand(serverNodeTag, serverNode.Parent?.Tag as ServerNodeTag);
                        return true;
                    }
                    else if (serverNodeTag.ClassIs(NodeClass.Variable))
                    {
                        await AddWriteItemCommandAsync(serverNodeTag);
                        return true;
                    }
                }
                else if (serverNodeTag.ClassIs(NodeClass.Variable))
                {
                    await AddItemsToSubscriptionAsync([serverNodeTag]);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Adds new subscription items to the configuration.
        /// </summary>
        private async Task AddItemsToSubscriptionAsync(List<ServerNodeTag> serverNodeTags)
        {
            // find subscription
            TreeNode deviceNode = tvDevice.SelectedNode;
            TreeNode subscriptionNode = deviceNode?.FindClosest(typeof(SubscriptionConfig)) ??
                subscriptionsNode.LastNode;
            SubscriptionConfig subscriptionConfig;

            if (subscriptionNode == null)
            {
                // add new subscription
                subscriptionConfig = new SubscriptionConfig();
                subscriptionNode = CreateSubscriptionNode(subscriptionConfig);
                tvDevice.Insert(subscriptionsNode, subscriptionNode,
                    deviceConfig.Subscriptions, subscriptionConfig);
            }
            else
            {
                subscriptionConfig = (SubscriptionConfig)subscriptionNode.Tag;
            }

            // add items
            TreeNode startNode = null;

            try
            {
                tvDevice.BeginUpdate();

                foreach (ServerNodeTag serverNodeTag in serverNodeTags)
                {
                    // create new monitored item
                    ItemConfig itemConfig = new()
                    {
                        NodeID = serverNodeTag.NodeIdStr,
                        DisplayName = serverNodeTag.DisplayName,
                        TagCode = GetTagCode(serverNodeTag),
                        Tag = new ItemConfigTag(0)
                    };

                    if (await GetDataTypeAsync(serverNodeTag.NodeId) is DataTypeInfo dataTypeInfo)
                    {
                        itemConfig.DataTypeName = dataTypeInfo.FullName;
                        itemConfig.IsArray = dataTypeInfo.IsArray;
                    }

                    // add monitored item
                    TreeNode itemNode = CreateItemNode(itemConfig);
                    tvDevice.Insert(subscriptionNode, itemNode, subscriptionConfig.Items, itemConfig);
                    startNode ??= itemNode;
                }
            }
            finally
            {
                tvDevice.EndUpdate();
            }

            UpdateTagNums(startNode);
            DeviceConfigModified = true;
        }

        /// <summary>
        /// Adds a new command of the WriteItem type to the configuration.
        /// </summary>
        private async Task AddWriteItemCommandAsync(ServerNodeTag serverNodeTag)
        {
            WriteItemCommandConfig commandConfig = new()
            {
                DisplayName = serverNodeTag.DisplayName,
                CmdCode = GetTagCode(serverNodeTag),
                NodeID = serverNodeTag.NodeIdStr,
                DataTypeName = (await GetDataTypeAsync(serverNodeTag.NodeId)).FullName ?? ""
            };

            tvDevice.Insert(commandsNode, CreateCommandNode(commandConfig), deviceConfig.Commands, commandConfig);
            DeviceConfigModified = true;
        }

        /// <summary>
        /// Adds a new command of the ReadHistory type to the configuration.
        /// </summary>
        private void AddReadHistoryCommand(ServerNodeTag serverNodeTag)
        {
            string cmdName = serverNodeTag.DisplayName + ".History";
            ReadHistoryCommandConfig commandConfig = new()
            {
                DisplayName = cmdName,
                CmdCode = cmdName
            };

            commandConfig.NodeIDs.Add(serverNodeTag.NodeIdStr);
            tvDevice.Insert(commandsNode, CreateCommandNode(commandConfig), deviceConfig.Commands, commandConfig);
            DeviceConfigModified = true;
        }

        /// <summary>
        /// Adds a new command of the CallMethod type to the configuration.
        /// </summary>
        private void AddCallMethodCommand(ServerNodeTag serverNodeTag, ServerNodeTag parentServerNodeTag)
        {
            CallMethodCommandConfig commandConfig = new()
            {
                DisplayName = serverNodeTag.DisplayName,
                CmdCode = GetTagCode(serverNodeTag),
                NodeID = serverNodeTag.NodeIdStr,
                ParentNodeID = parentServerNodeTag == null ? "" : parentServerNodeTag.NodeIdStr
            };

            tvDevice.Insert(commandsNode, CreateCommandNode(commandConfig), deviceConfig.Commands, commandConfig);
            DeviceConfigModified = true;
        }

        /// <summary>
        /// Gets the tag code depending on the editing options.
        /// </summary>
        private string GetTagCode(ServerNodeTag serverNodeTag)
        {
            return lineConfig.SubscriptionOptions.TagNamingMode == TagNamingMode.NodeID
                ? serverNodeTag.NodeIdStr
                : serverNodeTag.DisplayName;
        }

        /// <summary>
        /// Gets the data type name of the node.
        /// </summary>
        private async Task<DataTypeInfo> GetDataTypeAsync(NodeId nodeId)
        {
            ArgumentNullException.ThrowIfNull(nodeId, nameof(nodeId));

            if (opcSession == null)
                throw new InvalidOperationException("OPC session must not be null.");

            try
            {
                ReadValueIdCollection nodesToRead =
                [
                    new ReadValueId
                    {
                        NodeId = nodeId,
                        AttributeId = Attributes.Value
                    }
                ];

                ReadResponse response = await opcSession.ReadAsync(null, 0, TimestampsToReturn.Neither,
                    nodesToRead, CancellationToken.None);
                ClientBase.ValidateResponse(response.Results, nodesToRead);
                ClientBase.ValidateDiagnosticInfos(response.DiagnosticInfos, nodesToRead);
                DataValue nodeValue = response.Results[0];

                if (StatusCode.IsNotGood(nodeValue.StatusCode) || nodeValue.Value == null)
                    throw new ScadaException(DriverPhrases.UnableToReadData);

                Type dataType = nodeValue.Value.GetType();
                Type elemType = dataType.IsArray ? dataType.GetElementType() : dataType;
                return new DataTypeInfo
                {
                    FullName = elemType.FullName,
                    IsArray = dataType.IsArray && elemType != typeof(string) // string array not supported
                };
            }
            catch (Exception ex)
            {
                ScadaUiUtils.ShowError(ex.BuildErrorMessage(DriverPhrases.GetDataTypeError));
                return null;
            }
        }

        /// <summary>
        /// Saves the line and device configuration.
        /// </summary>
        private bool SaveConfig()
        {
            bool saveOK = true;

            // save line configuration
            if (LineConfigModified)
            {
                if (lineConfig.Save(lineConfigFileName, out string errMsg))
                {
                    LineConfigModified = false;
                }
                else
                {
                    saveOK = false;
                    ScadaUiUtils.ShowError(errMsg);
                }
            }

            // save device configuration
            if (DeviceConfigModified)
            {
                if (deviceConfig.Save(deviceConfigFileName, out string errMsg))
                {
                    DeviceConfigModified = false;
                }
                else
                {
                    saveOK = false;
                    ScadaUiUtils.ShowError(errMsg);
                }
            }

            return saveOK;
        }


        private void FrmDeviceConfig_Load(object sender, EventArgs e)
        {
            TranslateForm();

            // load configuration
            lineConfigFileName = Path.Combine(appDirs.ConfigDir, OpcLineConfig.GetFileName(lineNum));
            deviceConfigFileName = Path.Combine(appDirs.ConfigDir, OpcDeviceConfig.GetFileName(deviceNum));

            if (File.Exists(lineConfigFileName) && !lineConfig.Load(lineConfigFileName, out string errMsg))
                ScadaUiUtils.ShowError(errMsg);

            if (File.Exists(deviceConfigFileName) && !deviceConfig.Load(deviceConfigFileName, out errMsg))
                ScadaUiUtils.ShowError(errMsg);

            // display configuration
            TakeTreeViewImages();
            ConfigToControls();
            SetServerButtonsEnabled();
            SetDeviceButtonsEnabled();
            LineConfigModified = false;
            DeviceConfigModified = false;
        }

        private void FrmDeviceConfig_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (Modified)
            {
                DialogResult result = MessageBox.Show(CommPhrases.SaveDeviceConfigConfirm,
                    CommonPhrases.QuestionCaption, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                switch (result)
                {
                    case DialogResult.Yes:
                        e.Cancel = !SaveConfig();
                        break;

                    case DialogResult.No:
                        break;

                    default:
                        e.Cancel = true;
                        break;
                }
            }
        }

        private async void FrmDeviceConfig_FormClosed(object sender, FormClosedEventArgs e)
        {
            await opcSession?.CloseAsync();
        }


        private void txtServerUrl_TextChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.ConnectionOptions.ServerUrl = txtServerUrl.Text;
                LineConfigModified = true;
            }
        }

        private void btnSecurityOptions_Click(object sender, EventArgs e)
        {
            if (new FrmSecurityOptions(lineConfig.ConnectionOptions).ShowDialog() == DialogResult.OK)
                LineConfigModified = true;
        }

        private void numReconnectIfIdle_ValueChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.ConnectionOptions.ReconnectIfIdle = Convert.ToInt32(numReconnectIfIdle.Value);
                LineConfigModified = true;
            }
        }

        private void cbCreationMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.SubscriptionOptions.CreationMode = (SubscriptionCreationMode)cbCreationMode.SelectedIndex;
                LineConfigModified = true;
            }

            // enable/disable controls
            SubscriptionCreationMode mode = lineConfig.SubscriptionOptions.CreationMode;
            lblTagNamingMode.Enabled = cbTagNamingMode.Enabled = mode == SubscriptionCreationMode.Manual;
            lblNodeIdFormat.Enabled = lblNodeIdFormatExample.Enabled = txtNodeIdFormat.Enabled =
                lblMaxItemCount.Enabled = numMaxItemCount.Enabled = mode == SubscriptionCreationMode.ChannelBased;
        }

        private void txtNodeIdFormat_TextChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.SubscriptionOptions.NodeIdFormat = txtNodeIdFormat.Text;
                LineConfigModified = true;
            }
        }

        private void numMaxItemCount_ValueChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.SubscriptionOptions.MaxItemCount = Convert.ToInt32(numMaxItemCount.Value);
                LineConfigModified = true;
            }
        }

        private void cbTagNamingMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!changing)
            {
                lineConfig.SubscriptionOptions.TagNamingMode = (TagNamingMode)cbTagNamingMode.SelectedIndex;
                LineConfigModified = true;
            }
        }


        private async void btnConnect_ClickAsync(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(lineConfig.ConnectionOptions.ServerUrl))
                ScadaUiUtils.ShowError(DriverPhrases.ServerUrlRequired);
            else if (await ConnectToOpcServerAsync())
                await BrowseServerNodeAsync(null);
        }

        private async void btnDisconnect_Click(object sender, EventArgs e)
        {
            await DisconnectFromOpcServerAsync();
        }

        private void btnViewAttrs_Click(object sender, EventArgs e)
        {
            if (opcSession != null && tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag)
                new FrmNodeAttr(opcSession, serverNodeTag.NodeId).ShowDialog();
        }

        private void tvServer_AfterSelect(object sender, TreeViewEventArgs e)
        {
            SetServerButtonsEnabled();
            SetDeviceButtonsEnabled();
        }

        private async void tvServer_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            await BrowseServerNodeAsync(e.Node);
        }

        private async void tvServer_KeyDown(object sender, KeyEventArgs e)
        {
            TreeNode selectedNode = tvServer.SelectedNode;

            if (e.KeyCode == Keys.Enter && await AddItemAsync(selectedNode))
            {
                // go to the next node
                if (selectedNode.NextNode != null)
                    tvServer.SelectedNode = selectedNode.NextNode;
                else if (selectedNode.Parent?.NextNode != null)
                    tvServer.SelectedNode = selectedNode.Parent.NextNode;
            }
        }

        private void tvServer_NodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            // select tree node on right click
            if (e.Button == MouseButtons.Right && e.Node != null)
                tvServer.SelectedNode = e.Node;
        }

        private async void tvServer_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                await AddItemAsync(tvServer.SelectedNode);
        }


        private async void miAddAllItems_Click(object sender, EventArgs e)
        {
            // add all child items to subscription
            TreeNode selectedNode = tvServer.SelectedNode;

            if (selectedNode?.Tag is ServerNodeTag serverNodeTag &&
                (serverNodeTag.IsFilled || await BrowseServerNodeAsync(selectedNode)))
            {
                List<ServerNodeTag> childTags = [];

                foreach (TreeNode childNode in selectedNode.Nodes)
                {
                    if (childNode.Tag is ServerNodeTag childTag && childTag.ClassIs(NodeClass.Variable))
                        childTags.Add(childTag);
                }

                if (childTags.Count > 0)
                    await AddItemsToSubscriptionAsync(childTags);
                else
                    ScadaUiUtils.ShowWarning(DriverPhrases.NoItemsToAdd);
            }
        }

        private void cmsServerItem_Opening(object sender, CancelEventArgs e)
        {
            // enable or disable menu items
            if (tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag)
            {
                bool isVariable = serverNodeTag.ClassIs(NodeClass.Variable);
                miAddItemToSubscription.Enabled = isVariable;
                miAddWriteItemCommand.Enabled = isVariable;
                miAddReadHistoryCommand.Enabled = isVariable;
                miAddCallMethodCommand.Enabled = serverNodeTag.ClassIs(NodeClass.Method);
            }
        }

        private async void miAddItemToSubscription_Click(object sender, EventArgs e)
        {
            if (tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag &&
                serverNodeTag.ClassIs(NodeClass.Variable))
            {
                await AddItemsToSubscriptionAsync([serverNodeTag]);
            }
        }

        private async void miAddWriteItemCommand_Click(object sender, EventArgs e)
        {
            if (tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag &&
                serverNodeTag.ClassIs(NodeClass.Variable))
            {
                await AddWriteItemCommandAsync(serverNodeTag);
            }
        }

        private void miAddReadHistoryCommand_Click(object sender, EventArgs e)
        {
            if (tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag &&
                serverNodeTag.ClassIs(NodeClass.Variable))
            {
                AddReadHistoryCommand(serverNodeTag);
            }
        }

        private void miAddCallMethodCommand_Click(object sender, EventArgs e)
        {
            if (tvServer.SelectedNode?.Tag is ServerNodeTag serverNodeTag &&
                serverNodeTag.ClassIs(NodeClass.Method))
            {
                AddCallMethodCommand(serverNodeTag, tvServer.SelectedNode.Parent?.Tag as ServerNodeTag);
            }
        }


        private void btnAddSubscription_Click(object sender, EventArgs e)
        {
            // add a new subscription
            SubscriptionConfig subscriptionConfig = new();
            TreeNode subscriptionNode = CreateSubscriptionNode(subscriptionConfig);
            tvDevice.Insert(subscriptionsNode, subscriptionNode,
                deviceConfig.Subscriptions, subscriptionConfig);
            ctrlSubscription.SetFocus();
            DeviceConfigModified = true;
        }

        private async void btnAddItem_Click(object sender, EventArgs e)
        {
            await AddItemAsync(tvServer.SelectedNode);
        }

        private void btnMoveUpItem_Click(object sender, EventArgs e)
        {
            // move up the selected item
            TreeNode selectedNode = tvDevice.SelectedNode;
            object deviceNodeTag = selectedNode?.Tag;

            if (deviceNodeTag is SubscriptionConfig)
            {
                tvDevice.MoveUpSelectedNode(deviceConfig.Subscriptions);
                UpdateTagNums(selectedNode);
            }
            else if (deviceNodeTag is ItemConfig)
            {
                if (selectedNode.Parent.Tag is SubscriptionConfig subscriptionConfig)
                {
                    tvDevice.MoveUpSelectedNode(subscriptionConfig.Items);
                    SwapSignals(selectedNode, selectedNode.NextNode);
                }
            }
            else if (deviceNodeTag is CommandConfig)
            {
                tvDevice.MoveUpSelectedNode(deviceConfig.Commands);
            }

            DeviceConfigModified = true;
        }

        private void btnMoveDownItem_Click(object sender, EventArgs e)
        {
            // move down the selected item
            TreeNode selectedNode = tvDevice.SelectedNode;
            object deviceNodeTag = tvDevice.SelectedNode?.Tag;

            if (deviceNodeTag is SubscriptionConfig)
            {
                tvDevice.MoveDownSelectedNode(deviceConfig.Subscriptions);
                UpdateTagNums(selectedNode);
            }
            else if (deviceNodeTag is ItemConfig)
            {
                if (selectedNode.Parent.Tag is SubscriptionConfig subscriptionConfig)
                {
                    tvDevice.MoveDownSelectedNode(subscriptionConfig.Items);
                    SwapSignals(selectedNode, selectedNode.PrevNode);
                }
            }
            else if (deviceNodeTag is CommandConfig)
            {
                tvDevice.MoveDownSelectedNode(deviceConfig.Commands);
            }

            DeviceConfigModified = true;
        }

        private void btnDeleteItem_Click(object sender, EventArgs e)
        {
            // delete the selected item
            TreeNode selectedNode = tvDevice.SelectedNode;
            object deviceNodeTag = selectedNode?.Tag;

            if (deviceNodeTag is SubscriptionConfig)
            {
                TreeNode nextSubscrNode = selectedNode.NextNode;
                tvDevice.RemoveNode(selectedNode, deviceConfig.Subscriptions);
                UpdateTagNums(nextSubscrNode);
            }
            else if (deviceNodeTag is ItemConfig)
            {
                if (selectedNode.Parent.Tag is SubscriptionConfig subscriptionConfig)
                {
                    TreeNode subscrNode = selectedNode.Parent;
                    tvDevice.RemoveNode(selectedNode, subscriptionConfig.Items);
                    UpdateTagNums(subscrNode);
                }
            }
            else if (deviceNodeTag is CommandConfig)
            {
                tvDevice.RemoveNode(selectedNode, deviceConfig.Commands);
            }

            DeviceConfigModified = true;
        }

        private void tvDevice_AfterSelect(object sender, TreeViewEventArgs e)
        {
            // show parameters of the selected node
            HideControls();
            object deviceNodeTag = e.Node?.Tag;

            if (deviceNodeTag is SubscriptionConfig subscriptionConfig)
            {
                ctrlSubscription.SubscriptionConfig = subscriptionConfig;
                ctrlSubscription.Visible = true;
            }
            else if (deviceNodeTag is ItemConfig itemConfig)
            {
                ctrlItem.ItemConfig = itemConfig;
                ctrlItem.Visible = true;
            }
            else if (deviceNodeTag is WriteItemCommandConfig commandConfig1)
            {
                ctrlWriteItemCommand.CommandConfig = commandConfig1;
                ctrlWriteItemCommand.Visible = true;
            }
            else if (deviceNodeTag is CallMethodCommandConfig commandConfig2)
            {
                ctrlCallMethodCommand.CommandConfig = commandConfig2;
                ctrlCallMethodCommand.Visible = true;
            }
            else if (deviceNodeTag is ReadHistoryCommandConfig commandConfig3)
            {
                ctrlReadHistoryCommand.CommandConfig = commandConfig3;
                ctrlReadHistoryCommand.Visible = true;
            }
            else
            {
                ctrlEmptyItem.Visible = true;
            }

            SetDeviceButtonsEnabled();
        }

        private void tvDevice_AfterExpand(object sender, TreeViewEventArgs e)
        {
            SetFolderImage(e.Node);
        }

        private void tvDevice_AfterCollapse(object sender, TreeViewEventArgs e)
        {
            SetFolderImage(e.Node);
        }

        private void ctrlItem_ObjectChanged(object sender, ObjectChangedEventArgs e)
        {
            DeviceConfigModified = true;
            TreeNode selectedNode = tvDevice.SelectedNode;
            TreeUpdateTypes treeUpdateTypes = (TreeUpdateTypes)e.ChangeArgument;

            if (e.ChangedObject is SubscriptionConfig subscriptionConfig)
            {
                if (treeUpdateTypes.HasFlag(TreeUpdateTypes.CurrentNode))
                    selectedNode.Text = GetDisplayName(subscriptionConfig.DisplayName, DriverPhrases.UnnamedSubscription);
            }
            else if (e.ChangedObject is ItemConfig itemConfig)
            {
                if (treeUpdateTypes.HasFlag(TreeUpdateTypes.CurrentNode))
                    selectedNode.Text = GetDisplayName(itemConfig.DisplayName, DriverPhrases.UnnamedItem);

                if (treeUpdateTypes.HasFlag(TreeUpdateTypes.UpdateTagNums))
                    UpdateTagNums(selectedNode);
            }
            else if (e.ChangedObject is CommandConfig commandConfig)
            {
                if (treeUpdateTypes.HasFlag(TreeUpdateTypes.CurrentNode))
                    selectedNode.Text = GetDisplayName(commandConfig.DisplayName, DriverPhrases.UnnamedCommand);
            }
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            SaveConfig();
        }
    }
}
