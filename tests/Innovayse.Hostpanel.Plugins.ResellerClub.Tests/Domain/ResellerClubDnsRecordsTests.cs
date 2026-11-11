using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>The rules about the DNS records the plugin manages.</summary>
public sealed class ResellerClubDnsRecordsTests
{
    /// <summary>Builds a record.</summary>
    /// <param name="type">The type.</param>
    /// <param name="host">The host.</param>
    /// <param name="value">The value.</param>
    /// <param name="priority">The priority.</param>
    /// <returns>The record.</returns>
    private static RegistrarDnsRecord Record(
        RegistrarDnsRecordType type,
        string host,
        string value,
        int? priority = null)
    {
        return new RegistrarDnsRecord(null, type, host, value, 300, priority);
    }

    /// <summary>
    /// A service record, a record without a value and a mail record without a priority are not well formed.
    /// </summary>
    [Fact]
    public void IsWellFormed_RejectsWhatCannotBeSent()
    {
        Assert.True(ResellerClubDnsRecords.IsWellFormed(Record(RegistrarDnsRecordType.A, "@", "192.0.2.1")));
        Assert.False(
            ResellerClubDnsRecords.IsWellFormed(Record(RegistrarDnsRecordType.Srv, "_a._tcp", "x.example.test", 1)));
        Assert.False(ResellerClubDnsRecords.IsWellFormed(Record(RegistrarDnsRecordType.A, "@", " ")));
        Assert.False(ResellerClubDnsRecords.IsWellFormed(Record(RegistrarDnsRecordType.Mx, "@", "mail.example.test")));
        Assert.True(
            ResellerClubDnsRecords.IsWellFormed(Record(RegistrarDnsRecordType.Mx, "@", "mail.example.test", 0)));
    }

    /// <summary>The zone itself is written as the at sign, whatever the host was.</summary>
    [Fact]
    public void HostOf_WritesTheApexAsAtSign()
    {
        Assert.Equal("@", ResellerClubDnsRecords.HostOf(null));
        Assert.Equal("@", ResellerClubDnsRecords.HostOf(" "));
        Assert.Equal("www", ResellerClubDnsRecords.HostOf(" WWW "));
    }

    /// <summary>
    /// Records are the same by type, host and value; a name value ignores case and a trailing dot, a text value does
    /// not.
    /// </summary>
    [Fact]
    public void Same_ComparesTypeHostAndValue()
    {
        Assert.True(
            ResellerClubDnsRecords.Same(
                Record(RegistrarDnsRecordType.Cname, "WWW", "Example.Test."),
                Record(RegistrarDnsRecordType.Cname, "www", "example.test")));
        Assert.False(
            ResellerClubDnsRecords.Same(
                Record(RegistrarDnsRecordType.Txt, "@", "V=spf1"),
                Record(RegistrarDnsRecordType.Txt, "@", "v=spf1")));
        Assert.False(
            ResellerClubDnsRecords.Same(
                Record(RegistrarDnsRecordType.A, "@", "192.0.2.1"),
                Record(RegistrarDnsRecordType.Aaaa, "@", "192.0.2.1")));
    }
}
