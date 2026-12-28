// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Comm.Drivers.DrvModbus.Protocol
{
    /// <summary>
    /// Represents a Modbus device model.
    /// <para>Представляет модель устройства Modbus.</para>
    /// </summary>
    public class DeviceModel
    {
        private Dictionary<int, ModbusCmd> cmdByNum;     // the commands accessed by number
        private Dictionary<string, ModbusCmd> cmdByCode; // the commands accessed by code

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public DeviceModel()
        {
            cmdByNum = null;
            cmdByCode = null;

            Addr = 0;
            ElemGroups = [];
            Cmds = [];
        }


        /// <summary>
        /// Gets or sets the device address (unit ID).
        /// </summary>
        public byte Addr { get; set; }

        /// <summary>
        /// Gets the element groups.
        /// </summary>
        public List<ElemGroup> ElemGroups { get; private set; }

        /// <summary>
        /// Gets the commands.
        /// </summary>
        public List<ModbusCmd> Cmds { get; private set; }


        /// <summary>
        /// Creates a new group of Modbus elements.
        /// </summary>
        public virtual ElemGroup CreateElemGroup(DataBlock dataBlock)
        {
            return new ElemGroup(dataBlock);
        }

        /// <summary>
        /// Creates a new Modbus command.
        /// </summary>
        public virtual ModbusCmd CreateModbusCmd(DataBlock dataBlock, bool multiple)
        {
            return new ModbusCmd(dataBlock, multiple);
        }

        /// <summary>
        /// Initializes a command map.
        /// </summary>
        public void InitCmdMap()
        {
            cmdByNum = [];
            cmdByCode = [];

            foreach (ModbusCmd cmd in Cmds)
            {
                if (cmd.CmdNum > 0 && !cmdByNum.ContainsKey(cmd.CmdNum))
                    cmdByNum.Add(cmd.CmdNum, cmd);

                if (!string.IsNullOrEmpty(cmd.CmdCode) && !cmdByCode.ContainsKey(cmd.CmdCode))
                    cmdByCode.Add(cmd.CmdCode, cmd);
            };
        }

        /// <summary>
        /// Gets a command by the specified number.
        /// </summary>
        public ModbusCmd GetCmd(int cmdNum)
        {
            return cmdByNum != null && cmdNum > 0 && cmdByNum.TryGetValue(cmdNum, out ModbusCmd cmd) ? cmd : null;
        }

        /// <summary>
        /// Gets a command by the specified code.
        /// </summary>
        public ModbusCmd GetCmd(string cmdCode)
        {
            return cmdByCode != null && !string.IsNullOrEmpty(cmdCode) &&
                cmdByCode.TryGetValue(cmdCode, out ModbusCmd cmd) ? cmd : null;
        }
    }
}
