using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.Net.Http.Headers;

namespace Sacco.Api.Http;

/// <summary>
/// Conditional GET for API reads (docs/13 §8). Decided when the first byte is written, so nothing else is held in memory:
/// a 200 JSON answer whose endpoint set an ETag (a record version) streams through, or becomes 304 with no body when
/// If-None-Match matches; a 200 JSON answer without one is buffered up to <see cref="HashLimitBytes"/> to get a body-hash
/// ETag and the same 304; anything else — other statuses, other content, larger bodies — streams through untouched.
/// Every API response gets <c>Cache-Control: private, no-cache</c>: browsers may keep it but must revalidate; shared
/// caches never store member data.
/// </summary>
public sealed class ConditionalGetMiddleware(RequestDelegate next)
{
    /// <summary>The Cache-Control value of API responses.</summary>
    public const string CacheControl = "private, no-cache";

    /// <summary>Largest body that gets a hash ETag (256 KiB); larger ones stream without one.</summary>
    public const int HashLimitBytes = 256 * 1024;

    /// <summary>Runs the middleware.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var response = context.Response;
        response.OnStarting(() =>
        {
            if (!response.Headers.ContainsKey(HeaderNames.CacheControl))
            {
                response.Headers.CacheControl = CacheControl;
            }

            return Task.CompletedTask;
        });

        if (!HttpMethods.IsGet(context.Request.Method))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var original = response.Body;
        var body = new ConditionalBody(context, original);
        await using (body.ConfigureAwait(false))
        {
            response.Body = body;
            try
            {
                await next(context).ConfigureAwait(false);
                await body.CompleteAsync(context.RequestAborted).ConfigureAwait(false);
            }
            finally
            {
                response.Body = original;
            }
        }
    }

    internal static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var media)
        && (media.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) || media.Suffix.Equals("json", StringComparison.OrdinalIgnoreCase));

    private sealed class ConditionalBody(HttpContext context, Stream inner) : Stream
    {
        private Mode mode;
        private MemoryStream? buffer;

        private enum Mode
        {
            Undecided,
            PassThrough,
            Buffer,
            NotModified,
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> source, CancellationToken cancellationToken = default)
        {
            if (mode == Mode.Undecided)
            {
                Decide();
            }

            switch (mode)
            {
                case Mode.PassThrough:
                    await inner.WriteAsync(source, cancellationToken).ConfigureAwait(false);
                    break;
                case Mode.Buffer when buffer!.Length + source.Length > HashLimitBytes:
                    // Too large to hash: send what we have and stream the rest, without a hash ETag.
                    mode = Mode.PassThrough;
                    await inner.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), cancellationToken).ConfigureAwait(false);
                    await buffer.DisposeAsync().ConfigureAwait(false);
                    buffer = null;
                    await inner.WriteAsync(source, cancellationToken).ConfigureAwait(false);
                    break;
                case Mode.Buffer:
                    buffer!.Write(source.Span);
                    break;
                default:
                    break; // NotModified: the body is dropped
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Write(byte[] buffer, int offset, int count) =>
            WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            mode == Mode.PassThrough ? inner.FlushAsync(cancellationToken) : Task.CompletedTask;

        public override void Flush()
        {
            if (mode == Mode.PassThrough)
            {
                inner.Flush();
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        /// <summary>After the endpoint: a buffered body gets its hash ETag, then a 304 or the body.</summary>
        public async Task CompleteAsync(CancellationToken cancellationToken)
        {
            if (mode != Mode.Buffer || buffer is null)
            {
                return;
            }

            var etag = HashETag(buffer);
            context.Response.Headers.ETag = etag;
            if (ETags.NoneMatchHits(context.Request.Headers.IfNoneMatch, etag))
            {
                NotModified();
                return;
            }

            await inner.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), cancellationToken).ConfigureAwait(false);
        }

        public override async ValueTask DisposeAsync()
        {
            if (buffer is not null)
            {
                await buffer.DisposeAsync().ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                buffer?.Dispose();
            }

            base.Dispose(disposing);
        }

        private void Decide()
        {
            var response = context.Response;
            if (response.StatusCode != StatusCodes.Status200OK || !IsJson(response.ContentType))
            {
                mode = Mode.PassThrough;
            }
            else if (response.Headers.ETag.ToString() is { Length: > 0 } etag)
            {
                mode = ETags.NoneMatchHits(context.Request.Headers.IfNoneMatch, etag) ? Mode.NotModified : Mode.PassThrough;
                if (mode == Mode.NotModified)
                {
                    NotModified();
                }
            }
            else
            {
                mode = Mode.Buffer;
                buffer = new MemoryStream();
            }
        }

        private void NotModified()
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            context.Response.ContentType = null;
            context.Response.ContentLength = null;
        }

        // W/"<base64url of the first 16 bytes of SHA-256(body)>"
        private static string HashETag(MemoryStream body)
        {
            var hash = SHA256.HashData(body.GetBuffer().AsSpan(0, (int)body.Length));
            return $"W/\"{Base64Url.EncodeToString(hash.AsSpan(0, 16))}\"";
        }
    }
}
