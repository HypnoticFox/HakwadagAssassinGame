using System.Net;

namespace HakwadagAssassinGame.Infrastructure.Services;

/// <summary>Describes a push-service response that rejected a delivery request.</summary>
public sealed class PushDeliveryException : Exception
{
    /// <summary>Initializes an exception for a rejected push request.</summary>
    public PushDeliveryException(
        HttpStatusCode statusCode,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    /// <summary>Gets the HTTP status returned by the push service.</summary>
    public HttpStatusCode StatusCode { get; }
}
