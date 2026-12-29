using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Extensions.Configuration;
using VisoHelp.Agent;

ApplicationConfiguration.Initialize();

var localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var visoDir = Path.Combine(localRoot, "VisoHelp");
var targetExe = Path.Combine(visoDir, "VisoHelp.Agent.exe");

// Config por máquina (%ProgramData%): PC compartilhado = mesmo cliente e
// mesmo dispositivo p/ todos os usuários, sem refazer o assistente nem
// duplicar no inventário. Migra a config antiga do perfil, se houver.
var machineDir = AgentKeyStore.MachineDir;
var configPath = Path.Combine(machineDir, "config.json");
try
{
    Directory.CreateDirectory(machineDir);
    var legacyConfig = Path.Combine(visoDir, "config.json");
    if (!File.Exists(configPath) && File.Exists(legacyConfig) &&
        !AgentConfig.NeedsSetup(legacyConfig))
    {
        File.Copy(legacyConfig, configPath);
        AgentKeyStore.GrantAuthenticatedUsers(configPath);
    }
}
catch
{
    configPath = Path.Combine(visoDir, "config.json");
}

// Atalho da área de trabalho: abre o portal identificado pelo dispositivo
// (link de uso único) e sai, sem subir outra instância na bandeja.
if (args.Any(a => string.Equals(a, "--abrir-chamado", StringComparison.OrdinalIgnoreCase)))
{
    if (!AgentConfig.NeedsSetup(configPath))
    {
        var cfg = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Production.json", optional: true)
            .AddJsonFile(configPath, optional: true)
            .Build();
        await AgentPortalLink.OpenAsync(cfg);
        return;
    }
    // Sem config ainda: cai p/ o assistente de instalação abaixo.
}

if (AgentConfig.NeedsSetup(configPath))
    Application.Run(new SetupWizardForm(configPath, visoDir, targetExe));

if (AgentConfig.NeedsSetup(configPath))
    return;

AgentStartup.EnsureRegisteredInUserRun();

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddJsonFile(configPath, optional: true, reloadOnChange: true);

builder.Services.AddSingleton<AgentSyncCoordinator>();
builder.Services.AddHttpClient();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

var hostThread = new Thread(() =>
{
    try
    {
        host.Run();
    }
    catch (Exception ex)
    {
        Debug.WriteLine(ex);
    }
})
{
    IsBackground = false,
    Name = "VisoHelp.Host"
};

hostThread.Start();

Application.Run(new TrayApplicationContext(host));
