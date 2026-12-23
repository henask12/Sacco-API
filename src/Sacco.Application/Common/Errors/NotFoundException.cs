namespace Sacco.Application.Common.Errors;

/// <summary>The resource does not exist for this caller — also used for other tenants' or members' resources (docs/13 §7): 404.</summary>
public sealed class NotFoundException : AppException
{
    /// <summary>Creates the exception with a specific code, or NOT_FOUND.</summary>
    public NotFoundException(string code = "NOT_FOUND")
        : base(code, "The resource was not found", 404)
    {
    }

    /// <summary>Not for use; analyzers require it.</summary>
    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
