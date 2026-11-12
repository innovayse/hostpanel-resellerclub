using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// Finds and reads the files of the repository that the listing, release and manifest tests check, so the way to the
/// repository root, the manifest and the header of a WebP image is written once.
/// </summary>
internal static class RepositoryFiles
{
    /// <summary>The folder of the plugin project below the repository root.</summary>
    private const string PluginFolder = "Innovayse.Hostpanel.Plugins.ResellerClub";

    /// <summary>The name of the manifest file.</summary>
    private const string ManifestFile = "plugin.json";

    /// <summary>The fewest bytes a WebP file has: the container header and the first chunk header.</summary>
    private const int MinWebpBytes = 30;

    /// <summary>The mask of the 14 bits that hold a width or a height in a lossy or lossless WebP header.</summary>
    private const int Webp14Bits = 0x3FFF;

    /// <summary>Finds the repository root: the nearest folder above the test output with a solution file.</summary>
    /// <returns>The repository root folder.</returns>
    /// <exception cref="InvalidOperationException">No solution file is found above the test output.</exception>
    public static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Reads the manifest as written in the repository.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        var path = Path.Combine(Root(), "src", PluginFolder, ManifestFile);
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    /// <summary>Finds a file the package ships, as copied beside the test assembly.</summary>
    /// <param name="relativePath">The path relative to the package root, such as the manifest's icon.</param>
    /// <returns>The absolute path; the file may not exist.</returns>
    public static string ShippedPath(string relativePath)
    {
        return Path.Combine(AppContext.BaseDirectory, relativePath);
    }

    /// <summary>Reads the manifest copied beside the test assembly, which is the one the package ships.</summary>
    /// <returns>The text of the manifest.</returns>
    public static string ShippedManifestText()
    {
        return File.ReadAllText(ShippedPath(ManifestFile));
    }

    /// <summary>Reads the pixel size of a WebP image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy, lossless or extended WebP
    /// image.
    /// </returns>
    public static (int Width, int Height)? WebpSize(byte[] bytes)
    {
        var isWebp = bytes.Length >= MinWebpBytes
            && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF"
            && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP";
        if (!isWebp)
        {
            return null;
        }

        var chunk = Encoding.ASCII.GetString(bytes, 12, 4);
        if (chunk == "VP8 ")
        {
            return (BitConverter.ToUInt16(bytes, 26) & Webp14Bits, BitConverter.ToUInt16(bytes, 28) & Webp14Bits);
        }

        if (chunk == "VP8L")
        {
            var bits = BitConverter.ToUInt32(bytes, 21);
            return ((int)(bits & Webp14Bits) + 1, (int)((bits >> 14) & Webp14Bits) + 1);
        }

        if (chunk == "VP8X")
        {
            var width = bytes[24] | (bytes[25] << 8) | (bytes[26] << 16);
            var height = bytes[27] | (bytes[28] << 8) | (bytes[29] << 16);
            return (width + 1, height + 1);
        }

        return null;
    }
}
