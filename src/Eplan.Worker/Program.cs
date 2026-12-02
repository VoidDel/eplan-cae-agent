using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Eplan.Contracts;
using Eplan.Worker.Interop;
using Eplan.Worker.Services;

namespace Eplan.Worker;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly ConcurrentDictionary<string, EplanJobSnapshot> Jobs = new();

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        string listenUrl = GetOpt(args, "--url", Environment.GetEnvironmentVariable("EPLAN_WORKER_LISTEN_URL") ?? "http://0.0.0.0:5095");
        string w3uOverride = GetOpt(args, "--w3u", "");
        string workDir = Path.GetFullPath(GetOpt(args, "--workdir", "./work_jobs"));
        string macroDir = Path.GetFullPath(GetOpt(args, "--macros", "./templates/macros"));
        Directory.CreateDirectory(workDir);
        Directory.CreateDirectory(macroDir);

        var detector = new EplanW3uDetector();
        detector.Initialize(w3uOverride);

        var catalog = new EplanPartsAndMacroCatalogService();
        var calculator = new ElectricalEngineeringCalculator();
        var builder = new EplanScriptAndArtifactBuilder(detector, calculator);

        var health = detector.BuildHealthStatus(macroDir);
        Console.WriteLine($"[Eplan.Worker] {health.ModeDescription}");
        Console.WriteLine($"[Eplan.Worker] Workspace : {workDir}");

        using var listener = new HttpListener();
        var prefix = listenUrl.Replace("0.0.0.0", "+").Replace("127.0.0.1", "localhost").TrimEnd('/') + "/";
        try
        {
            listener.Prefixes.Add(prefix);
            listener.Start();
        }
        catch
        {
            listener.Prefixes.Clear();
            int port = new Uri(listenUrl.Replace("0.0.0.0", "127.0.0.1")).Port;
            prefix = $"http://localhost:{port}/";
            listener.Prefixes.Add(prefix);
            listener.Start();
        }

        Console.WriteLine($"[Eplan.Worker] REST & Native MCP Streamable HTTP listening on {prefix} (MCP endpoint: {prefix}mcp)");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
            listener.Stop();
        };

        while (!cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = listener.GetContext();
            }
            catch when (cts.IsCancellationRequested || !listener.IsListening)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[AcceptError] {ex.Message}");
                continue;
            }

            _ = Task.Run(() => HandleRequestAsync(ctx, workDir, macroDir, detector, catalog, calculator, builder));
        }

        return 0;
    }

    private static async Task HandleRequestAsync(
        HttpListenerContext ctx,
        string workDir,
        string macroDir,
        EplanW3uDetector detector,
        EplanPartsAndMacroCatalogService catalog,
        ElectricalEngineeringCalculator calculator,
        EplanScriptAndArtifactBuilder builder)
    {
        var req = ctx.Request;
        var resp = ctx.Response;
        string path = req.Url?.AbsolutePath.TrimEnd('/') ?? "";
        if (string.IsNullOrEmpty(path)) path = "/";

        try
        {
            if (string.Equals(path, "/mcp", StringComparison.OrdinalIgnoreCase))
            {
                if (req.HttpMethod == "POST")
                {
                    string rawBody = await ReadBodyAsync(req);
                    string mcpReply = HandleMcpJsonRpc(rawBody, workDir, macroDir, detector, catalog, calculator, builder);
                    if (string.IsNullOrEmpty(mcpReply))
                    {
                        resp.StatusCode = 202;
                        resp.Close();
                        return;
                    }
                    await WriteJsonRawAsync(resp, 200, mcpReply);
                    return;
                }
                await WriteJsonAsync(resp, 200, new { endpoint = "eplan-electrical-remote", protocol = "2025-03-26", status = "ok" });
                return;
            }

            if (path == "/api/health" && req.HttpMethod == "GET")
            {
                await WriteJsonAsync(resp, 200, detector.BuildHealthStatus(macroDir));
                return;
            }

            if (path == "/api/catalog" && req.HttpMethod == "GET")
            {
                await WriteJsonAsync(resp, 200, catalog.Search(req.QueryString["q"], req.QueryString["category"], req.QueryString["brand"]));
                return;
            }

            if (path == "/api/validate" && req.HttpMethod == "POST")
            {
                string body = await ReadBodyAsync(req);
                var spec = JsonSerializer.Deserialize<ElectricalProjectSpec>(body, JsonOpts) ?? new ElectricalProjectSpec();
                await WriteJsonAsync(resp, 200, calculator.CalculateAndValidate(spec));
                return;
            }

            if (path == "/api/jobs/build" && req.HttpMethod == "POST")
            {
                string body = await ReadBodyAsync(req);
                var spec = JsonSerializer.Deserialize<ElectricalProjectSpec>(body, JsonOpts) ?? new ElectricalProjectSpec();
                string jobDir = AllocateJobDir(workDir, "eplan");
                var snap = builder.ExecuteBuildSchematicJob(spec, jobDir, macroDir);
                Jobs[snap.JobId] = snap;
                await WriteJsonAsync(resp, 200, snap);
                return;
            }

            if (path.StartsWith("/api/jobs/", StringComparison.OrdinalIgnoreCase) && req.HttpMethod == "GET")
            {
                var segments = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length == 3 && Jobs.TryGetValue(segments[2], out var job))
                {
                    await WriteJsonAsync(resp, 200, job);
                    return;
                }
                if (segments.Length == 4 && segments[3] == "download" && Jobs.TryGetValue(segments[2], out var dlJob))
                {
                    if (!string.IsNullOrWhiteSpace(dlJob.ArchiveZipPath) && File.Exists(dlJob.ArchiveZipPath))
                    {
                        resp.StatusCode = 200;
                        resp.ContentType = "application/zip";
                        resp.AddHeader("Content-Disposition", $"attachment; filename=\"{Path.GetFileName(dlJob.ArchiveZipPath)}\"");
                        using var fs = File.OpenRead(dlJob.ArchiveZipPath);
                        resp.ContentLength64 = fs.Length;
                        await fs.CopyToAsync(resp.OutputStream);
                        resp.Close();
                        return;
                    }
                }
            }

            await WriteJsonAsync(resp, 404, new { error = $"Route not found: {req.HttpMethod} {path}" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RequestError] {ex}");
            try { await WriteJsonAsync(resp, 500, new { error = ex.Message }); }
            catch { try { resp.Abort(); } catch { } }
        }
    }

    private static string HandleMcpJsonRpc(
        string rawBody,
        string workDir,
        string macroDir,
        EplanW3uDetector detector,
        EplanPartsAndMacroCatalogService catalog,
        ElectricalEngineeringCalculator calculator,
        EplanScriptAndArtifactBuilder builder)
    {
        var req = JsonNode.Parse(rawBody);
        if (req == null) return "";
        string method = req["method"]?.GetValue<string>() ?? "";
        var idNode = req["id"];
        if (idNode == null || method.StartsWith("notifications/", StringComparison.Ordinal))
            return "";

        object resultPayload;
        try
        {
            if (method == "initialize")
            {
                resultPayload = new
                {
                    protocolVersion = "2025-03-26",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "eplan-electrical-remote", version = "1.0.0" }
                };
            }
            else if (method == "tools/list")
            {
                resultPayload = new
                {
                    tools = new object[]
                    {
                        new { name = "eplan_health_check", description = "检查 EPLAN W3u.exe 工作站版本与宏库状态。", inputSchema = new { type = "object", properties = new { } } },
                        new { name = "eplan_parts_catalog", description = "检索内置工业电气元器件选型库（施耐德/西门子/汇川/明纬/皮尔磁/欧姆龙）。", inputSchema = new { type = "object", properties = new { query = new { type = "string" }, category = new { type = "string" }, brand = new { type = "string" } } } },
                        new { name = "eplan_calculate_and_validate", description = "执行 IEC 60364 负载功率电流统计、断路器/铜导线截面积自动选型及电气规则 DRC 预检。", inputSchema = new { type = "object", properties = new { spec = new { type = "object" } }, required = new[] { "spec" } } },
                        new { name = "eplan_build_schematic", description = "生成免 EADN 签名的 EPLAN 自动出图脚本、采购 BOM、端子表、线号表与 TIA V21.1 AutomationML，并在装有 EPLAN 的工作站无头生成原理图与矢量 PDF。", inputSchema = new { type = "object", properties = new { spec = new { type = "object" } }, required = new[] { "spec" } } }
                    }
                };
            }
            else if (method == "tools/call")
            {
                string tName = req["params"]?["name"]?.GetValue<string>() ?? "";
                var args = req["params"]?["arguments"] as JsonObject ?? new JsonObject();
                object toolOut = tName switch
                {
                    "eplan_health_check" => detector.BuildHealthStatus(macroDir),
                    "eplan_parts_catalog" => catalog.Search(args["query"]?.GetValue<string>(), args["category"]?.GetValue<string>(), args["brand"]?.GetValue<string>()),
                    "eplan_calculate_and_validate" => calculator.CalculateAndValidate((args["spec"] ?? args).Deserialize<ElectricalProjectSpec>(JsonOpts) ?? new ElectricalProjectSpec()),
                    "eplan_build_schematic" => ExecuteAndTrack(builder, (args["spec"] ?? args).Deserialize<ElectricalProjectSpec>(JsonOpts) ?? new ElectricalProjectSpec(), workDir, macroDir),
                    _ => throw new ArgumentException($"Unknown tool: {tName}")
                };
                resultPayload = new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(toolOut, JsonOpts) } } };
            }
            else
            {
                resultPayload = new { };
            }
        }
        catch (Exception ex)
        {
            resultPayload = new { isError = true, content = new[] { new { type = "text", text = ex.Message } } };
        }

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = idNode.DeepClone(),
            ["result"] = JsonSerializer.SerializeToNode(resultPayload, JsonOpts)
        }.ToJsonString();
    }

    private static EplanJobSnapshot ExecuteAndTrack(EplanScriptAndArtifactBuilder builder, ElectricalProjectSpec spec, string workDir, string macroDir)
    {
        var snap = builder.ExecuteBuildSchematicJob(spec, AllocateJobDir(workDir, "eplan"), macroDir);
        Jobs[snap.JobId] = snap;
        return snap;
    }

    private static string AllocateJobDir(string root, string prefix)
    {
        string id = $"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
        string dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string GetOpt(string[] args, string flag, string fallback)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return fallback;
    }

    private static async Task<string> ReadBodyAsync(HttpListenerRequest req)
    {
        using var sr = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
        return await sr.ReadToEndAsync();
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, object payload)
        => await WriteJsonRawAsync(resp, statusCode, JsonSerializer.Serialize(payload, JsonOpts));

    private static async Task WriteJsonRawAsync(HttpListenerResponse resp, int statusCode, string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        resp.StatusCode = statusCode;
        resp.ContentType = "application/json; charset=utf-8";
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes, 0, bytes.Length);
        resp.Close();
    }
}
