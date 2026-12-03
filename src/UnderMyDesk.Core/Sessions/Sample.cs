namespace UnderMyDesk.Core.Sessions;

public sealed record Sample(
    DateTimeOffset At,
    double SpeedKmh,
    int ElapsedSec,
    double DistanceM,
    int Steps,
    double Kcal);
