---
name: eplan-schematic-builder
description: 根据设备工艺执行器清单（伺服电机、变频器、气缸阀岛、传感器、急停光栅）自动完成 IEC 60364 配电功率核算、空开/铜导线截面积选型、IEC 81346 结构化原理图架构设计，并驱动 EPLAN Electric P8 (W3u.exe 免 EADN 签名脚本引擎) 输出全套电气原理图 PDF、采购 BOM、端子排图与打号线号表。当用户要求设计电气方案、生成 EPLAN 图纸或导出电气 BOM/端子表时激活此技能。
---

# EPLAN 智能电气方案计算与无头自动出图技能 (`eplan-schematic-builder`)

本技能将机械工位负载需求直接转化为通过 IEC 60364 过载校核的标准 EPLAN 电气工程包。

## 标准四步工作流

### 第一步：检索标准元器件与典型电路宏
调用 `eplan_parts_and_macro_catalog` 获取真实订货号与 `eCl@ss` 分类（严禁凭空编造）：
- **断路器**：施耐德 `SE.A9F79306`..`A9F79363`（iC65N 3P 6A..63A）、西门子 `SIE.3RV2011-1JA10`；
- **伺服驱动器**：西门子 V90 PN `SIE.6SL3210-5FE10-8UF0` (0.75kW) / `5FE11-5UF0` (1.5kW)，汇川 `INO.SV660NS5R5I` (0.75kW) / `SV660NS012I` (1.5kW)；
- **24VDC 开关电源**：明纬 `MW.NDR-240-24` (10A) / `MW.SDR-480-24` (20A)，西门子 SITOP `SIE.6EP3334-7SB00-3AX0`；
- **安全继电器与中间继电器**：皮尔磁 `PNOZ.751103`（PNOZ s3）、西门子 `SIE.3SK1111-1AB30`、欧姆龙 `OMR.MY2N-GS-DC24`。

### 第二步：按 IEC 81346 组织 `ElectricalProjectSpec`
1. **高层功能与位置划分**：主配电归入 `=MAIN+CAB1`，安全联锁归入 `=SAFE+CAB1`，各工艺工位归入 `=OP10+CAB1`、`=OP20+CAB1`，PLC 系统归入 `=PLC+CAB1`。
2. **动力支路 (`powerCircuits`)**：填写每台伺服/电机/加热器的额定功率 `ratedPowerKw`、相数 `phases` 与是否带 24V 抱闸 `has24VHoldingBrake: true`（抱闸单轴计入 ~1A 24VDC 预算）。
3. **端子与通道映射 (`plcStations[].ioChannels`)**：
   - 数字输入（3线制 PNP 光电/磁开）统一接入 `-X2` 端子排，线号 `101..199`；
   - 数字输出（电磁阀/继电器线圈）统一接入 `-X3` 端子排，线号 `201..299`；
   - 模拟量信号接入 `-X4` 屏蔽端子排，线号 `301..399`。

### 第三步：强制 IEC 60364 负载与线径 DRC 校验
调用 `eplan_calculate_and_validate`：
- 核查返回报告中的 `recommendedMainBreakerAmps`、`recommendedMainWireMm2` 与 `recommendedPsu24VAmps`；
- 若 `errorCount > 0`（如 `DRC_WIRE01` 导线载流量低于断路器额定值、`DRC_DT01` 设备代号重名、`DRC_PLC01` IO 地址冲突），立即修正规格重验直至 `passed: true`。

### 第四步：输出 EPLAN 工程交付包与视觉审图
调用 `eplan_build_schematic` 生成全套工程交付物：
- `eplan_scripts/AutoBuild_*.cs`（可在任意 EPLAN 2022–2026 标准客户端免签名直接通过 `W3u.exe /Auto /Quiet ExecuteScript` 运行）；
- `manufacturing/BOM_PartsList.csv`、`Terminal_Plan.csv`；
- `automationml/*_PLC.aml` 与 `digital_thread_bridges/*_tia_v21_spec.json`、`*_cabinet_3d_spec.json`；
- 若工作站 `W3u.exe` 已在线产出 `*_Schematics.pdf`，交付前用 `read_file` 打开 PDF 核查页面图框与元器件排布无越界。
