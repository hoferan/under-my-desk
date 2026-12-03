using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.App.Services;

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.Now;
}
