namespace UnderMyDesk.Core.Sessions;

public interface IClock
{
    DateTimeOffset Now { get; }
}
