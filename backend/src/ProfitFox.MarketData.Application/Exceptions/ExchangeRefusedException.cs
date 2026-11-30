namespace ProfitFox.MarketData.Application.Exceptions;

/// <summary>
///     The exchange refused the request itself, with the <see cref="Code" /> of its error and, if it gave one, a <see cref="Text" />: the
///     same request fails again, so it is not retried.
/// </summary>
public sealed class ExchangeRefusedException(string code, string? text, Exception? innerException = null) : Exception(Describe(code, text), innerException)
{
    public string Code { get; } = code;

    public string? Text { get; } = text;

    private static string Describe(string code, string? text)
    {
        return text is null ? $"The exchange refused the request with the code {code}." : $"The exchange refused the request with the code {code}: {text}";
    }
}