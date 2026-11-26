namespace Messenger.Application.Auth.Dtos;

/// <summary>Nur für native Clients: Web nutzt den HttpOnly-Cookie (ADR-001).</summary>
public sealed record RefreshRequest(string? RefreshToken);
