using System.Text.Json.Serialization;

namespace DynamicPdfForms.Core.Errors;

public enum ErrorSeverity { Info, Warning, Error, Fatal }
public enum ErrorCode
{
    Unknown,
    FileNotFound,
    InvalidPdf,
    InvalidXfa,
    InvalidXml,
    XfaNotFound,
    AcroFormNotFound,
    StreamDecompressFailed,
    XmlSizeExceeded,
    XmlDepthExceeded,
    UnsupportedScript,
    FieldNotFound,
    FillFailed,
    ExportFailed,
    PackageEmbedFailed,
    ValidationFailed,
    ParseError,
}

public sealed record DynPdfError(
    ErrorCode Code,
    string Message,
    ErrorSeverity Severity = ErrorSeverity.Error,
    string? Detail = null,
    Exception? Exception = null);

public sealed class Result<T>
{
    public T? Value { get; }
    public IReadOnlyList<DynPdfError> Errors { get; }
    public bool IsSuccess => Errors.Count == 0 || Errors.All(e => e.Severity < ErrorSeverity.Error);

    private Result(T value, IReadOnlyList<DynPdfError> errors)
    {
        Value = value;
        Errors = errors;
    }

    public static Result<T> Ok(T value) => new(value, Array.Empty<DynPdfError>());
    public static Result<T> Fail(DynPdfError error) => new(default!, new[] { error });
    public static Result<T> Fail(IEnumerable<DynPdfError> errors) => new(default!, errors.ToArray());
    public static Result<T> OkWithWarnings(T value, IEnumerable<DynPdfError> warnings) => new(value, warnings.ToArray());
}
