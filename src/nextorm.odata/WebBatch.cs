using System.Collections;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.OData;

namespace NextORM.Core;

internal sealed record WebBatchRead(WebReadRequest Request, Type ResultType,
    Func<byte[], WebReadBudget, CancellationToken, Task<IList>> Materialize);

public sealed partial class WebContext
{
    internal Task<BatchResult> ExecuteBatch(WebBatchRead[] reads, CancellationToken token) =>
        WithDeadline(operation => ExecuteBatchCore(reads, operation), token);

    private async Task<BatchResult> ExecuteBatchCore(WebBatchRead[] reads, CancellationToken token)
    {
        if (reads.Length > MaterializationLimit)
            throw new InvalidOperationException("OData batch exceeds the operation limit.");

        var budget = new WebReadBudget(MaterializationLimit);
        byte[][] payloads;
        var batchUrl = RequestUri("$batch");
        using (var request = new HttpRequestMessage(HttpMethod.Post, batchUrl))
        {
            request.Headers.TryAddWithoutValidation("Prefer", "odata.continue-on-error");
            request.Content = Supports401 ? BuildJsonBatch(reads, token) : BuildMultipartBatch(reads, token);
            request.Headers.Accept.ParseAdd(Supports401 ? "application/json" : "multipart/mixed");
            using var response = await Send(request, token).ConfigureAwait(false);
            var body = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            payloads = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() switch
            {
                "application/json" when Supports401 => await ReadJsonBatch(batchUrl, body, reads.Length, budget, token)
                    .ConfigureAwait(false),
                "multipart/mixed" when !Supports401 => ReadMultipartBatch(body, response, reads.Length, token),
                _ => throw new InvalidDataException("Unexpected OData batch response media type.")
            };
        }

        var sets = new IList[reads.Length];
        var types = new Type[reads.Length];
        var columns = new string[reads.Length][];
        for (var i = 0; i < reads.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            types[i] = reads[i].ResultType;
            columns[i] = [];
            sets[i] = await reads[i].Materialize(payloads[i], budget, token).ConfigureAwait(false);
        }
        return new BatchResult(sets, types, columns, recordsAffected: -1);
    }

    private static HttpContent BuildJsonBatch(WebBatchRead[] reads, CancellationToken token)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("requests");
            for (var i = 0; i < reads.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                writer.WriteStartObject();
                writer.WriteString("id", (i + 1).ToString(CultureInfo.InvariantCulture));
                var operation = reads[i].Request;
                writer.WriteString("method", operation.QueryBody is null ? "GET" : "POST");
                writer.WriteString("url", operation.RequestUrl.PathAndQuery);
                if (operation.QueryBody is { } query)
                {
                    writer.WriteStartObject("headers");
                    writer.WriteString("content-type", "text/plain");
                    writer.WriteEndObject();
                    writer.WriteString("body", query);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return BatchContent(stream.ToArray(), "application/json");
    }

    private HttpContent BuildMultipartBatch(WebBatchRead[] reads, CancellationToken token)
    {
        using var stream = new MemoryStream();
        var message = new BatchMessage(stream) { Method = "POST", Url = RequestUri("$batch") };
        var settings = new ODataMessageWriterSettings(ODataVersion.V4)
        {
            BaseUri = _root,
            EnableMessageStreamDisposal = false
        };
        settings.SetContentType("multipart/mixed", null);
        using (var messageWriter = new ODataMessageWriter((IODataRequestMessage)message, settings))
        {
            var writer = messageWriter.CreateODataBatchWriter();
            writer.WriteStartBatch();
            foreach (var read in reads)
            {
                token.ThrowIfCancellationRequested();
                writer.CreateOperationRequestMessage("GET", read.Request.Url, null);
            }
            writer.WriteEndBatch();
        }
        return BatchContent(stream.ToArray(), message.GetHeader("Content-Type")!);
    }

    private static HttpContent BatchContent(byte[] body, string contentType)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return content;
    }

    private async Task<byte[][]> ReadJsonBatch(Uri url, byte[] body, int count, WebReadBudget budget, CancellationToken token)
    {
        var batchPath = url.AbsolutePath;
        var visited = new HashSet<Uri> { url };
        var payloads = new byte[count][];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            budget.StartPage();
            budget.AddBytes(body.Length);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            foreach (var part in root.GetProperty("responses").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (!int.TryParse(part.GetProperty("id").GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                    id <= 0 || id > count || payloads[id - 1] is not null)
                    throw new InvalidDataException("Unexpected or duplicate OData batch response ID.");
                CheckBatchStatus(part.GetProperty("status").GetInt32(), id);
                if (!part.TryGetProperty("body", out var payload))
                    payloads[id - 1] = [];
                else if (payload.ValueKind == JsonValueKind.String)
                    payloads[id - 1] = Encoding.UTF8.GetBytes(payload.GetString()!);
                else
                    payloads[id - 1] = Encoding.UTF8.GetBytes(payload.GetRawText());
            }
            if (!root.TryGetProperty("@nextLink", out var next) && !root.TryGetProperty("@odata.nextLink", out next))
                break;
            if (next.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("OData batch continuation is not a URL string.");
            url = Continuation(url, next.GetString()!, batchPath);
            if (!visited.Add(url))
                throw new InvalidDataException("OData batch continuation is cyclic.");
            body = await Read(url, token).ConfigureAwait(false);
        }
        if (payloads.Any(static payload => payload is null))
            throw new InvalidDataException("OData batch response is missing a requested operation.");
        return payloads;
    }

    private byte[][] ReadMultipartBatch(byte[] body, HttpResponseMessage response, int count, CancellationToken token)
    {
        using var stream = new MemoryStream(body, writable: false);
        var message = new BatchMessage(stream) { StatusCode = (int)response.StatusCode };
        message.SetHeader("Content-Type", response.Content.Headers.ContentType!.ToString());
        var settings = new ODataMessageReaderSettings(ODataVersion.V4) { BaseUri = _root };
        settings.MessageQuotas.MaxPartsPerBatch = count;
        settings.MessageQuotas.MaxReceivedMessageSize = _client.MaxResponseContentBufferSize;
        using var messageReader = new ODataMessageReader((IODataResponseMessage)message, settings);
        var reader = messageReader.CreateODataBatchReader();
        var payloads = new byte[count][];
        var index = 0;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (reader.State != ODataBatchReaderState.Operation || index >= count)
                throw new InvalidDataException("Unexpected part in an OData read batch response.");
            var part = reader.CreateOperationResponseMessage();
            CheckBatchStatus(part.StatusCode, index + 1);
            using var source = part.GetStream();
            using var payload = new MemoryStream();
            source.CopyTo(payload);
            payloads[index++] = payload.ToArray();
        }
        if (index != count)
            throw new InvalidDataException("OData batch response is missing a requested operation.");
        return payloads;
    }

    private static void CheckBatchStatus(int status, int ordinal)
    {
        if (status is < 200 or >= 300)
            throw new HttpRequestException($"OData batch operation {ordinal} failed (HTTP {status}).", null, (HttpStatusCode)status);
    }

    private sealed class BatchMessage(Stream stream) : IODataRequestMessage, IODataResponseMessage
    {
        private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);
        public IEnumerable<KeyValuePair<string, string>> Headers => _headers;
        public string Method { get; set; } = "";
        public Uri Url { get; set; } = null!;
        public int StatusCode { get; set; }
        public string? GetHeader(string headerName) => _headers.GetValueOrDefault(headerName);
        public void SetHeader(string headerName, string headerValue) => _headers[headerName] = headerValue;
        public Stream GetStream() => stream;
    }
}
