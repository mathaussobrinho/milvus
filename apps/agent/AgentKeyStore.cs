using System.Security.AccessControl;
using System.Security.Principal;

namespace VisoHelp.Agent;

/// <summary>
/// Chave do agente por MÁQUINA (%ProgramData%\VisoHelp\agent.key), não por
/// usuário: PC compartilhado (recepção com vários logins) continua sendo o
/// mesmo dispositivo, sem duplicar no inventário a cada perfil novo.
/// Migra a chave antiga de %LocalAppData% quando existir. A ACL libera
/// leitura/escrita p/ usuários autenticados da máquina (tradeoff aceito:
/// quem usa o PC pode abrir chamado como este dispositivo — é o objetivo
/// do atalho; a chave nunca sai em URL).
/// </summary>
internal static class AgentKeyStore
{
    internal static string MachineDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "VisoHelp");

    internal static string GetOrCreate()
    {
        var machinePath = Path.Combine(MachineDir, "agent.key");
        try
        {
            Directory.CreateDirectory(MachineDir);
            if (File.Exists(machinePath))
            {
                var existing = File.ReadAllText(machinePath).Trim();
                if (existing.Length >= 32)
                    return existing;
            }

            // Migração: chave do perfil atual (instalação antiga) vira a da máquina.
            var legacyPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VisoHelp", "agent.key");
            string? legacy = null;
            if (File.Exists(legacyPath))
            {
                var v = File.ReadAllText(legacyPath).Trim();
                if (v.Length >= 32)
                    legacy = v;
            }

            var key = legacy ?? Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            File.WriteAllText(machinePath, key);
            GrantAuthenticatedUsers(machinePath);
            return key;
        }
        catch
        {
            // Sem permissão em ProgramData (política restritiva): volta ao
            // comportamento antigo por usuário em vez de quebrar o agente.
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VisoHelp");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "agent.key");
            if (File.Exists(path))
            {
                var existing = File.ReadAllText(path).Trim();
                if (existing.Length >= 32)
                    return existing;
            }
            var key = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            File.WriteAllText(path, key);
            return key;
        }
    }

    internal static void GrantAuthenticatedUsers(string path)
    {
        try
        {
            var info = new FileInfo(path);
            var security = info.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                FileSystemRights.Modify,
                AccessControlType.Allow));
            info.SetAccessControl(security);
        }
        catch
        {
            /* ignore: sem ACL, o primeiro usuário segue dono da chave */
        }
    }
}
