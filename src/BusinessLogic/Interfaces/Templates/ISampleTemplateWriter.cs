using BusinessLogic.Models;

namespace BusinessLogic.Interfaces;

public interface ISampleTemplateWriter
{
    Task<int> SaveAsync(string name, SourceDescription source, SourceDescription target,
        IReadOnlyList<SampleFieldMapping> mappings);
}
