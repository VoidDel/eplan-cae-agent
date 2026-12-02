#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
EPLAN Electrical CAE Agent MCP Server (Dual-Mode: Offline IEC Engine + W3u.exe Workstation Bridge)
Zero third-party dependencies (Python 3 standard library only).

Completes the Mechatronic Digital Thread alongside:
  - solidworks-cad-suite (Mechanical 3D enclosures & actuator counts)
  - siemens-plc-suite    (TIA Portal V21.1 AutomationML .aml & SIMATIC SD .s7dcl/.s7res)
"""

import csv
import io
import json
import math
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid
import xml.etree.ElementTree as ET
import xml.sax.saxutils as saxutils
import zipfile
from pathlib import Path
from typing import Any, Optional

DEFAULT_PROTOCOL_VERSION = "2025-03-26"
WORKER_URL = os.environ.get("EPLAN_WORKER_URL", "http://127.0.0.1:5095").rstrip("/")


def log_err(msg: str) -> None:
    try:
        sys.stderr.write(f"[eplan-electrical-mcp] {msg}\n")
        sys.stderr.flush()
    except Exception:
        pass


# ============================================================================
# Multi-Brand Industrial Electrical Parts Catalog (eCl@ss Aligned) & Macros
# ============================================================================

PARTS_CATALOG = [
    {"id": "MCB_SCH_IC65N_3P_6A", "category": "Breaker", "brand": "Schneider", "modelName": "iC65N 3P C6A", "partNumber": "SE.A9F79306", "eclassCode": "27-14-19-01", "ratedCurrentAmps": 6.0, "ratedPowerKw": 0.0, "macroTemplate": "Power_Branch_3P.ema", "description": "施耐德 3P C6A 微型断路器（小功率支路保护）"},
    {"id": "MCB_SCH_IC65N_3P_10A", "category": "Breaker", "brand": "Schneider", "modelName": "iC65N 3P C10A", "partNumber": "SE.A9F79310", "eclassCode": "27-14-19-01", "ratedCurrentAmps": 10.0, "ratedPowerKw": 0.0, "macroTemplate": "Power_Branch_3P.ema", "description": "施耐德 3P C10A 微型断路器（0.75~1.5kW 伺服/电机支路）"},
    {"id": "MCB_SCH_IC65N_3P_16A", "category": "Breaker", "brand": "Schneider", "modelName": "iC65N 3P C16A", "partNumber": "SE.A9F79316", "eclassCode": "27-14-19-01", "ratedCurrentAmps": 16.0, "ratedPowerKw": 0.0, "macroTemplate": "Power_Branch_3P.ema", "description": "施耐德 3P C16A 微型断路器（2.2~4kW 动力支路）"},
    {"id": "MCB_SCH_IC65N_3P_32A", "category": "Breaker", "brand": "Schneider", "modelName": "iC65N 3P C32A", "partNumber": "SE.A9F79332", "eclassCode": "27-14-19-01", "ratedCurrentAmps": 32.0, "ratedPowerKw": 0.0, "macroTemplate": "MainPower_AC380V_Dist.emp", "description": "施耐德 3P C32A 单机总进线/大功率支路断路器"},
    {"id": "MCB_SCH_IC65N_3P_63A", "category": "Breaker", "brand": "Schneider", "modelName": "iC65N 3P C63A", "partNumber": "SE.A9F79363", "eclassCode": "27-14-19-01", "ratedCurrentAmps": 63.0, "ratedPowerKw": 0.0, "macroTemplate": "MainPower_AC380V_Dist.emp", "description": "施耐德 3P C63A 产线主柜总进线断路器"},
    {"id": "MPCB_SIE_3RV2_10A", "category": "Breaker", "brand": "Siemens", "modelName": "SIRIUS 3RV2011-1JA10 (7-10A)", "partNumber": "SIE.3RV2011-1JA10", "eclassCode": "27-37-04-01", "ratedCurrentAmps": 10.0, "ratedPowerKw": 0.0, "macroTemplate": "Motor_Direct_3P.ema", "description": "西门子 SIRIUS 电动机保护断路器"},
    {"id": "SERVO_SIE_V90_075KW", "category": "ServoDrive", "brand": "Siemens", "modelName": "SINAMICS V90 PN 0.75kW 3AC400V", "partNumber": "SIE.6SL3210-5FE10-8UF0", "eclassCode": "27-27-09-01", "ratedCurrentAmps": 2.6, "ratedPowerKw": 0.75, "macroTemplate": "Servo_V90_PN_Axis.emp", "description": "西门子 V90 PROFINET 0.75kW 伺服驱动器"},
    {"id": "SERVO_SIE_V90_150KW", "category": "ServoDrive", "brand": "Siemens", "modelName": "SINAMICS V90 PN 1.5kW 3AC400V", "partNumber": "SIE.6SL3210-5FE11-5UF0", "eclassCode": "27-27-09-01", "ratedCurrentAmps": 4.7, "ratedPowerKw": 1.5, "macroTemplate": "Servo_V90_PN_Axis.emp", "description": "西门子 V90 PROFINET 1.5kW 伺服驱动器"},
    {"id": "SERVO_INO_SV660N_075KW", "category": "ServoDrive", "brand": "Inovance", "modelName": "汇川 SV660N 0.75kW", "partNumber": "INO.SV660NS5R5I", "eclassCode": "27-27-09-01", "ratedCurrentAmps": 3.8, "ratedPowerKw": 0.75, "macroTemplate": "Servo_SV660N_Axis.emp", "description": "汇川 SV660N 总线型 0.75kW 伺服驱动器"},
    {"id": "SERVO_INO_SV660N_150KW", "category": "ServoDrive", "brand": "Inovance", "modelName": "汇川 SV660N 1.5kW", "partNumber": "INO.SV660NS012I", "eclassCode": "27-27-09-01", "ratedCurrentAmps": 6.2, "ratedPowerKw": 1.5, "macroTemplate": "Servo_SV660N_Axis.emp", "description": "汇川 SV660N 总线型 1.5kW 伺服驱动器"},
    {"id": "PSU_MW_NDR240_24", "category": "PowerSupply24V", "brand": "MeanWell", "modelName": "NDR-240-24 (24VDC/10A)", "partNumber": "MW.NDR-240-24", "eclassCode": "27-04-90-02", "ratedCurrentAmps": 10.0, "ratedPowerKw": 0.24, "macroTemplate": "PSU_24VDC_Distribution.emp", "description": "明纬导轨式 24VDC 10A 240W 开关电源"},
    {"id": "PSU_MW_SDR480_24", "category": "PowerSupply24V", "brand": "MeanWell", "modelName": "SDR-480-24 (24VDC/20A)", "partNumber": "MW.SDR-480-24", "eclassCode": "27-04-90-02", "ratedCurrentAmps": 20.0, "ratedPowerKw": 0.48, "macroTemplate": "PSU_24VDC_Distribution.emp", "description": "明纬导轨式 24VDC 20A 480W 高效开关电源"},
    {"id": "PSU_SIE_PSU6200_10A", "category": "PowerSupply24V", "brand": "Siemens", "modelName": "SITOP PSU6200 24V/10A", "partNumber": "SIE.6EP3334-7SB00-3AX0", "eclassCode": "27-04-90-02", "ratedCurrentAmps": 10.0, "ratedPowerKw": 0.24, "macroTemplate": "PSU_24VDC_Distribution.emp", "description": "西门子 SITOP PSU6200 24VDC/10A 诊断型电源"},
    {"id": "SAF_PILZ_PNOZ_S3", "category": "SafetyRelay", "brand": "Pilz", "modelName": "PNOZ s3 24VDC 2 n/o", "partNumber": "PNOZ.751103", "eclassCode": "27-37-18-19", "ratedCurrentAmps": 6.0, "ratedPowerKw": 0.0, "macroTemplate": "Safety_DualChannel_EStop.emp", "description": "皮尔磁 PNOZsigma 双通道急停/安全门安全继电器"},
    {"id": "SAF_SIE_3SK1", "category": "SafetyRelay", "brand": "Siemens", "modelName": "SIRIUS 3SK1111-1AB30", "partNumber": "SIE.3SK1111-1AB30", "eclassCode": "27-37-18-19", "ratedCurrentAmps": 5.0, "ratedPowerKw": 0.0, "macroTemplate": "Safety_DualChannel_EStop.emp", "description": "西门子 SIRIUS 3SK1 双通道安全继电器"},
    {"id": "SAF_OMR_G9SE", "category": "SafetyRelay", "brand": "Omron", "modelName": "G9SE-201 DC24", "partNumber": "OMR.G9SE-201-DC24", "eclassCode": "27-37-18-19", "ratedCurrentAmps": 5.0, "ratedPowerKw": 0.0, "macroTemplate": "Safety_DualChannel_EStop.emp", "description": "欧姆龙薄型双通道安全继电器"},
    {"id": "REL_OMR_MY2N_DC24", "category": "Relay", "brand": "Omron", "modelName": "MY2N-GS DC24 + PYFZ-08-E", "partNumber": "OMR.MY2N-GS-DC24", "eclassCode": "27-37-16-01", "ratedCurrentAmps": 7.0, "ratedPowerKw": 0.0, "macroTemplate": "IO_DQ16_Relay_Valves.ema", "description": "欧姆龙带灯中间继电器 24VDC"},
]

MACRO_TEMPLATES = [
    {"macroFile": "MainPower_AC380V_Dist.emp", "type": "PageMacro", "placeholders": ["<MainBreakerPart>", "<MainWireMm2>", "<SurgeProtector>"], "description": "AC380V 三相五线总进线、防雷浪涌与主断路器配电页宏"},
    {"macroFile": "PSU_24VDC_Distribution.emp", "type": "PageMacro", "placeholders": ["<PsuPartNo>", "<PsuAmps>", "<BranchFuses>"], "description": "DC24V 开关电源及控制/PLC/阀岛/传感器分路保护页宏"},
    {"macroFile": "Safety_DualChannel_EStop.emp", "type": "PageMacro", "placeholders": ["<SafetyRelayPart>", "<EStopCount>", "<DoorSwitchCount>"], "description": "ISO 13849 双通道急停与安全门锁联锁控制页宏"},
    {"macroFile": "Servo_V90_PN_Axis.emp", "type": "PageMacro", "placeholders": ["<AxisTag>", "<DrivePartNo>", "<MotorPowerKw>", "<BreakerPartNo>", "<WireMm2>"], "description": "西门子 SINAMICS V90 PN 伺服驱动器主回路+STO+抱闸标准页宏"},
    {"macroFile": "Servo_SV660N_Axis.emp", "type": "PageMacro", "placeholders": ["<AxisTag>", "<DrivePartNo>", "<MotorPowerKw>", "<BreakerPartNo>", "<WireMm2>"], "description": "汇川 SV660N 总线型伺服驱动器标准页宏"},
    {"macroFile": "IO_DI16_PNP_Sensors.ema", "type": "WindowMacro", "placeholders": ["<PlcCardTag>", "<StartAddr>", "<TerminalStrip>"], "description": "16通道 PNP 三线制光电/磁性传感器端子排接线窗口宏"},
    {"macroFile": "IO_DQ16_Relay_Valves.ema", "type": "WindowMacro", "placeholders": ["<PlcCardTag>", "<StartAddr>", "<RelayGroupTag>"], "description": "16通道中间继电器模组/电磁阀驱动输出窗口宏"},
]

BREAKER_STEPS = [6.0, 10.0, 16.0, 20.0, 25.0, 32.0, 40.0, 50.0, 63.0, 80.0, 100.0, 125.0]
WIRE_AMPACITY = [
    (0.75, 6.0),
    (1.0, 10.0),
    (1.5, 13.5),
    (2.5, 18.0),
    (4.0, 24.0),
    (6.0, 31.0),
    (10.0, 42.0),
    (16.0, 56.0),
    (25.0, 73.0),
    (35.0, 89.0),
]


# ============================================================================
# HTTP Client Helpers (LAN Proxy Bypass)
# ============================================================================


def _build_worker_opener(url: str) -> urllib.request.OpenerDirector:
    host = (urllib.parse.urlparse(url).hostname or "").lower()
    if host in ("localhost", "127.0.0.1", "::1") or host.startswith(("192.168.", "10.", "172.")):
        return urllib.request.build_opener(urllib.request.ProxyHandler({}))
    return urllib.request.build_opener()


def worker_http_json(method: str, path: str, payload: Any = None, timeout: int = 120) -> dict:
    url = f"{WORKER_URL}{path}"
    data = None
    headers = {"Accept": "application/json"}
    if payload is not None:
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        headers["Content-Type"] = "application/json; charset=utf-8"
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    with _build_worker_opener(url).open(req, timeout=timeout) as resp:
        raw = resp.read().decode("utf-8")
        return json.loads(raw) if raw.strip() else {}


def worker_download_zip(path: str, dest_zip: Path, timeout: int = 300) -> None:
    url = f"{WORKER_URL}{path}"
    req = urllib.request.Request(url, method="GET")
    with _build_worker_opener(url).open(req, timeout=timeout) as resp, open(dest_zip, "wb") as f:
        while True:
            chunk = resp.read(65536)
            if not chunk:
                break
            f.write(chunk)


# ============================================================================
# Offline IEC 60364 Load Calculator, DRC Validator & Digital Thread Generators
# ============================================================================


def sanitize_filename(name: str) -> str:
    return re.sub(r'[<>:"/\\|?*]', "_", name or "EPLAN_Project")


def _pick_breaker(req_amps: float) -> float:
    for b in BREAKER_STEPS:
        if b >= req_amps:
            return b
    return 125.0


def _pick_wire_mm2(breaker_amps: float, is_power: bool = True) -> float:
    floor_mm2 = 1.5 if is_power else 0.75
    for mm2, max_a in WIRE_AMPACITY:
        if mm2 >= floor_mm2 and max_a >= breaker_amps:
            return mm2
    return 35.0


def _get_wire_ampacity(mm2: float) -> float:
    for s, max_a in WIRE_AMPACITY:
        if abs(s - mm2) < 0.05:
            return max_a
    return mm2 * 2.5


def _rec_load_part(c: dict) -> str:
    ltype = (c.get("loadType") or "ServoDrive").lower()
    brand = (c.get("preferredBrand") or "Siemens").lower()
    kw = float(c.get("ratedPowerKw", 0.75))
    if "servo" in ltype:
        if brand == "inovance":
            return "INO.SV660NS5R5I" if kw <= 0.8 else "INO.SV660NS012I"
        return "SIE.6SL3210-5FE10-8UF0" if kw <= 0.8 else "SIE.6SL3210-5FE11-5UF0"
    return f"{brand.upper()}.{ltype.upper()}_{kw:g}KW"


def _rec_breaker_part(amps: float, brand: str = "Schneider") -> str:
    if (brand or "").lower() == "siemens" and amps <= 10.0:
        return "SIE.3RV2011-1JA10"
    if amps <= 6.0:
        return "SE.A9F79306"
    if amps <= 10.0:
        return "SE.A9F79310"
    if amps <= 16.0:
        return "SE.A9F79316"
    if amps <= 32.0:
        return "SE.A9F79332"
    return "SE.A9F79363"


def calculate_and_validate_local(spec: dict) -> dict:
    issues: list[dict] = []
    seen_dts: set[str] = set()
    supply_v = float(spec.get("supplyVoltageV", 380.0))
    reserve = max(1.15, float(spec.get("powerReserveFactor", 1.25)))

    total_ac_kw = 0.0
    total_ac_amps = 0.0
    dc24_amps = 0.8
    sizings: list[dict] = []

    for c in spec.get("powerCircuits") or []:
        hlf = c.get("higherLevelFunction") or "=OP10"
        loc = c.get("mountingLocation") or "+CAB1"
        dt = c.get("deviceTag") or "-U1"
        full_dt = f"{hlf}{loc}{dt}"

        if full_dt.upper() in seen_dts:
            issues.append(
                {
                    "severity": "Error",
                    "ruleId": "DRC_DT01",
                    "objectTag": full_dt,
                    "message": f"IEC 81346 设备完整标识符重复: '{full_dt}'",
                    "suggestion": "修改设备代号使其在同一功能与安装位置下唯一（如 -U1, -U2）。",
                }
            )
        seen_dts.add(full_dt.upper())

        if not dt.startswith("-"):
            issues.append(
                {
                    "severity": "Warning",
                    "ruleId": "DRC_IEC01",
                    "objectTag": full_dt,
                    "message": f"设备标识符 '{dt}' 未以 '-' 前缀开头。",
                    "suggestion": "采用标准 IEC 81346 前缀（如 -QF1, -KM1, -U1）。",
                }
            )

        kw = max(0.05, float(c.get("ratedPowerKw", 0.75)))
        phases = int(c.get("phases", 3))
        ltype = c.get("loadType") or "ServoDrive"
        pf_eff = 0.98 if ltype.lower() == "heater" else 0.82
        design_amps = (kw * 1000.0) / (math.sqrt(3.0) * supply_v * pf_eff) if phases == 3 else (kw * 1000.0) / (220.0 * pf_eff)

        total_ac_kw += kw
        total_ac_amps += design_amps
        if c.get("has24VHoldingBrake"):
            dc24_amps += 1.0

        rec_brk = _pick_breaker(design_amps * 1.35)
        actual_brk = float(c["breakerAmpsOverride"]) if c.get("breakerAmpsOverride") is not None else rec_brk
        min_wire = _pick_wire_mm2(actual_brk, is_power=True)
        actual_wire = float(c["wireCrossSectionMm2Override"]) if c.get("wireCrossSectionMm2Override") is not None else min_wire

        wire_max = _get_wire_ampacity(actual_wire)
        if wire_max + 0.5 < actual_brk:
            issues.append(
                {
                    "severity": "Error",
                    "ruleId": "DRC_WIRE01",
                    "objectTag": full_dt,
                    "message": f"导线过载风险：上游断路器 {actual_brk:g}A，但导线截面积 {actual_wire:g} mm² 柜内载流量仅 {wire_max:g}A。",
                    "suggestion": f"将导线截面积提升至 ≥ {min_wire:g} mm² 或减小断路器规格。",
                }
            )

        sizings.append(
            {
                "fullDeviceTag": full_dt,
                "loadType": ltype,
                "descriptionZh": c.get("descriptionZh", ""),
                "ratedPowerKw": round(kw, 3),
                "designCurrentAmps": round(design_amps, 2),
                "breakerAmps": actual_brk,
                "wireCrossSectionMm2": actual_wire,
                "selectedLoadPartNo": c.get("partNumberOverride") or _rec_load_part(c),
                "selectedBreakerPartNo": _rec_breaker_part(actual_brk, c.get("preferredBrand", "Schneider")),
            }
        )

    seen_ips: set[str] = set()
    for st in spec.get("plcStations") or []:
        dc24_amps += 1.2 + len(st.get("rackModules") or []) * 0.35 + len(st.get("profinetSlaves") or []) * 0.6
        ip = (st.get("ipAddress") or "").strip()
        if ip:
            if ip in seen_ips:
                issues.append(
                    {
                        "severity": "Error",
                        "ruleId": "DRC_NET01",
                        "objectTag": st.get("plcName", "PLC"),
                        "message": f"PLC 站点 IP 地址冲突: {ip}",
                        "suggestion": "确保每个 PROFINET 节点 IP 唯一。",
                    }
                )
            seen_ips.add(ip)

        seen_io: set[str] = set()
        seen_terms: set[str] = set()
        loc = st.get("mountingLocation") or "+CAB1"
        for ch in st.get("ioChannels") or []:
            addr = (ch.get("plcAddress") or "").strip()
            dc24_amps += 0.15 if addr.upper().startswith("%Q") else 0.03
            if addr.upper() in seen_io:
                issues.append(
                    {
                        "severity": "Error",
                        "ruleId": "DRC_PLC01",
                        "objectTag": f"{st.get('plcName', 'PLC')}:{ch.get('symbolicName', '')}",
                        "message": f"PLC 通道物理地址重复映射: {addr}",
                        "suggestion": "修正 EPLAN PLC 通道分配表地址冲突。",
                    }
                )
            if addr:
                seen_io.add(addr.upper())

            t_strip = ch.get("terminalStrip") or ""
            t_pin = ch.get("terminalPin") or ""
            if t_strip and t_pin:
                t_key = f"{loc}{t_strip}:{t_pin}".upper()
                if t_key in seen_terms:
                    issues.append(
                        {
                            "severity": "Warning",
                            "ruleId": "DRC_TERM01",
                            "objectTag": t_key,
                            "message": f"端子排引脚重复接线: {t_key} (信号 {ch.get('symbolicName', '')})",
                            "suggestion": "为不同现场信号分配独立端子号，或明确配置双层端子。",
                        }
                    )
                seen_terms.add(t_key)

    has_motion = any(
        any(k in (c.get("loadType") or "").lower() for k in ("servo", "motor"))
        for c in (spec.get("powerCircuits") or [])
    )
    has_safety = bool(spec.get("safetyCircuits")) or any(
        st.get("enableFailsafe") for st in (spec.get("plcStations") or [])
    )
    if has_motion and not has_safety:
        issues.append(
            {
                "severity": "Warning",
                "ruleId": "DRC_SAF01",
                "objectTag": spec.get("projectName", "Project"),
                "message": "包含伺服或电机动力回路，但未声明独立安全继电器或故障安全型 F-CPU。",
                "suggestion": "补充 safetyCircuits（如 Pilz PNOZ s3 / 西门子 3SK1 双通道急停安全回路）。",
            }
        )

    tot_kw = round(total_ac_kw + (dc24_amps * 24.0 / 1000.0), 3)
    tot_amps = round(total_ac_amps + 1.5, 2)
    main_brk = _pick_breaker(tot_amps * reserve)
    main_wire = _pick_wire_mm2(main_brk, is_power=True)
    psu_amps = 10.0 if dc24_amps * reserve <= 10.0 else 20.0

    summary = {
        "totalAcPowerKw": tot_kw,
        "totalAcCurrentAmps": tot_amps,
        "recommendedMainBreakerAmps": main_brk,
        "recommendedMainWireMm2": main_wire,
        "recommendedMainBreakerPartNo": _rec_breaker_part(main_brk, "Schneider"),
        "totalDc24VCurrentAmps": round(dc24_amps, 2),
        "recommendedPsu24VAmps": psu_amps,
        "recommendedPsu24VWatts": psu_amps * 24.0,
        "recommendedPsuPartNo": "MW.NDR-240-24" if psu_amps <= 10.0 else "MW.SDR-480-24",
        "estimatedCabinetHeatWatts": round(tot_kw * 1000.0 * 0.06 + dc24_amps * 24.0 * 0.15, 1),
        "circuitSizings": sizings,
    }

    errs = sum(1 for i in issues if i["severity"] == "Error")
    warns = sum(1 for i in issues if i["severity"] == "Warning")
    return {
        "passed": errs == 0,
        "errorCount": errs,
        "warningCount": warns,
        "loadSummary": summary,
        "issues": issues,
    }


def build_plc_aml_local(spec: dict) -> str:
    proj = saxutils.escape(spec.get("projectName") or "EPLAN_Project")
    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        f'<CAEXFile SchemaVersion="3.0" FileName="{proj}_PLC.aml" xmlns="http://www.dke.de/CAEX">',
        '  <AdditionalInformation AutomationMLVersion="2.10" />',
        "  <AdditionalInformation><WriterHeader><WriterName>EPLAN CAE Agent &lt;-&gt; Siemens TIA V21.1 Bridge</WriterName></WriterHeader></AdditionalInformation>",
        f'  <InstanceHierarchy Name="{proj}">',
    ]
    for st in spec.get("plcStations") or []:
        st_name = saxutils.escape(st.get("stationName") or "PLC_Station_1")
        plc_name = saxutils.escape(st.get("plcName") or "PLC_1")
        hlf = st.get("higherLevelFunction") or "=PLC"
        loc = st.get("mountingLocation") or "+CAB1"
        cpu_dt = saxutils.escape(f"{hlf}{loc}{st.get('cpuDeviceTag', '-K1')}")
        cpu_ord = saxutils.escape(st.get("cpuOrderNumber") or "6ES7 516-3AN03-0AB0")
        fw = saxutils.escape(st.get("firmwareVersion") or "V4.1")
        ip = saxutils.escape(st.get("ipAddress") or "192.168.0.10")
        mask = saxutils.escape(st.get("subnetMask") or "255.255.255.0")
        subnet = saxutils.escape(st.get("profinetSubnetName") or "PN_IE_1")

        lines += [
            f'    <InternalElement Name="{st_name}" ID="{uuid.uuid4()}">',
            f'      <InternalElement Name="{plc_name}" ID="{uuid.uuid4()}">',
            f'        <Attribute Name="DeviceTag"><Value>{cpu_dt}</Value></Attribute>',
            f'        <Attribute Name="TypeIdentifier"><Value>OrderNumber:{cpu_ord}/{fw}</Value></Attribute>',
            f'        <Attribute Name="IpAddress"><Value>{ip}</Value></Attribute>',
            f'        <Attribute Name="SubnetMask"><Value>{mask}</Value></Attribute>',
            f'        <Attribute Name="ProfinetSubnet"><Value>{subnet}</Value></Attribute>',
        ]
        for m in st.get("rackModules") or []:
            m_name = saxutils.escape(m.get("moduleName") or "IO_Mod")
            m_dt = saxutils.escape(f"{hlf}{loc}{m.get('deviceTag', '-K2')}")
            m_ord = saxutils.escape(m.get("orderNumber") or "")
            m_fw = saxutils.escape(m.get("firmwareVersion") or "V2.2")
            slot = int(m.get("slotNumber", 2))
            lines += [
                f'        <InternalElement Name="{m_name}" ID="{uuid.uuid4()}">',
                f'          <Attribute Name="DeviceTag"><Value>{m_dt}</Value></Attribute>',
                f'          <Attribute Name="PositionNumber"><Value>{slot}</Value></Attribute>',
                f'          <Attribute Name="TypeIdentifier"><Value>OrderNumber:{m_ord}/{m_fw}</Value></Attribute>',
                "        </InternalElement>",
            ]
        for ch in st.get("ioChannels") or []:
            sym = saxutils.escape(ch.get("symbolicName") or "")
            dt = saxutils.escape(ch.get("dataType") or "Bool")
            addr = saxutils.escape(ch.get("plcAddress") or "%I0.0")
            ft = saxutils.escape(ch.get("functionTextZh") or "")
            lines += [
                f'        <ExternalInterface Name="{sym}" ID="{uuid.uuid4()}">',
                f'          <Attribute Name="DataType"><Value>{dt}</Value></Attribute>',
                f'          <Attribute Name="LogicalAddress"><Value>{addr}</Value></Attribute>',
                f'          <Attribute Name="FunctionText"><Value>{ft}</Value></Attribute>',
                "        </ExternalInterface>",
            ]
        lines += ["      </InternalElement>", "    </InternalElement>"]
    lines += ["  </InstanceHierarchy>", "</CAEXFile>", ""]
    return "\n".join(lines)


def build_tia_v21_bridge_spec(spec: dict) -> dict:
    stations = []
    tag_tables = []
    for st in spec.get("plcStations") or []:
        plc_name = st.get("plcName") or "PLC_1"
        fs = bool(st.get("enableFailsafe", False))
        stations.append(
            {
                "stationName": st.get("stationName") or "S71500_Station_1",
                "plcName": plc_name,
                "orderNumber": st.get("cpuOrderNumber") or "6ES7 516-3AN03-0AB0",
                "firmwareVersion": st.get("firmwareVersion") or "V4.1",
                "ipAddress": st.get("ipAddress") or "192.168.0.10",
                "subnetMask": st.get("subnetMask") or "255.255.255.0",
                "profinetSubnetName": st.get("profinetSubnetName") or "PN_IE_1",
                "enableFailsafe": fs,
                "security": {
                    "protectConfigurationData": True,
                    "configurationPassword": "PlcCfg@2026!" if fs else None,
                    "accessLevel": "FullAccessInclFailsafe" if fs else "FullAccess",
                },
                "rackModules": [
                    {
                        "slotNumber": m.get("slotNumber", 2),
                        "moduleName": m.get("moduleName", "IO_Mod"),
                        "orderNumber": m.get("orderNumber", ""),
                        "firmwareVersion": m.get("firmwareVersion", "V2.2"),
                        "isFailsafeIo": bool(m.get("isFailsafeIo", False)),
                    }
                    for m in (st.get("rackModules") or [])
                ],
                "profinetDevices": [
                    {
                        "deviceName": s.get("deviceName", "ET200SP_1"),
                        "deviceRole": s.get("deviceRole", "RemoteIO"),
                        "orderNumber": s.get("orderNumber", ""),
                        "firmwareVersion": s.get("firmwareVersion", "V4.2"),
                        "ipAddress": s.get("ipAddress", "192.168.0.20"),
                    }
                    for s in (st.get("profinetSlaves") or [])
                ],
            }
        )
        tag_tables.append(
            {
                "name": f"IO_{plc_name}_FromEPLAN",
                "tags": [
                    {
                        "name": ch.get("symbolicName", ""),
                        "dataType": ch.get("dataType", "Bool"),
                        "logicalAddress": ch.get("plcAddress", "%I0.0"),
                        "commentZh": f"{ch.get('functionTextZh', '')} [{ch.get('fieldDeviceTag', '')} / {ch.get('terminalStrip', '')}:{ch.get('terminalPin', '')}]",
                        "commentEn": ch.get("functionTextEn", ""),
                    }
                    for ch in (st.get("ioChannels") or [])
                ],
            }
        )
    return {
        "projectName": f"{spec.get('projectName', 'AutoLine')}_PLC_V21",
        "tiaVersion": "21.1",
        "stations": stations,
        "tagTables": tag_tables,
        "udts": [],
        "dataBlocks": [],
        "codeBlocks": [],
    }


def convert_tia_to_eplan_stations(tia_data: dict) -> list[dict]:
    """Converts a Siemens TIA Portal V21.1 PlcProjectSpec JSON into EPLAN PlcStations + auto-assigned terminals."""
    all_tags = []
    for tbl in tia_data.get("tagTables") or []:
        all_tags.extend(tbl.get("tags") or [])

    eplan_stations = []
    for st in tia_data.get("stations") or []:
        io_channels = []
        di_pin = 1
        dq_pin = 1
        ai_pin = 1
        for idx, t in enumerate(all_tags, start=1):
            addr = t.get("logicalAddress") or "%I0.0"
            u_addr = addr.upper()
            if u_addr.startswith("%IW") or u_addr.startswith("%QW"):
                strip, pin, ftype, ftag = "-X4", str(ai_pin), "Analog4_20mA", f"-B{idx}"
                ai_pin += 1
            elif u_addr.startswith("%Q"):
                strip, pin, ftype, ftag = "-X3", str(dq_pin), "SolenoidValve24V", f"-Y{idx}"
                dq_pin += 1
            else:
                strip, pin, ftype, ftag = "-X2", str(di_pin), "Sensor3WirePNP", f"-B{idx}"
                di_pin += 1

            io_channels.append(
                {
                    "symbolicName": t.get("name", f"Tag_{idx}"),
                    "dataType": t.get("dataType", "Bool"),
                    "plcAddress": addr,
                    "fieldDeviceType": ftype,
                    "fieldDeviceTag": ftag,
                    "terminalStrip": strip,
                    "terminalPin": pin,
                    "wireNumber": f"{100 + idx}",
                    "functionTextZh": t.get("commentZh", ""),
                    "functionTextEn": t.get("commentEn", ""),
                }
            )

        eplan_stations.append(
            {
                "higherLevelFunction": "=PLC",
                "mountingLocation": "+CAB1",
                "stationName": st.get("stationName", "PLC_Station_1"),
                "plcName": st.get("plcName", "PLC_1"),
                "cpuDeviceTag": "-K1",
                "cpuOrderNumber": st.get("orderNumber", "6ES7 516-3AN03-0AB0"),
                "firmwareVersion": st.get("firmwareVersion", "V4.1"),
                "ipAddress": st.get("ipAddress", "192.168.0.10"),
                "subnetMask": st.get("subnetMask", "255.255.255.0"),
                "profinetSubnetName": st.get("profinetSubnetName", "PN_IE_1"),
                "enableFailsafe": bool(st.get("enableFailsafe", False)),
                "rackModules": [
                    {
                        "slotNumber": m.get("slotNumber", 2),
                        "deviceTag": f"-K{m.get('slotNumber', 2)}",
                        "moduleName": m.get("moduleName", "IO_Mod"),
                        "orderNumber": m.get("orderNumber", ""),
                        "firmwareVersion": m.get("firmwareVersion", "V2.2"),
                        "isFailsafeIo": bool(m.get("isFailsafeIo", False)),
                    }
                    for m in (st.get("rackModules") or [])
                ],
                "profinetSlaves": [
                    {
                        "deviceName": p.get("deviceName", "ET200SP_1"),
                        "deviceTag": f"-U{10 + i}",
                        "deviceRole": p.get("deviceRole", "RemoteIO"),
                        "orderNumber": p.get("orderNumber", ""),
                        "firmwareVersion": p.get("firmwareVersion", "V4.2"),
                        "ipAddress": p.get("ipAddress", "192.168.0.20"),
                    }
                    for i, p in enumerate(st.get("profinetDevices") or [])
                ],
                "ioChannels": io_channels,
            }
        )
    return eplan_stations


def parse_aml_to_eplan_stations(aml_path: Path) -> list[dict]:
    tree = ET.parse(aml_path)
    root = tree.getroot()
    ns_match = re.match(r"\{(.*)\}", root.tag)
    ns = f"{{{ns_match.group(1)}}}" if ns_match else ""

    stations = []
    ih = root.find(f"{ns}InstanceHierarchy")
    if ih is None:
        return stations

    for st_el in ih.findall(f"{ns}InternalElement"):
        st_name = st_el.attrib.get("Name", "Station_1")
        for plc_el in st_el.findall(f"{ns}InternalElement"):
            plc_name = plc_el.attrib.get("Name", "PLC_1")
            attrs = {}
            for a in plc_el.findall(f"{ns}Attribute"):
                v = a.find(f"{ns}Value")
                if v is not None and v.text:
                    attrs[a.attrib.get("Name", "")] = v.text.strip()

            type_id = attrs.get("TypeIdentifier", "OrderNumber:6ES7 516-3AN03-0AB0/V4.1")
            order_no, fw = "6ES7 516-3AN03-0AB0", "V4.1"
            if type_id.startswith("OrderNumber:") and "/" in type_id:
                raw_part = type_id[len("OrderNumber:") :]
                order_no, fw = raw_part.split("/", 1)

            mods = []
            for m_el in plc_el.findall(f"{ns}InternalElement"):
                m_attrs = {}
                for a in m_el.findall(f"{ns}Attribute"):
                    v = a.find(f"{ns}Value")
                    if v is not None and v.text:
                        m_attrs[a.attrib.get("Name", "")] = v.text.strip()
                m_tid = m_attrs.get("TypeIdentifier", "")
                m_ord, m_fw = "", "V2.2"
                if m_tid.startswith("OrderNumber:") and "/" in m_tid:
                    m_ord, m_fw = m_tid[len("OrderNumber:") :].split("/", 1)
                slot = int(m_attrs.get("PositionNumber", "2"))
                mods.append(
                    {
                        "slotNumber": slot,
                        "deviceTag": f"-K{slot}",
                        "moduleName": m_el.attrib.get("Name", f"Slot_{slot}"),
                        "orderNumber": m_ord,
                        "firmwareVersion": m_fw,
                    }
                )

            channels = []
            for idx, ext in enumerate(plc_el.findall(f"{ns}ExternalInterface"), start=1):
                c_attrs = {}
                for a in ext.findall(f"{ns}Attribute"):
                    v = a.find(f"{ns}Value")
                    if v is not None and v.text:
                        c_attrs[a.attrib.get("Name", "")] = v.text.strip()
                addr = c_attrs.get("LogicalAddress", "%I0.0")
                channels.append(
                    {
                        "symbolicName": ext.attrib.get("Name", f"IO_{idx}"),
                        "dataType": c_attrs.get("DataType", "Bool"),
                        "plcAddress": addr,
                        "fieldDeviceType": "SolenoidValve24V" if addr.upper().startswith("%Q") else "Sensor3WirePNP",
                        "fieldDeviceTag": f"-Y{idx}" if addr.upper().startswith("%Q") else f"-B{idx}",
                        "terminalStrip": "-X3" if addr.upper().startswith("%Q") else "-X2",
                        "terminalPin": str(idx),
                        "wireNumber": str(100 + idx),
                        "functionTextZh": c_attrs.get("FunctionText", ""),
                    }
                )

            stations.append(
                {
                    "higherLevelFunction": "=PLC",
                    "mountingLocation": "+CAB1",
                    "stationName": st_name,
                    "plcName": plc_name,
                    "cpuDeviceTag": "-K1",
                    "cpuOrderNumber": order_no,
                    "firmwareVersion": fw,
                    "ipAddress": attrs.get("IpAddress", "192.168.0.10"),
                    "subnetMask": attrs.get("SubnetMask", "255.255.255.0"),
                    "profinetSubnetName": attrs.get("ProfinetSubnet", "PN_IE_1"),
                    "enableFailsafe": attrs.get("FailsafeEnabled", "false").lower() == "true",
                    "rackModules": mods,
                    "profinetSlaves": [],
                    "ioChannels": channels,
                }
            )
            break
    return stations


def generate_eplan_csharp_script_local(spec: dict, elk_path: str, aml_path: str, pdf_path: str) -> str:
    safe_scheme = (spec.get("pdfExportScheme") or "Standard").replace('"', '""')
    lines = [
        "// Auto-generated EPLAN Headless Engineering Script (Zero EADN Binary Signing Required)",
        f"// Project: {spec.get('projectName', 'EPLAN_Project')} (Compatible with EPLAN 2022-2026 .NET 4.8 / .NET 8)",
        "using System;",
        "using System.IO;",
        "using Eplan.EplApi.ApplicationFramework;",
        "using Eplan.EplApi.Scripting;",
        "",
        "public class AutoBuildElectricalSchematic",
        "{",
        "    [Start]",
        "    public void Execute()",
        "    {",
        "        CommandLineInterpreter cli = new CommandLineInterpreter();",
        f'        string projectPath = @"{elk_path.replace(chr(34), chr(34)*2)}";',
        f'        string amlFile = @"{aml_path.replace(chr(34), chr(34)*2)}";',
        f'        string pdfOut = @"{pdf_path.replace(chr(34), chr(34)*2)}";',
        "",
        "        if (File.Exists(amlFile))",
        "        {",
        "            ActionCallingContext impCtx = new ActionCallingContext();",
        '            impCtx.AddParameter("TYPE", "BUSDATAIMPORT");',
        '            impCtx.AddParameter("PROJECTNAME", projectPath);',
        '            impCtx.AddParameter("IMPORTFILE", amlFile);',
        '            impCtx.AddParameter("CONVERTERID", "PlcDcExchangerSiemensTIA19AML");',
        '            cli.Execute("plcservice", impCtx);',
        "",
        "            ActionCallingContext genPlcCtx = new ActionCallingContext();",
        '            genPlcCtx.AddParameter("TYPE", "GENERATEPLCSCHEMATIC");',
        '            genPlcCtx.AddParameter("PROJECTNAME", projectPath);',
        '            cli.Execute("plcservice", genPlcCtx);',
        "        }",
        "",
        '        cli.Execute("generate");',
        '        cli.Execute("reports");',
        "",
        "        ActionCallingContext pdfCtx = new ActionCallingContext();",
        '        pdfCtx.AddParameter("TYPE", "PDFPROJECTSCHEME");',
        '        pdfCtx.AddParameter("PROJECTNAME", projectPath);',
        '        pdfCtx.AddParameter("EXPORTFILE", pdfOut);',
        f'        pdfCtx.AddParameter("EXPORTSCHEME", "{safe_scheme}");',
        '        cli.Execute("export", pdfCtx);',
        '        cli.Execute("ProjectClose");',
        "    }",
        "}",
        "",
    ]
    return "\n".join(lines)


def write_eplan_deliverables_local(spec: dict, validation: dict, output_dir: Path) -> list[str]:
    output_dir.mkdir(parents=True, exist_ok=True)
    script_dir = output_dir / "eplan_scripts"
    aml_dir = output_dir / "automationml"
    mfg_dir = output_dir / "manufacturing"
    bridge_dir = output_dir / "digital_thread_bridges"
    for d in (script_dir, aml_dir, mfg_dir, bridge_dir):
        d.mkdir(parents=True, exist_ok=True)

    safe_name = sanitize_filename(spec.get("projectName") or "EPLAN_Project")
    summary = validation["loadSummary"]
    written: list[str] = []

    aml_file = aml_dir / f"{safe_name}_PLC.aml"
    aml_file.write_text(build_plc_aml_local(spec), encoding="utf-8")
    written.append(str(aml_file))

    tia_spec_file = bridge_dir / f"{safe_name}_tia_v21_spec.json"
    tia_spec_file.write_text(json.dumps(build_tia_v21_bridge_spec(spec), ensure_ascii=False, indent=2), encoding="utf-8")
    written.append(str(tia_spec_file))

    cab = spec.get("cabinet") or {}
    sw_cab_file = bridge_dir / f"{safe_name}_cabinet_3d_spec.json"
    sw_cab_file.write_text(
        json.dumps(
            {
                "locationTag": cab.get("locationTag", "+CAB1"),
                "widthMm": cab.get("widthMm", 800),
                "heightMm": cab.get("heightMm", 1800),
                "depthMm": cab.get("depthMm", 500),
                "coolingFanCount": cab.get("coolingFanCount", 2),
                "estimatedHeatDissipationWatts": summary["estimatedCabinetHeatWatts"],
            },
            ensure_ascii=False,
            indent=2,
        ),
        encoding="utf-8",
    )
    written.append(str(sw_cab_file))

    # BOM CSV
    bom_buf = io.StringIO()
    bw = csv.writer(bom_buf, lineterminator="\n")
    bw.writerow(["ItemNo", "IEC_DeviceTag", "Category", "PartNumber", "Qty", "Spec_Rating", "Description"])
    idx = 1
    loc_tag = cab.get("locationTag", "+CAB1")
    bw.writerow([idx, f"=MAIN{loc_tag}-QF0", "MainBreaker", summary["recommendedMainBreakerPartNo"], 1, f"{summary['recommendedMainBreakerAmps']:g}A", f"总进线断路器(主线 {summary['recommendedMainWireMm2']:g}mm²)"])
    idx += 1
    bw.writerow([idx, f"=MAIN{loc_tag}-T1", "PowerSupply24V", summary["recommendedPsuPartNo"], 1, f"24VDC/{summary['recommendedPsu24VAmps']:g}A", "控制回路24V开关电源"])
    idx += 1
    for cs in summary["circuitSizings"]:
        bw.writerow([idx, f"{cs['fullDeviceTag']}_QF", "BranchBreaker", cs["selectedBreakerPartNo"], 1, f"{cs['breakerAmps']:g}A", f"{cs['descriptionZh']}支路断路器"])
        idx += 1
        bw.writerow([idx, cs["fullDeviceTag"], cs["loadType"], cs["selectedLoadPartNo"], 1, f"{cs['ratedPowerKw']:g}kW", cs["descriptionZh"]])
        idx += 1
    for saf in spec.get("safetyCircuits") or []:
        s_part = "SIE.3SK1111-1AB30" if (saf.get("safetyRelayBrand") or "").lower() == "siemens" else "PNOZ.751103"
        bw.writerow([idx, f"{saf.get('higherLevelFunction', '=SAFE')}{saf.get('mountingLocation', '+CAB1')}{saf.get('deviceTag', '-KF1')}", "SafetyRelay", s_part, 1, f"{saf.get('channelCount', 2)}CH", saf.get("descriptionZh", "安全继电器")])
        idx += 1
    for st in spec.get("plcStations") or []:
        hlf, ml = st.get("higherLevelFunction", "=PLC"), st.get("mountingLocation", "+CAB1")
        bw.writerow([idx, f"{hlf}{ml}{st.get('cpuDeviceTag', '-K1')}", "PLC_CPU", st.get("cpuOrderNumber", ""), 1, st.get("firmwareVersion", "V4.1"), st.get("stationName", "")])
        idx += 1
        for m in st.get("rackModules") or []:
            bw.writerow([idx, f"{hlf}{ml}{m.get('deviceTag', '-K2')}", "PLC_IO", m.get("orderNumber", ""), 1, f"Slot {m.get('slotNumber', 2)}", m.get("moduleName", "")])
            idx += 1
    bom_file = mfg_dir / "BOM_PartsList.csv"
    bom_file.write_text(bom_buf.getvalue(), encoding="utf-8-sig")
    written.append(str(bom_file))

    # Terminal Plan & Wire Labels CSV
    term_buf = io.StringIO()
    tw = csv.writer(term_buf, lineterminator="\n")
    tw.writerow(["TerminalStrip", "Pin", "WireNumber", "PlcAddress", "SymbolicName", "FieldDeviceTag", "FieldDeviceType", "FunctionText"])
    for st in spec.get("plcStations") or []:
        for ch in st.get("ioChannels") or []:
            tw.writerow([ch.get("terminalStrip", "-X2"), ch.get("terminalPin", "1"), ch.get("wireNumber", "101"), ch.get("plcAddress", ""), ch.get("symbolicName", ""), ch.get("fieldDeviceTag", ""), ch.get("fieldDeviceType", ""), ch.get("functionTextZh", "")])
    term_file = mfg_dir / "Terminal_Plan.csv"
    term_file.write_text(term_buf.getvalue(), encoding="utf-8-sig")
    written.append(str(term_file))

    cs_file = script_dir / f"AutoBuild_{safe_name}.cs"
    cs_file.write_text(
        generate_eplan_csharp_script_local(
            spec,
            str(output_dir / f"{safe_name}.elk"),
            str(aml_file),
            str(output_dir / f"{safe_name}_Schematics.pdf"),
        ),
        encoding="utf-8",
    )
    written.append(str(cs_file))
    return written


# ============================================================================
# MCP Tools Schema & Dispatcher
# ============================================================================

TOOLS_CATALOG = [
    {
        "name": "eplan_health_check",
        "description": "检查 EPLAN Electric P8 / Platform (2022–2026) W3u.exe 无头引擎状态、.NET 8 脚本支持能力、已挂载标准电路宏库及本机离线 IEC 计算引擎状态。",
        "inputSchema": {"type": "object", "properties": {}},
    },
    {
        "name": "eplan_parts_and_macro_catalog",
        "description": "检索内置工业电气元器件选型库（施耐德 iC65N、西门子 V90/3RV2/SITOP/3SK1、汇川 SV660N、明纬 NDR/SDR 24V电源、皮尔磁 PNOZ s3、欧姆龙继电器，含 eCl@ss 分类与额定电流）及标准电路宏列表。严禁臆造元器件型号。",
        "inputSchema": {
            "type": "object",
            "properties": {
                "query": {"type": "string", "description": "关键词，如 'V90', 'SV660N', '24V', 'PNOZ', 'iC65N'"},
                "category": {"type": "string", "description": "类别：Breaker / ServoDrive / PowerSupply24V / SafetyRelay / Relay / Macro"},
                "brand": {"type": "string", "description": "品牌过滤：Siemens / Inovance / Schneider / MeanWell / Pilz / Omron"},
            },
        },
    },
    {
        "name": "eplan_calculate_and_validate",
        "description": "建前毫秒级电气工程计算与 DRC 规则预检：统计总功率/总电流、按 IEC 60364 自动选型主/支路断路器与铜导线截面积 (mm²)、核算 DC24V 开关电源容量与电柜发热量，并拦截过载细线隐患、重复设备代号 (IEC 81346) 与 PLC 通道冲突。",
        "inputSchema": {
            "type": "object",
            "properties": {
                "spec": {"type": "object", "description": "ElectricalProjectSpec 电气工程规格对象"},
                "specFilePath": {"type": "string", "description": "或者传入本机 ElectricalProjectSpec .json 文件路径"},
            },
        },
    },
    {
        "name": "eplan_sync_plc_aml",
        "description": "EPLAN <-> 西门子 TIA Portal V21.1 双向数字主线桥接：支持将电气设计规格导出为博途兼容 AutomationML (.aml) 与 TiaPlcProjectSpec JSON（eplan_to_tia），或将现有博途 .aml / PlcProjectSpec JSON 逆向转换为带自动端子排与线号分配的 EPLAN PLC 站点配置（tia_to_eplan）。",
        "inputSchema": {
            "type": "object",
            "properties": {
                "direction": {"type": "string", "enum": ["eplan_to_tia", "tia_to_eplan"], "description": "转换方向"},
                "spec": {"type": "object", "description": "当 eplan_to_tia 时传入 ElectricalProjectSpec；当 tia_to_eplan 时可传入 TiaPlcProjectSpec"},
                "inputFilePath": {"type": "string", "description": "或者传入输入 .aml / .json 文件路径"},
                "outputDir": {"type": "string", "description": "输出转换文件目录"},
            },
            "required": ["direction", "outputDir"],
        },
    },
    {
        "name": "eplan_build_schematic",
        "description": "端到端生成 EPLAN 电气工程交付包：先运行 IEC 负载与 DRC 门禁校验，随后生成免 EADN 签名的 EPLAN 自动出图 C# 脚本 (.cs)、采购物料清单 (BOM_PartsList.csv)、端子排接线表 (Terminal_Plan.csv)、TIA V21.1 .aml 及 SolidWorks 电柜参数 JSON；若连接 Eplan.Worker 工作站则自动调用 W3u.exe 无头渲染原理图与智能跳转矢量 PDF。",
        "inputSchema": {
            "type": "object",
            "properties": {
                "spec": {"type": "object", "description": "ElectricalProjectSpec 电气工程规格对象"},
                "specFilePath": {"type": "string", "description": "或者传入本机 ElectricalProjectSpec .json 文件路径"},
                "outputDir": {"type": "string", "description": "交付成果保存目录"},
            },
            "required": ["outputDir"],
        },
    },
]


def _load_spec_obj(args: dict) -> dict:
    if isinstance(args.get("spec"), dict):
        return args["spec"]
    for key in ("specFilePath", "inputFilePath"):
        fp = args.get(key)
        if fp:
            p = Path(fp)
            if not p.exists():
                raise FileNotFoundError(f"File not found: {fp}")
            return json.loads(p.read_text(encoding="utf-8-sig"))
    raise ValueError("必须提供 'spec' 对象或文件路径参数。")


def handle_tool_call(name: str, args: dict) -> tuple[str, bool]:
    if name == "eplan_health_check":
        info: dict[str, Any] = {
            "mcpServer": "eplan-electrical-mcp",
            "offlineEngine": "Ready (IEC 60364 Load/Wire Calculator + DRC Validator + EADN-Free C# Script Generator + TIA V21.1 AML Bridge)",
            "configuredWorkerUrl": WORKER_URL,
        }
        try:
            w = worker_http_json("GET", "/api/health", timeout=4)
            info["workerConnected"] = True
            info["workerStatus"] = w
        except Exception as ex:
            info["workerConnected"] = False
            info["workerNote"] = (
                f"未检测到运行中的 Eplan.Worker ({ex})。本机离线选型计算、DRC 校核、BOM/端子表生成、免签名 .cs 脚本生成及 TIA V21.1 .aml 双向桥接均可 100% 正常使用；"
                "如需自动调起 W3u.exe 渲染 .elk 项目与智能跳转 .pdf 图册，请在装有 EPLAN 的工控机启动 Eplan.Worker.exe。"
            )
        return json.dumps(info, ensure_ascii=False, indent=2), False

    if name == "eplan_parts_and_macro_catalog":
        q = (args.get("query") or "").strip().lower()
        cat = (args.get("category") or "").strip().lower()
        brand = (args.get("brand") or "").strip().lower()

        parts_out = []
        if cat != "macro":
            for p in PARTS_CATALOG:
                if cat and p["category"].lower() != cat:
                    continue
                if brand and p["brand"].lower() != brand:
                    continue
                if q and not any(q in str(p.get(k, "")).lower() for k in ("id", "modelName", "partNumber", "brand", "description")):
                    continue
                parts_out.append(p)

        macros_out = []
        if not cat or cat == "macro":
            for m in MACRO_TEMPLATES:
                if q and not any(q in str(m.get(k, "")).lower() for k in ("macroFile", "description")):
                    continue
                macros_out.append(m)

        return json.dumps({"partsCatalog": parts_out, "standardMacros": macros_out}, ensure_ascii=False, indent=2), False

    if name == "eplan_calculate_and_validate":
        spec = _load_spec_obj(args)
        rep = calculate_and_validate_local(spec)
        return json.dumps(rep, ensure_ascii=False, indent=2), not rep["passed"]

    if name == "eplan_sync_plc_aml":
        direction = args["direction"]
        out_dir = Path(args["outputDir"]).resolve()
        out_dir.mkdir(parents=True, exist_ok=True)

        if direction == "eplan_to_tia":
            spec = _load_spec_obj(args)
            safe = sanitize_filename(spec.get("projectName") or "EPLAN_PLC")
            aml_path = out_dir / f"{safe}_PLC.aml"
            tia_json_path = out_dir / f"{safe}_tia_v21_spec.json"
            aml_path.write_text(build_plc_aml_local(spec), encoding="utf-8")
            tia_spec = build_tia_v21_bridge_spec(spec)
            tia_json_path.write_text(json.dumps(tia_spec, ensure_ascii=False, indent=2), encoding="utf-8")
            return (
                json.dumps(
                    {
                        "direction": "eplan_to_tia",
                        "amlFilePath": str(aml_path),
                        "tiaV21SpecFilePath": str(tia_json_path),
                        "stationCount": len(tia_spec["stations"]),
                        "totalIoTags": sum(len(t["tags"]) for t in tia_spec["tagTables"]),
                    },
                    ensure_ascii=False,
                    indent=2,
                ),
                False,
            )

        # tia_to_eplan
        in_fp = args.get("inputFilePath")
        if in_fp and str(in_fp).lower().endswith(".aml"):
            eplan_stations = parse_aml_to_eplan_stations(Path(in_fp))
            proj_name = Path(in_fp).stem
        else:
            tia_obj = _load_spec_obj(args)
            eplan_stations = convert_tia_to_eplan_stations(tia_obj)
            proj_name = tia_obj.get("projectName", "Imported_From_TIA_V21")

        eplan_spec = {
            "projectName": f"{proj_name}_Electrical",
            "drawingStandard": "GB_IEC_81346",
            "supplySystem": "AC380V_3P_N_PE",
            "supplyVoltageV": 380.0,
            "controlVoltageVdc": 24.0,
            "powerCircuits": [],
            "safetyCircuits": [{"higherLevelFunction": "=SAFE", "mountingLocation": "+CAB1", "deviceTag": "-KF1", "safetyType": "DualEStop"}],
            "plcStations": eplan_stations,
        }
        out_spec_path = out_dir / f"{sanitize_filename(proj_name)}_eplan_spec.json"
        out_spec_path.write_text(json.dumps(eplan_spec, ensure_ascii=False, indent=2), encoding="utf-8")
        return (
            json.dumps(
                {
                    "direction": "tia_to_eplan",
                    "eplanSpecFilePath": str(out_spec_path),
                    "importedStations": len(eplan_stations),
                    "autoAssignedTerminalsAndWires": sum(len(s["ioChannels"]) for s in eplan_stations),
                },
                ensure_ascii=False,
                indent=2,
            ),
            False,
        )

    if name == "eplan_build_schematic":
        spec = _load_spec_obj(args)
        rep = calculate_and_validate_local(spec)
        if not rep["passed"]:
            return (
                json.dumps({"state": "Failed", "reason": "Electrical DRC check failed", "validationReport": rep}, ensure_ascii=False, indent=2),
                True,
            )

        out_dir = Path(args["outputDir"]).resolve()
        local_files = write_eplan_deliverables_local(spec, rep, out_dir)

        try:
            snap = worker_http_json("POST", "/api/jobs/build", payload=spec, timeout=600)
            job_id = snap.get("jobId")
            if job_id and snap.get("archiveZipPath"):
                dl_zip = out_dir / f"{sanitize_filename(spec.get('projectName', 'EPLAN'))}_{job_id}.zip"
                worker_download_zip(f"/api/jobs/{job_id}/download", dl_zip)
                snap["localDownloadedZip"] = str(dl_zip)
            snap["localDeliverablesDir"] = str(out_dir)
            is_failed = str(snap.get("state")) in ("Failed", "3")
            return json.dumps(snap, ensure_ascii=False, indent=2), is_failed
        except Exception as ex:
            return (
                json.dumps(
                    {
                        "state": "CompletedOfflineBundle",
                        "w3uRuntimeExecuted": False,
                        "note": f"Eplan.Worker 未连接 ({ex})；已在本地完整生成通过 IEC 60364 校验的免签名 EPLAN C# 自动出图脚本、采购 BOM、端子接线表、TIA V21.1 AutomationML 与 SolidWorks 电柜桥接文件。",
                        "outputDir": str(out_dir),
                        "validationReport": rep,
                        "generatedFiles": local_files,
                    },
                    ensure_ascii=False,
                    indent=2,
                ),
                False,
            )

    return f"Unknown tool: {name}", True


# ============================================================================
# Dual-Framing JSON-RPC 2.0 Stdio Loop
# ============================================================================


def process_rpc_message(msg: dict) -> Optional[dict]:
    req_id = msg.get("id")
    method = msg.get("method", "")
    params = msg.get("params") or {}
    if req_id is None or method.startswith("notifications/"):
        return None

    try:
        if method == "initialize":
            proto = params.get("protocolVersion") or DEFAULT_PROTOCOL_VERSION
            return {
                "jsonrpc": "2.0",
                "id": req_id,
                "result": {
                    "protocolVersion": proto,
                    "capabilities": {"tools": {"listChanged": False}},
                    "serverInfo": {"name": "eplan-electrical-mcp", "version": "1.0.0"},
                },
            }
        if method == "ping":
            return {"jsonrpc": "2.0", "id": req_id, "result": {}}
        if method == "resources/list":
            return {"jsonrpc": "2.0", "id": req_id, "result": {"resources": []}}
        if method == "prompts/list":
            return {"jsonrpc": "2.0", "id": req_id, "result": {"prompts": []}}
        if method == "tools/list":
            return {"jsonrpc": "2.0", "id": req_id, "result": {"tools": TOOLS_CATALOG}}
        if method == "tools/call":
            t_name = params.get("name", "")
            t_args = params.get("arguments") or {}
            text, is_err = handle_tool_call(t_name, t_args)
            return {
                "jsonrpc": "2.0",
                "id": req_id,
                "result": {"content": [{"type": "text", "text": text}], "isError": is_err},
            }
        return {"jsonrpc": "2.0", "id": req_id, "error": {"code": -32601, "message": f"Method not found: {method}"}}
    except Exception as ex:
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": {"content": [{"type": "text", "text": f"MCP 工具执行异常: {ex}"}], "isError": True},
        }


def write_rpc_response(resp: dict, use_content_length: bool) -> None:
    payload = json.dumps(resp, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    out = sys.stdout.buffer
    if use_content_length:
        out.write(f"Content-Length: {len(payload)}\r\n\r\n".encode("ascii"))
        out.write(payload)
    else:
        out.write(payload + b"\n")
    out.flush()


def main() -> None:
    inp = sys.stdin.buffer
    use_content_length = False
    while True:
        line = inp.readline()
        if not line:
            break
        stripped = line.strip()
        if not stripped:
            continue
        if stripped.lower().startswith(b"content-length:"):
            use_content_length = True
            length = int(stripped.split(b":", 1)[1].strip())
            while True:
                hline = inp.readline()
                if not hline or hline in (b"\r\n", b"\n"):
                    break
            raw_text = inp.read(length).decode("utf-8-sig")
        else:
            raw_text = stripped.decode("utf-8-sig")
        try:
            parsed = json.loads(raw_text)
        except Exception:
            continue
        if isinstance(parsed, dict):
            resp = process_rpc_message(parsed)
            if resp is not None:
                write_rpc_response(resp, use_content_length)


if __name__ == "__main__":
    main()
