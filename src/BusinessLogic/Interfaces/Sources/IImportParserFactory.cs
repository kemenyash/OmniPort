using BusinessLogic.Enums;

namespace BusinessLogic.Interfaces
{
    public interface IImportParserFactory
    {
        IImportParser Create(SourceType sourceType);
        IImportParser CreateSample(SourceType sourceType) => Create(sourceType);
    }
}
