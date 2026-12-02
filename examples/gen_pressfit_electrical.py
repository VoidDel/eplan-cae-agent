#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Example: Dual-Axis Servo Press-Fit & Inspection Cell Electrical Engineering Spec (EPLAN Electric P8)
Aligned 1:1 with the Siemens TIA Portal V21.1 ServoPressFit_Cell_V21 project!
"""

import json
from pathlib import Path

ELECTRICAL_SPEC = {
    "projectName": "ServoPressFit_Cell_EPLAN",
    "drawingStandard": "GB_IEC_81346",
    "supplySystem": "AC380V_3P_N_PE",
    "supplyVoltageV": 380.0,
    "controlVoltageVdc": 24.0,
    "powerReserveFactor": 1.25,
    "pdfExportScheme": "Standard_Color_Jump",
    "cabinet": {
        "locationTag": "+CAB1",
        "widthMm": 800,
        "heightMm": 1800,
        "depthMm": 500,
        "coolingFanCount": 2,
        "includeCabinetLighting": True,
    },
    "powerCircuits": [
        {
            "higherLevelFunction": "=OP10",
            "mountingLocation": "+CAB1",
            "deviceTag": "-U1",
            "loadType": "ServoDrive",
            "descriptionZh": "压装主轴 Z 轴伺服驱动回路 (带24V抱闸)",
            "preferredBrand": "Siemens",
            "ratedPowerKw": 1.5,
            "phases": 3,
            "has24VHoldingBrake": True,
        },
        {
            "higherLevelFunction": "=OP10",
            "mountingLocation": "+CAB1",
            "deviceTag": "-U2",
            "loadType": "ServoDrive",
            "descriptionZh": "移载横轴 X 轴伺服驱动回路",
            "preferredBrand": "Inovance",
            "ratedPowerKw": 0.75,
            "phases": 3,
            "has24VHoldingBrake": False,
        },
    ],
    "safetyCircuits": [
        {
            "higherLevelFunction": "=SAFE",
            "mountingLocation": "+CAB1",
            "deviceTag": "-KF1",
            "safetyType": "DualEStop",
            "architecture": "SafetyRelay",
            "safetyRelayBrand": "Pilz",
            "channelCount": 2,
            "descriptionZh": "双通道急停按钮与安全光栅硬件联锁回路",
        }
    ],
    "plcStations": [
        {
            "higherLevelFunction": "=PLC",
            "mountingLocation": "+CAB1",
            "stationName": "OP10_PressFit_Station",
            "plcName": "PLC_Main",
            "cpuDeviceTag": "-K1",
            "cpuOrderNumber": "6ES7 516-3FP03-0AB0",
            "firmwareVersion": "V4.1",
            "ipAddress": "192.168.10.10",
            "subnetMask": "255.255.255.0",
            "profinetSubnetName": "PN_Cell_Line1",
            "enableFailsafe": True,
            "rackModules": [
                {"slotNumber": 2, "deviceTag": "-K2", "moduleName": "DI_32x24VDC_1", "orderNumber": "6ES7 521-1BL00-0AB0", "firmwareVersion": "V2.2"},
                {"slotNumber": 3, "deviceTag": "-K3", "moduleName": "DQ_32x24VDC_1", "orderNumber": "6ES7 522-1BL01-0AB0", "firmwareVersion": "V2.2"},
                {"slotNumber": 4, "deviceTag": "-K4", "moduleName": "AI_8xU_I_ForceSensor", "orderNumber": "6ES7 531-7KF00-0AB0", "firmwareVersion": "V2.1"},
                {"slotNumber": 5, "deviceTag": "-K5", "moduleName": "FDI_16x24VDC_Safety", "orderNumber": "6ES7 526-1BH00-0AB0", "firmwareVersion": "V1.0", "isFailsafeIo": True},
            ],
            "profinetSlaves": [
                {"deviceName": "ET200SP_ValveIsland", "deviceTag": "-U10", "deviceRole": "RemoteIO", "orderNumber": "6ES7 155-6AU01-0BN0", "firmwareVersion": "V4.2", "ipAddress": "192.168.10.21"},
                {"deviceName": "SCALANCE_Switch_OP10", "deviceTag": "-U11", "deviceRole": "ScalanceSwitch", "orderNumber": "6GK5 208-0BA00-2AC2", "firmwareVersion": "V4.3", "ipAddress": "192.168.10.2"},
            ],
            "ioChannels": [
                {"symbolicName": "diStartBtn", "dataType": "Bool", "plcAddress": "%I0.0", "fieldDeviceType": "PushButtonNO", "fieldDeviceTag": "-S1", "terminalStrip": "-X2", "terminalPin": "1", "wireNumber": "101", "functionTextZh": "双按钮启动", "functionTextEn": "Dual Start Button"},
                {"symbolicName": "diStopBtn", "dataType": "Bool", "plcAddress": "%I0.1", "fieldDeviceType": "PushButtonNC", "fieldDeviceTag": "-S2", "terminalStrip": "-X2", "terminalPin": "2", "wireNumber": "102", "functionTextZh": "正常停止按钮", "functionTextEn": "Stop Button"},
                {"symbolicName": "diClampHome", "dataType": "Bool", "plcAddress": "%I0.3", "fieldDeviceType": "Sensor3WirePNP", "fieldDeviceTag": "-B1", "terminalStrip": "-X2", "terminalPin": "3", "wireNumber": "103", "functionTextZh": "夹紧气缸原位磁开", "functionTextEn": "Clamp Cylinder Home"},
                {"symbolicName": "diClampWork", "dataType": "Bool", "plcAddress": "%I0.4", "fieldDeviceType": "Sensor3WirePNP", "fieldDeviceTag": "-B2", "terminalStrip": "-X2", "terminalPin": "4", "wireNumber": "104", "functionTextZh": "夹紧气缸动位磁开", "functionTextEn": "Clamp Cylinder Work"},
                {"symbolicName": "aiPressForceRaw", "dataType": "Int", "plcAddress": "%IW64", "fieldDeviceType": "Analog4_20mA", "fieldDeviceTag": "-B10", "terminalStrip": "-X4", "terminalPin": "1", "wireNumber": "301", "functionTextZh": "压装力传感器 4-20mA", "functionTextEn": "Press Force Loadcell"},
                {"symbolicName": "dqClampExtend", "dataType": "Bool", "plcAddress": "%Q0.0", "fieldDeviceType": "SolenoidValve24V", "fieldDeviceTag": "-Y1", "terminalStrip": "-X3", "terminalPin": "1", "wireNumber": "201", "functionTextZh": "夹紧气缸伸出电磁阀", "functionTextEn": "Clamp Extend Valve"},
                {"symbolicName": "dqClampRetract", "dataType": "Bool", "plcAddress": "%Q0.1", "fieldDeviceType": "SolenoidValve24V", "fieldDeviceTag": "-Y2", "terminalStrip": "-X3", "terminalPin": "2", "wireNumber": "202", "functionTextZh": "夹紧气缸缩回电磁阀", "functionTextEn": "Clamp Retract Valve"},
            ],
        }
    ],
    "customMacroPages": [
        {"pageName": "=MAIN+CAB1/1", "pageTitleZh": "AC380V 总电源配电图", "macroFileName": "MainPower_AC380V_Dist.emp", "variant": 0},
        {"pageName": "=MAIN+CAB1/2", "pageTitleZh": "DC24V 控制电源分配图", "macroFileName": "PSU_24VDC_Distribution.emp", "variant": 0},
        {"pageName": "=SAFE+CAB1/3", "pageTitleZh": "急停与安全光栅回路图", "macroFileName": "Safety_DualChannel_EStop.emp", "variant": 0},
        {"pageName": "=OP10+CAB1/4", "pageTitleZh": "Z轴西门子V90伺服驱动图", "macroFileName": "Servo_V90_PN_Axis.emp", "variant": 0},
        {"pageName": "=OP10+CAB1/5", "pageTitleZh": "X轴汇川SV660N伺服驱动图", "macroFileName": "Servo_SV660N_Axis.emp", "variant": 0},
    ],
}


if __name__ == "__main__":
    out = Path(__file__).resolve().parent / "pressfit_electrical_spec.json"
    out.write_text(json.dumps(ELECTRICAL_SPEC, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Generated electrical spec: {out}")
