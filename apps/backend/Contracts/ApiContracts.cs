namespace VisoHelp.Api.Contracts;

public record TicketListItemDto(
    Guid Id,
    string Title,
    string? Description,
    string Status,
    string Priority,
    Guid? ClientId,
    string? ClientName,
    Guid? AssigneeAnalystId,
    string? AssigneeName,
    Guid? DeviceId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? FirstResponseAt = null,
    DateTimeOffset? ResolvedAt = null,
    DateTimeOffset? SlaFirstResponseDueAt = null,
    DateTimeOffset? SlaResolutionDueAt = null,
    bool SlaBreached = false,
    bool SlaAtRisk = false,
    string? Protocol = null);

public record CreateTicketRequest(
    string Title,
    string? ClientMessage,
    string? InternalNotes,
    string Priority,
    Guid? ClientId,
    Guid? DeviceId,
    /// <summary>Alias aceito de InternalNotes (antes era descartado em silêncio).</summary>
    string? Description = null,
    string? RequesterName = null,
    string? RequesterEmail = null,
    string? RequesterPhone = null,
    string? RequesterDepartment = null,
    string? RequesterRole = null,
    Guid? RequesterEmployeeId = null,
    Guid? AssigneeAnalystId = null);

public record PatchTicketRequest(
    string? Status,
    string? Title,
    string? Description,
    bool? UpdateDescription,
    string? Priority,
    Guid? ClientId,
    Guid? DeviceId,
    Guid? AssigneeAnalystId,
    bool? UpdateAssignee,
    bool? ClearClientId = null,
    bool? ClearDeviceId = null);

public record DeviceListItemDto(
    Guid Id,
    Guid? ClientId,
    string ClientName,
    string Hostname,
    string IpAddress,
    string MacAddress,
    string Username,
    string OperatingSystem,
    bool IsOnline,
    int OpenAlertCount,
    int OpenTicketCount,
    DateTimeOffset LastSeenAt,
    long? TotalRamMb,
    int? TotalDiskGb,
    string? AntivirusSummary,
    string? CpuSummary,
    string? GpuSummary,
    DateTimeOffset? LastOsBootAt,
    int? CpuTempC,
    string? AgentVersion,
    int? FreeDiskGb = null,
    string? DiskSummary = null,
    string AdoptionStatus = "active",
    Guid? PossibleDuplicateOfDeviceId = null);

public record DeviceDetailDto(
    Guid Id,
    Guid? ClientId,
    string ClientName,
    string Hostname,
    string IpAddress,
    string MacAddress,
    string Username,
    string OperatingSystem,
    bool IsOnline,
    int OpenAlertCount,
    int OpenTicketCount,
    DateTimeOffset LastSeenAt,
    long? TotalRamMb,
    int? TotalDiskGb,
    string? AntivirusSummary,
    string? CpuSummary,
    string? GpuSummary,
    DateTimeOffset? LastOsBootAt,
    int? CpuTempC,
    string? AgentVersion,
    string? Notes,
    string AgentKey,
    DateTimeOffset CreatedAt,
    int? FreeDiskGb = null,
    string? DiskSummary = null,
    string AdoptionStatus = "active",
    Guid? PossibleDuplicateOfDeviceId = null);

public record PatchDeviceRequest(
    string? ClientName,
    string? Hostname,
    string? Username,
    string? Notes,
    Guid? ClientId,
    bool? ClearClientId);

public record AgentSyncRequest(
    string AgentKey,
    string Hostname,
    string Username,
    string OperatingSystem,
    string IpAddress,
    string? MacAddress,
    string? ClientName,
    string? ClientPublicCode,
    long? TotalRamMb,
    int? TotalDiskGb,
    string? AntivirusSummary,
    string? CpuSummary,
    string? GpuSummary,
    DateTimeOffset? LastOsBootAt,
    int? CpuTempC,
    string? AgentVersion = null,
    int? FreeDiskGb = null,
    string? DiskSummary = null);

/// <summary>Troca do link de uso único do agente por sessão do portal do dispositivo.</summary>
public record DevicePortalSessionRequest(string PublicCode, string DeviceToken);

