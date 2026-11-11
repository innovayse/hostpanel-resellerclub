using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Converts a DNS record between the host's shape and ResellerClub's, in both directions and in the one place.
/// </summary>
internal static class ResellerClubDnsMapper
{
    /// <summary>
    /// The HTTP status reported when an answer row is unusable; the answer itself was an ordinary success.
    /// </summary>
    private const int AnswerStatus = 200;

    /// <summary>Gets the record type's name as ResellerClub writes it in a search.</summary>
    /// <param name="type">A type the plugin supports.</param>
    /// <returns>The name, such as <c>AAAA</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The type is not one the plugin supports.</exception>
    public static string TypeName(RegistrarDnsRecordType type)
    {
        return type switch
        {
            RegistrarDnsRecordType.A => "A",
            RegistrarDnsRecordType.Aaaa => "AAAA",
            RegistrarDnsRecordType.Cname => "CNAME",
            RegistrarDnsRecordType.Mx => "MX",
            RegistrarDnsRecordType.Txt => "TXT",
            RegistrarDnsRecordType.Ns => "NS",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The record type is not supported."),
        };
    }

    /// <summary>Gets the word of a record type in the path of an add or a remove call.</summary>
    /// <param name="type">A type the plugin supports.</param>
    /// <returns>The word, such as <c>ipv6</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The type is not one the plugin supports.</exception>
    public static string PathWord(RegistrarDnsRecordType type)
    {
        return type switch
        {
            RegistrarDnsRecordType.A => "ipv4",
            RegistrarDnsRecordType.Aaaa => "ipv6",
            RegistrarDnsRecordType.Cname => "cname",
            RegistrarDnsRecordType.Mx => "mx",
            RegistrarDnsRecordType.Txt => "txt",
            RegistrarDnsRecordType.Ns => "ns",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The record type is not supported."),
        };
    }

    /// <summary>Writes the fields that find a record: the zone, the host and the value.</summary>
    /// <param name="domainName">The fully qualified domain name of the zone.</param>
    /// <param name="record">The record.</param>
    /// <returns>The fields.</returns>
    public static List<KeyValuePair<string, string>> ToFields(string domainName, RegistrarDnsRecord record)
    {
        return
        [
            new(ResellerClubFields.DomainName, domainName),
            new(ResellerClubFields.Host, ResellerClubDnsRecords.HostOf(record.Host)),
            new(ResellerClubFields.Value, record.Value.Trim()),
        ];
    }

    /// <summary>Reads one row of a record search.</summary>
    /// <param name="type">The type the search asked for.</param>
    /// <param name="row">The row.</param>
    /// <returns>The record, without an id.</returns>
    /// <exception cref="ResellerClubApiException">The row has no host or no value.</exception>
    public static RegistrarDnsRecord FromRow(RegistrarDnsRecordType type, ResellerClubJsonObject row)
    {
        var host = row.Text(ResellerClubFields.Host);
        var value = row.Text(ResellerClubFields.Value);
        if (string.IsNullOrWhiteSpace(value) || host is null)
        {
            throw new ResellerClubApiException(
                ResellerClubPaths.DnsSearchRecords,
                AnswerStatus,
                "a record row has no host or no value");
        }

        var ttl = 0;
        if (row.Number(ResellerClubFields.RecordTimeToLive) is { } seconds && seconds <= int.MaxValue)
        {
            ttl = (int)seconds;
        }

        int? priority = null;
        var priorityText = row.Text(ResellerClubFields.Priority);
        if (type == RegistrarDnsRecordType.Mx
            && int.TryParse(priorityText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            priority = parsed;
        }

        return new RegistrarDnsRecord(null, type, ResellerClubDnsRecords.HostOf(host), value.Trim(), ttl, priority);
    }
}
