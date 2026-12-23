static void AssertDecision(
    bool launchedAtSignIn,
    bool previousAttemptPending,
    StartupLaunchDecision expected)
{
    var actual = StartupRecoveryPolicy.Decide(launchedAtSignIn, previousAttemptPending);
    if (actual != expected)
        throw new InvalidOperationException(
            $"Expected {expected} for startup={launchedAtSignIn}, pending={previousAttemptPending}; got {actual}.");
}

AssertDecision(false, false, StartupLaunchDecision.ManualLaunch);
AssertDecision(false, true, StartupLaunchDecision.ManualLaunch);
AssertDecision(true, false, StartupLaunchDecision.RecordPendingAttempt);
AssertDecision(true, true, StartupLaunchDecision.PauseAfterPreviousFailure);
Console.WriteLine("PASS: failed automatic startup pauses on the next sign-in; manual recovery remains available.");
