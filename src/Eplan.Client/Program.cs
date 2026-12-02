using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Eplan.Contracts;

namespace Eplan.Client;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        string cmd = args[0].ToLowerInvariant();
        string server = GetOpt(args, "--server", "http://127.0.0.1:5095").TrimEnd('/');
        var host = new Uri(server).Host.ToLowerInvariant();
        bool bypassProxy = host == "localhost" || host == "127.0.0.1" || host.StartsWith("192.168.") || host.StartsWith("10.") || host.StartsWith("172.");

        using var handler = new HttpClientHandler { UseProxy = !bypassProxy };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(15) };

        switch (cmd)
        {
            case "check":
                Console.WriteLine(await http.GetStringAsync($"{server}/api/health"));
                return 0;
            case "catalog":
                string q = Uri.EscapeDataString(GetOpt(args, "--query", ""));
                Console.WriteLine(await http.GetStringAsync($"{server}/api/catalog?q={q}"));
                return 0;
            case "validate":
            {
                string specPath = GetOpt(args, "--spec", "");
                using var content = new StringContent(await File.ReadAllTextAsync(specPath), Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync($"{server}/api/validate", content);
                Console.WriteLine(await resp.Content.ReadAsStringAsync());
                return resp.IsSuccessStatusCode ? 0 : 2;
            }
            case "build":
            {
                string specPath = GetOpt(args, "--spec", "");
                string outDir = GetOpt(args, "--output", "./output");
                using var content = new StringContent(await File.ReadAllTextAsync(specPath), Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync($"{server}/api/jobs/build", content);
                string body = await resp.Content.ReadAsStringAsync();
                Console.WriteLine(body);

                var snap = JsonSerializer.Deserialize<EplanJobSnapshot>(body, JsonOpts);
                if (snap != null && !string.IsNullOrEmpty(snap.JobId) && snap.State == EplanJobState.Completed)
                {
                    Directory.CreateDirectory(outDir);
                    string destZip = Path.Combine(outDir, $"{snap.ProjectName}_{snap.JobId}.zip");
                    using var dlResp = await http.GetAsync($"{server}/api/jobs/{snap.JobId}/download");
                    if (dlResp.IsSuccessStatusCode)
                    {
                        await using var fs = File.Create(destZip);
                        await dlResp.Content.CopyToAsync(fs);
                        Console.WriteLine($"[Downloaded] {Path.GetFullPath(destZip)}");
                    }
                }
                return snap?.State == EplanJobState.Completed ? 0 : 2;
            }
            default:
                PrintUsage();
                return 1;
        }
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

    private static void PrintUsage()
    {
        Console.WriteLine("EPLAN Electrical CAE Agent CLI (Eplan.Client)");
        Console.WriteLine("  check    [--server http://127.0.0.1:5095]");
        Console.WriteLine("  catalog  [--query V90] [--server http://127.0.0.1:5095]");
        Console.WriteLine("  validate --spec <electrical_spec.json> [--server http://127.0.0.1:5095]");
        Console.WriteLine("  build    --spec <electrical_spec.json> [--output ./output] [--server http://127.0.0.1:5095]");
    }
}
