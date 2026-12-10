namespace Core.Tests.Integration.Hosts;

/// <summary>A row of the screen of the configuration: the value as its cell shows it, or the words of a value absent or hidden, and the origin in words.</summary>
internal sealed record ConfigurationRow(string Value, string Origin);
