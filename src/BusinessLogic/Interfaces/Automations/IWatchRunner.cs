namespace BusinessLogic.Interfaces;

public interface IWatchRunner
{
    Task<bool> RunNowAsync(int watchId);
    Task<bool> ChangeVersionAsync(int watchId, int versionId);
}
