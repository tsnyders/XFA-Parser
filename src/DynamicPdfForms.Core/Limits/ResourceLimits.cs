namespace DynamicPdfForms.Core.Limits;

public static class ResourceLimits
{
    public const int MaxXmlSizeBytes = 50 * 1024 * 1024; // 50 MB
    public const int MaxXmlNestingDepth = 200;
    public const int MaxScriptSizeBytes = 1 * 1024 * 1024; // 1 MB
    public const int MaxFieldCount = 10_000;
    public const int MaxPdfSizeBytes = 500 * 1024 * 1024; // 500 MB
}
