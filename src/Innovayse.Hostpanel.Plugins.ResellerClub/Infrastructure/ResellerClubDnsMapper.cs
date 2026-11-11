using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Converts a DNS record between the host's shape and ResellerClub's, in both directions and in the one place.
/// </summary>
internal static class ResellerClubDnsMapper
{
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

    /// <summary>Gets the word of a record type in the path of an add, a change or a remove call.</summary>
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
        return [
            new(ResellerClubFields.DomainName, domainName),
            new(ResellerClubFields.Host, ResellerClubDnsRecords.HostOf(record.Host)),
            new(ResellerClubFields.Value, record.Value.Trim()),
        ];
    }

    /// <summary>Writes the fields that change a record in place.</summary>
    /// <param name="domainName">The fully qualified domain name of the zone.</param>
    /// <param name="held">The record as the zone holds it now.</param>
    /// <param name="wanted">The record with the value, the time to live and the priority that are wanted.</param>
    /// <returns>The fields.</returns>
    public static List<KeyValuePair<string, string>> ToUpdateFields(
        string domainName,
        RegistrarDnsRecord held,
        RegistrarDnsRecord wanted)
    {
        List<KeyValuePair<string, string>> fields = [
            new(ResellerClubFields.DomainName, domainName),
            new(ResellerClubFields.Host, ResellerClubDnsRecords.HostOf(held.Host)),
            new(ResellerClubFields.CurrentValue, held.Value.Trim()),
            new(ResellerClubFields.NewValue, wanted.Value.Trim()),
        ];
        AppendTiming(fields, wanted);
        return fields;
    }

    /// <summary>
    /// Adds the time to live and, for a mail record, the priority to the fields of a call. A time to live of zero is
    /// left out, which keeps the registrar's own.
    /// </summary>
    /// <param name="fields">The fields of an add or a change call.</param>
    /// <param name="record">The record with the wanted time to live and priority.</param>
    public static void AppendTiming(List<KeyValuePair<string, string>> fields, RegistrarDnsRecord record)
    {
        if (record.Ttl > 0)
        {
            fields.Add(new(ResellerClubFields.TimeToLive, record.Ttl.ToString(CultureInfo.InvariantCulture)));
        }

        if (record.Type == RegistrarDnsRecordType.Mx && record.Priority is { } priority)
        {
            fields.Add(new(ResellerClubFields.Priority, priority.ToString(CultureInfo.InvariantCulture)));
        }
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
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DnsSearchRecords,
                ResellerClubApiFault.InvalidRecordRow);
        }

        var ttl = 0;
        if (row.Number(ResellerClubFields.RecordTimeToLive) is { } seconds && seconds <= int.MaxValue)
        {
            ttl = (int)seconds;
        }

        int? priority = null;
        var priorityText = row.Text(ResellerClubFields.Priority);
        var isPriority = int.TryParse(priorityText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed);
        if (type == RegistrarDnsRecordType.Mx && isPriority)
        {
            priority = parsed;
        }

        return new RegistrarDnsRecord(null, type, ResellerClubDnsRecords.HostOf(host), value.Trim(), ttl, priority);
    }
}
