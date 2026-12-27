namespace Watch2Gether.Shared;

public sealed record PlaybackState(string Route, long Revision, long Session,
    double Position, bool Paused, bool Buffering, DateTimeOffset Timestamp)
{
    public double PositionAt(DateTimeOffset now) =>
        Position + (Paused || Buffering ? 0 : Math.Max(0, (now - Timestamp).TotalSeconds));
}
