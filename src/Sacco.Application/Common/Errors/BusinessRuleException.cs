namespace Sacco.Application.Common.Errors;

/// <summary>A business rule refused the request: 422 with the rule's code.</summary>
public sealed class BusinessRuleException : AppException
{
    /// <summary>Creates the exception.</summary>
    public BusinessRuleException(string code, string title)
        : base(code, title, 422)
    {
    }

    /// <summary>Not for use; analyzers require it.</summary>
    public BusinessRuleException()
        : base("BUSINESS_RULE", "A business rule was broken", 422)
    {
    }

    /// <summary>Not for use; analyzers require it.</summary>
    public BusinessRuleException(string message)
        : base("BUSINESS_RULE", message, 422)
    {
    }

    /// <summary>A 422 caused by another exception; <paramref name="message"/> stays out of the response.</summary>
    public BusinessRuleException(string message, Exception innerException)
        : base("BUSINESS_RULE", "A business rule was broken", 422, message, innerException)
    {
    }
}
