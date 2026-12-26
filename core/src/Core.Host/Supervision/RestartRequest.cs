namespace Core.Host.Supervision;

/// <summary>A request to restart the language service: who asked, an opaque reference that ties the request to its outcome in the log, and the number of the attempt when the core asks.</summary>
internal sealed record RestartRequest(RestartRequester Requester, Guid Reference, int? Attempt = null);
