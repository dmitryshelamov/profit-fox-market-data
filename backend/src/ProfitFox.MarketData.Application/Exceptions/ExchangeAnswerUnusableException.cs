namespace ProfitFox.MarketData.Application.Exceptions;

/// <summary>
///     The exchange answered, but the answer cannot be what it should be, such as a schedule without any trading on a whole week of
///     weekdays: it is a failure of the read, and nothing of it is saved.
/// </summary>
public sealed class ExchangeAnswerUnusableException(string message) : Exception(message);