namespace UnderMyDesk.Core.Stats;

public sealed record DayTotals(DateOnly Day, int Steps, double DistanceM, int ElapsedSec, double Kcal, int WalkCount);
