using BusinessLogic.Interfaces;
using System.Xml;
using System.Text;

namespace Infrastructure.Parsers
{
    public class XmlImportParser : IImportParser
    {
        private readonly string recordNodeName;
        private readonly bool retainStructure;

        public XmlImportParser(string recordNodeName, bool retainStructure = false)
        {
            this.recordNodeName = recordNodeName;
            this.retainStructure = retainStructure;
        }

        public async Task<IReadOnlyList<IDictionary<string, object?>>> ParseAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            using StreamReader reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string xmlText = await reader.ReadToEndAsync(cancellationToken);

            XmlDocument xmlDocument = new XmlDocument();
            xmlDocument.LoadXml(xmlText);

            List<IDictionary<string, object?>> rows = new List<IDictionary<string, object?>>();
            XmlNodeList nodes = xmlDocument.GetElementsByTagName(recordNodeName);
            foreach (XmlNode node in nodes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (retainStructure && node is XmlElement element)
                {
                    rows.Add(ReadObject(element));
                    continue;
                }

                Dictionary<string, object?> dict = new Dictionary<string, object?>();
                foreach (XmlNode child in node.ChildNodes)
                {
                    dict[child.Name] = child.InnerText;
                }
                rows.Add(dict);
            }

            return rows;
        }

        private static IDictionary<string, object?> ReadObject(XmlElement element)
        {
            var values = element.Attributes.Cast<XmlAttribute>()
                .ToDictionary(attribute => "@" + attribute.Name, attribute => (object?)attribute.Value, StringComparer.Ordinal);
            var ownText = string.Concat(element.ChildNodes.Cast<XmlNode>()
                .Where(node => node.NodeType is XmlNodeType.Text or XmlNodeType.CDATA).Select(node => node.Value));
            if (!string.IsNullOrWhiteSpace(ownText)) values["#text"] = ownText;

            foreach (var children in element.ChildNodes.OfType<XmlElement>().GroupBy(node => node.Name, StringComparer.Ordinal))
            {
                var items = children.Select(ReadValue).ToArray();
                values.Add(children.Key, items.Length == 1 ? items[0] : items);
            }

            return values;
        }

        private static object ReadValue(XmlElement element) =>
            element.HasAttributes || element.ChildNodes.OfType<XmlElement>().Any()
                ? ReadObject(element) : element.InnerText;
    }
}
