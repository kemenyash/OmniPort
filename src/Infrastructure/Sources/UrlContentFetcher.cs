using System.Text;

namespace Infrastructure.Sources
{
    public sealed class UrlContentFetcher
    {
        private readonly BusinessLogic.Interfaces.IRemoteSourceClient remoteSourceClient;

        public UrlContentFetcher(BusinessLogic.Interfaces.IRemoteSourceClient remoteSourceClient)
        {
            this.remoteSourceClient = remoteSourceClient;
        }

        public async Task<ContentSnapshot> DownloadEffectiveContent(string effectiveUrl, CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(2));
            var address = new Uri(effectiveUrl);
            var first = await Download(address, deadline.Token);
            if (IsHtml(first))
            {
                var direct = TryFindDirectFileLink(PeekText(first.Bytes, 512 * 1024), address);
                if (direct is not null)
                {
                    return await Download(direct, deadline.Token);
                }
            }

            return first;
        }

        private async Task<ContentSnapshot> Download(Uri address, CancellationToken ct)
        {
            using var response = await remoteSourceClient.OpenAsync(address, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int count;
            while ((count = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + count > 200L * 1024 * 1024)
                {
                    throw new InvalidOperationException("Remote source exceeds the watch size limit.");
                }
                buffer.Write(chunk, 0, count);
            }
            return new ContentSnapshot(buffer.ToArray(), response.Content.Headers.ContentType?.MediaType ?? "");
        }

        private static bool IsHtml(ContentSnapshot snap)
        {
            if (snap.ContentType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string head = PeekText(snap.Bytes, 4096);
            return head.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase)
                   || head.Contains("<html", StringComparison.OrdinalIgnoreCase);
        }

        private static string PeekText(byte[] bytes, int maxBytes)
        {
            int len = Math.Min(maxBytes, bytes.Length);
            if (len <= 0) return string.Empty;

            try
            {
                string t = Encoding.UTF8.GetString(bytes, 0, len);
                return t.Replace("\0", "").Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static Uri? TryFindDirectFileLink(string html, Uri baseUri)
        {
            if (string.IsNullOrWhiteSpace(html)) return null;

            if (IndexOfHrefWithExtensions(html, out string? href, new[] { ".xlsx", ".csv", ".json", ".xml" }) < 0)
            {
                return null;
            }

            return Uri.TryCreate(baseUri, href, out Uri? abs) ? abs : null;

            static int IndexOfHrefWithExtensions(string html, out string? href, string[] exts)
            {
                href = null;
                string lower = html.ToLowerInvariant();
                const string key = "href";
                int pos = 0;

                while ((pos = lower.IndexOf(key, pos, StringComparison.Ordinal)) >= 0)
                {
                    int eq = lower.IndexOf('=', pos + key.Length);
                    if (eq < 0) { pos += key.Length; continue; }

                    int i = eq + 1;
                    while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
                    if (i >= html.Length) break;

                    char quote = html[i];
                    string candidate;

                    if (quote == '"' || quote == '\'')
                    {
                        i++;
                        int j = html.IndexOf(quote, i);
                        if (j < 0) break;
                        candidate = html.Substring(i, j - i);
                        pos = j + 1;
                    }
                    else
                    {
                        int j = i;
                        while (j < html.Length && !char.IsWhiteSpace(html[j]) && html[j] != '>')
                        {
                            j++;
                        }
                        candidate = html.Substring(i, j - i);
                        pos = j;
                    }

                    if (exts.Any(e => candidate.Contains(e, StringComparison.OrdinalIgnoreCase)))
                    {
                        href = candidate.Trim();
                        return pos;
                    }
                }

                return -1;
            }
        }
    }
}
