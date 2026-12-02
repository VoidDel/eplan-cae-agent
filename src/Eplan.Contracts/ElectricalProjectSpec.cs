using System;
using System.Collections.Generic;

namespace Eplan.Contracts;

/// <summary>
/// Full specification for generating an EPLAN Electric P8 / Pro Panel electrical project,
/// performing IEC 60364 load & wire sizing, and synchronizing AutomationML (.aml) with TIA Portal V21.1.
/// </summary>
public sealed class ElectricalProjectSpec
{
    public string ProjectName { get; set; } = "AutoStation_Electrical_EPLAN";
    public string DrawingStandard { get; set; } = "GB_IEC_81346";
    /// <summary>
    /// Incoming supply: AC380V_3P_N_PE | AC220V_1P_N_PE
    /// </summary>
    public string SupplySystem { get; set; } = "AC380V_3P_N_PE";
    public double SupplyVoltageV { get; set; } = 380.0;
    public double ControlVoltageVdc { get; set; } = 24.0;
    public double PowerReserveFactor { get; set; } = 1.25;

    public string? ProjectTemplatePath { get; set; }
    public string? PdfExportScheme { get; set; } = "Standard_Color_Jump";
    public CabinetEnclosureSpec Cabinet { get; set; } = new();

    public List<PowerCircuitSpec> PowerCircuits { get; set; } = new();
    public List<SafetyCircuitSpec> SafetyCircuits { get; set; } = new();
    public List<EplanPlcStationSpec> PlcStations { get; set; } = new();
    public List<SchematicMacroCallSpec> CustomMacroPages { get; set; } = new();
}

public sealed class CabinetEnclosureSpec
{
    public string LocationTag { get; set; } = "+CAB1";
    public double WidthMm { get; set; } = 800;
    public double HeightMm { get; set; } = 1800;
    public double DepthMm { get; set; } = 500;
    public int CoolingFanCount { get; set; } = 2;
    public bool IncludeCabinetLighting { get; set; } = true;
}

public sealed class PowerCircuitSpec
{
    /// <summary>
    /// Higher-level function per IEC 81346, e.g. "=OP10"
    /// </summary>
    public string HigherLevelFunction { get; set; } = "=OP10";
    public string MountingLocation { get; set; } = "+CAB1";
    /// <summary>
    /// IEC 81346 device tag, e.g. "-U1", "-M1", "-E1"
    /// </summary>
    public string DeviceTag { get; set; } = "-U1";
    /// <summary>
    /// ServoDrive | VfdMotor | DirectMotor3P | Heater | DcPowerSupply24V | PneumaticValveIsland | IndustrialPC
    /// </summary>
    public string LoadType { get; set; } = "ServoDrive";
    public string DescriptionZh { get; set; } = "X轴伺服驱动回路";
    public string DescriptionEn { get; set; } = "X-Axis Servo Drive Circuit";
    /// <summary>
    /// Preferred brand: Siemens | Inovance | Schneider | MeanWell | Chint
    /// </summary>
    public string PreferredBrand { get; set; } = "Siemens";
    public string? PartNumberOverride { get; set; }
    public double RatedPowerKw { get; set; } = 0.75;
    public int Phases { get; set; } = 3;
    public double? BreakerAmpsOverride { get; set; }
    public double? WireCrossSectionMm2Override { get; set; }
    public bool Has24VHoldingBrake { get; set; } = false;
}

public sealed class SafetyCircuitSpec
{
    public string HigherLevelFunction { get; set; } = "=SAFE";
    public string MountingLocation { get; set; } = "+CAB1";
    public string DeviceTag { get; set; } = "-KF1";
    /// <summary>
    /// DualEStop | GuardDoorLock | SafetyLightCurtain | TwoHandStart
    /// </summary>
    public string SafetyType { get; set; } = "DualEStop";
    /// <summary>
    /// SafetyRelay (Pilz/Omron/3SK1) | FailsafePlcFDI (S7-1500F / 1200FC G2)
    /// </summary>
    public string Architecture { get; set; } = "SafetyRelay";
    public string SafetyRelayBrand { get; set; } = "Pilz";
    public int ChannelCount { get; set; } = 2;
    public string DescriptionZh { get; set; } = "双通道急停与安全门联锁回路";
}

public sealed class EplanPlcStationSpec
{
    public string HigherLevelFunction { get; set; } = "=PLC";
    public string MountingLocation { get; set; } = "+CAB1";
    public string StationName { get; set; } = "OP10_PressFit_Station";
    public string PlcName { get; set; } = "PLC_Main";
    public string CpuDeviceTag { get; set; } = "-K1";
    public string CpuOrderNumber { get; set; } = "6ES7 516-3FP03-0AB0";
    public string FirmwareVersion { get; set; } = "V4.1";
    public string IpAddress { get; set; } = "192.168.10.10";
    public string SubnetMask { get; set; } = "255.255.255.0";
    public string ProfinetSubnetName { get; set; } = "PN_Cell_Line1";
    public bool EnableFailsafe { get; set; } = false;

    public List<EplanPlcModuleSpec> RackModules { get; set; } = new();
    public List<EplanProfinetSlaveSpec> ProfinetSlaves { get; set; } = new();
    public List<EplanIoChannelSpec> IoChannels { get; set; } = new();
}

public sealed class EplanPlcModuleSpec
{
    public int SlotNumber { get; set; } = 2;
    public string DeviceTag { get; set; } = "-K2";
    public string ModuleName { get; set; } = "DI_32x24VDC_1";
    public string OrderNumber { get; set; } = "6ES7 521-1BL00-0AB0";
    public string FirmwareVersion { get; set; } = "V2.2";
    public bool IsFailsafeIo { get; set; } = false;
}

public sealed class EplanProfinetSlaveSpec
{
    public string DeviceName { get; set; } = "ET200SP_ValveIsland";
    public string DeviceTag { get; set; } = "-U10";
    public string DeviceRole { get; set; } = "RemoteIO";
    public string OrderNumber { get; set; } = "6ES7 155-6AU01-0BN0";
    public string FirmwareVersion { get; set; } = "V4.2";
    public string IpAddress { get; set; } = "192.168.10.21";
}

public sealed class EplanIoChannelSpec
{
    public string SymbolicName { get; set; } = "";
    public string DataType { get; set; } = "Bool";
    /// <summary>
    /// %I0.0, %Q0.0, %IW64
    /// </summary>
    public string PlcAddress { get; set; } = "%I0.0";
    /// <summary>
    /// Sensor3WirePNP | PushButtonNO | PushButtonNC | SolenoidValve24V | RelayOutput24V | Analog4_20mA | Analog0_10V
    /// </summary>
    public string FieldDeviceType { get; set; } = "Sensor3WirePNP";
    public string FieldDeviceTag { get; set; } = "-B1";
    public string TerminalStrip { get; set; } = "-X2";
    public string TerminalPin { get; set; } = "1";
    public string WireNumber { get; set; } = "101";
    public string FunctionTextZh { get; set; } = "";
    public string FunctionTextEn { get; set; } = "";
}

public sealed class SchematicMacroCallSpec
{
    public string PageName { get; set; } = "=OP10+CAB1/10";
    public string PageTitleZh { get; set; } = "";
    public string MacroFileName { get; set; } = "Power_Main_AC380V.emp";
    public int Variant { get; set; } = 0;
    public string? ValueSetName { get; set; }
    public Dictionary<string, string> Placeholders { get; set; } = new();
}
