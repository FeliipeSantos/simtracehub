namespace SimTraceHub.Application.Common;

/// <summary>Base for expected application errors. Mapped to RFC 7807 problem details by the API.</summary>
public abstract class AppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class NotFoundException(string resource)
    : AppException("not_found", $"{resource} was not found.");

public sealed class ConflictException(string code, string message) : AppException(code, message);

public sealed class UnauthorizedException(string code = "unauthorized", string message = "Authentication failed.")
    : AppException(code, message);

public sealed class ForbiddenException(string code, string message) : AppException(code, message);

public sealed class ValidationException(IDictionary<string, string[]> errors)
    : AppException("validation_failed", "One or more validation errors occurred.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;

    public static ValidationException Single(string field, string message) => new(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Collects field errors and throws a single <see cref="ValidationException"/>.</summary>
public sealed class Validator
{
    private readonly Dictionary<string, List<string>> _errors = new();

    public Validator Require(bool condition, string field, string message)
    {
        if (!condition)
        {
            if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
            list.Add(message);
        }
        return this;
    }

    public bool HasErrors => _errors.Count > 0;

    public void ThrowIfInvalid()
    {
        if (HasErrors) throw new ValidationException(_errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
    }
}
