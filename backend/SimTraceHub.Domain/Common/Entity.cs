namespace SimTraceHub.Domain.Common;

/// <summary>Base entity with a time-ordered UUID (v7) primary key, which keeps B-tree indexes compact.</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
}

/// <summary>Entity with audit timestamps (always UTC). Filled automatically on save.</summary>
public abstract class AuditableEntity : Entity
{
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Marks data that belongs to a single user. Every query must be scoped by <see cref="UserId"/>.</summary>
public interface IUserOwned
{
    Guid UserId { get; }
}

/// <summary>Violation of a business rule.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
