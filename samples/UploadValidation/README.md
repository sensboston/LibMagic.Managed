# Upload validation sample

```sh
dotnet run --project samples/UploadValidation -c Release -f net8.0 -- --urls http://127.0.0.1:5080
curl --data-binary @picture.png http://127.0.0.1:5080/uploads
```

Send one raw file body. The endpoint returns the detected MIME type (200) for
`image/png` or `image/gif`, rejects other results (415), and rejects bodies over
1 MiB (413), including chunked requests. Kestrel allows up to 64 KiB extra
for HTTP/1.1 chunk framing; that is not extra file payload. It does not trust the client filename
or Content-Type. It keeps at most the first 64 KiB for inspection, disables
decompression by default, and never saves or serves the upload. `BytesMax` is
an inspection limit, not a substitute for the separate HTTP body limit.

This is content classification, not malware scanning, image decoding or proof
that the rest of the file is valid. An acceptable prefix can be followed by
unrelated data. Apply application-specific decoding, storage and access rules
before using accepted uploads. Configure any reverse proxy's body limits too.

The sample counts the entire request and inspects its retained prefix. Calling
`IdentifyAsync` on a request body alone would inspect only a bounded prefix,
not enforce the payload limit. See [stream semantics](../../docs/API.md#stream-io-and-cancellation).
