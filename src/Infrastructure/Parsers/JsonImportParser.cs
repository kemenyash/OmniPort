using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using BusinessLogic.Interfaces;
using System.Text;

namespace Infrastructure.Parsers
{
    public class JsonImportParser : IImportParser
    {
        public async Task<IReadOnlyList<IDictionary<string, object?>>> ParseAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string text = await streamReader.ReadToEndAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(text))
            {
                return Array.Empty<IDictionary<string, object?>>();
            }

            text = text.Trim();

            if (text.StartsWith("["))
            {
                try
                {
                    var jsonArray = ReadJson<JArray>(text);
                    List<IDictionary<string, object?>> rows = new List<IDictionary<string, object?>>(jsonArray.Count);
                    foreach (JToken token in jsonArray)
                    {
                        if (token is JObject jsonObject)
                        {
                            rows.Add(ToRecord(jsonObject));
                        }
                    }
                    return rows;
                }
                catch (JsonException)
                {

                }
            }

            if (text.StartsWith("{"))
            {
                try
                {
                    var jsonObject = ReadJson<JObject>(text);
                    return new[]
                    {
                        ToRecord(jsonObject)
                    };
                }
                catch (JsonException)
                {
                }
            }

            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            List<IDictionary<string, object?>> list = new List<IDictionary<string, object?>>();
            foreach (string line in lines)
            {
                string? trimedLine = line?.Trim();
                if (string.IsNullOrEmpty(trimedLine)) continue;
                if (!trimedLine.StartsWith("{")) continue;

                try
                {
                    var jsonObject = ReadJson<JObject>(trimedLine);
                    list.Add(ToRecord(jsonObject));
                }
                catch (JsonException)
                {
                }
            }

            return list;
        }

        private static T ReadJson<T>(string text) where T : JToken
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            return JToken.ReadFrom(reader) is T value && !reader.Read()
                ? value : throw new JsonReaderException("Unexpected JSON input.");
        }

        private static Dictionary<string, object?> ToRecord(JObject value) =>
            value.Properties().ToDictionary(property => property.Name, property => ToValue(property.Value),
                StringComparer.Ordinal);

        private static object? ToValue(JToken value) => value switch
        {
            JObject record => ToRecord(record),
            JArray array => array.Select(ToValue).ToList(),
            JValue scalar => scalar.Value,
            _ => null
        };
    }
}
