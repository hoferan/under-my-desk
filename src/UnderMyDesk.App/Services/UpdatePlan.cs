namespace UnderMyDesk.App.Services;

/// <summary>What <see cref="Updater"/> does after a check found, or didn't find, a release.</summary>
public enum CheckOutcome
{
    UpToDate,

    /// <summary>The downloaded update is still the newest one.</summary>
    KeepPending,
    Download,
}

/// <summary>The update decisions, apart from Velopack, so they can be tested.</summary>
public static class UpdatePlan
{
    /// <summary>
    /// A downloaded update is installed when the app starts, before tracking does. Not right after a restart for an
    /// update, though: if that one didn't install, applying it again would restart the app over and over.
    /// </summary>
    public static bool ApplyAtStart(bool pending, bool restartedForUpdate) => pending && !restartedForUpdate;

    /// <summary>The timer keeps checking while an update waits, since a newer release replaces it.</summary>
    public static bool ShouldCheck(UpdateState state) =>
        state is UpdateState.UpToDate or UpdateState.Failed or UpdateState.Ready;

    public static CheckOutcome AfterCheck(bool found, bool pending, bool newerThanPending) =>
        !found ? pending ? CheckOutcome.KeepPending : CheckOutcome.UpToDate
        : !pending || newerThanPending ? CheckOutcome.Download
        : CheckOutcome.KeepPending;
}
