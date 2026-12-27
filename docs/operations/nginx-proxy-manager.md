# Running Tidhold behind Nginx Proxy Manager

[Documentation](../README.md) · [Version française](nginx-proxy-manager.fr.md)

Nginx Proxy Manager (NPM) receives the HTTPS requests and passes them to Tidhold. Its defaults suit web pages, not file
transfers: it refuses bodies over 1 MB and copies each upload to its own disk before passing it on. This guide sets it up for
Tidhold.

## Declare the proxy to Tidhold

Set `Tidhold:ReverseProxy:KnownProxies` to the address of the NPM host, as seen from Tidhold. Without it, Tidhold ignores the
`X-Forwarded-For` header, and every request seems to come from NPM: rate limits, lockouts and fail2ban would then target the
proxy instead of the client.

Until the proxy is declared, Tidhold also sees every request as plain HTTP. Its sign-in cookies are sent over HTTPS only, so a
browser gets a page titled "Open Tidhold through its HTTPS address", with the status 400, instead of the interface. The same
page appears when someone opens the address of Tidhold itself, without NPM. `/health/live` and `/health/ready` keep
answering in plain HTTP for `tidholdctl` and the monitoring.

## Proxy host settings

1. In NPM, open the proxy host of Tidhold. Set **Scheme** to `http`, with the address and port of Tidhold (`5000` by
   default). NPM ends HTTPS and passes `X-Forwarded-Proto: https`, which Tidhold reads because NPM is in
   `KnownProxies`. The firewall protects the link between NPM and Tidhold by letting only NPM reach that port. Also turn
   on **Block Common Exploits** and **Websockets Support**.
2. In the **SSL** tab, choose the certificate, then turn on **Force SSL** and **HTTP/2 Support**. Leave HSTS to
   Tidhold, which sends it itself (`Tidhold:Hsts`).
3. In the **Advanced** tab, paste:

   ```nginx
   # Largest upload. Keep it equal to Tidhold:Files:MaximumUploadBytes (10 GiB by default).
   client_max_body_size 10g;

   # Pass uploads and downloads through as they arrive, instead of copying them to NPM's disk first.
   proxy_request_buffering off;
   proxy_buffering off;
   proxy_max_temp_file_size 0;

   # A slow connection may take a long time to send a large file.
   proxy_read_timeout 3600s;
   proxy_send_timeout 3600s;
   ```

4. Save, then send a file larger than 1 MB from the Tidhold interface to check the settings.

## When something goes wrong

| Symptom | Cause |
|---------|-------|
| Uploads over 1 MB fail with "413 Request Entity Too Large" from nginx | `client_max_body_size` is missing or too small. |
| Large uploads stop after 60 seconds | `proxy_read_timeout` is missing. |
| NPM's disk fills up during large uploads | `proxy_request_buffering off` is missing. |
| Chat messages appear only after a reload, or late | Something between the browser and Tidhold holds the stream of events: check that `proxy_buffering off` is set, and that no other proxy or CDN in front buffers responses. Tidhold also sends `X-Accel-Buffering: no`. |
| A WebDAV client cannot connect, or every folder looks empty | Something in front of Tidhold refuses the WebDAV methods (`PROPFIND`, `MKCOL`, `MOVE`, `COPY`, `LOCK`) or drops the `Authorization`, `Depth`, `Destination` and `Overwrite` headers. NPM passes them as they are. A CDN or web application firewall in front may not. |
| Tidhold answers 413 with a JSON problem | The file is larger than `Tidhold:Files:MaximumUploadBytes`. |
| Tidhold answers 507 | The disk of the storage location has less free space than `Tidhold:Storage:MinimumFreeSpaceMegabytes` would leave. |
| A page "Open Tidhold through its HTTPS address" with the status 400 | The server was reached in plain HTTP. Either the browser opened its own address, such as `http://192.168.1.20:5000`, instead of the HTTPS address of NPM, or the request came through NPM but NPM is not in `Tidhold:ReverseProxy:KnownProxies` (or `KnownNetworks`), so Tidhold does not read its `X-Forwarded-Proto: https`. Declare the address of NPM as Tidhold sees it, check that NPM sends `X-Forwarded-Proto`, and restart Tidhold. The log names the address of an undeclared proxy that sends `X-Forwarded-For`. Calls of the API answer the same text as a JSON problem. |
