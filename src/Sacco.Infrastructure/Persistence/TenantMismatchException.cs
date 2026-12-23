namespace Sacco.Infrastructure.Persistence;

/// <summary>Raised when a change would cross tenants or run without one. Never caught to continue.</summary>
public sealed class TenantMismatchException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    public TenantMismatchException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    public TenantMismatchException()
        : base("The change does not belong to the current tenant.")
    {
    }

    /// <summary>Creates the exception.</summary>
    public TenantMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
