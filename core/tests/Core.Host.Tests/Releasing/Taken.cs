using System.Net;

namespace Core.Host.Tests.Releasing;

/// <summary>What answered the taking of a file, with its bytes as they arrived.</summary>
internal sealed record Taken(HttpStatusCode Status, byte[] Body, string? Type, string? Disposition, string? Cache);
