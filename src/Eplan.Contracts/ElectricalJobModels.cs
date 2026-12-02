using System;
using System.Collections.Generic;

namespace Eplan.Contracts;

public enum EplanJobState
{
    Queued = 0,
    Running = 1,
    Completed = 2,
    Failed = 3
}

public sealed class EplanHealthStatus
{
    public string ServiceName { get; set; } = "Eplan.Worker";
    public string ServiceVersion { get; set; } = "1.0.0";
    public bool W3uCliAvailable { get; set; }
    public string? DetectedEplanVersion { get; set; }
    public string? W3uExecutablePath { get; set; }
    public bool SupportsDotNet8Scripting { get; set; }
    public string MacroLibraryDirectory { get; set; } = "";
    public int InstalledMacroCount { get; set; }
    public string ModeDescription { get; set; } = "";
    public string ServerTimeUtc { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class ElectricalLoadSummary
{
    public double TotalAcPowerKw { get; set; }
    public double TotalAcCurrentAmps { get; set; }
    public double RecommendedMainBreakerAmps { get; set; }
    public double RecommendedMainWireMm2 { get; set; }
    public string RecommendedMainBreakerPartNo { get; set; } = "";

    public double TotalDc24VCurrentAmps { get; set; }
    public double RecommendedPsu24VAmps { get; set; }
    public double RecommendedPsu24VWatts { get; set; }
    public string RecommendedPsuPartNo { get; set; } = "";

    public double EstimatedCabinetHeatWatts { get; set; }
    public List<CircuitSizingResult> CircuitSizings { get; set; } = new();
}

public sealed class CircuitSizingResult
{
    public string FullDeviceTag { get; set; } = "";
    public string LoadType { get; set; } = "";
    public string DescriptionZh { get; set; } = "";
    public double RatedPowerKw { get; set; }
    public double DesignCurrentAmps { get; set; }
    public double BreakerAmps { get; set; }
    public double WireCrossSectionMm2 { get; set; }
    public string SelectedLoadPartNo { get; set; } = "";
    public string SelectedBreakerPartNo { get; set; } = "";
}

public sealed class ElectricalDrcIssue
{
    /// <summary>
    /// Error | Warning | Info
    /// </summary>
    public string Severity { get; set; } = "Warning";
    public string RuleId { get; set; } = "";
    public string ObjectTag { get; set; } = "";
    public string Message { get; set; } = "";
    public string Suggestion { get; set; } = "";
}

public sealed class ElectricalValidationReport
{
    public bool Passed { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public ElectricalLoadSummary LoadSummary { get; set; } = new();
    public List<ElectricalDrcIssue> Issues { get; set; } = new();
}

public sealed class EplanPartCatalogEntry
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Brand { get; set; } = "";
    public string ModelName { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string EclassCode { get; set; } = "";
    public double RatedCurrentAmps { get; set; }
    public double RatedPowerKw { get; set; }
    public string MacroTemplate { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class EplanJobSnapshot
{
    public string JobId { get; set; } = "";
    public string JobType { get; set; } = "build-schematic";
    public string ProjectName { get; set; } = "";
    public EplanJobState State { get; set; } = EplanJobState.Queued;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
    public bool W3uRuntimeExecuted { get; set; }
    public string? OutputDirectory { get; set; }
    public string? GeneratedScriptPath { get; set; }
    public string? GeneratedPdfPath { get; set; }
    public string? GeneratedAmlPath { get; set; }
    public string? ArchiveZipPath { get; set; }
    public string? ErrorMessage { get; set; }

    public ElectricalValidationReport? ValidationReport { get; set; }
    public List<string> GeneratedFiles { get; set; } = new();
    public List<string> Logs { get; set; } = new();
}
