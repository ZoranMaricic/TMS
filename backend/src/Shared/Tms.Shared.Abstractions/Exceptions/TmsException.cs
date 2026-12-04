using Tms.Shared.Abstractions.Kernel;

namespace Tms.Shared.Abstractions.Exceptions;

/// <summary>
/// Base for business errors. Mapped to ProblemDetails: English <c>detail</c>, stable <see cref="Code"/> and
/// <see cref="Params"/> (for the UI translation), plus optional structured <see cref="Extensions"/>.
/// </summary>
public abstract class TmsException(string code, string message, int statusCode) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
    public Dictionary<string, string> Params { get; } = new();
    public IDictionary<string, object?> Extensions { get; } = new Dictionary<string, object?>();

    /// <summary>Adds a translation parameter.</summary>
    public TmsException P(string key, object? value)
    {
        if (value is not null) Params[key] = MessageDto.Format(value);
        return this;
    }

    /// <summary>Adds a structured extension member (e.g. a list of problems).</summary>
    public TmsException With(string key, object? value) { Extensions[key] = value; return this; }
}

/// <summary>422: request is well-formed but violates a business rule.</summary>
public class ValidationException(string code, string message) : TmsException(code, message, 422)
{
    public IDictionary<string, string[]> Errors { get; } = new Dictionary<string, string[]>();
}

/// <summary>409: state conflict (concurrency, overlapping reservation, already issued...).</summary>
public class ConflictException(string code, string message) : TmsException(code, message, 409);

/// <summary>404. <paramref name="entity"/> is an English entity code such as "order" or "trip".</summary>
public class NotFoundException : TmsException
{
    public NotFoundException(string entity, object id) : base("not_found", $"{entity} '{id}' was not found.", 404)
    {
        P("entity", entity);
        P("id", id.ToString());
    }
}

public class ForbiddenException(string code, string message) : TmsException(code, message, 403);
