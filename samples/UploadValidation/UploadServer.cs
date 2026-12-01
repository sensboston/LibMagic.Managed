namespace LibMagic.Managed.Samples;

public static class UploadServer
{
    public const int RequestLimit = 1024 * 1024;
    private const int InspectionLimit = 64 * 1024;

    public static WebApplication Create(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        // Kestrel counts HTTP/1.1 chunk framing too. Bound wire overhead separately
        // so a normally chunked file at the exact payload limit still fits.
        const int framingAllowance = 64 * 1024;
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = RequestLimit + framingAllowance);
        builder.Services.AddSingleton(new Magic(MagicDatabase.Default, MagicFlags.MimeType,
            new MagicOptions { BytesMax = InspectionLimit, TimeZone = TimeZoneInfo.Utc }));
        var app = builder.Build();
        app.MapPost("/uploads", InspectAsync);
        return app;
    }

    private static async Task<IResult> InspectAsync(HttpRequest request, Magic magic, CancellationToken cancellationToken)
    {
        if (request.ContentLength > RequestLimit) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }

        // This endpoint takes one raw file body, not multipart form data. Keep only
        // the prefix but count the whole body: chunked requests have no Content-Length.
        byte[] prefix = new byte[InspectionLimit];
        byte[] scratch = new byte[8192];
        int total = 0;
        while (true)
        {
            int budget = Math.Min(scratch.Length, RequestLimit - total + 1);
            int read = await request.Body.ReadAsync(scratch.AsMemory(0, budget), cancellationToken);
            if (read == 0) { break; }
            if (total + read > RequestLimit) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }
            if (total < prefix.Length)
            {
                scratch.AsSpan(0, Math.Min(read, prefix.Length - total)).CopyTo(prefix.AsSpan(total));
            }
            total += read;
        }

        string type = magic.Identify(prefix.AsSpan(0, Math.Min(total, prefix.Length))).Description;
        return type is "image/gif" or "image/png"
            ? Results.Text(type)
            : Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    }
}
