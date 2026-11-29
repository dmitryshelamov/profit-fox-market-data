namespace ProfitFox.MarketData.Application.Exceptions;

/// <summary>
///     The exchange does not accept the token of the app, revoked or without the rights the request needs: no retry helps until the token is
///     replaced.
/// </summary>
public sealed class ExchangeTokenRejectedException(string message, Exception? innerException = null) : Exception(message, innerException);