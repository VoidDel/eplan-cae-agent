using System;
using System.Collections.Generic;
using System.Linq;
using Eplan.Contracts;

namespace Eplan.Worker.Services;

/// <summary>
/// Performs IEC 60364 / GB 50054 load capacity calculation, breaker & copper wire cross-section matching,
/// 24VDC control power budget sizing, and EPLAN DRC pre-checks.
/// </summary>
public sealed class ElectricalEngineeringCalculator
{
    private static readonly double[] StandardBreakerSteps = { 6, 10, 16, 20, 25, 32, 40, 50, 63, 80, 100, 125 };

    // Conservative PVC copper conductor ampacity in cabinet trunking (IEC 60364-5-52 Method B1, 3 loaded conductors)
    private static readonly (double CrossSectionMm2, double MaxAmps)[] WireAmpacityTable =
    {
        (0.75, 6.0),
        (1.0,  10.0),
        (1.5,  13.5),
        (2.5,  18.0),
        (4.0,  24.0),
        (6.0,  31.0),
        (10.0, 42.0),
        (16.0, 56.0),
        (25.0, 73.0),
        (35.0, 89.0)
    };

    public ElectricalValidationReport CalculateAndValidate(ElectricalProjectSpec spec)
    {
        var issues = new List<ElectricalDrcIssue>();
        var summary = new ElectricalLoadSummary();
        var seenDeviceTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        double totalAcKw = 0.0;
        double totalAcAmps = 0.0;
        double dc24Amps = 0.8; // Base CPU + HMI standby draw

        // 1. Evaluate power circuits
        foreach (var c in spec.PowerCircuits)
        {
            string fullDt = $"{c.HigherLevelFunction}{c.MountingLocation}{c.DeviceTag}";
            if (!seenDeviceTags.Add(fullDt))
            {
                issues.Add(new ElectricalDrcIssue
                {
                    Severity = "Error",
                    RuleId = "DRC_DT01",
                    ObjectTag = fullDt,
                    Message = $"IEC 81346 设备完整标识符重复: '{fullDt}'",
                    Suggestion = "确保同一高层代号与安装位置下每个设备代号（如 -U1, -U2, -QF1）唯一。"
                });
            }

            if (!c.DeviceTag.StartsWith("-", StringComparison.Ordinal))
            {
                issues.Add(new ElectricalDrcIssue
                {
                    Severity = "Warning",
                    RuleId = "DRC_IEC01",
                    ObjectTag = fullDt,
                    Message = $"设备代号 '{c.DeviceTag}' 未以 '-' 前缀开头。",
                    Suggestion = "遵循 IEC 81346 标准（=功能+位置-设备代号，如 -U1、-KM1、-QF1）。"
                });
            }

            double kw = Math.Max(0.05, c.RatedPowerKw);
            totalAcKw += kw;

            double pfEff = c.LoadType.Equals("Heater", StringComparison.OrdinalIgnoreCase) ? 0.98 : 0.82;
            double designAmps = c.Phases == 3
                ? (kw * 1000.0) / (Math.Sqrt(3.0) * spec.SupplyVoltageV * pfEff)
                : (kw * 1000.0) / (220.0 * pfEff);
            totalAcAmps += designAmps;

            if (c.Has24VHoldingBrake)
                dc24Amps += 1.0; // Typical 24VDC servo holding brake ~0.8-1.0A

            double recBreaker = PickBreaker(designAmps * 1.35);
            double actualBreaker = c.BreakerAmpsOverride ?? recBreaker;
            double minSafeWire = PickWireMm2(actualBreaker, isPowerCircuit: true);
            double actualWire = c.WireCrossSectionMm2Override ?? minSafeWire;

            // Critical Fire/Overcurrent DRC Check: wire ampacity MUST cover upstream breaker rating!
            double wireMaxAmps = GetWireAmpacity(actualWire);
            if (wireMaxAmps + 0.5 < actualBreaker)
            {
                issues.Add(new ElectricalDrcIssue
                {
                    Severity = "Error",
                    RuleId = "DRC_WIRE01",
                    ObjectTag = fullDt,
                    Message = $"导线截面积过小存在过载发热隐患：上游断路器 {actualBreaker}A，但所选导线 {actualWire} mm² 柜内载流量仅 {wireMaxAmps}A。",
                    Suggestion = $"将导线截面积升级至 ≥ {minSafeWire} mm² 或调小断路器额定电流。"
                });
            }

            summary.CircuitSizings.Add(new CircuitSizingResult
            {
                FullDeviceTag = fullDt,
                LoadType = c.LoadType,
                DescriptionZh = c.DescriptionZh,
                RatedPowerKw = Math.Round(kw, 3),
                DesignCurrentAmps = Math.Round(designAmps, 2),
                BreakerAmps = actualBreaker,
                WireCrossSectionMm2 = actualWire,
                SelectedLoadPartNo = c.PartNumberOverride ?? RecommendLoadPart(c),
                SelectedBreakerPartNo = RecommendBreakerPart(actualBreaker, c.PreferredBrand)
            });
        }

        // 2. Evaluate PLC Stations & Field IO DC24V consumption + IO / Terminal uniqueness
        var seenPlcIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var st in spec.PlcStations)
        {
            dc24Amps += 1.2; // PLC CPU + PROFINET ports
            dc24Amps += st.RackModules.Count * 0.35;
            dc24Amps += st.ProfinetSlaves.Count * 0.6;

            if (!seenPlcIps.Add(st.IpAddress))
            {
                issues.Add(new ElectricalDrcIssue
                {
                    Severity = "Error",
                    RuleId = "DRC_NET01",
                    ObjectTag = st.PlcName,
                    Message = $"PLC 站点 PROFINET IP 地址重复: {st.IpAddress}",
                    Suggestion = "为每台 PLC 与分布式从站分配唯一 IP。"
                });
            }

            var seenIoAddrs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenTerminals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ch in st.IoChannels)
            {
                if (ch.PlcAddress.StartsWith("%Q", StringComparison.OrdinalIgnoreCase))
                    dc24Amps += 0.15; // Solenoid valve / relay coil concurrency allowance
                else
                    dc24Amps += 0.03; // 3-wire PNP sensor

                if (!seenIoAddrs.Add(ch.PlcAddress))
                {
                    issues.Add(new ElectricalDrcIssue
                    {
                        Severity = "Error",
                        RuleId = "DRC_PLC01",
                        ObjectTag = $"{st.PlcName}:{ch.SymbolicName}",
                        Message = $"PLC 通道地址重复绑定: {ch.PlcAddress}",
                        Suggestion = "修正 EPLAN PLC 通道分配表中的地址冲突，确保与 TIA Portal 一一对应。"
                    });
                }

                if (!string.IsNullOrWhiteSpace(ch.TerminalStrip) && !string.IsNullOrWhiteSpace(ch.TerminalPin))
                {
                    string termKey = $"{st.MountingLocation}{ch.TerminalStrip}:{ch.TerminalPin}";
                    if (!seenTerminals.Add(termKey))
                    {
                        issues.Add(new ElectricalDrcIssue
                        {
                            Severity = "Warning",
                            RuleId = "DRC_TERM01",
                            ObjectTag = termKey,
                            Message = $"端子排引脚重复接线: {termKey} (信号 {ch.SymbolicName})",
                            Suggestion = "除非使用双层端子或插拔式横联桥接件，否则建议一个端子号只接一根现场信号线。"
                        });
                    }
                }
            }
        }

        // 3. Evaluate Safety Circuits
        if (spec.PowerCircuits.Any(c => c.LoadType.IndexOf("Servo", StringComparison.OrdinalIgnoreCase) >= 0 || c.LoadType.IndexOf("Motor", StringComparison.OrdinalIgnoreCase) >= 0)
            && spec.SafetyCircuits.Count == 0
            && !spec.PlcStations.Any(p => p.EnableFailsafe))
        {
            issues.Add(new ElectricalDrcIssue
            {
                Severity = "Warning",
                RuleId = "DRC_SAF01",
                ObjectTag = spec.ProjectName,
                Message = "项目包含伺服或电机动力负载，但未配置独立硬件安全继电器回路或故障安全型 F-CPU。",
                Suggestion = "按照 ISO 13849-1 / GB/T 5226.1 机械电气安全标准添加双通道急停安全继电器回路（如 Pilz PNOZ s3 / 西门子 3SK1）。"
            });
        }

        double reserve = Math.Max(1.15, spec.PowerReserveFactor);
        summary.TotalAcPowerKw = Math.Round(totalAcKw + (dc24Amps * 24.0 / 1000.0), 3);
        summary.TotalAcCurrentAmps = Math.Round(totalAcAmps + 1.5, 2);
        summary.RecommendedMainBreakerAmps = PickBreaker(summary.TotalAcCurrentAmps * reserve);
        summary.RecommendedMainWireMm2 = PickWireMm2(summary.RecommendedMainBreakerAmps, isPowerCircuit: true);
        summary.RecommendedMainBreakerPartNo = RecommendBreakerPart(summary.RecommendedMainBreakerAmps, "Schneider");

        summary.TotalDc24VCurrentAmps = Math.Round(dc24Amps, 2);
        summary.RecommendedPsu24VAmps = dc24Amps * reserve <= 10.0 ? 10.0 : 20.0;
        summary.RecommendedPsu24VWatts = summary.RecommendedPsu24VAmps * 24.0;
        summary.RecommendedPsuPartNo = summary.RecommendedPsu24VAmps <= 10.0 ? "MW.NDR-240-24" : "MW.SDR-480-24";

        summary.EstimatedCabinetHeatWatts = Math.Round(summary.TotalAcPowerKw * 1000.0 * 0.06 + summary.TotalDc24VCurrentAmps * 24.0 * 0.15, 1);

        int errs = issues.Count(x => x.Severity == "Error");
        int warns = issues.Count(x => x.Severity == "Warning");
        return new ElectricalValidationReport
        {
            Passed = errs == 0,
            ErrorCount = errs,
            WarningCount = warns,
            LoadSummary = summary,
            Issues = issues
        };
    }

    private static double PickBreaker(double requiredAmps)
    {
        foreach (var step in StandardBreakerSteps)
        {
            if (step >= requiredAmps) return step;
        }
        return 125;
    }

    private static double PickWireMm2(double breakerAmps, bool isPowerCircuit)
    {
        double floorMm2 = isPowerCircuit ? 1.5 : 0.75;
        foreach (var (mm2, maxA) in WireAmpacityTable)
        {
            if (mm2 >= floorMm2 && maxA >= breakerAmps)
                return mm2;
        }
        return 35.0;
    }

    private static double GetWireAmpacity(double mm2)
    {
        foreach (var (s, maxA) in WireAmpacityTable)
        {
            if (Math.Abs(s - mm2) < 0.05) return maxA;
        }
        return mm2 * 2.5;
    }

    private static string RecommendLoadPart(PowerCircuitSpec c)
    {
        if (c.LoadType.IndexOf("Servo", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            bool ino = string.Equals(c.PreferredBrand, "Inovance", StringComparison.OrdinalIgnoreCase);
            if (c.RatedPowerKw <= 0.8) return ino ? "INO.SV660NS5R5I" : "SIE.6SL3210-5FE10-8UF0";
            return ino ? "INO.SV660NS012I" : "SIE.6SL3210-5FE11-5UF0";
        }
        return $"{c.PreferredBrand.ToUpperInvariant()}.{c.LoadType.ToUpperInvariant()}_{c.RatedPowerKw:0.##}KW";
    }

    private static string RecommendBreakerPart(double amps, string brand)
    {
        if (string.Equals(brand, "Siemens", StringComparison.OrdinalIgnoreCase) && amps <= 10)
            return "SIE.3RV2011-1JA10";
        if (amps <= 6) return "SE.A9F79306";
        if (amps <= 10) return "SE.A9F79310";
        if (amps <= 16) return "SE.A9F79316";
        if (amps <= 32) return "SE.A9F79332";
        return "SE.A9F79363";
    }
}
