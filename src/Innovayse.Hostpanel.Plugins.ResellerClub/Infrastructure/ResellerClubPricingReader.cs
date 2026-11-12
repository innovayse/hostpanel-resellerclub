using System.Globalization;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Reads the price list of ResellerClub into the host's per top level domain shape, in the one place the shape of that
/// answer is known. The price list names its prices by product key, and the product list says which top level domains
/// each product key covers, so the two answers are read together.
/// </summary>
internal static class ResellerClubPricingReader
{
    /// <summary>The length of an ISO 4217 currency code.</summary>
    private const int CurrencyLength = 3;

    /// <summary>The character a top level domain is written without in the host's shape.</summary>
    private const char TldDot = '.';

    /// <summary>Reads the currency the reseller pays the registrar in.</summary>
    /// <param name="reseller">The answer of the reseller details call.</param>
    /// <returns>The ISO 4217 code, in upper case.</returns>
    /// <exception cref="ResellerClubApiException">The answer holds no three letter currency code.</exception>
    public static string ReadCurrency(ResellerClubJsonObject reseller)
    {
        var code = reseller.Text(ResellerClubFields.AccountingCurrency)?.Trim().ToUpperInvariant();
        if (code is null || code.Length != CurrencyLength || !code.All(char.IsAsciiLetter))
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.ResellerDetails,
                ResellerClubApiFault.MissingCurrency);
        }

        return code;
    }

    /// <summary>Reads the prices of every top level domain the products cover.</summary>
    /// <param name="currency">The currency of the prices.</param>
    /// <param name="products">The answer of the product details call.</param>
    /// <param name="costs">The answer of the cost price call.</param>
    /// <returns>
    /// One entry per top level domain; a product that is not a domain product, or that has no price entry, is left out.
    /// </returns>
    /// <exception cref="ResellerClubApiException">
    /// A period or a price cannot be read, a product with domain prices lists no top level domains, a top level domain
    /// is listed under two products, or no top level domain is priced at all.
    /// </exception>
    public static IReadOnlyList<RegistrarTldPricing> Read(
        string currency,
        ResellerClubJsonObject products,
        ResellerClubJsonObject costs)
    {
        var pricing = new Dictionary<string, RegistrarTldPricing>(StringComparer.Ordinal);
        foreach (var (key, product) in products.Members())
        {
            var cost = costs.Child(key);
            if (cost is null)
            {
                continue;
            }

            var registerPrices = cost.Child(ResellerClubFields.PriceRegister);
            var transferPrices = cost.Child(ResellerClubFields.PriceTransfer);
            var renewPrices = cost.Child(ResellerClubFields.PriceRenew);
            if (registerPrices is null && transferPrices is null && renewPrices is null)
            {
                // A product with no domain price is not a domain product, such as hosting.
                continue;
            }

            if (product.Texts(ResellerClubFields.TldList) is not { Count: > 0 } tlds)
            {
                throw ResellerClubApiException.Unusable(
                    ResellerClubPaths.ProductDetails,
                    ResellerClubApiFault.MissingTldList);
            }

            var register = Periods(registerPrices);
            var transfer = Periods(transferPrices);
            var renew = Periods(renewPrices);
            foreach (var tld in tlds.Select(Normalized))
            {
                if (!pricing.TryAdd(tld, new RegistrarTldPricing(tld, currency, register, transfer, renew)))
                {
                    throw ResellerClubApiException.Unusable(
                        ResellerClubPaths.ProductDetails,
                        ResellerClubApiFault.DuplicateTld);
                }
            }
        }

        if (pricing.Count == 0)
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.ResellerCostPrice,
                ResellerClubApiFault.EmptyPriceList);
        }

        return pricing.Values.ToList();
    }

    /// <summary>Writes a top level domain the way the host keeps it: no leading dot, in lower case.</summary>
    /// <param name="tld">The top level domain as the product list writes it.</param>
    /// <returns>The top level domain.</returns>
    private static string Normalized(string tld)
    {
        return tld.Trim().TrimStart(TldDot).ToLowerInvariant();
    }

    /// <summary>Reads the prices of one action by number of years.</summary>
    /// <param name="action">The member of the price list that holds the years, or <see langword="null"/>.</param>
    /// <returns>The price by number of years; empty when the product has no such action.</returns>
    /// <exception cref="ResellerClubApiException">A period or a price cannot be read.</exception>
    private static Dictionary<int, decimal> Periods(ResellerClubJsonObject? action)
    {
        var periods = new Dictionary<int, decimal>();
        foreach (var (years, price) in action?.Members() ?? [])
        {
            var validYears = int.TryParse(years, NumberStyles.None, CultureInfo.InvariantCulture, out var count);
            var validPrice = decimal.TryParse(
                price.Scalar(),
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var amount);
            if (!validYears || !validPrice)
            {
                throw ResellerClubApiException.Unusable(
                    ResellerClubPaths.ResellerCostPrice,
                    ResellerClubApiFault.InvalidPrice);
            }

            periods[count] = amount;
        }

        return periods;
    }
}
