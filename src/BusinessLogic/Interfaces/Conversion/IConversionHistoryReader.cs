using BusinessLogic.Records;

namespace BusinessLogic.Interfaces;

public interface IConversionHistoryReader
{
    Task<ConversionHistoryPage> ReadAsync(string search, bool? isUrl, int page, int pageSize,
        CancellationToken cancellationToken = default);
}

