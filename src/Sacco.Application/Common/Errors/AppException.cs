namespace Sacco.Application.Common.Errors;

/// <summary>
/// An expected failure with a stable machine code (docs/13 §7). The API turns it into ProblemDetails with the same
/// <see cref="Code"/>, <see cref="Title"/> and <see cref="Status"/>; it is logged at Information, never as an error.
/// </summary>
public class AppException : Exception
{
    /// <summary>Creates the exception.</summary>
    public AppException(string code, string title, int status)
        : base(title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Code = code;
        Title = title;
        Status = status;
    }

    /// <summary>
    /// For subclasses: a coded failure whose <paramref name="message"/> (for logs) differs from its client-facing
    /// <paramref name="title"/>, with the exception that caused it.
    /// </summary>
    protected AppException(string code, string title, int status, string? message, Exception? innerException)
        : base(message ?? title, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Code = code;
        Title = title;
        Status = status;
    }

    /// <summary>Creates the exception (serialization and analyzers); prefer the coded constructor.</summary>
    public AppException()
        : this("INTERNAL_ERROR", "An unexpected error occurred", 500)
    {
    }

    /// <summary>Creates the exception (analyzers); prefer the coded constructor.</summary>
    public AppException(string message)
        : this("INTERNAL_ERROR", message, 500)
    {
    }

    /// <summary>Creates the exception (analyzers); prefer the coded constructor.</summary>
    public AppException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "INTERNAL_ERROR";
        Title = message;
        Status = 500;
    }

    /// <summary>Stable machine code clients branch on, e.g. SAV_INSUFFICIENT_AVAILABLE_BALANCE.</summary>
    public string Code { get; }

    /// <summary>Short human title sent to the client (English in Phase 0; localized later). Never personal data.</summary>
    public string Title { get; }

    /// <summary>HTTP status, per docs/13 §7.</summary>
    public int Status { get; }
}
