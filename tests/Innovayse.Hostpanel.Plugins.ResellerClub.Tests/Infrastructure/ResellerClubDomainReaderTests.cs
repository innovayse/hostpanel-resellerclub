using System.Text.Json;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>The one place the answer of a details call is read into a domain order.</summary>
public sealed class ResellerClubDomainReaderTests
{
    /// <summary>The expiry of the sample answer, as seconds since the Unix epoch.</summary>
    private const long ExpirySeconds = 1893456000;

    /// <summary>A details answer for order 123 with every member the plugin reads.</summary>
    private const string FullAnswer = """
        {"orderid":"123","domainname":" Example.Test ","currentstatus":"Active","endtime":"1893456000",
         "recurring":"true","isprivacyprotected":"false","orderstatus":["transferlock"],"customerid":" 77 ",
         "domsecret":"SYNTH-CODE","ns1":"ns1.example.test","ns2":" ns2.example.test ",
         "registrantcontact":{"name":"Ada Sample","company":"Not Applicable","emailaddr":"owner@example.test",
         "address1":"1 Example Street","city":"Example City","state":"Example State","country":"US",
         "zip":"00000","telnocc":"1","telno":"5550100"}}
        """;

    /// <summary>Reads a JSON text into the view.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The view of its root.</returns>
    private static ResellerClubJsonObject Answer(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new ResellerClubJsonObject(document.RootElement.Clone());
    }

    /// <summary>Every member the plugin reads comes out in the domain order.</summary>
    [Fact]
    public void Read_FullAnswer_FillsTheDomainOrder()
    {
        var domain = ResellerClubDomainReader.Read(Answer(FullAnswer), "123");

        Assert.Equal("123", domain.OrderId);
        Assert.Equal("example.test", domain.Name);
        Assert.Equal(ResellerClubDomainStatus.Active, domain.Status);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(ExpirySeconds), domain.ExpiresAt);
        Assert.True(domain.AutoRenew);
        Assert.False(domain.WhoisPrivacy);
        Assert.True(domain.RegistrarLock);
        Assert.Equal(new[] { "ns1.example.test", "ns2.example.test" }, domain.Nameservers);
        Assert.Equal("77", domain.CustomerId);
        Assert.Equal(new RegistrarEppCode("SYNTH-CODE"), domain.EppCode);
        Assert.Equal(FakeResellerClub.SampleContact(), domain.Registrant);
    }

    /// <summary>A member the answer leaves out reads as not reported, never as a guess.</summary>
    [Fact]
    public void Read_AnswerWithOnlyTheRequiredMembers_ReportsTheRestAsUnknown()
    {
        var domain = ResellerClubDomainReader.Read(
            Answer("""{"orderid":"5","domainname":"a.test","currentstatus":"InActive"}"""),
            "5");

        Assert.Equal(ResellerClubDomainStatus.Pending, domain.Status);
        Assert.Null(domain.ExpiresAt);
        Assert.Null(domain.AutoRenew);
        Assert.Null(domain.WhoisPrivacy);
        Assert.Null(domain.RegistrarLock);
        Assert.Empty(domain.Nameservers);
        Assert.Null(domain.CustomerId);
        Assert.Null(domain.EppCode);
        Assert.Null(domain.Registrant);
    }

    /// <summary>An order list without the transfer lock entry reads as unlocked.</summary>
    [Fact]
    public void Read_OrderStatesWithoutTheTransferLock_ReadAsUnlocked()
    {
        var domain = ResellerClubDomainReader.Read(
            Answer("""{"orderid":"5","domainname":"a.test","currentstatus":"Active","orderstatus":["other"]}"""),
            "5");

        Assert.False(domain.RegistrarLock);
    }

    /// <summary>Every status the knowledge base lists is read, in any case.</summary>
    [Fact]
    public void Read_EveryDocumentedStatus_IsRead()
    {
        var statuses = new Dictionary<string, ResellerClubDomainStatus>
        {
            ["active"] = ResellerClubDomainStatus.Active,
            ["INACTIVE"] = ResellerClubDomainStatus.Pending,
            ["Suspended"] = ResellerClubDomainStatus.Suspended,
            ["Pending Delete Restorable"] = ResellerClubDomainStatus.PendingDeleteRestorable,
            ["Deleted"] = ResellerClubDomainStatus.Deleted,
            ["Archived"] = ResellerClubDomainStatus.Archived,
        };

        foreach (var (text, expected) in statuses)
        {
            var domain = ResellerClubDomainReader.Read(
                Answer($$"""{"orderid":"5","domainname":"a.test","currentstatus":"{{text}}"}"""),
                "5");

            Assert.Equal(expected, domain.Status);
        }
    }

    /// <summary>An answer about another order than the one asked for is refused.</summary>
    [Fact]
    public void Read_AnswerAboutAnotherOrder_ThrowsWrongOrder()
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(Answer(FullAnswer), "999"));

        Assert.Equal(ResellerClubApiFault.WrongOrder, failure.Fault);
    }

    /// <summary>An answer with no domain name is refused.</summary>
    [Fact]
    public void Read_AnswerWithoutADomainName_ThrowsMissingDomainName()
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(Answer("""{"orderid":"5","currentstatus":"Active"}"""), "5"));

        Assert.Equal(ResellerClubApiFault.MissingDomainName, failure.Fault);
    }

    /// <summary>A status the knowledge base does not list, or none at all, is refused.</summary>
    [Fact]
    public void Read_UnknownOrMissingStatus_ThrowsUnknownOrderStatus()
    {
        var unknown = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(
                Answer("""{"orderid":"5","domainname":"a.test","currentstatus":"Frozen"}"""),
                "5"));
        var missing = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(Answer("""{"orderid":"5","domainname":"a.test"}"""), "5"));

        Assert.Equal(ResellerClubApiFault.UnknownOrderStatus, unknown.Fault);
        Assert.Equal(ResellerClubApiFault.UnknownOrderStatus, missing.Fault);
    }

    /// <summary>An expiry that is not a moment, or lies beyond the year 9999, is refused.</summary>
    [Fact]
    public void Read_ExpiryThatIsNotAMoment_ThrowsInvalidExpiry()
    {
        var text = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(
                Answer("""{"orderid":"5","domainname":"a.test","currentstatus":"Active","endtime":"soon"}"""),
                "5"));
        var huge = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubDomainReader.Read(
                Answer("""{"orderid":"5","domainname":"a.test","currentstatus":"Active","endtime":"999999999999"}"""),
                "5"));

        Assert.Equal(ResellerClubApiFault.InvalidExpiry, text.Fault);
        Assert.Equal(ResellerClubApiFault.InvalidExpiry, huge.Fault);
    }

    /// <summary>The nameservers are read in order until one is missing, and a gap ends the list.</summary>
    [Fact]
    public void ReadNameservers_ListWithAGap_StopsAtTheGap()
    {
        var servers = ResellerClubDomainReader.ReadNameservers(
            Answer("""{"ns1":"a.example.test","ns2":" ","ns3":"c.example.test"}"""));

        Assert.Equal(new[] { "a.example.test" }, servers);
    }

    /// <summary>At most thirteen nameservers are read, which is the most a domain can have.</summary>
    [Fact]
    public void ReadNameservers_MoreThanThirteen_ReadsThirteen()
    {
        var members = string.Join(',', Enumerable.Range(1, 15).Select(index => $"\"ns{index}\":\"n{index}.example.test\""));

        var servers = ResellerClubDomainReader.ReadNameservers(Answer("{" + members + "}"));

        Assert.Equal(13, servers.Count);
    }
}
