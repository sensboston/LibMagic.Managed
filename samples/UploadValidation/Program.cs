using LibMagic.Managed.Samples;

await using var app = UploadServer.Create(args);
await app.RunAsync();
