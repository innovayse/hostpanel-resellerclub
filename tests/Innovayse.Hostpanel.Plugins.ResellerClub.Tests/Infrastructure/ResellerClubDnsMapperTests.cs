using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>The one place a DNS record is turned into ResellerClub's words and fields and read back from a row.</summary>
public sealed class ResellerClubDnsMapperTests
{
    /// <summary>A mail record the tests write.</summary>
    private static readonly RegistrarDnsRecord Mail = new(
        null,
        RegistrarDnsRecordType.Mx,
        "WWW",
        " mail.example.test ",
        300,
        10);

    /// <summary>Reads a JSON text into the view.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The view of its root.</returns>
    private static ResellerClubJsonObject Row(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new ResellerClubJsonObject(document.RootElement.Clone());
    }

    /// <summary>Every supported type has the name ResellerClub writes in a search and the word of a call path.</summary>
    [Fact]
    public void TypeNameAndPathWord_EverySupportedType_AreWrittenTheWayTheRegistrarDoes()
    {
        Assert.Equal("A", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.A));
        Assert.Equal("AAAA", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Aaaa));
        Assert.Equal("CNAME", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Cname));
        Assert.Equal("MX", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Mx));
        Assert.Equal("TXT", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Txt));
        Assert.Equal("NS", ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Ns));
        Assert.Equal("ipv4", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.A));
        Assert.Equal("ipv6", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Aaaa));
        Assert.Equal("cname", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Cname));
        Assert.Equal("mx", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Mx));
        Assert.Equal("txt", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Txt));
        Assert.Equal("ns", ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Ns));
    }

    /// <summary>A type the plugin does not support has no name and no path word.</summary>
    [Fact]
    public void TypeNameAndPathWord_ServiceType_AreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ResellerClubDnsMapper.TypeName(RegistrarDnsRecordType.Srv));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResellerClubDnsMapper.PathWord(RegistrarDnsRecordType.Srv));
    }

    /// <summary>The fields that find a record are the zone, the host in its one form, and the trimmed value.</summary>
    [Fact]
    public void ToFields_Record_NamesTheZoneTheHostAndTheValue()
    {
        var fields = ResellerClubDnsMapper.ToFields("example.test", Mail).ToDictionary(f => f.Key, f => f.Value);

        Assert.Equal("example.test", fields["domain-name"]);
        Assert.Equal("www", fields["host"]);
        Assert.Equal("mail.example.test", fields["value"]);
    }

    /// <summary>The zone itself is written as the apex host.</summary>
    [Fact]
    public void ToFields_RecordOfTheZoneItself_UsesTheApexHost()
    {
        var fields = ResellerClubDnsMapper.ToFields("example.test", Mail with { Host = " " })
            .ToDictionary(f => f.Key, f => f.Value);

        Assert.Equal("@", fields["host"]);
    }

    /// <summary>A change in place names the held value and the wanted one, with the wanted timing.</summary>
    [Fact]
    public void ToUpdateFields_HeldAndWanted_NamesBothValuesAndTheWantedTiming()
    {
        var held = Mail with { Value = "old.example.test", Ttl = 60, Priority = 5 };

        var fields = ResellerClubDnsMapper.ToUpdateFields("example.test", held, Mail)
            .ToDictionary(f => f.Key, f => f.Value);

        Assert.Equal("old.example.test", fields["current-value"]);
        Assert.Equal("mail.example.test", fields["new-value"]);
        Assert.Equal("300", fields["ttl"]);
        Assert.Equal("10", fields["priority"]);
    }

    /// <summary>A time to live of zero is left out so the registrar keeps its own, and only a mail record has a priority.</summary>
    [Fact]
    public void AppendTiming_ZeroTimeToLiveAndAnAddressRecord_AddsNothing()
    {
        var fields = new List<KeyValuePair<string, string>>();

        ResellerClubDnsMapper.AppendTiming(
            fields,
            new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "@", "192.0.2.1", 0, 10));

        Assert.Empty(fields);
    }

    /// <summary>A row of a search is read into a record with its host, value, time to live and mail priority.</summary>
    [Fact]
    public void FromRow_MailRow_IsReadWithItsTimingAndPriority()
    {
        var row = Row("""{"host":"WWW","value":" mail.example.test ","timetolive":"300","priority":"10"}""");

        var record = ResellerClubDnsMapper.FromRow(RegistrarDnsRecordType.Mx, row);

        Assert.Equal(new RegistrarDnsRecord(null, RegistrarDnsRecordType.Mx, "www", "mail.example.test", 300, 10), record);
    }

    /// <summary>Only a mail record has a priority, whatever else the row says, and a missing time to live is zero.</summary>
    [Fact]
    public void FromRow_AddressRowWithAPriority_HasNoPriority()
    {
        var row = Row("""{"host":"","value":"192.0.2.1","priority":"10"}""");

        var record = ResellerClubDnsMapper.FromRow(RegistrarDnsRecordType.A, row);

        Assert.Equal(new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "@", "192.0.2.1", 0, null), record);
    }

    /// <summary>A time to live that does not fit a whole number of the host reads as zero.</summary>
    [Fact]
    public void FromRow_TimeToLiveTooLarge_ReadsAsZero()
    {
        var row = Row("""{"host":"www","value":"192.0.2.1","timetolive":"99999999999"}""");

        Assert.Equal(0, ResellerClubDnsMapper.FromRow(RegistrarDnsRecordType.A, row).Ttl);
    }

    /// <summary>A row with no host or no value is an answer the plugin cannot use.</summary>
    [Fact]
    public void FromRow_RowWithoutAHostOrAValue_ThrowsInvalidRecordRow()
    {
        var noValue = Row("""{"host":"www","value":" "}""");
        var noHost = Row("""{"value":"192.0.2.1"}""");

        var first = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDnsMapper.FromRow(RegistrarDnsRecordType.A, noValue));
        var second = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDnsMapper.FromRow(RegistrarDnsRecordType.A, noHost));

        Assert.Equal(ResellerClubApiFault.InvalidRecordRow, first.Fault);
        Assert.Equal(ResellerClubApiFault.InvalidRecordRow, second.Fault);
    }
}
