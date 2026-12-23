namespace Sacco.Application.Common.Errors;

/// <summary>The request is malformed or incomplete: 400 VALIDATION_FAILED with field errors (docs/13 §7).</summary>
public sealed class RequestValidationException : AppException
{
    /// <summary>Creates the exception from field → messages.</summary>
    public RequestValidationException(IDictionary<string, string[]> errors)
        : base("VALIDATION_FAILED", "The request is not valid", 400)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = new Dictionary<string, string[]>(errors, StringComparer.Ordinal);
    }

    /// <summary>Not for use; analyzers require it.</summary>
    public RequestValidationException()
        : this(new Dictionary<string, string[]>())
    {
    }

    /// <summary>Not for use; analyzers require it.</summary>
    public RequestValidationException(string message)
        : this(new Dictionary<string, string[]>())
    {
        _ = message;
    }

    /// <summary>A 400 caused by another exception; <paramref name="message"/> stays out of the response.</summary>
    public RequestValidationException(string message, Exception innerException)
        : base("VALIDATION_FAILED", "The request is not valid", 400, message, innerException)
    {
        Errors = new Dictionary<string, string[]>();
    }

    /// <summary>Field name (camelCase, as in the request) → messages.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
