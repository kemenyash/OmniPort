namespace BusinessLogic.Mappers;

public sealed class InvalidMappingFieldException : FormatException
{
    public InvalidMappingFieldException(string sourcePath) : base("A mapped field value is invalid.")
    {
        SourcePath = sourcePath;
    }

    public string SourcePath { get; }
}
