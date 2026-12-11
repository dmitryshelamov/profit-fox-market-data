using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

public static class OrderBookMinuteGenerator
{
    /// <summary>
    ///     A minute of the book of an instrument that starts at <paramref name="time" />, each value the same in all its
    ///     <paramref name="samples" />: a spread of 0.001, slippages of 0.0002, a book visible whole and a depth of 1000 in every band of
    ///     both sides unless said otherwise. A value given as null was in no sample.
    /// </summary>
    public static OrderBookMinute Generate(
        Guid instrumentId,
        DateTimeOffset time,
        int samples = 60,
        double? spread = 0.001,
        double? bidReach = null,
        double?[]? bidDepths = null,
        double?[]? askDepths = null)
    {
        return new OrderBookMinute(
            instrumentId,
            time,
            samples,
            Mean(spread, samples),
            Mean(value: 0.0002, samples),
            Mean(value: 0.0002, samples),
            Mean(bidReach, samples),
            Mean(value: null, samples),
            [.. (bidDepths ?? Depths()).Select(depth => Mean(depth, samples))],
            [.. (askDepths ?? Depths()).Select(depth => Mean(depth, samples))]);
    }

    private static double?[] Depths()
    {
        return [.. OrderBookSample.BandPercents.Select(_ => (double?)1000)];
    }

    private static OrderBookMean Mean(double? value, int samples)
    {
        return value is { } known ? new OrderBookMean(known * samples, samples) : OrderBookMean.None;
    }
}