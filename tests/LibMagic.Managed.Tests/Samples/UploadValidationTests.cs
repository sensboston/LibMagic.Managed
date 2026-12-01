using System.Net;
using System.Net.Http.Headers;
using LibMagic.Managed.Samples;

namespace LibMagic.Managed.Tests.Samples;

public sealed class UploadValidationTests
{
    [Fact]
    public async Task OnlyContentDeterminesTypeAndTheWholeRequestIsSizeLimited()
    {
        await using var app = UploadServer.Create([]);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        byte[] gif = Convert.FromHexString("47494638396101000100800000000000FFFFFF21F90400000000002C00000000010001000002024401003B");
        async Task Check(byte[] data, string claimedMime, HttpStatusCode status, string? expected = null, bool chunked = false)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/uploads");
            request.Content = new ByteArrayContent(data);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(claimedMime);
            request.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "client.gif" };
            if (chunked) { request.Headers.TransferEncodingChunked = true; }
            using var response = await client.SendAsync(request);
            Assert.Equal(status, response.StatusCode);
            if (expected is not null) { Assert.Equal(expected, await response.Content.ReadAsStringAsync()); }
        }

        await Check(gif, "text/plain", HttpStatusCode.OK, "image/gif");
        byte[] png = Convert.FromHexString("89504e470d0a1a0a0000000d4948445200000001000000010802000000907753de" +
            "0000000c49444154789c63a85760040001c200a11ad9af080000000049454e44ae426082");
        await Check(png, "image/png", HttpStatusCode.OK, "image/png");
        await Check("not a picture\n"u8.ToArray(), "image/gif", HttpStatusCode.UnsupportedMediaType);
        await Check([0, 255, 5], "image/png", HttpStatusCode.UnsupportedMediaType);
        await Check([], "image/gif", HttpStatusCode.UnsupportedMediaType);
        byte[] boundary = new byte[UploadServer.RequestLimit];
        gif.CopyTo(boundary, 0);
        await Check(boundary, "application/octet-stream", HttpStatusCode.OK, "image/gif", chunked: true);
        Array.Resize(ref boundary, boundary.Length + 1);
        await Check(boundary, "image/gif", HttpStatusCode.RequestEntityTooLarge);
        await Check(boundary, "image/gif", HttpStatusCode.RequestEntityTooLarge, chunked: true);
        await app.StopAsync();
    }
}
