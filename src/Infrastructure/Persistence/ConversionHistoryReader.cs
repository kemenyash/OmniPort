using BusinessLogic.Interfaces;
using BusinessLogic.Records;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class ConversionHistoryReader : IConversionHistoryReader
{
    private readonly OmniPortDataContext database;

    public ConversionHistoryReader(OmniPortDataContext database)
    {
        this.database = database;
    }
    public async Task<ConversionHistoryPage> ReadAsync(string search, bool? isUrl, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var files = database.FileConversionHistory.AsNoTracking()
            .Select(row => new { row.Id, IsUrl = false, Source = row.FileName, row.ConvertedAt,
                row.MappingTemplateId, Template = row.MappingTemplateName ?? "", row.OutputUrl });
        var urls = database.UrlConversionHistory.AsNoTracking()
            .Select(row => new { row.Id, IsUrl = true, Source = row.InputUrl, row.ConvertedAt,
                row.MappingTemplateId, Template = row.MappingTemplateName ?? "", row.OutputUrl });

        var query = isUrl switch { true => urls, false => files, null => files.Concat(urls) };
        var term = search.Trim();
        if (term.Length > 0)
        {
            var connection = (SqliteConnection)database.Database.GetDbConnection();
            connection.CreateFunction<string, string, bool>("omniport_contains",
                (value, pattern) => value.Contains(pattern, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
            query = query.Where(row => OmniPortDataContext.ContainsIgnoreCase(row.Source, term)
                || OmniPortDataContext.ContainsIgnoreCase(row.Template, term));
        }

        var results = await query.OrderByDescending(row => row.ConvertedAt)
            .ThenBy(row => row.IsUrl).ThenByDescending(row => row.Id)
            .Skip(checked(page * pageSize)).Take(pageSize + 1)
            .Select(row => new ConversionHistoryItem(row.Id, row.IsUrl, row.Source, row.ConvertedAt,
                row.MappingTemplateId, row.Template, row.OutputUrl))
            .ToListAsync(cancellationToken);
        var hasNext = results.Count > pageSize;
        if (hasNext)
        {
            results.RemoveAt(pageSize);
        }

        return new(results, hasNext);
    }
}
