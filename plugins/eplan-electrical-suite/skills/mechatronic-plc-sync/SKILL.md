---
name: mechatronic-plc-sync
description: 打通机械三维 (solidworks-cad-suite) <-> 电气原理图 (eplan-electrical-suite) <-> 西门子博途 V21.1 控制程序 (siemens-plc-suite) 的机电软一体化双向同步工作流，通过 AutomationML (.aml) 与统一 JSON 桥接消除跨专业 IO 点表、元器件代号与电柜尺寸不一致。当用户要求机电软联合设计、EPLAN 与博途 PLC 互导点表或产线全套工程协同出图时激活此技能。
---

# 机电软一体化数字主线协同技能 (`mechatronic-plc-sync`)

本技能连接本机三大工业工程智能体套件（**SolidWorks 3D + EPLAN Electric P8 + Siemens TIA Portal V21.1**），实现单一数据源驱动跨学科零偏差交付。

## 一、 正向全链路协同（从需求到 3D + 电气原理图 + PLC 代码）

1. **机械层（`solidworks-cad-suite`）**：统计各工位伺服轴数、气缸电磁阀数量、光电传感器数量及机架底部/侧挂电控柜包络尺寸（`WidthMm × HeightMm × DepthMm`）。
2. **电气层（`eplan-electrical-suite`）**：
   - 将上述负载清单构建为 `ElectricalProjectSpec`，调用 `eplan_calculate_and_validate` 核算电柜总功率、散热量与配电规格；
   - 调用 `eplan_build_schematic` 生成电气原理图脚本、采购 BOM、端子排表，并自动在 `digital_thread_bridges/` 下产出两份跨专业桥接文件：
     - **`*_tia_v21_spec.json` + `*_PLC.aml`**：100% 包含 CPU 订货号、机架槽位、PROFINET 从站 IP 以及带 `[设备代号 / 端子号]` 完整注释的 IO 变量表；
     - **`*_cabinet_3d_spec.json`**：包含电柜三维尺寸、散热量与四排导轨高度，可回传 SolidWorks 验证电柜空间与散热风扇布置。
3. **控制层（`siemens-plc-suite`）**：
   - 以 `*_tia_v21_spec.json` 为基座补充工艺 `udts`、`dataBlocks` 与 `codeBlocks`（SCL / LAD `SIMATIC SD`）；
   - 调用 `plc_validate_code` 与 `plc_build_project` 直接生成硬件槽位、网络 IP、符号名与电气图纸 100% 一致的博途 V21.1 工程。

## 二、 逆向同步（从现有 TIA Portal V21.1 同步回 EPLAN）

当软件工程师在博途侧新增了传感器/气缸点位或调整了硬件插槽时：
1. 调用 `eplan_sync_plc_aml(direction="tia_to_eplan", inputFilePath="<tia_spec.json 或 .aml>", outputDir=...)`；
2. 引擎自动解析所有 CPU 机架插槽与 `%I / %Q / %IW` 变量表，按信号类型自动分配 `-X2`（DI）、`-X3`（DQ）、`-X4`（AI）端子排引脚与 `101+` 线号，输出可直接送入 `eplan_build_schematic` 的 `*_eplan_spec.json`；
3. 在 EPLAN 工作站执行 `plcservice /TYPE:BUSDATAIMPORT` + `plcservice /TYPE:GENERATEPLCSCHEMATIC` 一键刷新多线制 PLC 卡件原理图。
