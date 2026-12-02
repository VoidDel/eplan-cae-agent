using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using Eplan.Contracts;
using Eplan.Worker.Interop;

namespace Eplan.Worker.Services;

/// <summary>
/// Generates EADN-free EPLAN Scripting (.cs) files, TIA Portal V21.1 compatible AutomationML (.aml),
/// cross-plugin TIA & SolidWorks bridge specs, and manufacturing BOM/Terminal/Wire-Label CSVs,
/// and invokes W3u.exe headlessly when EPLAN Electric P8 is installed on the host.
/// </summary>
public sealed class EplanScriptAndArtifactBuilder
{
    private readonly EplanW3uDetector _detector;
    private readonly ElectricalEngineeringCalculator _calculator;
    private readonly object _w3uLock = new();

    public EplanScriptAndArtifactBuilder(EplanW3uDetector detector, ElectricalEngineeringCalculator calculator)
    {
        _detector = detector;
        _calculator = calculator;
    }

    public EplanJobSnapshot ExecuteBuildSchematicJob(ElectricalProjectSpec spec, string jobDir, string macroRoot)
    {
        var snap = new EplanJobSnapshot
        {
            JobId = Path.GetFileName(jobDir),
            JobType = "build-schematic",
            ProjectName = spec.ProjectName,
            State = EplanJobState.Running,
            OutputDirectory = jobDir
        };

        try
        {
            snap.Logs.Add($"[IEC-Check] Calculating AC380V / DC24V loads, wire cross-sections & DRC for '{spec.ProjectName}'...");
            var report = _calculator.CalculateAndValidate(spec);
            snap.ValidationReport = report;
            snap.Logs.Add($"[IEC-Check] TotalPower={report.LoadSummary.TotalAcPowerKw}kW, MainBreaker={report.LoadSummary.RecommendedMainBreakerAmps}A, 24VPSU={report.LoadSummary.RecommendedPsu24VAmps}A, Errors={report.ErrorCount}, Warnings={report.WarningCount}");

            if (!report.Passed)
            {
                snap.State = EplanJobState.Failed;
                snap.ErrorMessage = $"Electrical DRC check failed with {report.ErrorCount} error(s). Fix wire sizing / tag conflicts first.";
                snap.CompletedAtUtc = DateTime.UtcNow;
                return snap;
            }

            var bundleDir = Path.Combine(jobDir, "eplan_deliverables");
            var scriptDir = Path.Combine(bundleDir, "eplan_scripts");
            var amlDir = Path.Combine(bundleDir, "automationml");
            var mfgDir = Path.Combine(bundleDir, "manufacturing");
            var bridgeDir = Path.Combine(bundleDir, "digital_thread_bridges");
            foreach (var d in new[] { bundleDir, scriptDir, amlDir, mfgDir, bridgeDir })
                Directory.CreateDirectory(d);

            // 1. AutomationML (.aml) for EPLAN plcservice <-> Siemens TIA Portal V21.1
            string safeName = Sanitize(spec.ProjectName);
            string amlPath = Path.Combine(amlDir, $"{safeName}_PLC.aml");
            File.WriteAllText(amlPath, BuildPlcAutomationMl(spec), new UTF8Encoding(false));
            snap.GeneratedAmlPath = amlPath;
            snap.GeneratedFiles.Add(amlPath);

            // 2. Direct TIA Portal V21.1 Project Spec Bridge (consumable by siemens-plc-suite!)
            string tiaBridgePath = Path.Combine(bridgeDir, $"{safeName}_tia_v21_spec.json");
            File.WriteAllText(tiaBridgePath, BuildTiaV21BridgeJson(spec), new UTF8Encoding(false));
            snap.GeneratedFiles.Add(tiaBridgePath);

            // 3. Direct SolidWorks 3D Cabinet Enclosure Spec Bridge (consumable by solidworks-cad-suite!)
            string swBridgePath = Path.Combine(bridgeDir, $"{safeName}_cabinet_3d_spec.json");
            File.WriteAllText(swBridgePath, BuildSolidWorksCabinetBridgeJson(spec, report.LoadSummary), new UTF8Encoding(false));
            snap.GeneratedFiles.Add(swBridgePath);

            // 4. Manufacturing CSVs (BOM Parts List, Terminal Plan, Wire Tube Labels, PLC IO Assignment)
            string bomPath = Path.Combine(mfgDir, "BOM_PartsList.csv");
            File.WriteAllText(bomPath, BuildBomCsv(spec, report.LoadSummary), new UTF8Encoding(true));
            snap.GeneratedFiles.Add(bomPath);

            string termPath = Path.Combine(mfgDir, "Terminal_Plan.csv");
            File.WriteAllText(termPath, BuildTerminalCsv(spec), new UTF8Encoding(true));
            snap.GeneratedFiles.Add(termPath);

            string wirePath = Path.Combine(mfgDir, "Wire_Tube_Labels.csv");
            File.WriteAllText(wirePath, BuildWireLabelsCsv(spec, report.LoadSummary), new UTF8Encoding(true));
            snap.GeneratedFiles.Add(wirePath);

            string ioPath = Path.Combine(mfgDir, "PLC_IO_Assignment.csv");
            File.WriteAllText(ioPath, BuildPlcIoCsv(spec), new UTF8Encoding(true));
            snap.GeneratedFiles.Add(ioPath);

            // 5. EADN-free EPLAN C# Automation Script (Job_<ProjectName>.cs)
            string pdfTargetPath = Path.Combine(bundleDir, $"{safeName}_Schematics.pdf");
            string elkTargetPath = Path.Combine(jobDir, "eplan_project", $"{safeName}.elk");
            Directory.CreateDirectory(Path.GetDirectoryName(elkTargetPath)!);

            string csScriptPath = Path.Combine(scriptDir, $"AutoBuild_{safeName}.cs");
            File.WriteAllText(
                csScriptPath,
                BuildEplanCSharpScript(spec, elkTargetPath, amlPath, pdfTargetPath, Path.GetFullPath(macroRoot), _detector.SupportsDotNet8Scripting),
                new UTF8Encoding(false));
            snap.GeneratedScriptPath = csScriptPath;
            snap.GeneratedFiles.Add(csScriptPath);

            // 6. Execute W3u.exe headlessly if installed on workstation
            if (_detector.IsAvailable && !string.IsNullOrWhiteSpace(_detector.W3uExecutablePath))
            {
                lock (_w3uLock)
                {
                    ExecuteW3uHeadless(_detector.W3uExecutablePath!, csScriptPath, snap);
                    if (File.Exists(pdfTargetPath))
                    {
                        snap.GeneratedPdfPath = pdfTargetPath;
                        snap.GeneratedFiles.Add(pdfTargetPath);
                    }
                }
            }
            else
            {
                snap.W3uRuntimeExecuted = false;
                snap.Logs.Add("[W3u] EPLAN W3u.exe runtime not installed on this host. Generated complete EADN-free .cs automation script, BOM/Terminal/Wire CSVs, and TIA V21.1 AutomationML package.");
            }

            string zipPath = Path.Combine(jobDir, $"{safeName}_EPLAN_Deliverables.zip");
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(bundleDir, zipPath);
            snap.ArchiveZipPath = zipPath;
            snap.State = EplanJobState.Completed;
            snap.CompletedAtUtc = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            snap.State = EplanJobState.Failed;
            snap.ErrorMessage = ex.Message;
            snap.Logs.Add($"[Error] {ex.Message}");
            snap.CompletedAtUtc = DateTime.UtcNow;
        }

        return snap;
    }

