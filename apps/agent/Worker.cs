using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Reflection;

namespace VisoHelp.Agent;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly AgentSyncCoordinator _syncCoordinator;
    private readonly string _agentKey = AgentKeyStore.GetOrCreate();
    private readonly SemaphoreSlim _syncGate = new(1, 1);

    public Worker(
        ILogger<Worker> logger,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        AgentSyncCoordinator syncCoordinator)
    {
        _logger = logger;
        _httpFactory = httpFactory;
        _config = config;
        _syncCoordinator = syncCoordinator;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunSyncOnceAsync(stoppingToken);

        var periodic = RunPeriodicAsync(stoppingToken);
        var immediate = RunImmediateChannelAsync(stoppingToken);
        await Task.WhenAll(periodic, immediate);
    }

    private async Task RunPeriodicAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await RunSyncOnceAsync(stoppingToken);
        }
    }

    private async Task RunImmediateChannelAsync(CancellationToken stoppingToken)
    {
        await foreach (var _ in _syncCoordinator.Reader.ReadAllAsync(stoppingToken))
            await RunSyncOnceAsync(stoppingToken);
    }

    private async Task RunSyncOnceAsync(CancellationToken stoppingToken)
    {
        if (!await _syncGate.WaitAsync(0, stoppingToken))
            return;

        try
        {
            await DoSyncAsync(stoppingToken);
        }
        finally
        {
            _syncGate.Release();
        }
    }

    private async Task DoSyncAsync(CancellationToken stoppingToken)
    {
        var baseUrl = _config["VisoHelp:ApiBase"]?.Trim().TrimEnd('/') ?? "http://127.0.0.1:5212";
        var publicCode = _config["VisoHelp:ClientPublicCode"]?.Trim() ?? "";
        var clientName = _config["VisoHelp:ClientName"]?.Trim();
        if (string.IsNullOrEmpty(clientName))
            clientName = Environment.MachineName;

        var snap = HardwareInfo.CollectForSync();
        var ramMb = snap.TotalRamMb;
        var diskGb = snap.TotalDiskGb;
        var av = snap.AntivirusSummary;
        var cpu = snap.CpuSummary;
        var gpu = snap.GpuSummary;
        var lastBoot = snap.LastOsBootAt;
        var cpuTempC = snap.CpuTempC;

        try
        {
            var client = _httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);

            var (ipAddress, macAddress) = GetPrimaryNetwork();
            var body = new Dictionary<string, object?>
            {
                ["agentKey"] = _agentKey,
                ["hostname"] = Environment.MachineName,
                ["username"] = Environment.UserName,
                ["operatingSystem"] = string.IsNullOrWhiteSpace(snap.OperatingSystem)
                    ? Environment.OSVersion.VersionString
                    : snap.OperatingSystem,
                ["ipAddress"] = ipAddress,
                ["macAddress"] = macAddress,
                ["clientName"] = clientName,
                ["agentVersion"] = AgentVersion()
            };

            if (!string.IsNullOrWhiteSpace(publicCode))
                body["clientPublicCode"] = publicCode;
            if (ramMb.HasValue)
                body["totalRamMb"] = ramMb.Value;
            if (diskGb.HasValue)
                body["totalDiskGb"] = diskGb.Value;
            if (snap.FreeDiskGb.HasValue)
                body["freeDiskGb"] = snap.FreeDiskGb.Value;
            if (!string.IsNullOrWhiteSpace(snap.DiskSummary))
                body["diskSummary"] = snap.DiskSummary;
            body["antivirusSummary"] = av;
            if (!string.IsNullOrWhiteSpace(cpu))
                body["cpuSummary"] = cpu;
            if (!string.IsNullOrWhiteSpace(gpu))
                body["gpuSummary"] = gpu;
            if (lastBoot.HasValue)
                body["lastOsBootAt"] = lastBoot.Value;
            if (cpuTempC.HasValue)
                body["cpuTempC"] = cpuTempC.Value;

            var response = await client.PostAsJsonAsync(
                $"{baseUrl}/api/v1/agent/sync",
                body,
                stoppingToken);

            if (response.IsSuccessStatusCode)
                _logger.LogInformation("VisoHelp: inventario sincronizado com a API.");
            else
                _logger.LogWarning(
                    "VisoHelp: falha ao sincronizar ({Status}). API em {Base}",
                    (int)response.StatusCode,
                    baseUrl);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "VisoHelp: erro ao contatar a API.");
        }
    }

    private static string AgentVersion()
    {
        var asm = Assembly.GetExecutingAssembly();
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
            return info.Split('+')[0];
        return asm.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    /// <summary>
    /// IP e MAC da interface real da máquina (mesma interface pros dois).
    /// Ignora link-local (169.254.x.x) e desprioriza adaptadores virtuais/VPN,
    /// que antes venciam por aparecerem primeiro e sujavam o inventário.
    /// </summary>
    private static (string Ip, string Mac) GetPrimaryNetwork()
    {
        try
        {
            var candidates = new List<(int Score, string Ip, string Mac)>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                var props = ni.GetIPProperties();
                var ip = props.UnicastAddresses
                    .Select(a => a.Address)
                    .FirstOrDefault(a =>
                        a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                        !a.ToString().StartsWith("169.254.", StringComparison.Ordinal));
                if (ip is null)
                    continue;
                var macRaw = ni.GetPhysicalAddress().ToString();
                var mac = macRaw.Length >= 12
                    ? string.Join(":", Enumerable.Range(0, 6).Select(i => macRaw.Substring(i * 2, 2)))
                    : "";
                var score = 0;
                if (props.GatewayAddresses.Any(g =>
                        g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                        !g.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)))
                    score += 4;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet
                    or NetworkInterfaceType.Wireless80211)
                    score += 2;
                var desc = $"{ni.Name} {ni.Description}";
                if (desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Tunnel", StringComparison.OrdinalIgnoreCase))
                    score -= 3;
                candidates.Add((score, ip.ToString(), mac));
            }

            var best = candidates.OrderByDescending(c => c.Score).FirstOrDefault();
            if (best.Ip is not null)
                return (best.Ip, best.Mac);
        }
        catch
        {
            /* ignore */
        }

        return ("", "");
    }
}
