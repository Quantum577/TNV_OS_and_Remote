public enum StartupLaunchDecision
{
    ManualLaunch,
    RecordPendingAttempt,
    PauseAfterPreviousFailure
}

public static class StartupRecoveryPolicy
{
    public static StartupLaunchDecision Decide(bool launchedAtSignIn, bool previousAttemptPending)
    {
        if (!launchedAtSignIn)
            return StartupLaunchDecision.ManualLaunch;
        return previousAttemptPending
            ? StartupLaunchDecision.PauseAfterPreviousFailure
            : StartupLaunchDecision.RecordPendingAttempt;
    }
}
