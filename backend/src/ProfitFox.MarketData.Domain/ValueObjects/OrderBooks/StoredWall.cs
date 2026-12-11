namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     A wall as storage holds it, with when it was saved the last time: a wall found gone after a restart ended then at the latest.
/// </summary>
public sealed record StoredWall
{
    public Wall Wall { get; }

    public DateTimeOffset SavedAt { get; }

    public StoredWall(Wall wall, DateTimeOffset savedAt)
    {
        Wall = wall;
        SavedAt = savedAt;
    }
}