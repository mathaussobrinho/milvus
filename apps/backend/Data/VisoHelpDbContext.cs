using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using VisoHelp.Api.Domain;
using VisoHelp.Api.Services;

namespace VisoHelp.Api.Data;

public class VisoHelpDbContext(
    DbContextOptions<VisoHelpDbContext> options,
    TenantContext? tenantContext = null) : DbContext(options)
{
    private readonly TenantContext _tenant = tenantContext ?? new TenantContext();

    // Lidos pelos query filters (Fase 1): sem tenant e sem bypass, nada aparece.
    public string? CurrentTenantId => _tenant.TenantId;
    public bool TenantBypass => _tenant.Bypass;

    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceAlert> DeviceAlerts => Set<DeviceAlert>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ClientEmployee> ClientEmployees => Set<ClientEmployee>();
    public DbSet<Analyst> Analysts => Set<Analyst>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<AnalystTeam> AnalystTeams => Set<AnalystTeam>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<ServiceApiKey> ServiceApiKeys => Set<ServiceApiKey>();
    public DbSet<RequesterAccessToken> RequesterAccessTokens => Set<RequesterAccessToken>();
    public DbSet<DevicePortalToken> DevicePortalTokens => Set<DevicePortalToken>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<EmailOutbox> EmailOutbox => Set<EmailOutbox>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<TicketEmailReplyToken> TicketEmailReplyTokens => Set<TicketEmailReplyToken>();
    public DbSet<EmailInbound> EmailInbounds => Set<EmailInbound>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Sqlite (testes/dev) nao ordena/compara DateTimeOffset: grava ticks.
        // Postgres (producao) usa timestamp with time zone normalmente.
        if (Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            var converter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero));
            var nullableConverter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null,
                v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                        property.SetValueConverter(converter);
                    else if (property.ClrType == typeof(DateTimeOffset?))
                        property.SetValueConverter(nullableConverter);
                }
            }
        }

        modelBuilder.Entity<Device>(entity =>
        {
            entity.ToTable("devices");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasColumnName("id");
            entity.Property(d => d.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(d => d.AgentKeyHash).HasColumnName("agent_key_hash").HasMaxLength(64).IsRequired();
            entity.Property(d => d.ClientName).HasColumnName("client_name").HasMaxLength(200).IsRequired();
            entity.Property(d => d.Hostname).HasColumnName("hostname").HasMaxLength(150).IsRequired();
            entity.Property(d => d.OperatingSystem).HasColumnName("operating_system").HasMaxLength(120).IsRequired();
            entity.Property(d => d.Username).HasColumnName("username").HasMaxLength(120).IsRequired();
            entity.Property(d => d.IpAddress).HasColumnName("ip_address").HasMaxLength(100).IsRequired();
            entity.Property(d => d.MacAddress).HasColumnName("mac_address").HasMaxLength(80).IsRequired();
            entity.Property(d => d.IsOnline).HasColumnName("is_online");
            entity.Property(d => d.LastSeenAt).HasColumnName("last_seen_at");
            entity.Property(d => d.CreatedAt).HasColumnName("created_at");
            entity.Property(d => d.ClientId).HasColumnName("client_id");
            entity.Property(d => d.TotalRamMb).HasColumnName("total_ram_mb");
            entity.Property(d => d.TotalDiskGb).HasColumnName("total_disk_gb");
            entity.Property(d => d.FreeDiskGb).HasColumnName("free_disk_gb");
            entity.Property(d => d.DiskSummary).HasColumnName("disk_summary").HasMaxLength(300);
            entity.Property(d => d.AdoptionStatus).HasColumnName("adoption_status").HasMaxLength(20).IsRequired().HasDefaultValue("active");
            entity.Property(d => d.PossibleDuplicateOfDeviceId).HasColumnName("possible_duplicate_of_device_id");
            entity.Property(d => d.AntivirusSummary).HasColumnName("antivirus_summary").HasMaxLength(200);
            entity.Property(d => d.CpuSummary).HasColumnName("cpu_summary").HasMaxLength(300);
            entity.Property(d => d.AgentVersion).HasColumnName("agent_version").HasMaxLength(40);
            entity.Property(d => d.GpuSummary).HasColumnName("gpu_summary").HasMaxLength(500);
            entity.Property(d => d.LastOsBootAt).HasColumnName("last_os_boot_at");
            entity.Property(d => d.CpuTempC).HasColumnName("cpu_temp_c");
            entity.Property(d => d.Notes).HasColumnName("notes").HasMaxLength(2000);
            entity.HasIndex(d => d.AgentKeyHash).IsUnique();
            entity.HasIndex(d => d.TenantId);
            entity.HasIndex(d => d.ClientId);
            entity.Property(d => d.UpdatedAt).HasColumnName("updated_at");
            entity.HasOne(d => d.Client)
                .WithMany()
                .HasForeignKey(d => d.ClientId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DevicePortalToken>(entity =>
        {
            entity.ToTable("device_portal_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id");
            entity.Property(t => t.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(t => t.DeviceId).HasColumnName("device_id");
            entity.Property(t => t.Kind).HasColumnName("kind").HasMaxLength(20).IsRequired();
            entity.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.Property(t => t.ExpiresAt).HasColumnName("expires_at");
            entity.Property(t => t.UsedAt).HasColumnName("used_at");
            entity.Property(t => t.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(t => t.TokenHash);
            entity.HasIndex(t => t.DeviceId);
        });

        modelBuilder.Entity<DeviceAlert>(entity =>
        {
            entity.ToTable("device_alerts");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasColumnName("id");
            entity.Property(d => d.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired().HasDefaultValue(Tenant.DefaultId);
            entity.Property(d => d.DeviceId).HasColumnName("device_id");
            entity.Property(d => d.Level).HasColumnName("level").HasMaxLength(20).IsRequired();
            entity.Property(d => d.Message).HasColumnName("message").HasMaxLength(500).IsRequired();
            entity.Property(d => d.IsResolved).HasColumnName("is_resolved");
            entity.Property(d => d.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.ToTable("tickets");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id");
            entity.Property(t => t.ProtocolNumber).HasColumnName("protocol_number");
            entity.Property(t => t.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(t => t.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(t => t.ClientProvidedDescription).HasColumnName("client_provided_description")
                .HasMaxLength(4000);
            entity.Property(t => t.Description).HasColumnName("description").HasMaxLength(4000);
            entity.Property(t => t.ClientId).HasColumnName("client_id");
            entity.Property(t => t.AssigneeAnalystId).HasColumnName("assignee_analyst_id");
            entity.Property(t => t.DeviceId).HasColumnName("device_id");
            entity.Property(t => t.RequesterName).HasColumnName("requester_name").HasMaxLength(200);
            entity.Property(t => t.RequesterEmail).HasColumnName("requester_email").HasMaxLength(200);
            entity.Property(t => t.RequesterPhone).HasColumnName("requester_phone").HasMaxLength(50);
            entity.Property(t => t.RequesterDepartment).HasColumnName("requester_department").HasMaxLength(120);
            entity.Property(t => t.RequesterRole).HasColumnName("requester_role").HasMaxLength(120);
            entity.Property(t => t.RequesterEmployeeId).HasColumnName("requester_employee_id");
            entity.Property(t => t.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(t => t.Priority).HasColumnName("priority").HasMaxLength(30).IsRequired();
            entity.Property(t => t.CreatedAt).HasColumnName("created_at");
            entity.Property(t => t.UpdatedAt).HasColumnName("updated_at");
            entity.Property(t => t.FirstResponseAt).HasColumnName("first_response_at");
            entity.Property(t => t.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(t => t.SlaFirstResponseDueAt).HasColumnName("sla_first_response_due_at");
            entity.Property(t => t.SlaResolutionDueAt).HasColumnName("sla_resolution_due_at");
            entity.Property(t => t.SlaFirstResponseAlertSentAt).HasColumnName("sla_first_response_alert_sent_at");
            entity.Property(t => t.SlaResolutionAlertSentAt).HasColumnName("sla_resolution_alert_sent_at");
            entity.HasOne(t => t.Client)
                .WithMany()
                .HasForeignKey(t => t.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.AssigneeAnalyst)
                .WithMany()
                .HasForeignKey(t => t.AssigneeAnalystId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Device>()
                .WithMany()
                .HasForeignKey(t => t.DeviceId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(t => new { t.TenantId, t.Status });
            entity.HasIndex(t => t.ClientId);
            entity.HasIndex(t => t.AssigneeAnalystId);
            entity.HasIndex(t => t.DeviceId);
            entity.HasIndex(t => new { t.TenantId, t.UpdatedAt });
            entity.HasIndex(t => new { t.TenantId, t.ProtocolNumber }).IsUnique();
            entity.HasIndex(t => t.RequesterEmployeeId);
        });

        modelBuilder.Entity<TicketComment>(entity =>
        {
            entity.ToTable("ticket_comments");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).HasColumnName("id");
            entity.Property(c => c.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(c => c.TicketId).HasColumnName("ticket_id");
            entity.Property(c => c.Body).HasColumnName("body").HasMaxLength(4000).IsRequired();
            entity.Property(c => c.IsInternalOnly).HasColumnName("is_internal_only");
            entity.Property(c => c.AuthorAnalystId).HasColumnName("author_analyst_id");
            entity.Property(c => c.AuthorName).HasColumnName("author_name").HasMaxLength(200).IsRequired();
            entity.Property(c => c.IsFromClient).HasColumnName("is_from_client");
            entity.Property(c => c.CreatedAt).HasColumnName("created_at");
            entity.HasOne(c => c.Ticket)
                .WithMany()
                .HasForeignKey(c => c.TicketId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(c => c.TicketId);
            entity.HasOne(c => c.AuthorAnalyst)
                .WithMany()
                .HasForeignKey(c => c.AuthorAnalystId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Client>(entity =>
        {
            entity.ToTable("clients");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).HasColumnName("id");
            entity.Property(c => c.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(c => c.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(c => c.Email).HasColumnName("email").HasMaxLength(200);
            entity.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(50);
            entity.Property(c => c.PublicCode).HasColumnName("public_code").HasMaxLength(20);
            entity.Property(c => c.CreatedAt).HasColumnName("created_at");
            entity.Property(c => c.UpdatedAt).HasColumnName("updated_at");
            // Codigo publico resolve o tenant no portal/agente: unico global.
            entity.HasIndex(c => c.PublicCode)
                .IsUnique()
                .HasFilter("public_code IS NOT NULL");
        });

        modelBuilder.Entity<ClientEmployee>(entity =>
        {
            entity.ToTable("client_employees");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(e => e.ClientId).HasColumnName("client_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(e => e.Department).HasColumnName("department").HasMaxLength(120);
            entity.Property(e => e.Role).HasColumnName("role").HasMaxLength(120);
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(200);
            entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(50);
            entity.Property(e => e.IsPrimary).HasColumnName("is_primary");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne(e => e.Client)
                .WithMany()
                .HasForeignKey(e => e.ClientId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.ClientId, e.Name });
            entity.HasIndex(e => new { e.ClientId, e.Email });
        });

        modelBuilder.Entity<Analyst>(entity =>
        {
            entity.ToTable("analysts");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasColumnName("id");
            entity.Property(a => a.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(a => a.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(a => a.Email).HasColumnName("email").HasMaxLength(200).IsRequired();
            entity.Property(a => a.Phone).HasColumnName("phone").HasMaxLength(50);
            entity.Property(a => a.AvatarDataUrl).HasColumnName("avatar_data_url");
            entity.Property(a => a.PasswordHash).HasColumnName("password_hash").HasMaxLength(200).IsRequired();
            entity.Property(a => a.MustChangePassword).HasColumnName("must_change_password");
            entity.Property(a => a.IsMaster).HasColumnName("is_master");
            entity.Property(a => a.Role).HasColumnName("role").HasMaxLength(30).IsRequired().HasDefaultValue(AnalystRoles.Analista);
            entity.Property(a => a.LastLoginAt).HasColumnName("last_login_at");
            entity.Property(a => a.TokenVersion).HasColumnName("token_version");
            entity.Property(a => a.FailedLoginCount).HasColumnName("failed_login_count");
            entity.Property(a => a.LockedUntil).HasColumnName("locked_until");
            entity.Property(a => a.CreatedAt).HasColumnName("created_at");
            entity.Property(a => a.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(a => new { a.TenantId, a.Email }).IsUnique();
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.ToTable("teams");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id");
            entity.Property(t => t.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(t => t.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(t => t.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(t => new { t.TenantId, t.Name }).IsUnique();
        });

        modelBuilder.Entity<AnalystTeam>(entity =>
        {
            entity.ToTable("analyst_teams");
            entity.HasKey(x => new { x.AnalystId, x.TeamId });
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired().HasDefaultValue(Tenant.DefaultId);
            entity.Property(x => x.AnalystId).HasColumnName("analyst_id");
            entity.Property(x => x.TeamId).HasColumnName("team_id");
            entity.HasOne(x => x.Analyst)
                .WithMany(a => a.AnalystTeams)
                .HasForeignKey(x => x.AnalystId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Team)
                .WithMany(t => t.AnalystTeams)
                .HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.ToTable("password_reset_tokens");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired().HasDefaultValue(Tenant.DefaultId);
            entity.Property(x => x.AnalystId).HasColumnName("analyst_id");
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => x.AnalystId);
            entity.HasOne(x => x.Analyst)
                .WithMany()
                .HasForeignKey(x => x.AnalystId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("tenants");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id").HasMaxLength(100);
            entity.Property(t => t.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(t => t.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(t => t.Plan).HasColumnName("plan").HasMaxLength(50).IsRequired();
            entity.Property(t => t.TrialEndsAt).HasColumnName("trial_ends_at");
            entity.Property(t => t.EmailVerifiedAt).HasColumnName("email_verified_at");
            entity.Property(t => t.TermsAcceptedAt).HasColumnName("terms_accepted_at");
            entity.Property(t => t.TermsAcceptedIp).HasColumnName("terms_accepted_ip").HasMaxLength(64);
            entity.Property(t => t.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(100).IsRequired();
            entity.Property(t => t.BusinessStartHour).HasColumnName("business_start_hour");
            entity.Property(t => t.BusinessEndHour).HasColumnName("business_end_hour");
            entity.Property(t => t.BusinessDays).HasColumnName("business_days").HasMaxLength(30).IsRequired();
            entity.Property(t => t.NextTicketProtocol).HasColumnName("next_ticket_protocol").HasDefaultValue(1L);
            entity.Property(t => t.CreatedAt).HasColumnName("created_at");
            entity.Property(t => t.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<SlaPolicy>(entity =>
        {
            entity.ToTable("sla_policies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Priority).HasColumnName("priority").HasMaxLength(30).IsRequired();
            entity.Property(x => x.FirstResponseMinutes).HasColumnName("first_response_minutes");
            entity.Property(x => x.ResolutionMinutes).HasColumnName("resolution_minutes");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.TenantId, x.Priority }).IsUnique();
        });

        modelBuilder.Entity<TicketEvent>(entity =>
        {
            entity.ToTable("ticket_events");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.TicketId).HasColumnName("ticket_id");
            entity.Property(x => x.Type).HasColumnName("type").HasMaxLength(50).IsRequired();
            entity.Property(x => x.ActorName).HasColumnName("actor_name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.ActorAnalystId).HasColumnName("actor_analyst_id");
            entity.Property(x => x.ActorType).HasColumnName("actor_type").HasMaxLength(20).IsRequired().HasDefaultValue("analyst");
            entity.Property(x => x.Details).HasColumnName("details").HasMaxLength(500);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TicketId, x.CreatedAt });
            entity.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ServiceApiKey>(entity =>
        {
            entity.ToTable("service_api_keys");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Prefix).HasColumnName("prefix").HasMaxLength(30).IsRequired();
            entity.Property(x => x.KeyHash).HasColumnName("key_hash").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Scopes).HasColumnName("scopes").HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedByAnalystId).HasColumnName("created_by_analyst_id");
            entity.Property(x => x.LastUsedAt).HasColumnName("last_used_at");
            entity.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => x.KeyHash).IsUnique();
        });

        modelBuilder.Entity<RequesterAccessToken>(entity =>
        {
            entity.ToTable("requester_access_tokens");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ClientId).HasColumnName("client_id");
            entity.Property(x => x.Email).HasColumnName("email").HasMaxLength(200).IsRequired();
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => x.TokenHash);
            entity.HasIndex(x => new { x.ClientId, x.Email });
        });

        modelBuilder.Entity<AdminAuditLog>(entity =>
        {
            entity.ToTable("admin_audit_logs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ActorType).HasColumnName("actor_type").HasMaxLength(20).IsRequired();
            entity.Property(x => x.ActorId).HasColumnName("actor_id");
            entity.Property(x => x.ActorName).HasColumnName("actor_name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            entity.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(50);
            entity.Property(x => x.TargetId).HasColumnName("target_id").HasMaxLength(100);
            entity.Property(x => x.Details).HasColumnName("details").HasMaxLength(500);
            entity.Property(x => x.IpAddress).HasColumnName("ip_address").HasMaxLength(64);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.CreatedAt });
        });

        modelBuilder.Entity<EmailOutbox>(entity =>
        {
            entity.ToTable("email_outbox");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.To).HasColumnName("to_email").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(300).IsRequired();
            entity.Property(x => x.Body).HasColumnName("body").HasMaxLength(10000).IsRequired();
            entity.Property(x => x.ReplyTo).HasColumnName("reply_to").HasMaxLength(320);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            entity.Property(x => x.Attempts).HasColumnName("attempts");
            entity.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.Property(x => x.SentAt).HasColumnName("sent_at");
            entity.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(500);
            entity.Property(x => x.DedupeKey).HasColumnName("dedupe_key").HasMaxLength(200);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
            entity.HasIndex(x => x.DedupeKey).IsUnique().HasFilter("dedupe_key IS NOT NULL");
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("idempotency_records");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Scope).HasColumnName("scope").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Key).HasColumnName("key").HasMaxLength(200).IsRequired();
            entity.Property(x => x.RequestHash).HasColumnName("request_hash").HasMaxLength(64).IsRequired();
            entity.Property(x => x.ResourceId).HasColumnName("resource_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.Scope, x.Key }).IsUnique();
        });

        modelBuilder.Entity<EmailVerificationToken>(entity =>
        {
            entity.ToTable("email_verification_tokens");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.AnalystId).HasColumnName("analyst_id");
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => x.TokenHash);
        });

        modelBuilder.Entity<TicketEmailReplyToken>(entity =>
        {
            entity.ToTable("ticket_email_reply_tokens");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.TicketId).HasColumnName("ticket_id");
            entity.Property(x => x.RequesterEmail).HasColumnName("requester_email").HasMaxLength(200).IsRequired();
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(100).IsRequired();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.TicketId, x.RequesterEmail });
            entity.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailInbound>(entity =>
        {
            entity.ToTable("email_inbound");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(x => x.MessageId).HasColumnName("message_id").HasMaxLength(300).IsRequired();
            entity.Property(x => x.TicketId).HasColumnName("ticket_id");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(200);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => x.MessageId).IsUnique();
        });

        // Concorrência otimista no Postgres (xmin); Sqlite de teste não tem.
        if (Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            modelBuilder.Entity<Ticket>().Property<uint>("xmin").IsRowVersion();
            modelBuilder.Entity<Client>().Property<uint>("xmin").IsRowVersion();
            modelBuilder.Entity<Device>().Property<uint>("xmin").IsRowVersion();
            modelBuilder.Entity<Analyst>().Property<uint>("xmin").IsRowVersion();
        }

        // Isolamento multi-tenant (Fase 1): filtro global em tudo que tem tenant.
        modelBuilder.Entity<Device>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<DeviceAlert>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Ticket>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<TicketComment>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<TicketEvent>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Client>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ClientEmployee>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Analyst>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Team>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AnalystTeam>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<PasswordResetToken>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<SlaPolicy>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ServiceApiKey>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<RequesterAccessToken>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<DevicePortalToken>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AdminAuditLog>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<EmailVerificationToken>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<TicketEmailReplyToken>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<EmailInbound>().HasQueryFilter(e => TenantBypass || e.TenantId == CurrentTenantId);
        // EmailOutbox/IdempotencyRecord: sem filtro (worker/escopo próprio), nunca expostos por API.
    }
}
