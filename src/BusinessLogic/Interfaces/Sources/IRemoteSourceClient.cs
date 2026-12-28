namespace BusinessLogic.Interfaces;

public interface IRemoteSourceClient
{
    Task<HttpResponseMessage> OpenAsync(Uri address, CancellationToken cancellationToken);
}
