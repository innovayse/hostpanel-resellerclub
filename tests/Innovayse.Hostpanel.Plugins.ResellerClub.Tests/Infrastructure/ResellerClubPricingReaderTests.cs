using System.Text.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>Reading the price list of ResellerClub into the host's per top level domain shape.</summary>
public sealed class ResellerClubPricingReaderTests
{
    /// <summary>The product list of the samples: two domain products and a hosting product.</summary>
    private const string Products =
        """{"domcno":{"tldlist":["com",".NET"]},"dotorg":{"tldlist":["org"]},"hosting":{"plans":5}}""";

    /// <summary>Reads JSON text as an answer of the registrar.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The view of the answer.</returns>
    private static ResellerClubJsonObject Answer(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new ResellerClubJsonObject(document.RootElement.Clone());
    }

    /// <summary>Lists prices by number of years, shortest period first.</summary>
    /// <param name="prices">The prices by number of years.</param>
    /// <returns>The pairs of years and price.</returns>
    private static (int Years, decimal Price)[] Listed(IReadOnlyDictionary<int, decimal> prices)
    {
        return prices.OrderBy(price => price.Key).Select(price => (price.Key, price.Value)).ToArray();
    }

    /// <summary>
    /// Every top level domain of a product gets the prices of that product, text prices and number prices alike, and a
    /// product that has no list of top level domains or no price is left out.
    /// </summary>
    [Fact]
    public void Read_GivesEveryTopLevelDomainTheProductsPrices()
    {
        const string costs = """
            {"domcno":{"addnewdomain":{"1":"9.50","2":19},"renewdomain":{"1":10.5},"addtransferdomain":{"1":"9"}},
            "hosting":{"plans":1}}
            """;

        var pricing = ResellerClubPricingReader.Read("USD", Answer(Products), Answer(costs));

        Assert.Equal(new[] { "com", "net" }, pricing.Select(entry => entry.Tld).ToArray());
        var com = pricing[0];
        Assert.Equal("USD", com.Currency);
        Assert.Equal(new[] { (1, 9.50m), (2, 19m) }, Listed(com.Register));
        Assert.Equal(new[] { (1, 10.5m) }, Listed(com.Renew));
        Assert.Equal(new[] { (1, 9m) }, Listed(com.Transfer));
        Assert.Equal(Listed(com.Register), Listed(pricing[1].Register));
    }

    /// <summary>An action the product has no price for is an empty list of periods, not a failure.</summary>
    [Fact]
    public void Read_ForAMissingAction_GivesNoPeriods()
    {
        const string costs = """{"dotorg":{"addnewdomain":{"1":"11.25"}}}""";

        var pricing = ResellerClubPricingReader.Read("USD", Answer(Products), Answer(costs));

        var org = Assert.Single(pricing);
        Assert.Equal("org", org.Tld);
        Assert.Empty(org.Renew);
        Assert.Empty(org.Transfer);
    }

    /// <summary>A period or a price that is not a number throws a fault of that kind.</summary>
    /// <param name="costs">The cost price answer.</param>
    [Theory]
    [InlineData("""{"dotorg":{"addnewdomain":{"one":"11.25"}}}""")]
    [InlineData("""{"dotorg":{"addnewdomain":{"1":"free"}}}""")]
    [InlineData("""{"dotorg":{"addnewdomain":{"1":{"nested":1}}}}""")]
    public void Read_ForAnUnreadablePrice_ThrowsAnInvalidPriceFault(string costs)
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubPricingReader.Read("USD", Answer(Products), Answer(costs)));

        Assert.Equal(ResellerClubApiFault.InvalidPrice, failure.Fault);
    }

    /// <summary>
    /// A product that has domain prices but lists no top level domains, or an empty list, cannot be priced without a
    /// guess, so it throws a fault of that kind.
    /// </summary>
    /// <param name="products">The product details answer.</param>
    [Theory]
    [InlineData("""{"domcno":{"name":"Domains"}}""")]
    [InlineData("""{"domcno":{"tldlist":[]}}""")]
    [InlineData("""{"domcno":{"tldlist":"com"}}""")]
    public void Read_ForAPricedProductWithoutTopLevelDomains_ThrowsAMissingTldListFault(string products)
    {
        const string costs = """{"domcno":{"addnewdomain":{"1":"9"}}}""";

        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubPricingReader.Read("USD", Answer(products), Answer(costs)));

        Assert.Equal(ResellerClubApiFault.MissingTldList, failure.Fault);
    }

    /// <summary>A price list in which no top level domain is priced is not an empty catalogue, it throws.</summary>
    /// <param name="costs">The cost price answer.</param>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"hosting":{"plans":1}}""")]
    [InlineData("""{"other":{"addnewdomain":{"1":"9"}}}""")]
    public void Read_WhenNothingIsPriced_ThrowsAnEmptyPriceListFault(string costs)
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubPricingReader.Read("USD", Answer(Products), Answer(costs)));

        Assert.Equal(ResellerClubApiFault.EmptyPriceList, failure.Fault);
    }

    /// <summary>A top level domain that two products claim cannot be priced without a guess, so it throws.</summary>
    [Fact]
    public void Read_ForATopLevelDomainOfTwoProducts_ThrowsADuplicateTldFault()
    {
        const string products = """{"domcno":{"tldlist":["com"]},"dotcom":{"tldlist":["COM"]}}""";
        const string costs = """{"domcno":{"addnewdomain":{"1":"9"}},"dotcom":{"addnewdomain":{"1":"8"}}}""";

        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubPricingReader.Read("USD", Answer(products), Answer(costs)));

        Assert.Equal(ResellerClubApiFault.DuplicateTld, failure.Fault);
    }

    /// <summary>The currency is the three letters of the accounting currency, in upper case.</summary>
    [Fact]
    public void ReadCurrency_GivesTheAccountingCurrency()
    {
        const string reseller = """{"sellingcurrencysymbol":"EUR","accountingcurrencysymbol":" usd "}""";

        Assert.Equal("USD", ResellerClubPricingReader.ReadCurrency(Answer(reseller)));
    }

    /// <summary>A currency that is missing or is not a three letter code is not guessed.</summary>
    /// <param name="reseller">The reseller details answer.</param>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"accountingcurrencysymbol":"US$"}""")]
    [InlineData("""{"accountingcurrencysymbol":"DOLLAR"}""")]
    [InlineData("""{"sellingcurrencysymbol":"EUR"}""")]
    public void ReadCurrency_ForAnUnusableCurrency_ThrowsAMissingCurrencyFault(string reseller)
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubPricingReader.ReadCurrency(Answer(reseller)));

        Assert.Equal(ResellerClubApiFault.MissingCurrency, failure.Fault);
    }
}
