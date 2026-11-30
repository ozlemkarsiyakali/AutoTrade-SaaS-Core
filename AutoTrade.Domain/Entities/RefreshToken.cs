namespace AutoTrade.Domain.Entities;

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty; // düz token DB'ye yazılmaz
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }          // rotation zinciri

    public bool IsActive => RevokedAt == null && DateTime.UtcNow < ExpiresAt;
}