namespace ProfitFox.MarketData.Application.Exceptions;

/// <summary>
///     A read whose input is well formed but which the stored data or the settings refuse: a step of price too small for the rows it
///     would give, or a turnover below the one storage keeps. The API answers it with a 400.
/// </summary>
public sealed class QueryRefusedException(string message) : Exception(message);