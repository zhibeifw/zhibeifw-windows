namespace Zhibei;

public static class CourseLink
{
    public const int MaxLength = 1024;
    const string Prefix = "zhibeifw://series";
    const string CourseParameter = "?id=";

    public static string? Parse(string address)
    {
        if (address.Length > MaxLength || !address.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        ReadOnlySpan<char> query = address.AsSpan(Prefix.Length);
        // Edge adds a root path before passing the URL to the Windows handler.
        if (query.StartsWith("/", StringComparison.Ordinal)) query = query[1..];
        if (!query.StartsWith(CourseParameter, StringComparison.Ordinal)) return null;
        string id = Uri.UnescapeDataString(query[CourseParameter.Length..].ToString());
        try { return Catalog.ValidId(id) ? id : null; }
        catch (ArgumentException) { return null; }
    }
}