    private static void ExecuteW3uHeadless(string w3uExe, string scriptPath, EplanJobSnapshot snap)
    {
        string cliArgs = $"/Variant:\"Electric P8\" /NoSplash /Frame:0 /Auto /Quiet ExecuteScript /ScriptFile:\"{scriptPath}\"";
        snap.Logs.Add($"[W3u] Launching headless EPLAN CLI: \"{w3uExe}\" {cliArgs}");

        var psi = new ProcessStartInfo
        {
            FileName = w3uExe,
            Arguments = cliArgs,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to spawn W3u.exe process.");
        if (!proc.WaitForExit(300_000))
        {
            try { proc.Kill(); } catch { }
            throw new TimeoutException("W3u.exe headless script execution timed out after 300 seconds.");
        }

        snap.W3uRuntimeExecuted = true;
        snap.Logs.Add($"[W3u] Exited with code {proc.ExitCode}.");
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"W3u.exe returned non-zero exit code: {proc.ExitCode}");
        }
    }

    public string BuildEplanCSharpScript(
        ElectricalProjectSpec spec,
        string elkPath,
        string amlPath,
        string pdfOutPath,
        string macroRootDir,
        bool isPlatform2026)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// Auto-generated EPLAN Headless Engineering Script (Zero EADN Binary Signing Required)");
        sb.AppendLine($"// Target Project : {spec.ProjectName}");
        sb.AppendLine($"// Runtime Profile: {(isPlatform2026 ? "EPLAN Platform 2026 (.NET 8 / C# 13)" : "EPLAN Electric P8 (.NET Framework 4.8)")}");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.IO;");
        sb.AppendLine("using Eplan.EplApi.ApplicationFramework;");
        sb.AppendLine("using Eplan.EplApi.Scripting;");
        sb.AppendLine();
        sb.AppendLine("public class AutoBuildElectricalSchematic");
        sb.AppendLine("{");
        sb.AppendLine("    [Start]");
        sb.AppendLine("    public void Execute()");
        sb.AppendLine("    {");
        sb.AppendLine("        CommandLineInterpreter cli = new CommandLineInterpreter();");
        sb.AppendLine($"        string projectPath = @\"{EscapeVerbatim(elkPath)}\";");
        sb.AppendLine($"        string amlFile = @\"{EscapeVerbatim(amlPath)}\";");
        sb.AppendLine($"        string pdfOut = @\"{EscapeVerbatim(pdfOutPath)}\";");
        sb.AppendLine($"        string macroRoot = @\"{EscapeVerbatim(macroRootDir)}\";");
        sb.AppendLine();

        // Step 1: Create or open project
        if (!string.IsNullOrWhiteSpace(spec.ProjectTemplatePath))
        {
            sb.AppendLine("        // 1. Create new EPLAN project from standard .zw9 / .ept template");
            sb.AppendLine("        ActionCallingContext createCtx = new ActionCallingContext();");
            sb.AppendLine("        createCtx.AddParameter(\"Project\", projectPath);");
            sb.AppendLine($"        createCtx.AddParameter(\"Template\", @\"{EscapeVerbatim(spec.ProjectTemplatePath!)}\");");
            sb.AppendLine("        cli.Execute(\"CreateProjectByTemplate\", createCtx);");
        }
        else
        {
            sb.AppendLine("        // 1. Open or initialize active project context");
            sb.AppendLine("        if (File.Exists(projectPath))");
            sb.AppendLine("        {");
            sb.AppendLine("            ActionCallingContext openCtx = new ActionCallingContext();");
            sb.AppendLine("            openCtx.AddParameter(\"Project\", projectPath);");
            sb.AppendLine("            cli.Execute(\"ProjectOpen\", openCtx);");
            sb.AppendLine("        }");
        }
        sb.AppendLine();

        // Step 2: Insert standard power, safety, and custom circuit macros
        sb.AppendLine("        // 2. Insert parameterized Multi-Pole circuit macros");
        foreach (var mc in spec.CustomMacroPages)
        {
            sb.AppendLine("        {");
            sb.AppendLine($"            string macroPath = Path.Combine(macroRoot, @\"{EscapeVerbatim(mc.MacroFileName)}\");");
            sb.AppendLine("            if (File.Exists(macroPath))");
            sb.AppendLine("            {");
            sb.AppendLine("                ActionCallingContext mCtx = new ActionCallingContext();");
            sb.AppendLine("                mCtx.AddParameter(\"Name\", \"XMIaInsertMacro\");");
            sb.AppendLine("                mCtx.AddParameter(\"filename\", macroPath);");
            sb.AppendLine($"                mCtx.AddParameter(\"variant\", \"{mc.Variant}\");");
            sb.AppendLine("                mCtx.AddParameter(\"RepresentationType\", \"2\"); // Multi-pole");
            sb.AppendLine("                cli.Execute(\"XGedStartInteractionAction\", mCtx);");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
        }
        sb.AppendLine();

        // Step 3: Import PLC AutomationML & auto-generate PLC IO schematic pages
        if (spec.PlcStations.Count > 0)
        {
            sb.AppendLine("        // 3. Import PLC AutomationML (.aml) and auto-generate PLC multi-line schematics");
            sb.AppendLine("        if (File.Exists(amlFile))");
            sb.AppendLine("        {");
            sb.AppendLine("            ActionCallingContext impCtx = new ActionCallingContext();");
            sb.AppendLine("            impCtx.AddParameter(\"TYPE\", \"BUSDATAIMPORT\");");
            sb.AppendLine("            impCtx.AddParameter(\"PROJECTNAME\", projectPath);");
            sb.AppendLine("            impCtx.AddParameter(\"IMPORTFILE\", amlFile);");
            sb.AppendLine("            impCtx.AddParameter(\"CONVERTERID\", \"PlcDcExchangerSiemensTIA19AML\");");
            sb.AppendLine("            cli.Execute(\"plcservice\", impCtx);");
            sb.AppendLine();
            sb.AppendLine("            ActionCallingContext genPlcCtx = new ActionCallingContext();");
            sb.AppendLine("            genPlcCtx.AddParameter(\"TYPE\", \"GENERATEPLCSCHEMATIC\");");
            sb.AppendLine("            genPlcCtx.AddParameter(\"PROJECTNAME\", projectPath);");
            sb.AppendLine("            cli.Execute(\"plcservice\", genPlcCtx);");
            sb.AppendLine("        }");
            sb.AppendLine();
        }

        // Step 4: Refresh connections & project reports (BOM, Terminal Diagrams, Cable Overview)
        sb.AppendLine("        // 4. Refresh potentials/connections & exclusively update all project reports");
        sb.AppendLine("        cli.Execute(\"generate\");");
        if (isPlatform2026)
        {
            sb.AppendLine("        ActionCallingContext repCtx = new ActionCallingContext();");
            sb.AppendLine("        repCtx.AddParameter(\"TYPE\", \"UPDATEPROJECT\");");
            sb.AppendLine("        repCtx.AddParameter(\"PROJECTNAME\", projectPath);");
            sb.AppendLine("        cli.Execute(\"reports\", repCtx);");
        }
        else
        {
            sb.AppendLine("        cli.Execute(\"reports\");");
        }
        sb.AppendLine();

        // Step 5: Export Smart Jump Vector PDF
        sb.AppendLine("        // 5. Export navigable smart vector PDF schematic book");
        sb.AppendLine("        ActionCallingContext pdfCtx = new ActionCallingContext();");
        sb.AppendLine("        pdfCtx.AddParameter(\"TYPE\", \"PDFPROJECTSCHEME\");");
        sb.AppendLine("        pdfCtx.AddParameter(\"PROJECTNAME\", projectPath);");
        sb.AppendLine("        pdfCtx.AddParameter(\"EXPORTFILE\", pdfOut);");
        sb.AppendLine($"        pdfCtx.AddParameter(\"EXPORTSCHEME\", \"{EscapeVerbatim(spec.PdfExportScheme ?? "Standard")}\");");
        sb.AppendLine("        cli.Execute(\"export\", pdfCtx);");
        sb.AppendLine();
        sb.AppendLine("        // 6. Close project cleanly");
        sb.AppendLine("        cli.Execute(\"ProjectClose\");");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public string BuildPlcAutomationMl(ElectricalProjectSpec spec)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine($"<CAEXFile SchemaVersion=\"3.0\" FileName=\"{SecurityElement.Escape(spec.ProjectName)}_PLC.aml\" xmlns=\"http://www.dke.de/CAEX\">");
        sb.AppendLine("  <AdditionalInformation AutomationMLVersion=\"2.10\" />");
        sb.AppendLine("  <AdditionalInformation><WriterHeader><WriterName>EPLAN CAE Agent &lt;-&gt; Siemens TIA V21.1 Bridge</WriterName></WriterHeader></AdditionalInformation>");
        sb.AppendLine($"  <InstanceHierarchy Name=\"{SecurityElement.Escape(spec.ProjectName)}\">");

        foreach (var st in spec.PlcStations)
        {
            sb.AppendLine($"    <InternalElement Name=\"{SecurityElement.Escape(st.StationName)}\" ID=\"{Guid.NewGuid()}\">");
            sb.AppendLine($"      <InternalElement Name=\"{SecurityElement.Escape(st.PlcName)}\" ID=\"{Guid.NewGuid()}\">");
            sb.AppendLine($"        <Attribute Name=\"DeviceTag\"><Value>{SecurityElement.Escape(st.HigherLevelFunction + st.MountingLocation + st.CpuDeviceTag)}</Value></Attribute>");
            sb.AppendLine($"        <Attribute Name=\"TypeIdentifier\"><Value>OrderNumber:{SecurityElement.Escape(st.CpuOrderNumber)}/{SecurityElement.Escape(st.FirmwareVersion)}</Value></Attribute>");
            sb.AppendLine($"        <Attribute Name=\"IpAddress\"><Value>{SecurityElement.Escape(st.IpAddress)}</Value></Attribute>");
            sb.AppendLine($"        <Attribute Name=\"SubnetMask\"><Value>{SecurityElement.Escape(st.SubnetMask)}</Value></Attribute>");
            sb.AppendLine($"        <Attribute Name=\"ProfinetSubnet\"><Value>{SecurityElement.Escape(st.ProfinetSubnetName)}</Value></Attribute>");

            foreach (var m in st.RackModules)
            {
                sb.AppendLine($"        <InternalElement Name=\"{SecurityElement.Escape(m.ModuleName)}\" ID=\"{Guid.NewGuid()}\">");
                sb.AppendLine($"          <Attribute Name=\"DeviceTag\"><Value>{SecurityElement.Escape(st.HigherLevelFunction + st.MountingLocation + m.DeviceTag)}</Value></Attribute>");
                sb.AppendLine($"          <Attribute Name=\"PositionNumber\"><Value>{m.SlotNumber}</Value></Attribute>");
                sb.AppendLine($"          <Attribute Name=\"TypeIdentifier\"><Value>OrderNumber:{SecurityElement.Escape(m.OrderNumber)}/{SecurityElement.Escape(m.FirmwareVersion)}</Value></Attribute>");
                sb.AppendLine("        </InternalElement>");
            }

            foreach (var ch in st.IoChannels)
            {
                sb.AppendLine($"        <ExternalInterface Name=\"{SecurityElement.Escape(ch.SymbolicName)}\" ID=\"{Guid.NewGuid()}\">");
                sb.AppendLine($"          <Attribute Name=\"DataType\"><Value>{SecurityElement.Escape(ch.DataType)}</Value></Attribute>");
                sb.AppendLine($"          <Attribute Name=\"LogicalAddress\"><Value>{SecurityElement.Escape(ch.PlcAddress)}</Value></Attribute>");
                sb.AppendLine($"          <Attribute Name=\"FunctionText\"><Value>{SecurityElement.Escape(ch.FunctionTextZh)}</Value></Attribute>");
                sb.AppendLine("        </ExternalInterface>");
            }

            sb.AppendLine("      </InternalElement>");
            sb.AppendLine("    </InternalElement>");
        }

        sb.AppendLine("  </InstanceHierarchy>");
        sb.AppendLine("</CAEXFile>");
        return sb.ToString();
    }

    public string BuildTiaV21BridgeJson(ElectricalProjectSpec spec)
    {
        var stations = spec.PlcStations.Select(st => new
        {
            stationName = st.StationName,
            plcName = st.PlcName,
            orderNumber = st.CpuOrderNumber,
            firmwareVersion = st.FirmwareVersion,
            ipAddress = st.IpAddress,
            subnetMask = st.SubnetMask,
            profinetSubnetName = st.ProfinetSubnetName,
            enableFailsafe = st.EnableFailsafe,
            rackModules = st.RackModules.Select(m => new
            {
                slotNumber = m.SlotNumber,
                moduleName = m.ModuleName,
                orderNumber = m.OrderNumber,
                firmwareVersion = m.FirmwareVersion,
                isFailsafeIo = m.IsFailsafeIo
            }).ToList(),
            profinetDevices = st.ProfinetSlaves.Select(s => new
            {
                deviceName = s.DeviceName,
                deviceRole = s.DeviceRole,
                orderNumber = s.OrderNumber,
                firmwareVersion = s.FirmwareVersion,
                ipAddress = s.IpAddress
            }).ToList()
        }).ToList();

        var tagTables = spec.PlcStations.Select(st => new
        {
            name = $"IO_{st.PlcName}_FromEPLAN",
            tags = st.IoChannels.Select(ch => new
            {
                name = ch.SymbolicName,
                dataType = ch.DataType,
                logicalAddress = ch.PlcAddress,
                commentZh = $"{ch.FunctionTextZh} [{ch.FieldDeviceTag} / {ch.TerminalStrip}:{ch.TerminalPin}]",
                commentEn = ch.FunctionTextEn
            }).ToList()
        }).ToList();

        var bridgeObj = new
        {
            projectName = $"{spec.ProjectName}_PLC_V21",
            tiaVersion = "21.1",
            stations,
            tagTables,
            udts = Array.Empty<object>(),
            dataBlocks = Array.Empty<object>(),
            codeBlocks = Array.Empty<object>()
        };

        return JsonSerializer.Serialize(bridgeObj, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string BuildSolidWorksCabinetBridgeJson(ElectricalProjectSpec spec, ElectricalLoadSummary summary)
    {
        var obj = new
        {
            locationTag = spec.Cabinet.LocationTag,
            widthMm = spec.Cabinet.WidthMm,
            heightMm = spec.Cabinet.HeightMm,
            depthMm = spec.Cabinet.DepthMm,
            coolingFanCount = spec.Cabinet.CoolingFanCount,
            estimatedHeatDissipationWatts = summary.EstimatedCabinetHeatWatts,
            dinRailRows = new[]
            {
                new { rowIndex = 1, yHeightFromBottomMm = 1500, role = "MainBreaker_PSU24V_SafetyRelay" },
                new { rowIndex = 2, yHeightFromBottomMm = 1150, role = "PLC_CPU_IO_Rack" },
                new { rowIndex = 3, yHeightFromBottomMm = 750,  role = "ServoDrives_Contactors" },
                new { rowIndex = 4, yHeightFromBottomMm = 300,  role = "TerminalStrips_X1_X2_PE" }
            }
        };
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string BuildBomCsv(ElectricalProjectSpec spec, ElectricalLoadSummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ItemNo,IEC_DeviceTag,Category,PartNumber,Qty,Spec_Rating,Description");
        int idx = 1;
        sb.AppendLine($"{idx++},=MAIN{spec.Cabinet.LocationTag}-QF0,MainBreaker,{summary.RecommendedMainBreakerPartNo},1,{summary.RecommendedMainBreakerAmps}A,总进线断路器(导线 {summary.RecommendedMainWireMm2}mm²)");
        sb.AppendLine($"{idx++},=MAIN{spec.Cabinet.LocationTag}-T1,PowerSupply24V,{summary.RecommendedPsuPartNo},1,24VDC/{summary.RecommendedPsu24VAmps}A ({summary.RecommendedPsu24VWatts}W),控制回路24V开关电源");

        foreach (var cs in summary.CircuitSizings)
        {
            sb.AppendLine($"{idx++},{cs.FullDeviceTag}_QF,BranchBreaker,{cs.SelectedBreakerPartNo},1,{cs.BreakerAmps}A,{cs.DescriptionZh}保护断路器");
            sb.AppendLine($"{idx++},{cs.FullDeviceTag},{cs.LoadType},{cs.SelectedLoadPartNo},1,{cs.RatedPowerKw}kW,{cs.DescriptionZh}");
        }

        foreach (var saf in spec.SafetyCircuits)
        {
            string partNo = string.Equals(saf.SafetyRelayBrand, "Siemens", StringComparison.OrdinalIgnoreCase)
                ? "SIE.3SK1111-1AB30"
                : "PNOZ.751103";
            sb.AppendLine($"{idx++},{saf.HigherLevelFunction}{saf.MountingLocation}{saf.DeviceTag},SafetyRelay,{partNo},1,{saf.ChannelCount}CH,{saf.DescriptionZh}");
        }

        foreach (var st in spec.PlcStations)
        {
            sb.AppendLine($"{idx++},{st.HigherLevelFunction}{st.MountingLocation}{st.CpuDeviceTag},PLC_CPU,{st.CpuOrderNumber},1,FW {st.FirmwareVersion},{st.StationName} 主控制器 ({st.IpAddress})");
            foreach (var m in st.RackModules)
            {
                sb.AppendLine($"{idx++},{st.HigherLevelFunction}{st.MountingLocation}{m.DeviceTag},PLC_IO,{m.OrderNumber},1,Slot {m.SlotNumber},{m.ModuleName}");
            }
            foreach (var s in st.ProfinetSlaves)
            {
                sb.AppendLine($"{idx++},{st.HigherLevelFunction}{st.MountingLocation}{s.DeviceTag},{s.DeviceRole},{s.OrderNumber},1,{s.IpAddress},{s.DeviceName}");
            }
        }
        return sb.ToString();
    }

    private static string BuildTerminalCsv(ElectricalProjectSpec spec)
    {
        var sb = new StringBuilder();
        sb.AppendLine("TerminalStrip,Pin,WireNumber,PlcAddress,SymbolicName,FieldDeviceTag,FieldDeviceType,FunctionText");
        foreach (var st in spec.PlcStations)
        {
            foreach (var ch in st.IoChannels)
            {
                sb.AppendLine($"{ch.TerminalStrip},{ch.TerminalPin},{ch.WireNumber},{ch.PlcAddress},{ch.SymbolicName},{ch.FieldDeviceTag},{ch.FieldDeviceType},\"{ch.FunctionTextZh}\"");
            }
        }
        return sb.ToString();
    }

    private static string BuildWireLabelsCsv(ElectricalProjectSpec spec, ElectricalLoadSummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("WireNumber,CrossSectionMm2,Color,SourceEndpoint,TargetEndpoint,Remark");
        sb.AppendLine($"L1/L2/L3,{summary.RecommendedMainWireMm2},BK,=MAIN{spec.Cabinet.LocationTag}-QF0,=MAIN{spec.Cabinet.LocationTag}-X0,AC380V主母线");
        sb.AppendLine("L+24V,1.5,BU,=MAIN+CAB1-T1:+,=PLC+CAB1-X24:+,DC24V控制正极");
        sb.AppendLine("M24V,1.5,BU/WH,=MAIN+CAB1-T1:-,=PLC+CAB1-X24:-,DC24V公共0V");

        foreach (var st in spec.PlcStations)
        {
            foreach (var ch in st.IoChannels)
            {
                string color = ch.PlcAddress.StartsWith("%Q", StringComparison.OrdinalIgnoreCase) ? "RD" : "BU";
                sb.AppendLine($"{ch.WireNumber},0.75,{color},{st.CpuDeviceTag}:{ch.PlcAddress},{ch.TerminalStrip}:{ch.TerminalPin},\"{ch.FunctionTextZh}\"");
            }
        }
        return sb.ToString();
    }

    private static string BuildPlcIoCsv(ElectricalProjectSpec spec)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PlcName,SymbolicName,DataType,LogicalAddress,FieldDeviceTag,Terminal,CommentZh,CommentEn");
        foreach (var st in spec.PlcStations)
        {
            foreach (var ch in st.IoChannels)
            {
                sb.AppendLine($"{st.PlcName},{ch.SymbolicName},{ch.DataType},{ch.PlcAddress},{ch.FieldDeviceTag},{ch.TerminalStrip}:{ch.TerminalPin},\"{ch.FunctionTextZh}\",\"{ch.FunctionTextEn}\"");
            }
        }
        return sb.ToString();
    }

    private static string EscapeVerbatim(string s) => (s ?? "").Replace("\"", "\"\"");

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }
}