/// <summary>Aprovação de adoção em quarentena; MergeIntoDeviceId = fundir no dispositivo existente.</summary>
public record ApproveAdoptionRequest(Guid? MergeIntoDeviceId = null);

public record PublicClientByCodeDto(Guid Id, string Name, string PublicCode);

public record PublicCreateTicketRequest(
    string PublicCode,
    string Title,
    string? ClientMessage,
    string? RequesterName,
    string? RequesterEmail,
    string? RequesterPhone,
    string? RequesterDepartment,
    string? RequesterRole,
    string? AgentKey,
    string? CaptchaToken = null,
    string? DeviceSession = null,
    Guid? RequesterEmployeeId = null);

/// <summary>Perfil do solicitante para pre-preencher o portal (atalho com agentKey).</summary>
public record PublicRequesterProfileDto(
    string Name,
    string Email,
    string? Phone,
    string? Department,
    string? Role);

/// <summary>Lista de chamados do portal publico (KEY + agentKey → dispositivo).</summary>
public record PublicMyTicketItemDto(
    Guid Id,
    string Title,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Protocol = null);

/// <summary>Funcionário do cliente p/ escolher no portal (PC compartilhado).</summary>
public record PublicEmployeeDto(
    Guid Id,
    string Name,
    string? Department,
    string? Role,
    string? Email);

public record PublicReopenTicketRequest(
    string PublicCode,
    string? AgentKey = null,
    string? RequesterToken = null,
    string? DeviceSession = null);

public record PublicTicketCommentForClientDto(
    Guid Id,
    string Body,
    bool IsFromClient,
    string AuthorName,
    DateTimeOffset CreatedAt);

public record PublicTicketDetailForClientDto(
    Guid Id,
    string Title,
    string? ClientProvidedDescription,
    string Status,
    string Priority,
    string? RequesterName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PublicTicketCommentForClientDto> Comments,
    DateTimeOffset? SlaResolutionDueAt = null,
    string? AssigneeName = null,
    string? Protocol = null);

/// <summary>Comentario publico: use <see cref="AgentKey"/> (atalho do agente) ou <see cref="RequesterEmail"/> (legado).</summary>
public record PublicTicketCommentCreateRequest(
    string PublicCode,
    string Body,
    string? AgentKey,
    string? RequesterEmail,
    string? RequesterToken = null,
    string? DeviceSession = null);

