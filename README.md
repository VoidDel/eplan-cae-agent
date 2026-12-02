# EPLAN Electrical CAE Agent & Mechatronic Digital Thread MCP Suite

[![License: MIT](https://img.shields.io/badge/License-MIT-E11D48.svg)](LICENSE)
[![EPLAN Platform](https://img.shields.io/badge/EPLAN%20Electric%20P8-2022--2026%20(.NET%208)-991B1B.svg)](https://www.eplan.com)
[![MCP](https://img.shields.io/badge/MCP-2025--03--26-F59E0B.svg)](https://modelcontextprotocol.io)

基于 **EPLAN Electric P8 / Platform (2022–2026)** 无头命令行与动态脚本引擎（`W3u.exe` + `Eplan.EplApi.Scripting`）以及 **Model Context Protocol (MCP)** 构建的智能电气 CAE 自动化平台。

与 **[solidworks-cad-agent](https://github.com/VoidDel/solidworks-cad-agent)**（机械 3D/2D）及 **[siemens-plc-agent](https://github.com/VoidDel/siemens-plc-agent)**（TIA Portal V21.1 PLC）无缝协同，打通 **“机械负载与电柜空间 ↔ 电气原理图/BOM/端子表 ↔ 西门子 PLC 硬件组态与 IO 符号表”** 全链路数字主线。

---

## 核心亮点

1. **100% 免除昂贵 EADN API 加密签名封锁（常规商业版 EPLAN 即插即用）**
   - 避开传统编译型 `.dll` 插件强制要求官方 EADN 云端加密签名与开发者授权（5 页上限）的商业壁垒；
   - 采用 **动态生成纯文本 C# 脚本 (`AutoBuild_*.cs`) + `W3u.exe /NoSplash /Frame:0 /Auto /Quiet` 无头调度 + 标准电路宏拼装 + `plcservice`** 架构，兼容 EPLAN 2022–2025 (`.NET 4.8`) 与最新 **EPLAN Platform 2026 (`.NET 8 / C# 13` 脚本内核 + `reports /TYPE:UPDATEPROJECT`)**。
2. **毫秒级离线 IEC 60364 配电计算与电气火灾隐患 DRC 预检**
   - 自动核算 AC380V 总功率/电流、DC24V 开关电源容量（自动计入 PLC 机架、传感器、电磁阀与伺服 24V 抱闸功耗并预留 25% 裕量）及电柜发热功率；
   - 建前强制校验 **支路铜导线载流量是否匹配上游断路器额定值（拦截大空开配细线隐患）**、IEC 81346 `=功能+位置-代号` 唯一性、端子重复接线与 PLC 通道地址冲突。
3. **内置多品牌 `eCl@ss` 标准元器件选型库**
   - 覆盖非标自动化主流品牌：**西门子**（V90 PN 伺服、SIRIUS 3RV2、SITOP 电源、3SK1 安全继电器）、**汇川**（SV660N 伺服）、**施耐德**（iC65N 断路器）、**明纬**（NDR/SDR 导轨电源）、**皮尔磁**（PNOZ s3）与**欧姆龙**（G9SE / MY2N-GS）。
4. **双向 `AutomationML (.aml)` 机电软三端直通**
   - **正向（EPLAN → TIA Portal V21.1 & SolidWorks）**：一键生成带 `[元器件代号 / 端子排号]` 完整注释的 `*_PLC.aml`、`*_tia_v21_spec.json`（直接送入 `siemens-plc-suite` 编译 `.ap21`）以及 `*_cabinet_3d_spec.json` 电柜参数；
   - **逆向（TIA Portal V21.1 → EPLAN）**：读取博途 `.aml` 或 `PlcProjectSpec` JSON，按 DI/DQ/AI 自动分配 `-X2/-X3/-X4` 端子排与 `101+` 线号，一键刷新 EPLAN 多线制 PLC 原理图。

---

## 目录结构

```text
eplan-cae-agent/
├── src/
│   ├── Eplan.Contracts/              # 跨平台电气工程规格与校核报告契约 (net48;net10.0)
│   ├── Eplan.Worker/                 # EPLAN 工作站后台服务 (W3u 探测 + 脚本调度 + REST + 原生 /mcp)
│   └── Eplan.Client/                 # 跨平台命令行客户端 (check / catalog / validate / build)
├── mcp/
│   └── eplan_mcp_server.py           # 零依赖 Python 3 Stdio MCP Server (离线计算 + DRC + AML 双向桥接)
├── plugins/
│   └── eplan-electrical-suite/       # Antigravity 一体化插件包 (plugin.json + Agent + Skills + Rules + Logo)
├── examples/
│   └── gen_pressfit_electrical.py    # 双轴伺服压装工位完整电气工程生成与跨插件联动示例
├── tests/
│   └── test_eplan_mcp_and_worker.py  # 离线计算 + DRC 拦截 + TIA V21.1 双向同步 + Worker/CLI 集成测试
├── publish-worker.ps1                # 一键发布 Eplan.Worker 脚本
└── EplanCaeAgent.sln                 # .NET 解决方案
```

---

## 快速开始

```powershell
# 1. 编译解决方案
dotnet build EplanCaeAgent.sln -c Release

# 2. 运行全套自动化集成测试（含与 TIA V21.1 双向点表/AML 互转测试）
python tests/test_eplan_mcp_and_worker.py

# 3. 在装有 EPLAN Electric P8 的工控机启动无头服务 (可选，默认监听 5095 端口)
./publish-worker.ps1
./dist/Eplan.Worker/Eplan.Worker.exe --url http://0.0.0.0:5095
```

## License

MIT License. EPLAN、Electric P8 及 Pro Panel 为 EPLAN Software & Service GmbH & Co. KG 的注册商标；在工作站执行真机 `W3u.exe` 无头出图需安装合法授权的 EPLAN 软件。
