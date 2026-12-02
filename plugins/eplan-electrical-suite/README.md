# EPLAN Electric P8 智能电气 CAE 套件 (`eplan-electrical-suite`)

面向 **Antigravity IDE** 及 MCP 客户端的非标自动化电气工程插件包，与 `solidworks-cad-suite` 和 `siemens-plc-suite` 组成完整的机电软一体化智能体矩阵。

## 核心组件

- **MCP 工具集 (`eplan-electrical-mcp` / `eplan-electrical-remote`)**：
  - `eplan_health_check`：探测工作站 EPLAN (2022–2026) `W3u.exe`、`.NET 8` 脚本能力与宏库状态；
  - `eplan_parts_and_macro_catalog`：检索施耐德/西门子/汇川/明纬/皮尔磁/欧姆龙标准元器件型号（含 `eCl@ss` 编码）与典型电路宏；
  - `eplan_calculate_and_validate`：IEC 60364 负载功率电流核算、空开与铜导线截面积自动选型、24V 电源裕量计算及电气规则 DRC 门禁校验；
  - `eplan_sync_plc_aml`：EPLAN ↔ 西门子 TIA Portal V21.1 `AutomationML (.aml)` 与项目规格双向无损转换；
  - `eplan_build_schematic`：生成免 EADN 签名的 EPLAN 自动出图脚本（`.cs`）、采购 BOM、端子接线表、打号线号表及跨专业桥接包，支持驱动 `W3u.exe` 无头导出矢量 PDF。
- **专属智能体 (`eplan-engineer`)** 与两大技能（`eplan-schematic-builder`、`mechatronic-plc-sync`）。