public record ClientListItemDto(
    Guid Id,
    string Name,
    string PublicCode,
    string? Email,
    string? Phone,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record ClientDetailDto(
    Guid Id,
    string Name,
    string PublicCode,
    string? Email,
    string? Phone,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<TicketListItemDto> Tickets,
    IReadOnlyList<ClientEmployeeDto> Employees);

public record CreateClientRequest(string Name, string? Email, string? Phone);

public record PatchClientRequest(string? Name, string? Email, string? Phone);

public record ClientEmployeeDto(
    Guid Id,
    string Name,
    string? Department,
    string? Role,
    string? Email,
    string? Phone,
    bool IsPrimary,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record CreateClientEmployeeRequest(
    string Name,
    string? Department,
    string? Role,
    string? Email,
    string? Phone,
    bool? IsPrimary);

public record PatchClientEmployeeRequest(
    string? Name,
    string? Department,
    string? Role,
    string? Email,
    string? Phone,
    bool? IsPrimary);

public record AnalystListItemDto(
    Guid Id,
    string Name,
    string Email,
    string? Phone,
    bool IsMaster,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Role = "Analista");

public record CreateAnalystRequest(string Name, string Email, string Password, bool? MustChangePasswordOnNextLogin, string? Phone, string? Role = null);

public record PatchAnalystRequest(string? Name, string? Email, string? Password, bool? MustChangePassword, string? Phone, string? Role = null);

public record LoginRequest(string Email, string Password, string? TenantSlug = null);

public record MeAnalystDto(
    Guid Id,
    string Name,
    string Email,
    string? Phone,
    string? AvatarDataUrl,
    bool IsMaster,
    bool MustChangePassword,
    IReadOnlyList<string> Groups,
    string TenantId = "default",
    string Role = "Analista");

public record TenantDto(
    string Id,
    string Name,
    string Status,
    string Plan,
    DateTimeOffset? TrialEndsAt);

public record LoginResponse(string AccessToken, int ExpiresIn, MeAnalystDto Analyst, TenantDto? Tenant = null);

public record ProfileResponse(
    Guid Id,
    string Name,
    string Email,
    string? Phone,
    string? AvatarDataUrl,
    bool IsMaster,
    bool MustChangePassword,
    IReadOnlyList<string> Groups,
    string TenantId = "default",
    string Role = "Analista");

public record PatchProfileRequest(string? Name, string? Phone, string? AvatarDataUrl);

public record ForgotPasswordRequest(string Email, string? TenantSlug = null);

public record ResetPasswordRequest(string Email, string Token, string NewPassword, string? TenantSlug = null);

public record TicketCommentItemDto(
    Guid Id,
    string Body,
    bool IsInternalOnly,
    string AuthorName,
    bool IsFromClient,
    Guid? AuthorAnalystId,
    DateTimeOffset CreatedAt);

public record TicketDetailDto(
    Guid Id,
    string Title,
    string? ClientProvidedDescription,
    string? Description,
    string Status,
    string Priority,
    Guid? ClientId,
    string? ClientName,
    Guid? AssigneeAnalystId,
    string? AssigneeName,
    Guid? DeviceId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<TicketCommentItemDto> Comments,
    string? RequesterName = null,
    string? RequesterEmail = null,
    string? RequesterPhone = null,
    string? RequesterDepartment = null,
    string? RequesterRole = null,
    DeviceSummaryDto? Device = null,
    DateTimeOffset? FirstResponseAt = null,
    DateTimeOffset? ResolvedAt = null,
    DateTimeOffset? SlaFirstResponseDueAt = null,
    DateTimeOffset? SlaResolutionDueAt = null,
    bool SlaBreached = false,
    bool SlaAtRisk = false,
    IReadOnlyList<TicketEventDto>? Events = null,
    string? Protocol = null,
    Guid? RequesterEmployeeId = null);

public record DeviceSummaryDto(
    Guid Id,
    string Hostname,
    string Username,
    string OperatingSystem,
    bool IsOnline,
    DateTimeOffset LastSeenAt);

public record TicketEventDto(
    Guid Id,
    string Type,
    string ActorName,
    string? Details,
    DateTimeOffset CreatedAt);

public record CreateTicketCommentRequest(string Body, bool IsInternalOnly);


/// <summary>Cadastro self-service: cria tenant (trial 7 dias) + admin e ja entra.</summary>
public record SignupRequest(
    string CompanyName,
    string AdminName,
    string Email,
    string Password,
    string? Slug = null,
    bool? AcceptTerms = null,
    string? CaptchaToken = null);

public record VerifyEmailRequest(string Email, string Token, string? TenantSlug = null);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Pede o token do solicitante por e-mail (portal sem e-mail digitado como senha).</summary>
public record RequesterAccessRequest(string PublicCode, string Email);

public record CreateServiceKeyRequest(string Name, string? Scopes = null, DateTimeOffset? ExpiresAt = null);

public record ServiceKeyDto(
    Guid Id,
    string Name,
    string Prefix,
    string Scopes,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt = null);

public record PatchTenantRequest(
    string? Name,
    string? TimeZoneId,
    int? BusinessStartHour,
    int? BusinessEndHour,
    string? BusinessDays);

public record SlaPolicyDto(string Priority, int FirstResponseMinutes, int ResolutionMinutes);

public record UpdateSlaPoliciesRequest(IReadOnlyList<SlaPolicyDto> Policies);

public record AnalystRankingItemDto(
    Guid AnalystId,
    string AnalystName,
    int ResolvedCount,
    double? AvgResolutionMinutes,
    double? SlaCompliancePercent,
    int FirstResponseCount = 0);

public record AnalystRankingDto(
    string Period,
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlyList<AnalystRankingItemDto> Items);

/// <summary>
/// E-mail de entrada entregue por um receptor (webhook assinado): o corpo já
/// vem extraído em texto; o token de resposta vai no endereço de destino.
/// </summary>
public record InboundEmailRequest(
    string? MessageId,
    string? From,
    string? To,
    string? Subject,
    string? TextBody,
    string? AutoSubmitted = null,
    string? Precedence = null);
