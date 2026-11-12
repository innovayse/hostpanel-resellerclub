namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>One record in a zone of the fake registrar.</summary>
/// <param name="Type">The record type name as the registrar writes it, such as <c>A</c>.</param>
/// <param name="Host">The host name.</param>
/// <param name="Value">The value.</param>
/// <param name="Ttl">The time to live in seconds.</param>
/// <param name="Priority">The priority of an MX record, or <see langword="null"/>.</param>
internal sealed record FakeDnsRecord(string Type, string Host, string Value, int Ttl, int? Priority);
