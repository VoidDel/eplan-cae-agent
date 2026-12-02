using System;
using System.Collections.Generic;
using System.Linq;
using Eplan.Contracts;

namespace Eplan.Worker.Services;

public sealed class EplanPartsAndMacroCatalogService
{
    private static readonly List<EplanPartCatalogEntry> Catalog = new()
    {
        // Breakers (MCB / MPCB)
        new EplanPartCatalogEntry { Id = "MCB_SCH_IC65N_3P_6A", Category = "Breaker", Brand = "Schneider", ModelName = "iC65N 3P C6A", PartNumber = "SE.A9F79306", EclassCode = "27-14-19-01", RatedCurrentAmps = 6, MacroTemplate = "Power_Branch_3P.ema", Description = "施耐德 3P C6A 微型断路器（小功率伺服/风扇支路）" },
        new EplanPartCatalogEntry { Id = "MCB_SCH_IC65N_3P_10A", Category = "Breaker", Brand = "Schneider", ModelName = "iC65N 3P C10A", PartNumber = "SE.A9F79310", EclassCode = "27-14-19-01", RatedCurrentAmps = 10, MacroTemplate = "Power_Branch_3P.ema", Description = "施耐德 3P C10A 微型断路器（0.75~1.5kW 伺服/电机支路）" },
        new EplanPartCatalogEntry { Id = "MCB_SCH_IC65N_3P_16A", Category = "Breaker", Brand = "Schneider", ModelName = "iC65N 3P C16A", PartNumber = "SE.A9F79316", EclassCode = "27-14-19-01", RatedCurrentAmps = 16, MacroTemplate = "Power_Branch_3P.ema", Description = "施耐德 3P C16A 微型断路器（2.2~4kW 动力支路）" },
        new EplanPartCatalogEntry { Id = "MCB_SCH_IC65N_3P_32A", Category = "Breaker", Brand = "Schneider", ModelName = "iC65N 3P C32A", PartNumber = "SE.A9F79332", EclassCode = "27-14-19-01", RatedCurrentAmps = 32, MacroTemplate = "MainPower_AC380V_Dist.emp", Description = "施耐德 3P C32A 主配电/大功率支路断路器" },
        new EplanPartCatalogEntry { Id = "MCB_SCH_IC65N_3P_63A", Category = "Breaker", Brand = "Schneider", ModelName = "iC65N 3P C63A", PartNumber = "SE.A9F79363", EclassCode = "27-14-19-01", RatedCurrentAmps = 63, MacroTemplate = "MainPower_AC380V_Dist.emp", Description = "施耐德 3P C63A 产线主柜总进线断路器" },
        new EplanPartCatalogEntry { Id = "MPCB_SIE_3RV2_10A", Category = "Breaker", Brand = "Siemens", ModelName = "SIRIUS 3RV2011-1JA10 (7-10A)", PartNumber = "SIE.3RV2011-1JA10", EclassCode = "27-37-04-01", RatedCurrentAmps = 10, MacroTemplate = "Motor_Direct_3P.ema", Description = "西门子 SIRIUS 电动机保护断路器 7..10A" },

        // Servo Drives
        new EplanPartCatalogEntry { Id = "SERVO_SIE_V90_075KW", Category = "ServoDrive", Brand = "Siemens", ModelName = "SINAMICS V90 PN 0.75kW 3AC400V", PartNumber = "SIE.6SL3210-5FE10-8UF0", EclassCode = "27-27-09-01", RatedCurrentAmps = 2.6, RatedPowerKw = 0.75, MacroTemplate = "Servo_V90_PN_Axis.emp", Description = "西门子 V90 PROFINET 0.75kW 伺服驱动器（支持博途 Startdrive / TO）" },
        new EplanPartCatalogEntry { Id = "SERVO_SIE_V90_150KW", Category = "ServoDrive", Brand = "Siemens", ModelName = "SINAMICS V90 PN 1.5kW 3AC400V", PartNumber = "SIE.6SL3210-5FE11-5UF0", EclassCode = "27-27-09-01", RatedCurrentAmps = 4.7, RatedPowerKw = 1.5, MacroTemplate = "Servo_V90_PN_Axis.emp", Description = "西门子 V90 PROFINET 1.5kW 伺服驱动器（重载压装/龙门轴）" },
        new EplanPartCatalogEntry { Id = "SERVO_INO_SV660N_075KW", Category = "ServoDrive", Brand = "Inovance", ModelName = "汇川 SV660N 0.75kW", PartNumber = "INO.SV660NS5R5I", EclassCode = "27-27-09-01", RatedCurrentAmps = 3.8, RatedPowerKw = 0.75, MacroTemplate = "Servo_SV660N_Axis.emp", Description = "汇川 SV660N 总线型 0.75kW 伺服驱动器" },
        new EplanPartCatalogEntry { Id = "SERVO_INO_SV660N_150KW", Category = "ServoDrive", Brand = "Inovance", ModelName = "汇川 SV660N 1.5kW", PartNumber = "INO.SV660NS012I", EclassCode = "27-27-09-01", RatedCurrentAmps = 6.2, RatedPowerKw = 1.5, MacroTemplate = "Servo_SV660N_Axis.emp", Description = "汇川 SV660N 总线型 1.5kW 伺服驱动器" },

        // 24VDC Power Supplies
        new EplanPartCatalogEntry { Id = "PSU_MW_NDR240_24", Category = "PowerSupply24V", Brand = "MeanWell", ModelName = "NDR-240-24 (24VDC/10A)", PartNumber = "MW.NDR-240-24", EclassCode = "27-04-90-02", RatedCurrentAmps = 10, RatedPowerKw = 0.24, MacroTemplate = "PSU_24VDC_Distribution.emp", Description = "明纬导轨式 24VDC 10A 240W 开关电源" },
        new EplanPartCatalogEntry { Id = "PSU_MW_SDR480_24", Category = "PowerSupply24V", Brand = "MeanWell", ModelName = "SDR-480-24 (24VDC/20A)", PartNumber = "MW.SDR-480-24", EclassCode = "27-04-90-02", RatedCurrentAmps = 20, RatedPowerKw = 0.48, MacroTemplate = "PSU_24VDC_Distribution.emp", Description = "明纬导轨式 24VDC 20A 480W 高效开关电源（多轴抱闸/大阀岛）" },
        new EplanPartCatalogEntry { Id = "PSU_SIE_PSU6200_10A", Category = "PowerSupply24V", Brand = "Siemens", ModelName = "SITOP PSU6200 24V/10A", PartNumber = "SIE.6EP3334-7SB00-3AX0", EclassCode = "27-04-90-02", RatedCurrentAmps = 10, RatedPowerKw = 0.24, MacroTemplate = "PSU_24VDC_Distribution.emp", Description = "西门子 SITOP PSU6200 24VDC/10A 诊断型电源" },

        // Safety Relays & Intermediate Relays
        new EplanPartCatalogEntry { Id = "SAF_PILZ_PNOZ_S3", Category = "SafetyRelay", Brand = "Pilz", ModelName = "PNOZ s3 24VDC 2 n/o", PartNumber = "PNOZ.751103", EclassCode = "27-37-18-19", RatedCurrentAmps = 6, MacroTemplate = "Safety_DualChannel_EStop.emp", Description = "皮尔磁 PNOZsigma 双通道急停/安全门安全继电器" },
        new EplanPartCatalogEntry { Id = "SAF_SIE_3SK1", Category = "SafetyRelay", Brand = "Siemens", ModelName = "SIRIUS 3SK1111-1AB30", PartNumber = "SIE.3SK1111-1AB30", EclassCode = "27-37-18-19", RatedCurrentAmps = 5, MacroTemplate = "Safety_DualChannel_EStop.emp", Description = "西门子 SIRIUS 3SK1 标准双通道安全继电器" },
        new EplanPartCatalogEntry { Id = "SAF_OMR_G9SE", Category = "SafetyRelay", Brand = "Omron", ModelName = "G9SE-201 DC24", PartNumber = "OMR.G9SE-201-DC24", EclassCode = "27-37-18-19", RatedCurrentAmps = 5, MacroTemplate = "Safety_DualChannel_EStop.emp", Description = "欧姆龙薄型双通道安全继电器" },
        new EplanPartCatalogEntry { Id = "REL_OMR_MY2N_DC24", Category = "Relay", Brand = "Omron", ModelName = "MY2N-GS DC24 + PYFZ-08-E", PartNumber = "OMR.MY2N-GS-DC24", EclassCode = "27-37-16-01", RatedCurrentAmps = 7, MacroTemplate = "IO_DQ16_Relay_Valves.ema", Description = "欧姆龙带灯中间继电器 24VDC（PLC 数字量隔离输出）" }
    };

    public IReadOnlyList<EplanPartCatalogEntry> Search(string? query = null, string? category = null, string? brand = null)
    {
        IEnumerable<EplanPartCatalogEntry> q = Catalog;
        if (!string.IsNullOrWhiteSpace(category))
            q = q.Where(x => string.Equals(x.Category, category, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(brand))
            q = q.Where(x => string.Equals(x.Brand, brand, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(query))
        {
            var kw = query!.Trim();
            q = q.Where(x =>
                x.Id.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                x.ModelName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                x.PartNumber.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                x.Brand.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                x.Description.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        return q.ToList();
    }
}
