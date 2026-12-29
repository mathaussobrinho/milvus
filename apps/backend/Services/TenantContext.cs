namespace VisoHelp.Api.Services;

/// <summary>
/// Tenant da requisicao atual (scoped). Alimenta os query filters do EF.
/// Sem tenant e sem Bypass, nenhuma linha tenant-scoped e visivel (fail
/// closed). Bypass so para resolucao inicial (login por e-mail, portal por
/// codigo publico, sync por agentKey, bootstrap e worker de SLA), sempre
/// seguido de fixar o tenant resolvido.
/// </summary>
public class TenantContext
{
    public string? TenantId { get; private set; }
    public bool Bypass { get; private set; }

    public void SetTenant(string tenantId)
    {
        TenantId = tenantId;
        Bypass = false;
    }

    public void BypassFilters()
    {
        TenantId = null;
        Bypass = true;
    }
}
