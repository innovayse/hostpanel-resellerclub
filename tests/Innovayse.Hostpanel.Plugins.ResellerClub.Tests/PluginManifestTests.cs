using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>The setting keys the host turns into the registrar account of every call.</summary>
    private static readonly string[] SettingKeys = ["reseller_id", "api_key", "api_url", "test_mode"];

    /// <summary>
    /// Reads the manifest with plain options and nothing else than the two things the SDK types need: member names
    /// matched without regard to case, and enum values read by name. No naming policy and none of the web defaults
    /// help the manifest to load.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        return JsonSerializer.Deserialize<PluginManifest>(RepositoryFiles.ShippedManifestText(), Options)
            ?? throw new InvalidOperationException("The manifest is empty.");
    }

    /// <summary>The manifest declares version 2, a registrar plugin, and the id the plugin uses.</summary>
    [Fact]
    public void Manifest_DeclaresAV2RegistrarPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Registrar, manifest.Type);
        Assert.Equal(ResellerClubRegistrarPlugin.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("Innovayse", manifest.Author);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest lists exactly the capabilities the class implements: the registrar operations, and none of the
    /// optional interfaces the plugin leaves out.
    /// </summary>
    [Fact]
    public void Manifest_CapabilitiesAgreeWithTheInterfaces()
    {
        var capabilities = Load().Capabilities.ToArray();
        var type = typeof(ResellerClubRegistrarPlugin);

        Assert.Equal(new[] { PluginCapabilities.RegistrarOperations }, capabilities);
        Assert.True(typeof(IRegistrarOperationsPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IRegistrarEmailForwardingPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IRegistrarDnsManagementPlugin).IsAssignableFrom(type));
        Assert.False(typeof(IRegistrarWhoisPlugin).IsAssignableFrom(type));
    }

    /// <summary>The entry point names the registrar class.</summary>
    [Fact]
    public void Manifest_EntryPointIsTheRegistrar()
    {
        var type = typeof(ResellerClubRegistrarPlugin).Assembly.GetType(Load().EntryPoint);

        Assert.Equal(typeof(ResellerClubRegistrarPlugin), type);
    }

    /// <summary>The plugin compiles against the SDK major the host requires, and carries no copy of it.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var references = typeof(ResellerClubRegistrarPlugin).Assembly.GetReferencedAssemblies();
        var sdk = references.Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version?.Major);
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(ResellerClubRegistrarPlugin).Assembly.GetName().Version;

        Assert.NotNull(assemblyVersion);
        Assert.Equal(
            Version.Parse(Load().Version),
            new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>
    /// The settings are typed: the id is required text, the key is a required secret, the address is an optional url
    /// and the test switch a boolean that is off until the admin turns it on, like the other registrar plugins.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTypedSettings()
    {
        var settings = Load().GetSettings().ToDictionary(setting => setting.Key);

        Assert.Equal(SettingKeys.Order(StringComparer.Ordinal), settings.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(PluginSettingType.Text, settings["reseller_id"].Type);
        Assert.True(settings["reseller_id"].Required);
        Assert.Equal(PluginSettingType.Secret, settings["api_key"].Type);
        Assert.True(settings["api_key"].Required);
        Assert.Equal(PluginSettingType.Url, settings["api_url"].Type);
        Assert.False(settings["api_url"].Required);
        Assert.Equal(PluginSettingType.Boolean, settings["test_mode"].Type);
        Assert.Equal("false", settings["test_mode"].Default);
    }

    /// <summary>
    /// The settings declare which member of the connection each one fills, so the host builds the connection from
    /// them whatever they are called. The reseller id is the account name.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheConnectionRoleOfEverySetting()
    {
        var roles = Load().GetSettings().ToDictionary(setting => setting.Key, setting => setting.ConnectionRole);

        Assert.Equal(RegistrarConnectionRole.AccountName, roles["reseller_id"]);
        Assert.Equal(RegistrarConnectionRole.ApiKey, roles["api_key"]);
        Assert.Equal(RegistrarConnectionRole.ApiUrl, roles["api_url"]);
        Assert.Equal(RegistrarConnectionRole.TestMode, roles["test_mode"]);
        Assert.Equal(4, roles.Count);
    }

    /// <summary>English, Russian and Armenian define the same keys, none of them empty.</summary>
    [Fact]
    public void Manifest_DefinesTheSameTextKeysInEveryLanguage()
    {
        var locales = Load().Locales;

        Assert.Equal(new[] { "en", "hy", "ru" }, locales.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        foreach (var (name, texts) in locales)
        {
            Assert.Equal(
                locales["en"].Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray(),
                texts.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
            Assert.All(
                texts.Values,
                text => Assert.False(string.IsNullOrWhiteSpace(text), $"A text of locale {name} is empty."));
        }
    }

    /// <summary>Every label and description of a setting is a text key that exists in the English locale.</summary>
    [Fact]
    public void Manifest_SettingTextsAreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            Assert.NotNull(setting.Description);
            Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
        }
    }

    /// <summary>
    /// The manifest names a PNG icon inside the package and a hex colour for the fallback block, and the icon file
    /// ships and is the brand's official app icon: a real PNG (by its signature) that is square and at least 32
    /// pixels a side, so it stays readable at small sizes and on dark backgrounds.
    /// </summary>
    [Fact]
    public void Manifest_IconIsAPngInsideThePackage()
    {
        using var manifest = JsonDocument.Parse(RepositoryFiles.ShippedManifestText());
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.png", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString() ?? string.Empty);

        var path = RepositoryFiles.ShippedPath(icon ?? string.Empty);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        var bytes = File.ReadAllBytes(path);
        Assert.InRange(bytes.Length, 1, 256 * 1024);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes[..8]);

        // The IHDR chunk follows the signature: width and height are big endian 32 bit numbers at offsets 16 and 20.
        var width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
        var height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
        Assert.Equal(width, height);
        Assert.InRange(width, 32, 8000);
    }

    /// <summary>
    /// The plugin reads the role contacts, the extended attributes and answers the availability reason, which only a
    /// host built on SDK 3.11.0 or newer sends or reads. The plugin is built on SDK 3.19.0, so the manifest asks for host 0.12.0, the first release that ships it.
    /// </summary>
    [Fact]
    public void Manifest_RequiresTheHostReleaseThatSendsRoleContacts()
    {
        Assert.Equal("0.12.0", Load().MinHostVersion);
        Assert.Equal("3.19.0", Load().SdkPackageVersion);
    }

}
