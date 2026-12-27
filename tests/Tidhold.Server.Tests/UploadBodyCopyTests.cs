using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

public sealed class UploadBodyCopyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CopyBodyAsync_WhenTheClientLeavesBeforeTheEnd_ReturnsInterrupted()
    {
        var staged = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.part");
        try
        {
            var body = new LeavingClientStream(bytesBeforeLeaving: 1000);
            await using (body.ConfigureAwait(false))
            {
                var space = new UploadSpace(new UnknownFreeSpaceReader(), Path.GetTempPath(), MinimumBytes: 0, QuotaBytes: long.MaxValue);

                var copy = () => FileEndpoints.CopyBodyAsync(body, staged, new FilesOptions(), space, Token);

                (await copy.Should().NotThrowAsync()).Which.Should().Be(CopyOutcome.Interrupted);
            }
        }
        finally
        {
            File.Delete(staged);
        }
    }

    [Fact]
    public void DeleteStaged_WhenTheFileIsHeldOpen_DoesNotHideTheAnswerOfTheUpload()
    {
        var staged = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.part");
        using (new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var delete = () => FileEndpoints.DeleteStaged(staged, NullLogger.Instance);

            delete.Should().NotThrow();
        }

        File.Delete(staged);
    }

    private sealed class UnknownFreeSpaceReader : IFreeSpaceReader
    {
        public long? GetAvailableBytes(string directory) => null;
    }

    /// <summary>A request body whose client goes away after some bytes, the way Kestrel reports it.</summary>
    private sealed class LeavingClientStream(int bytesBeforeLeaving) : Stream
    {
        private int _sent;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _sent;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_sent >= bytesBeforeLeaving)
            {
                throw new BadHttpRequestException("Unexpected end of request content.", StatusCodes.Status400BadRequest);
            }

            var count = Math.Min(buffer.Length, bytesBeforeLeaving - _sent);
            buffer[..count].Clear();
            _sent += count;
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
