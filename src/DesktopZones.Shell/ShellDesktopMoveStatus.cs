namespace DesktopZones.Shell;

public enum ShellDesktopMoveStatus
{
    DryRun = 0,
    Applied = 1,
    Failed = 2,
    RolledBack = 3,
    RollbackFailed = 4,
}