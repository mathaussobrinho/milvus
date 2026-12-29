using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;
using Xunit;

namespace VisoHelp.Api.Tests;

public class SlaServiceTests
{
    private static readonly Tenant Tenant = new()
    {
        Id = "teste", Name = "Teste", TimeZoneId = "America/Sao_Paulo",
        BusinessStartHour = 8, BusinessEndHour = 18, BusinessDays = "1,2,3,4,5"
    };

    [Fact]
    public void PrazoDentroDoExpediente()
    {
        // Segunda 2026-12-28 10:00 em Sao Paulo = 13:00 UTC. +60 min uteis = 11:00 local.
        var start = new DateTimeOffset(2026, 12, 28, 13, 0, 0, TimeSpan.Zero);
        var due = SlaService.AddBusinessMinutes(start, 60, Tenant);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 14, 0, 0, TimeSpan.Zero), due);
    }

    [Fact]
    public void PrazoAtravessaFimDeSemana()
    {
        // Sexta 2026-12-25 17:00 local (20:00 UTC), +120 min uteis:
        // 60 min na sexta + 60 min na segunda 08:00 -> segunda 09:00 local (12:00 UTC).
        var start = new DateTimeOffset(2026, 12, 25, 20, 0, 0, TimeSpan.Zero);
        var due = SlaService.AddBusinessMinutes(start, 120, Tenant);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero), due);
    }

    [Fact]
    public void AberturaForaDoExpedienteComecaNoProximoDiaUtil()
    {
        // Domingo 2026-12-27 15:00 local (18:00 UTC) + 30 min -> segunda 08:30 local (11:30 UTC).
        var start = new DateTimeOffset(2026, 12, 27, 18, 0, 0, TimeSpan.Zero);
        var due = SlaService.AddBusinessMinutes(start, 30, Tenant);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 11, 30, 0, TimeSpan.Zero), due);
    }
}
