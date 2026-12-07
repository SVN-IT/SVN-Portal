using System.Globalization;
using System.Xml.Linq;
using SigmaHub.Web.Shared;

namespace SigmaHub.Tests;

/// <summary>Reads the shared resx files directly, so tests compare against the real texts of each language (ADR-006).</summary>
public static class Res
{
    static readonly Lazy<IReadOnlyDictionary<string, string>> ViStrings = new(() => Load("SharedResource.resx"));
    static readonly Lazy<IReadOnlyDictionary<string, string>> EnStrings = new(() => Load("SharedResource.en.resx"));

    public static IReadOnlyDictionary<string, string> AllVi => ViStrings.Value;
    public static IReadOnlyDictionary<string, string> AllEn => EnStrings.Value;

    public static string ResourcesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        return Path.Combine(dir.FullName, "src", "SigmaHub.Web", "Shared", "Resources");
    }

    public static string Vi(string key, params object[] args) => Format(ViStrings.Value, key, args);
    public static string En(string key, params object[] args) => Format(EnStrings.Value, key, args);
    public static string Vi(UserMessage message) => Vi(message.Key, message.Args);
    public static string En(UserMessage message) => En(message.Key, message.Args);

    static string Format(IReadOnlyDictionary<string, string> strings, string key, object[] args) =>
        strings.TryGetValue(key, out string? text)
            ? string.Format(CultureInfo.InvariantCulture, text, args)
            : throw new KeyNotFoundException($"Resource key '{key}' is missing.");

    static IReadOnlyDictionary<string, string> Load(string file) =>
        XDocument.Load(Path.Combine(ResourcesDir(), file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!);
}
