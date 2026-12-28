using BusinessLogic.Models;
using BusinessLogic.Utilities;

namespace BusinessLogic.Mappers
{
    public class ImportMapper
    {
        private readonly ImportProfile profile;

        public ImportMapper(ImportProfile profile)
        {
            this.profile = profile;
        }

        public IDictionary<string, object?> MapRow(IDictionary<string, object?> sourceRow)
        {
            Dictionary<string, object?> result = new Dictionary<string, object?>();

            foreach (FieldMapping mapping in profile.Mappings)
            {
                if (!FieldPath.TryRead(sourceRow, mapping.SourceField, out object? value))
                {
                    continue;
                }

                object? transformed;
                try
                {
                    transformed = mapping.CustomTransform != null
                        ? mapping.CustomTransform(value)
                        : DataTypeConverter.ConvertToType(value, mapping);
                }
                catch (FormatException)
                {
                    throw new InvalidMappingFieldException(mapping.SourceField);
                }

                if (profile.NestedOutput)
                {
                    FieldPath.Write(result, mapping.TargetField, transformed);
                }
                else
                {
                    result[mapping.TargetField] = transformed;
                }
            }

            return result;
        }
    }
}
